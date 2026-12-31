using BepInEx.Configuration;
using BepInEx.Logging;
using NuclearBindings;

namespace NuclearDualSense
{
    internal enum CursorMode
    {
        CenteredReticle,
        MousePointer,
    }

    // Plain object outside the plugin component: a destroyed plugin component reads as
    // null, which stopped every feature of NuclearSpectator on the user's client.
    internal sealed class Settings
    {
        internal ConfigEntry<bool> Enabled { get; }

        internal ConfigEntry<bool> SwipeLookEnabled { get; }
        internal ConfigEntry<float> OrbitZoomSensitivity { get; }
        internal ConfigEntry<float> SwipeSensitivity { get; }
        internal ConfigEntry<bool> TouchpadEnabled { get; }
        internal ConfigEntry<bool> ClickTogglesMap { get; }
        internal ConfigEntry<CursorMode> Mode { get; }
        internal ConfigEntry<float> PanSensitivity { get; }
        internal ConfigEntry<float> ZoomSensitivity { get; }
        internal ConfigEntry<float> PointerSensitivity { get; }
        internal ConfigEntry<bool> InvertPan { get; }
        internal ConfigEntry<float> ReticleSize { get; }
        internal ConfigEntry<float> ReticleOpacity { get; }

        internal ConfigEntry<bool> TriggersEnabled { get; }
        internal ConfigEntry<float> OverallStrength { get; }
        internal ConfigEntry<float> StiffnessCurve { get; }
        internal ConfigEntry<float> MinimumResistance { get; }
        internal ConfigEntry<float> GroundSteeringFeel { get; }
        internal ConfigEntry<bool> LinearWhenDisabled { get; }
        internal ConfigEntry<float> LinearStrength { get; }
        internal ConfigEntry<int> TestStrengthOverride { get; }

        internal ConfigEntry<bool> GyroEnabled { get; }
        internal ConfigEntry<GyroActivation> GyroActivation { get; }
        internal InputBinding GyroActivate { get; }
        internal InputBinding GyroRecenter { get; }
        internal ConfigEntry<GyroPreset> GyroPreset { get; }
        internal ConfigEntry<float> GyroYawSensitivity { get; }
        internal ConfigEntry<float> GyroPitchSensitivity { get; }
        internal ConfigEntry<bool> GyroInvertYaw { get; }
        internal ConfigEntry<bool> GyroInvertPitch { get; }
        internal ConfigEntry<float> GyroMaxYaw { get; }
        internal ConfigEntry<float> GyroMaxPitch { get; }
        internal ConfigEntry<float> GyroSmoothing { get; }
        internal ConfigEntry<float> GyroDeadzone { get; }
        internal ConfigEntry<float> GyroRecenterTime { get; }

        internal ConfigEntry<bool> HapticsEnabled { get; }
        internal ConfigEntry<float> HapticsOverall { get; }
        internal ConfigEntry<float> HapticsWeapons { get; }
        internal ConfigEntry<float> HapticsBuffetAndDamage { get; }
        internal ConfigEntry<float> HapticsEngine { get; }
        internal ConfigEntry<float> HapticsGroundRoll { get; }

        internal Haptics.HapticsConfig GetHapticsConfig()
            => new Haptics.HapticsConfig(
                Enabled.Value && HapticsEnabled.Value,
                HapticsOverall.Value,
                HapticsWeapons.Value,
                HapticsBuffetAndDamage.Value,
                HapticsEngine.Value,
                HapticsGroundRoll.Value);

        internal Settings(ConfigFile config, ManualLogSource log)
        {
            Enabled = config.Bind("General", "Enabled", true,
                "Master switch. Off turns the touchpad map, the trigger resistance and gyro head look off.");

            const string look = "Touchpad Look";
            SwipeLookEnabled = config.Bind(look, "Enabled", true,
                "Swipe to look and pinch to zoom in third-person orbit view.");
            SwipeSensitivity = config.Bind(look, "Sensitivity", 1f, new ConfigDescription(
                "At 1, a full-width swipe turns the view 180 degrees at normal zoom.",
                new AcceptableValueRange<float>(0.2f, 4f)));

            OrbitZoomSensitivity = config.Bind(look, "Zoom Sensitivity", 1.5f, new ConfigDescription(
                "Spread two fingers to move closer or pinch to pull back. Higher values zoom further.",
                new AcceptableValueRange<float>(0.25f, 4f)));

            const string map = "Touchpad Map";
            TouchpadEnabled = config.Bind(map, "Enabled", true,
                "Use the DualSense touchpad on the expanded map: move the map and zoom with your fingers.");
            ClickTogglesMap = config.Bind(map, "Click Toggles Map", true,
                "Pressing the touchpad down opens and closes the expanded map, like the game's Map key.");
            Mode = config.Bind(map, "Cursor Mode", CursorMode.CenteredReticle,
                "CenteredReticle: one finger moves the map under a fixed aim mark in the middle and two fingers zoom; your controller's Select button picks what is under the mark. "
                + "MousePointer: one finger moves the mouse pointer, two fingers move and zoom the map. Both modes are here for testing; one may be removed before release.");
            PanSensitivity = config.Bind(map, "Pan Sensitivity", 1f, new ConfigDescription(
                "How far the map moves for a finger movement. 1 moves the map about one map width for a swipe across the whole touchpad.",
                new AcceptableValueRange<float>(0.2f, 4f)));
            ZoomSensitivity = config.Bind(map, "Zoom Sensitivity", 1.5f, new ConfigDescription(
                "How much a pinch or spread zooms. Higher zooms further for the same finger movement.",
                new AcceptableValueRange<float>(0.25f, 4f)));
            PointerSensitivity = config.Bind(map, "Pointer Sensitivity", 1f, new ConfigDescription(
                "MousePointer mode only: how far the mouse pointer moves. 1 moves it one screen width for a swipe across the whole touchpad.",
                new AcceptableValueRange<float>(0.2f, 4f)));
            InvertPan = config.Bind(map, "Invert Pan", false,
                "Off: your finger moves the view across the map (like a stick). On: the map follows your finger (like dragging a phone screen).");
            ReticleSize = config.Bind(map, "Reticle Size", 1f, new ConfigDescription(
                "CenteredReticle mode only: size of the aim mark in the middle of the map.",
                new AcceptableValueRange<float>(0.5f, 2.5f)));
            ReticleOpacity = config.Bind(map, "Reticle Opacity", 0.7f, new ConfigDescription(
                "CenteredReticle mode only: how visible the aim mark is. It fades further while you use the mouse.",
                new AcceptableValueRange<float>(0.1f, 1f)));

            const string triggers = "Adaptive Triggers";
            TriggersEnabled = config.Bind(triggers, "Enabled", true,
                "L2 and R2 push back like rudder pedals while you fly. The force is the game's live physics: the aerodynamic force on your rudders, "
                + "tail rotor, fan and yaw nozzle thrust, and the load on the steering wheels on the ground, scaled to each aircraft. Damaged or lost rudders feel weaker or go slack.");
            OverallStrength = config.Bind(triggers, "Overall Strength", 1f, new ConfigDescription(
                "How hard the triggers push back at full load. 1 lets full load reach the firmest level the controller can do (8 of 8); 0.8 stops at about 6 of 8.",
                new AcceptableValueRange<float>(0f, 1f)));
            StiffnessCurve = config.Bind(triggers, "Stiffness Curve", 1.5f, new ConfigDescription(
                "How the resistance builds along the trigger travel. 1 rises evenly; higher keeps the first part light and makes the end of the pull stiff.",
                new AcceptableValueRange<float>(0.5f, 3f)));
            MinimumResistance = config.Bind(triggers, "Minimum Resistance", 0.12f, new ConfigDescription(
                "A light resistance that stays while your rudder works, even when slow. 0 lets the triggers go fully slack at low speed.",
                new AcceptableValueRange<float>(0f, 0.5f)));
            GroundSteeringFeel = config.Bind(triggers, "Ground Steering Feel", 0.3f, new ConfigDescription(
                "Resistance while the steering wheels are on the ground, for taxiing. 0 turns it off.",
                new AcceptableValueRange<float>(0f, 1f)));
            LinearWhenDisabled = config.Bind(triggers, "Linear Triggers When Disabled", false,
                "When Adaptive Triggers is off: on gives L2 and R2 a fixed, even resistance while you fly; off leaves them free.");
            LinearStrength = config.Bind(triggers, "Linear Trigger Strength", 0.45f, new ConfigDescription(
                "How firm the fixed resistance of Linear Triggers When Disabled feels.",
                new AcceptableValueRange<float>(0f, 1f)));
            TestStrengthOverride = config.Bind(triggers, "Test Strength Override", 0, new ConfigDescription(
                "Feel test. 0 is off (normal behaviour). 1 to 8 sends that raw controller resistance level along the whole trigger travel while you fly, "
                + "with or without Adaptive Triggers, so you can feel each of the controller's 8 steps. Set it back to 0 when you are done.",
                new AcceptableValueRange<int>(0, TriggerMath.MaxStrength)));

            const string gyro = "Gyro Head Look";
            GyroEnabled = config.Bind(gyro, "Enabled", false,
                "Turn the cockpit view by turning the DualSense (its motion sensor). Off by default. It adds to the right stick, the mouse and a head tracker (TrackIR and others): "
                + "it never turns them off and they keep working. It does nothing in other views, on the expanded map, in menus or while chat or text entry has the controls.");
            GyroActivation = config.Bind(gyro, "Activation Mode", NuclearDualSense.GyroActivation.Hold,
                "Hold: gyro look works while you hold Activate Binding; when you let go, the view glides back to the centre. Hold needs a control in Activate Binding, or it does nothing. "
                + "Toggle: each press of Activate Binding switches gyro look on or off; switching off glides back to the centre. "
                + "AlwaysOn: gyro look always works in the cockpit view while Enabled is on (no binding needed).");
            GyroActivate = InputBinding.Bind(config, log, gyro, "Activate Binding", "",
                "The control for Activation Mode Hold or Toggle. Unbound by default, so it cannot take a flight control: pick a control you do not use for flying (for example a stick click or a back button). "
                + "The game also still does its own action for that control.");
            GyroRecenter = InputBinding.Bind(config, log, gyro, "Recenter Binding", "",
                "Glide the gyro offset back to the centre. Unbound by default. The game's own view reset (Center) also recenters the gyro, and the head tracker as usual.");
            GyroPreset = config.Bind(gyro, "Feel Preset", NuclearDualSense.GyroPreset.Normal,
                "Normal: full cockpit look. The gyro can turn the view as far as the game's own look limits (165 degrees left and right, 65 up and down), "
                + "with Yaw Sensitivity, Pitch Sensitivity and Smoothing as set. "
                + "TrackIRFine: a small correction layer for use on top of a head tracker: sensitivities times 0.35, at most 25 degrees left and right and 15 up and down, "
                + "and twice the Smoothing plus 0.03 s for a calmer feel. "
                + "Custom: Yaw Sensitivity, Pitch Sensitivity, Smoothing, Max Yaw and Max Pitch exactly as set. Max Yaw and Max Pitch are used only by Custom.");
            GyroYawSensitivity = config.Bind(gyro, "Yaw Sensitivity", 2f, new ConfigDescription(
                "View degrees per degree you turn the controller left or right. 1 turns the view as much as the controller; 2 turns it twice as much. TrackIRFine uses 0.35 times this.",
                new AcceptableValueRange<float>(0.1f, 8f)));
            GyroPitchSensitivity = config.Bind(gyro, "Pitch Sensitivity", 2f, new ConfigDescription(
                "View degrees per degree you tilt the controller up or down. TrackIRFine uses 0.35 times this.",
                new AcceptableValueRange<float>(0.1f, 8f)));
            GyroInvertYaw = config.Bind(gyro, "Invert Yaw", false,
                "Turn the view the other way when you turn the controller left or right.");
            GyroInvertPitch = config.Bind(gyro, "Invert Pitch", false,
                "Tilt the view the other way when you tilt the controller up or down.");
            GyroMaxYaw = config.Bind(gyro, "Max Yaw", 165f, new ConfigDescription(
                "Custom preset only: how far the gyro can turn the view left or right, in degrees.",
                new AcceptableValueRange<float>(5f, 165f)));
            GyroMaxPitch = config.Bind(gyro, "Max Pitch", 65f, new ConfigDescription(
                "Custom preset only: how far the gyro can tilt the view up or down, in degrees. The total view never tilts past straight up or down.",
                new AcceptableValueRange<float>(5f, 89f)));
            GyroSmoothing = config.Bind(gyro, "Smoothing", 0.04f, new ConfigDescription(
                "Seconds the view takes to follow the controller (time constant). 0 follows at once; higher is smoother but slower. TrackIRFine uses twice this plus 0.03.",
                new AcceptableValueRange<float>(0f, 0.5f)));
            GyroDeadzone = config.Bind(gyro, "Deadzone", 1f, new ConfigDescription(
                "Turn rates below this (degrees per second) are ignored, so hand tremor and sensor drift do not move the view. Faster turns lose this amount.",
                new AcceptableValueRange<float>(0f, 10f)));
            GyroRecenterTime = config.Bind(gyro, "Recenter Time", 0.3f, new ConfigDescription(
                "Seconds the glide back to the centre takes (to about 95%). 0 snaps back at once. Gyro input is ignored during the glide.",
                new AcceptableValueRange<float>(0f, 2f)));

            const string haptics = "USB HD Haptics";
            HapticsEnabled = config.Bind(haptics, "Enabled", true,
                "Stream synthesized HD haptics to the DualSense USB 4-channel audio device (channels 3 and 4 only; controller speaker channels 1 and 2 stay silent). "
                + "Stays inactive automatically over Bluetooth or if Windows does not expose 4 channels.");
            HapticsOverall = config.Bind(haptics, "Overall Strength", 0.8f, new ConfigDescription(
                "Master gain for all USB HD haptic effects.",
                new AcceptableValueRange<float>(0f, 1f)));
            HapticsWeapons = config.Bind(haptics, "Weapons Strength", 0.9f, new ConfigDescription(
                "Strength of gun fire pulses.",
                new AcceptableValueRange<float>(0f, 1f)));
            HapticsBuffetAndDamage = config.Bind(haptics, "Buffet And Damage Strength", 0.85f, new ConfigDescription(
                "Strength of AoA/transonic buffet, explosions, hits and touchdown thumps.",
                new AcceptableValueRange<float>(0f, 1f)));
            HapticsEngine = config.Bind(haptics, "Engine Strength", 0.35f, new ConfigDescription(
                "Subtle continuous engine and rotor texture tied to RPM.",
                new AcceptableValueRange<float>(0f, 1f)));
            HapticsGroundRoll = config.Bind(haptics, "Ground Roll Strength", 0.5f, new ConfigDescription(
                "Runway rolling texture while wheels have weight on them.",
                new AcceptableValueRange<float>(0f, 1f)));
            config.Bind(haptics, "Test Haptic Pulse", false, new ConfigDescription(
                "Play a short left-then-right test pulse on DualSense channels 3 and 4 to verify USB HD haptics.",
                null,
                new ConfigurationManagerAttributes
                {
                    HideDefaultButton = true,
                    CustomDrawer = _ =>
                    {
                        if (UnityEngine.GUILayout.Button("Play Test Pulse (L -> R)", UnityEngine.GUILayout.ExpandWidth(true)))
                            Haptics.HapticsController.TriggerTestPulse();
                    },
                }));

            // Earlier builds had Full Stiffness Airspeed; the force now comes from the game's
            // own physics, so drop it from saved files.
            var removed = new ConfigDefinition(triggers, "Full Stiffness Airspeed");
            config.Bind(removed, 0f, new ConfigDescription("Removed setting."));
            config.Remove(removed);

            // Overall Strength defaulted to 0.8 before revision 1, which capped full load at
            // level 6 of 8. Move a saved 0.8 to the new default once.
            var revision = config.Bind("Internal", "Defaults Revision", 0,
                new ConfigDescription("Marks which default changes were applied to this file. Do not edit.", null,
                    new ConfigurationManagerAttributes { Browsable = false }));
            if (revision.Value < 1)
            {
                if (System.Math.Abs(OverallStrength.Value - 0.8f) < 0.0001f) OverallStrength.Value = 1f;
                revision.Value = 1;
            }
            if (revision.Value < 2)
            {
                if (System.Math.Abs(HapticsOverall.Value - 0.7f) < 0.0001f) HapticsOverall.Value = 0.8f;
                if (System.Math.Abs(HapticsEngine.Value - 0.25f) < 0.0001f) HapticsEngine.Value = 0.35f;
                revision.Value = 2;
            }
            config.Save();
        }
    }

    // ConfigurationManager reads this type by name.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable;
        public bool? HideDefaultButton;
        public System.Action<ConfigEntryBase>? CustomDrawer;
    }
}
