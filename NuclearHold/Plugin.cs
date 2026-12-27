using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using NuclearBindings;
using UnityEngine;

namespace NuclearHold
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    public sealed class Plugin : BaseUnityPlugin
    {
        // Settings live outside the component: a destroyed plugin component reads as null,
        // which stopped every feature of NuclearSpectator on the user's client.
        internal static Settings? Instance { get; private set; }
        internal static ManualLogSource? Log { get; private set; }

        private static readonly HashSet<string> Reported = new HashSet<string>();

        private void Awake()
        {
            Log = Logger;
            Instance = new Settings(Config, Logger);

            var harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            harmony.PatchAll(typeof(Plugin).Assembly);
            PhysicalHud.Install(harmony);
            Logger.LogInfo($"Harmony installation owns {harmony.GetPatchedMethods().Count()} patched methods; effective settings: {string.Join("; ", Config.Select(entry => $"[{entry.Key.Section}] {entry.Key.Key}={Convert.ToString(entry.Value.BoxedValue, System.Globalization.CultureInfo.InvariantCulture)}"))}");

            var build = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Plugin).Assembly)?.InformationalVersion;
            Logger.LogInfo($"Loaded {MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} (build {build})");
        }

        // Second driver of the per-frame work; the first is the game's camera LateUpdate.
        private void LateUpdate() => Frame.Tick();

        // The patches keep working without this component, so nothing is torn down here.
        private void OnDestroy()
            => Logger.LogInfo($"Plugin component destroyed at frame {Time.frameCount}, realtime {Time.realtimeSinceStartup:F2}s; the hold keeps running.");

        // One log line per failing feature, so a broken hook cannot flood the log.
        internal static void Report(string feature, Exception error)
        {
            if (Reported.Add(feature)) Log?.LogError($"{feature} failed: {error}");
        }
    }

    // Per-frame work, once per frame whichever driver comes first. Each part has its own
    // failure scope: a broken display must never stop the hold, and the other way round.
    internal static class Frame
    {
        private static int lastFrame = -1;

        internal static void Tick()
        {
            if (Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            try { HoldController.FrameTick(); } catch (Exception error) { Plugin.Report("hold frame tick", error); }
            try { Cue.Tick(); } catch (Exception error) { Plugin.Report("hold cue", error); }
            try { HudDisplay.Tick(); } catch (Exception error) { Plugin.Report("HUD display", error); }
            try { PanelDisplay.Tick(); } catch (Exception error) { Plugin.Report("cockpit panel display", error); }
        }
    }

    internal sealed class Settings
    {
        private const float DefaultClimbRate = 50f;

        internal ConfigEntry<bool> Enabled { get; }

        internal InputBinding ToggleAltitude { get; }
        internal InputBinding ToggleVector { get; }
        internal InputBinding Return { get; }
        internal InputBinding NextRunway { get; }
        internal InputBinding Follow { get; }
        internal InputBinding Toggle { get; }
        internal InputBinding HeadingLeft { get; }
        internal InputBinding HeadingRight { get; }
        internal InputBinding AltitudeUp { get; }
        internal InputBinding AltitudeDown { get; }
        internal ConfigEntry<float> HeadingStep { get; }
        internal ConfigEntry<float> DoubleTapWindow { get; }
        internal ConfigEntry<float> VectorHeadingStep { get; }
        internal ConfigEntry<float> VectorElevationStep { get; }
        internal ConfigEntry<float> AltitudeStepMetres { get; }
        internal ConfigEntry<float> AltitudeStepFeet { get; }
        internal ConfigEntry<bool> SnapToStep { get; }
        internal ConfigEntry<int> FastStepFactor { get; }

        internal ConfigEntry<bool> StickAdjust { get; }
        internal ConfigEntry<bool> StickDisengage { get; }
        internal ConfigEntry<float> TapZoneStart { get; }
        internal ConfigEntry<float> DisengageAt { get; }

        internal ConfigEntry<float> GLimit { get; }
        internal ConfigEntry<float> ClimbRateLimit { get; }
        internal ConfigEntry<float> SwitchOnPathLimit { get; }
        internal ConfigEntry<bool> TerrainAvoidance { get; }
        internal ConfigEntry<float> FollowHeight { get; }
        internal ConfigEntry<float> CollisionMargin { get; }
        internal ConfigEntry<bool> ReturnAfterTerrain { get; }

        internal ConfigEntry<bool> ShowHud { get; }
        internal ConfigEntry<bool> ShowPanel { get; }
        internal ConfigEntry<bool> ShowMessages { get; }
        internal ConfigEntry<bool> Sound { get; }
        internal ConfigEntry<float> SoundVolume { get; }

        internal Settings(ConfigFile config, ManualLogSource log)
        {
            const string general = "General";
            Enabled = config.Bind(general, "Enabled", true,
                "Altitude Hold, Vector Hold, Terrain Follow and RTB for your own aircraft.");

            const string controls = "Controls";
            Toggle = InputBinding.Bind(config, log, controls, "Toggle Hold", "",
                "Tap once for Altitude Hold or twice for Vector Hold. Repeat the active mode to switch off.", allowFullMap: true);
            ToggleAltitude = InputBinding.Bind(config, log, controls, "Toggle Altitude Hold", "",
                "Press to hold heading and altitude immediately. Press again to disengage.", allowFullMap: true);
            ToggleVector = InputBinding.Bind(config, log, controls, "Toggle Vector Hold", "",
                "Press to hold your flight path immediately. Press again to disengage.", allowFullMap: true);
            Return = InputBinding.Bind(config, log, controls, "Toggle RTB", "",
                "Fly the approach to a friendly runway. Control power and take over to land.", allowFullMap: true);
            NextRunway = InputBinding.Bind(config, log, controls, "Next RTB Runway", "",
                "Cycle suitable friendly runways while RTB is active.", allowFullMap: true);
            Follow = InputBinding.Bind(config, log, controls, "Toggle Terrain Follow", "",
                "Hold heading and radar height. Use Altitude Up and Down to adjust height. Press again to disengage.", allowFullMap: true);
            DoubleTapWindow = config.Bind(controls, "Double Tap Window", 0.30f, new ConfigDescription(
                "Applies only to Toggle Hold. Zero disables double taps. Separate mode buttons always act immediately.", new AcceptableValueRange<float>(0f, 0.8f)));
            VectorHeadingStep = config.Bind(controls, "Vector Course Step", 1f, new ConfigDescription(
                "Degrees of ground track per horizontal step in Vector Hold.", new AcceptableValueRange<float>(0.1f, 15f)));
            VectorElevationStep = config.Bind(controls, "Vector Elevation Step", 0.5f, new ConfigDescription(
                "Degrees of climb or descent per vertical step in Vector Hold.", new AcceptableValueRange<float>(0.1f, 5f)));
            HeadingLeft = InputBinding.Bind(config, log, controls, "Heading Left", "",
                "Turns the target heading left by one step while the hold is on. Hold it to repeat. Not bound by default.", allowFullMap: true);
            HeadingRight = InputBinding.Bind(config, log, controls, "Heading Right", "",
                "Turns the target heading right by one step while the hold is on. Hold it to repeat. Not bound by default.", allowFullMap: true);
            AltitudeUp = InputBinding.Bind(config, log, controls, "Altitude Up", "",
                "Raises the target altitude by one step while the hold is on. Hold it to repeat. Not bound by default.", allowFullMap: true);
            AltitudeDown = InputBinding.Bind(config, log, controls, "Altitude Down", "",
                "Lowers the target altitude by one step while the hold is on. Hold it to repeat. Not bound by default.", allowFullMap: true);
            HeadingStep = config.Bind(controls, "Heading Step", 5f, new ConfigDescription(
                "Degrees per step of the target heading: one press of a binding or one small push of the stick.", new AcceptableValueRange<float>(1f, 45f)));
            AltitudeStepMetres = config.Bind(controls, "Altitude Step (m)", 2f, new ConfigDescription(
                "Metres per step of the target altitude, when the game shows metric units.", new AcceptableValueRange<float>(1f, 1000f)));
            AltitudeStepFeet = config.Bind(controls, "Altitude Step (ft)", 10f, new ConfigDescription(
                "Feet per step of the target altitude, when the game shows imperial units.", new AcceptableValueRange<float>(5f, 5000f)));
            SnapToStep = config.Bind(controls, "Snap To Step", true,
                "A step goes to the next multiple of the step size: with 5 degrees, 233 goes to 235 and then 240. Off: a step adds its size, so 233 goes to 238.");
            FastStepFactor = config.Bind(controls, "Fast Step Factor", 5, new ConfigDescription(
                "Altitude only. While you hold a binding or a small push for more than about 1.5 seconds, each repeat is this many altitude steps at once (with the defaults: 10 m). 1 keeps every repeat a single step.", new AcceptableValueRange<int>(1, 20)));

            const string stick = "Stick";
            StickAdjust = config.Bind(stick, "Stick Adjust", true,
                "While the hold is on, a small push of the stick changes the targets: left and right the heading, forward and back the altitude. Off: only the bindings change them.");
            StickDisengage = config.Bind(stick, "Stick Disengage", true,
                "A large push of the stick switches the hold off and gives you the aircraft.");
            TapZoneStart = config.Bind(stick, "Small Push Starts At", 0.12f, new ConfigDescription(
                "Stick travel (0 to 1) at which a small push starts to count. Below it nothing happens.", new AcceptableValueRange<float>(0.03f, 0.5f)));
            DisengageAt = config.Bind(stick, "Large Push Starts At", 0.6f, new ConfigDescription(
                "Stick travel (0 to 1) at which the hold switches off.", new AcceptableValueRange<float>(0.2f, 1f)));

            const string flight = "Flight";
            TerrainAvoidance = config.Bind(flight, "Terrain Avoidance", true,
                "Look ahead and climb over terrain in Altitude and Vector Hold. Terrain Follow and RTB always check for collisions. The pilot controls power. A late or steep obstacle can still cause a crash.");
            CollisionMargin = config.Bind(flight, "Collision Margin (m)", 1f, new ConfigDescription(
                "Extra space on each side of the aircraft collision box.", new AcceptableValueRange<float>(0f, 50f)));
            FollowHeight = config.Bind(flight, "Terrain Follow Height (m)", 20f, new ConfigDescription(
                "Initial radar height for Terrain Follow. You control power.", new AcceptableValueRange<float>(1f, 500f)));
            ReturnAfterTerrain = config.Bind(flight, "Return To Previous Altitude", false,
                "Altitude Hold only. Descend to the selected altitude after the route clears. Off keeps the higher altitude. Vector Hold levels out after avoidance.");
            GLimit = config.Bind(flight, "G Limit", 6.5f, new ConfigDescription(
                "Maximum planned g in turns and pull-ups. The aircraft may have less lift available.", new AcceptableValueRange<float>(1.5f, 9f)));
            ClimbRateLimit = config.Bind(flight, "Climb Rate Limit", DefaultClimbRate, new ConfigDescription(
                "Rate limit in m/s for ordinary altitude changes. Terrain recovery, Terrain Follow and Vector Hold use the aircraft's flight-path limit.", new AcceptableValueRange<float>(1f, 150f)));

            SwitchOnPathLimit = config.Bind(flight, "Switch-On Path Limit", 20f, new ConfigDescription(
                "The hold does not switch on while your flight path climbs or descends steeper than this, in degrees. It then shows HOLD NOT AVAILABLE - too steep. Levelling off from a steep climb costs much altitude.", new AcceptableValueRange<float>(5f, 45f)));

            // 0.1.0 had Flight / Bank Limit (fixed 25 degrees) and a climb rate limit of 15 m/s.
            // Once per file: drop the old key and move a climb rate still at the old default.
            var revision = config.Bind("Internal", "Defaults Revision", 0,
                new ConfigDescription("Marks which default changes were applied to this file. Do not edit.", null,
                    new ConfigurationManagerAttributes { Browsable = false }));
            if (revision.Value < 1)
            {
                var bankLimit = new ConfigDefinition(flight, "Bank Limit");
                config.Bind(bankLimit, "", new ConfigDescription("Removed setting."));
                config.Remove(bankLimit);
                if (ClimbRateLimit.Value == 15f) ClimbRateLimit.Value = DefaultClimbRate;
                revision.Value = 1;
                config.Save();
            }
            // Up to the first 0.2.0 build the steps were coarse (5 degrees, 100 m, 500 ft). Steps
            // still at those defaults move to the fine ones.
            if (revision.Value < 2)
            {
                if (HeadingStep.Value == 5f) HeadingStep.Value = 1f;
                if (AltitudeStepMetres.Value == 100f) AltitudeStepMetres.Value = 10f;
                if (AltitudeStepFeet.Value == 500f) AltitudeStepFeet.Value = 50f;
                revision.Value = 2;
                config.Save();
            }
            // 0.2.1 had 1 degree, 10 m and 50 ft. User decision 2026-11-29: 5 degrees, 2 m (10 ft).
            if (revision.Value < 3)
            {
                if (HeadingStep.Value == 1f) HeadingStep.Value = 5f;
                if (AltitudeStepMetres.Value == 10f) AltitudeStepMetres.Value = 2f;
                if (AltitudeStepFeet.Value == 50f) AltitudeStepFeet.Value = 10f;
                revision.Value = 3;
                config.Save();
            }

            const string display = "Display";
            ShowHud = config.Bind(display, "Show On HUD", true,
                "Show heading and altitude targets, VEC course and angle with a diamond flight-path marker, TF radar height and CLB altitude during terrain avoidance.");
            ShowPanel = config.Bind(display, "Show On Cockpit Screen", true,
                "While the hold is on, the cockpit screen's fuel, heat and throttle gauges give their place to a HOLD panel with both targets. The gauges return when the hold goes off. The CI-22 Cricket has no such panel.");
            ShowMessages = config.Bind(display, "Show Messages", true,
                "Show a short line in the game's own message area when the hold switches on, and why it switched off.");
            Sound = config.Bind(display, "Sound", true,
                "Play a short tone when the hold switches on and another when it switches off.");
            SoundVolume = config.Bind(display, "Sound Volume", 0.5f, new ConfigDescription(
                "Volume of the hold tones.", new AcceptableValueRange<float>(0f, 1f)));
        }
    }

    // Read by name by BepInEx Configuration Manager.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
    }
}
