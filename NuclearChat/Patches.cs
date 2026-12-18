using HarmonyLib;
using Mirage;
using NuclearOption.Chat;
using NuclearOption.Networking;
using System;

namespace NuclearChat
{
    // What the game is about to show. The hooks below fill it just before the game
    // formats a message, and the MessageFeed.Enqueue hook reads it for the first line.
    // The game still builds every line itself (filters, colours, links), so a line
    // without context is shown exactly as the game wrote it.
    internal enum Source { None, Kill, Repair, Join, Leave, JoinFaction, Deployed, PlayerChat }

    internal sealed class KillInfo
    {
        internal PersistentUnit? Killer;
        internal PersistentUnit Victim = null!;
        internal KillType Type;
        internal KillCause Cause;
        internal bool Own;
        internal bool PlayerInvolved;
    }

    internal static class Context
    {
        internal static Source Source;
        internal static KillInfo? Kill;
        internal static string? Name;
        internal static string? PlayerKey;
        internal static Arrival Arrival;
        internal static bool Drop; // nobody left: the game is only cleaning up
        internal static string? Sender;

        internal static void Clear()
        {
            Source = Source.None;
            Kill = null;
            Name = null;
            PlayerKey = null;
            Arrival = Arrival.Joined;
            Drop = false;
            Sender = null;
        }
    }

    [HarmonyPatch(typeof(MessageFeed), nameof(MessageFeed.Enqueue))]
    internal static class EnqueuePatch
    {
        private static bool Prefix(MessageFeed __instance, string text)
        {
            var settings = Plugin.Instance;
            if (settings == null || !settings.Enabled.Value) return true;
            var feed = View.FeedOf(__instance);
            if (feed == null) return true;
            try
            {
                Store.Add(feed.Value, text);
                return false;
            }
            catch (Exception error)
            {
                Plugin.Report("add message", error);
                return true;
            }
            finally
            {
                Context.Clear();
            }
        }
    }

    [HarmonyPatch(typeof(MessageUI), "Awake")]
    internal static class AwakePatch
    {
        private static void Postfix(MessageUI __instance)
        {
            try { View.Attach(__instance); }
            catch (Exception error) { Plugin.Report("attach panel", error); }
        }
    }

    [HarmonyPatch(typeof(MessageUI), "LateUpdate")]
    internal static class LateUpdatePatch
    {
        private static void Postfix(MessageUI __instance)
        {
            try { View.Tick(__instance); }
            catch (Exception error) { Plugin.Report("panel update", error); }
        }
    }

    // The game hides the box when its own feeds are empty; they stay empty while the
    // mod shows the messages, so the box stays up while the mod has lines to show.
    // Runs first, so other mods that hide the box (NuclearCinema) still win.
    [HarmonyPatch(typeof(MessageUI), "ShouldHide")]
    [HarmonyPriority(Priority.First)]
    internal static class ShouldHidePatch
    {
        private static void Postfix(ref bool __result)
        {
            if (__result && View.HasVisible && !PlayerSettings.cinematicMode) __result = false;
        }
    }

    // The /clear chat command.
    [HarmonyPatch(typeof(MessageUI), nameof(MessageUI.ClearMessages))]
    internal static class ClearPatch
    {
        private static void Postfix() => Store.Clear(Feed.Chat);
    }

    [HarmonyPatch(typeof(MessageManager), "UserCode_RpcKillMessage_-1524228520")]
    internal static class KillPatch
    {
        private static void Prefix(PersistentID killerID, PersistentID killedID, KillType killedType, KillCause cause)
        {
            try
            {
                if (!UnitRegistry.TryGetPersistentUnit(killedID, out var victim)) return;
                UnitRegistry.TryGetPersistentUnit(killerID, out var killer);
                Context.Source = Source.Kill;
                Context.Kill = new KillInfo
                {
                    Killer = killer,
                    Victim = victim,
                    Type = killedType,
                    Cause = cause,
                    Own = GameManager.IsLocalPlayer(victim.player) || (killer != null && GameManager.IsLocalPlayer(killer.player)),
                    PlayerInvolved = victim.player != null || (killer != null && killer.player != null),
                };
            }
            catch (Exception error) { Plugin.Report("kill context", error); Context.Clear(); }
        }

        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(MessageManager), "UserCode_RpcRepairMessage_1444052622")]
    internal static class RepairPatch
    {
        private static void Prefix() => Context.Source = Source.Repair;
        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.JoinMessage))]
    internal static class JoinPatch
    {
        private static void Prefix(Player joinedPlayer)
        {
            try
            {
                if (joinedPlayer == null) return;
                Context.Arrival = Session.Arrived(joinedPlayer);
                Context.PlayerKey = Session.KeyOf(joinedPlayer);
                Context.Name = joinedPlayer.GetDisplayName(PlayerNameContext.ChatOrLeaderboard);
                Context.Source = Source.Join;
            }
            catch (Exception error) { Plugin.Report("join context", error); Context.Clear(); }
        }

        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.DisconnectedMessage))]
    internal static class LeavePatch
    {
        private static void Prefix(Player player)
        {
            try
            {
                if (player == null) return;
                Context.Drop = !Session.Left(player);
                Context.PlayerKey = Session.KeyOf(player);
                Context.Name = player.GetDisplayName(PlayerNameContext.ChatOrLeaderboard);
                Context.Source = Source.Leave;
            }
            catch (Exception error) { Plugin.Report("leave context", error); Context.Clear(); }
        }

        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(MessageManager), "UserCode_RpcPlayerJoinFactionMessage_156835807")]
    internal static class JoinFactionPatch
    {
        private static void Prefix() => Context.Source = Source.JoinFaction;
        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(MessageManager), nameof(MessageManager.AircraftDeployedMessage))]
    internal static class DeployedPatch
    {
        private static void Prefix() => Context.Source = Source.Deployed;
        private static void Finalizer() => Context.Clear();
    }

    [HarmonyPatch(typeof(ChatManager), "UserCode_TargetReceiveMessage_1307761090")]
    internal static class PlayerChatPatch
    {
        private static void Prefix(Player player)
        {
            Context.Source = Source.PlayerChat;
            Context.Sender = player != null ? player.SteamID.ToString() : null;
        }

        private static void Finalizer() => Context.Clear();
    }

    // Your connection is gone and the client removes every object, every player included.
    [HarmonyPatch(typeof(ClientObjectManager), nameof(ClientObjectManager.DestroyAllClientObjects))]
    internal static class DisconnectPatch
    {
        private static void Prefix() => Session.Disconnecting = true;
        private static void Finalizer() => Session.Disconnecting = false;
    }

    // The server tells its clients to wait for the next map; it removes the players after that.
    [HarmonyPatch(typeof(NetworkManagerNuclearOption), "HandleLoadWaitingMessage")]
    internal static class MapEndPatch
    {
        private static void Prefix() => Session.MapEnding();
    }
}
