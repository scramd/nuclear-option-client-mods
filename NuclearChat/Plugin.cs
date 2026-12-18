using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NuclearChat
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public sealed class Plugin : BaseUnityPlugin
    {
        // Plain objects, not the plugin component: BepInEx can destroy its shared manager
        // object (and this component) early, and the mod must keep running after that.
        internal static Settings? Instance { get; private set; }
        internal static ManualLogSource? Log { get; private set; }

        private static readonly HashSet<string> Reported = new HashSet<string>();
        private static Harmony? harmony;

        private void Awake()
        {
            Log = Logger;
            Instance = new Settings(Config);
            try
            {
                harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
                harmony.PatchAll(typeof(Plugin).Assembly);
            }
            catch (Exception error)
            {
                Logger.LogError("Harmony patching failed; the game's own chat panel stays in use: " + error);
            }
            Logger.LogInfo($"Loaded {MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION}; {harmony?.GetPatchedMethods().Count() ?? 0} patched methods.");
        }

        // Deliberately keeps patches: this also runs when BepInEx destroys its shared
        // manager object during normal play, and the patches keep the mod going.
        private void OnDestroy()
            => Logger.LogInfo($"Plugin component destroyed at frame {Time.frameCount}; the chat panel keeps running.");

        // Logs each failure scope once per process, with its stack.
        internal static void Report(string scope, Exception error)
        {
            if (Reported.Add("error:" + scope)) Log?.LogError($"{scope} failed: {error}");
        }
    }

    internal sealed class Settings
    {
        // The game's own values (0.34.6 chat panel), used as defaults where the
        // mod keeps the game's look.
        internal const float GameWidth = 600f;
        internal const float GameFontSize = 16f;
        internal const int GameMaxLines = 20;

        internal ConfigEntry<bool> Enabled { get; }

        internal ConfigEntry<float> Width { get; }
        internal ConfigEntry<float> FontSize { get; }
        internal ConfigEntry<int> MaxLines { get; }
        internal ConfigEntry<float> HistoryHeight { get; }
        internal ConfigEntry<float> HistoryMinutes { get; }
        internal ConfigEntry<bool> HistoryKillFeed { get; }

        internal ConfigEntry<float> ChatTime { get; }
        internal ConfigEntry<float> KillFeedTime { get; }
        internal ConfigEntry<float> TimePerCharacter { get; }

        internal ConfigEntry<bool> Grouping { get; }
        internal ConfigEntry<bool> RepeatCounter { get; }
        internal ConfigEntry<bool> KillBursts { get; }
        internal ConfigEntry<float> KillBurstWindow { get; }
        internal ConfigEntry<bool> JoinLeave { get; }
        internal ConfigEntry<bool> SmallEvents { get; }
        internal ConfigEntry<bool> FrontSummary { get; }
        internal ConfigEntry<bool> ChatRuns { get; }

        internal event Action? Changed;

        internal Settings(ConfigFile config)
        {
            const string general = "General";
            const string panel = "Panel";
            const string timing = "Timing";
            const string grouping = "Grouping";

            Enabled = config.Bind(general, "Enabled", true,
                "Master switch. Off: the game's own chat panel, as without the mod.");

            Width = config.Bind(panel, "Width", GameWidth,
                new ConfigDescription("Width of the chat box in pixels at 1080p (the game scales it with the screen). The game's own width is 600.", new AcceptableValueRange<float>(300f, 1600f)));
            FontSize = config.Bind(panel, "Font Size", GameFontSize,
                new ConfigDescription("Text size of chat and kill feed. The game's own size is 16.", new AcceptableValueRange<float>(10f, 40f)));
            MaxLines = config.Bind(panel, "Max Lines", GameMaxLines,
                new ConfigDescription("While the chat is closed: the most chat lines shown at the same time, and the most kill feed lines (the game's Kill Feed Lines setting can lower that). The game shows 20 of each.", new AcceptableValueRange<int>(1, 60)));
            HistoryHeight = config.Bind(panel, "History Height", 400f,
                new ConfigDescription("While the chat is open: height in pixels (at 1080p) of the history above the text field. Scroll it with the mouse wheel over the box, or Page Up and Page Down.", new AcceptableValueRange<float>(100f, 1000f)));
            HistoryMinutes = config.Bind(panel, "History Minutes", 30f,
                new ConfigDescription("How many minutes of messages the history keeps.", new AcceptableValueRange<float>(1f, 240f)));
            HistoryKillFeed = config.Bind(panel, "History Includes Kill Feed", true,
                "While the chat is open, the history shows the kill feed lines between the chat lines, in the order they came, and the separate kill feed area is hidden. Off: the history shows only chat and game messages, and the kill feed stays as it is.");

            ChatTime = config.Bind(timing, "Chat Message Time", 12f,
                new ConfigDescription("Seconds a chat or game message stays on screen while the chat is closed, before the time per character is added. The game uses 8.", new AcceptableValueRange<float>(1f, 600f)));
            KillFeedTime = config.Bind(timing, "Kill Feed Time", 8f,
                new ConfigDescription("Seconds a kill feed line stays on screen, before the time per character is added. The game uses 5.", new AcceptableValueRange<float>(1f, 600f)));
            TimePerCharacter = config.Bind(timing, "Time Per Character", 0.2f,
                new ConfigDescription("Extra seconds for each character of a message, so long messages stay longer. Counted like the game counts it, colour codes included. The game uses 0.2.", new AcceptableValueRange<float>(0f, 2f)));

            Grouping = config.Bind(grouping, "Enabled", true,
                "Master switch for all grouping. Your own kills and deaths always get their own line, and the text of player chat is never changed (except the repeat counter).");
            RepeatCounter = config.Bind(grouping, "Repeat Counter", true,
                "The same line again within 60 seconds is not added again: the earlier line gets a counter (x3) and moves to the bottom.");
            KillBursts = config.Bind(grouping, "Kill Bursts", true,
                "Kills by the same attacker close together become one line (\"Bram destroyed T-90 x2, Linebacker\"). With more than four different targets the line shows counts by type instead. Kills without an attacker (crashed, sank) group the same way.");
            KillBurstWindow = config.Bind(grouping, "Kill Burst Window", 8f,
                new ConfigDescription("Seconds after the last kill in which a new kill by the same attacker still joins its line.", new AcceptableValueRange<float>(1f, 60f)));
            JoinLeave = config.Bind(grouping, "Join And Leave", true,
                "Players who join or leave within 30 seconds share one line. A player who leaves and joins again in that time shows as reconnected.");
            SmallEvents = config.Bind(grouping, "Small Events", true,
                "Repairs within 30 seconds share one line, and aircraft deployed at the same airbase within 30 seconds share one line.");
            FrontSummary = config.Bind(grouping, "AI Front Summary", false,
                "Kills where no player is the attacker or the target are not shown one by one. Every 20 seconds one line shows what each side lost. Kills that involve a player always show.");
            ChatRuns = config.Bind(grouping, "Chat Runs", false,
                "Several messages in a row from the same player show the name once; the next messages are indented under it.");

            config.SettingChanged += (_, _) => Changed?.Invoke();
        }
    }
}
