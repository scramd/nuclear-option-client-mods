using System.Collections.Generic;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NuclearChat
{
    // What a join message of the game really means.
    internal enum Arrival
    {
        Joined, // came in after you
        Here,   // was on the server before you
        Back,   // left a moment ago and is back
        Silent, // no news: you yourself, or a player who was here before the map change
    }

    // The game sends "X joined the game" for every player object it creates and
    // "X Disconnected" for every one it removes. It also does both when you connect, when you
    // leave and when the server changes the map, and then nobody joined or left. The game's
    // own box dies with the scene, so most of that never shows there; the mod's history stays.
    internal static class Session
    {
        private const float BackWindow = 300f;
        private const float StayedWindow = 180f;

        private static INetworkPlayer? connection;
        private static readonly HashSet<string> present = new HashSet<string>();
        private static readonly HashSet<string> carried = new HashSet<string>();
        private static readonly Dictionary<string, float> left = new Dictionary<string, float>();
        private static float carriedUntil;

        // The server is changing the map: it removes all player objects.
        private static bool mapEnding;
        // Your connection is gone: the client removes all objects.
        internal static bool Disconnecting;

        private static bool TearingDown => Disconnecting || mapEnding || !GameManager.gameState.IsSingleOrMultiplayer();

        private static INetworkPlayer? Connection()
        {
            var manager = NetworkManagerNuclearOption.i;
            return manager != null && manager.Client != null ? manager.Client.Player : null;
        }

        // A new chat box, so a new map: on the same connection it is a map change, else another server.
        internal static void NewBox()
        {
            var current = Connection();
            bool sameServer = current != null && ReferenceEquals(current, connection);
            connection = current;
            mapEnding = false;
            Disconnecting = false;
            carried.Clear();
            if (sameServer)
            {
                carried.UnionWith(present);
                carriedUntil = Time.realtimeSinceStartup + StayedWindow;
                Store.CloseAll();
            }
            else
            {
                left.Clear();
                Store.Reset();
            }
            present.Clear();
        }

        internal static void MapEnding() => mapEnding = true;

        internal static string KeyOf(Player player)
            => player.SteamID != 0 ? player.SteamID.ToString() : "net" + player.NetId;

        internal static Arrival Arrived(Player player)
        {
            var key = KeyOf(player);
            float now = Time.realtimeSinceStartup;
            present.Add(key);
            bool stayed = carried.Remove(key) && now < carriedUntil;
            bool back = left.TryGetValue(key, out float at) && now - at <= BackWindow;
            left.Remove(key);
            if (stayed) return Arrival.Silent;
            if (back) return Arrival.Back;
            // The server numbers its objects in order, so a lower number was there before you.
            var own = Connection()?.Identity;
            if (own == null || player.NetId < own.NetId) return Arrival.Here;
            return player.NetId == own.NetId ? Arrival.Silent : Arrival.Joined;
        }

        // False: nobody left, the game only cleans up.
        internal static bool Left(Player player)
        {
            if (TearingDown) return false;
            var key = KeyOf(player);
            present.Remove(key);
            left[key] = Time.realtimeSinceStartup;
            return true;
        }
    }
}
