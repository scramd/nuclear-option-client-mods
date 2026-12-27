using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearBindings;
using Rewired;
using UnityEngine;

namespace NuclearMinimap
{
    [BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
    [BepInIncompatibility("dev.dikka.nuclearmfdmap")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static Plugin? Instance;
        private ConfigEntry<bool> enabledSetting = null!;
        private ConfigEntry<bool> automaticZoom = null!;
        private ConfigEntry<float> switchSpeed = null!;
        private ConfigEntry<float> startingZoom = null!;
        private ConfigEntry<MapOrientation> orientation = null!;
        private InputBinding zoomIn = null!, zoomOut = null!;
        private ConfigEntry<float> zoomSpeed = null!, holdThreshold = null!;
        private ConfigEntry<bool> consumeBindings = null!;
        private readonly LiveMapControls controls = new LiveMapControls();
        private readonly MapInputConsumption input = new MapInputConsumption();
        private Harmony? harmony;
        private int warnings;
        private bool FeatureEnabled => isActiveAndEnabled && enabledSetting.Value;

        private void Awake()
        {
            Instance = this;
            MinimapConfigMigration.Import(Config, Logger);
            enabledSetting = Config.Bind("General", "Enabled", true, "Enable HUD minimap orientation and hold zoom.");
            automaticZoom = Config.Bind("Display", "Automatic Zoom", true,
                "Show 2.5 km in each direction while taxiing. Fit the 10 km ring at the selected speed or on liftoff. Manual zoom lasts until the next switch.");
            switchSpeed = Config.Bind("Display", "Zoom Out Speed (m/s)", MapZoom.DefaultSwitchSpeed,
                new ConfigDescription("Automatic Zoom switches to the 10 km view at this speed or at liftoff, whichever comes first. 30 m/s is 108 km/h or about 58 kt.",
                    new AcceptableValueRange<float>(1f, 150f)));
            startingZoom = Config.Bind("Display", "Starting Zoom", MapZoom.Starting,
                new ConfigDescription("Initial HUD minimap zoom when Automatic Zoom is off. The game's default is 2. Lower values show more terrain.",
                    new AcceptableValueRange<float>(MapZoom.Minimum, MapZoom.Maximum)));
            orientation = Config.Bind("Display", "Minimap Orientation", MapOrientation.NorthUp,
                "HeadingUp rotates the minimap with your aircraft; NorthUp keeps north at the top. Applies to the HUD minimap. The expanded map keeps its native orientation and controls.");
            BindZoomControls();
            zoomSpeed = Config.Bind("Controls", "Zoom Speed", 1f, new ConfigDescription("Zoom doublings per second of held input. Applies to the HUD minimap; menus, text entry and unfocused windows suspend input.", new AcceptableValueRange<float>(.1f, 5f)));
            consumeBindings = Config.Bind("Controls", "Consume Zoom Bindings", true,
                "Short taps replay their normal game bindings on release; long holds zoom without firing those bindings. Other bindings for the same action still work. Turn off to also allow native actions during zoom holds. Menus and the expanded map keep native controls; saved assignments are preserved.");
            holdThreshold = Config.Bind("Controls", "Zoom Hold Delay", .3f,
                new ConfigDescription("Seconds before a press becomes map zoom. With Consume Zoom Bindings on, release earlier to trigger the normal game binding; reaching this delay consumes the press instead. Normal taps therefore wait until release.", new AcceptableValueRange<float>(.1f, 1f)));
            harmony = new Harmony(MyPluginInfo.PLUGIN_GUID);
            harmony.PatchAll(typeof(Plugin).Assembly);
            StartInput();
            Logger.LogInfo("Loaded NuclearMinimap " + MyPluginInfo.PLUGIN_VERSION + " build=" + typeof(Plugin).Assembly.ManifestModule.ModuleVersionId + " owned patches=" + harmony.GetPatchedMethods().Count());
        }

        // 0.4.x and older kept each zoom direction in a keyboard shortcut, a generic controller
        // control and shared device rows. They move once into one binding per direction.
        private void BindZoomControls()
        {
            bool saved = BindingMigration.IsSaved(Config, "Controls", "Zoom In") || BindingMigration.IsSaved(Config, "Controls", "Zoom Out");
            bool converted = MinimapBindingMigration.Convert(
                BindingMigration.TakeLegacy(Config, "Controls", "Hold Zoom In"), BindingMigration.TakeLegacy(Config, "Controls", "Hold Zoom Out"),
                BindingMigration.TakeLegacy(Config, "Controls", "Controller Hold Zoom In"), BindingMigration.TakeLegacy(Config, "Controls", "Controller Hold Zoom Out"),
                BindingMigration.TakeLegacy(Config, "Controls", "Device Zoom Bindings"), out var inText, out var outText, out var problem);
            zoomIn = InputBinding.Bind(Config, Logger, "Controls", "Zoom In", "Gamepad:DPadUp",
                "Hold to zoom the HUD minimap in. Defaults to gamepad D-pad up (or the hat of another assigned controller). A joystick binding replaces the gamepad defaults on that joystick.");
            zoomOut = InputBinding.Bind(Config, Logger, "Controls", "Zoom Out", "Gamepad:DPadDown",
                "Hold to zoom the HUD minimap out. Defaults to gamepad D-pad down. Holding both directions cancels zoom.");
            zoomIn.RowNote = zoomOut.RowNote = AxisNote;
            if (converted && !saved)
            {
                zoomIn.Entry.Value = inText; zoomOut.Entry.Value = outText;
                Logger.LogInfo("Moved saved zoom controls into Zoom In = '" + inText + "' and Zoom Out = '" + outText + "'.");
            }
            if (problem.Length > 0) Logger.LogWarning("Minimap zoom bindings: " + problem);
            if (converted) Config.Save();
        }

        // Consumption cannot take full-axis or analog game controls on a zoom axis; say so in F1.
        private static string AxisNote(BindingRow row)
        {
            if (row.Kind != RowKind.Device || !row.IsAxis || !ReInput.isReady) return "";
            var controller = BindingInput.Resolve(row, BindingInput.Devices());
            var player = ReInput.players.GetPlayer(0);
            if (controller == null || player == null) return "";
            foreach (var map in player.controllers.maps.GetAllMaps())
            {
                if (!map.enabled || map.controllerType != controller.type || map.controllerId != controller.id) continue;
                foreach (var element in map.AllMaps)
                {
                    if (!element.enabled || element.elementIdentifierId != row.ElementId || element.elementType != ControllerElementType.Axis) continue;
                    var action = ReInput.mapping.GetAction(element.actionId);
                    if (element.axisRange == AxisRange.Full || action == null || action.type != InputActionType.Button)
                        return "This axis also has game controls. Those controls remain active while zooming.";
                }
            }
            return "";
        }

        internal void BeforeMapUpdate(DynamicMap value)
        {
            try
            {
                if (!FeatureEnabled) { RestoreControls(); return; }
                controls.Update(value, orientation.Value, automaticZoom.Value, startingZoom.Value, switchSpeed.Value, input.ZoomInHeld, input.ZoomOutHeld, zoomSpeed.Value);
            }
            catch (Exception error) { RestoreControls(); Report(error); }
        }
        internal void AfterMapCenter(DynamicMap value)
        {
            if (!FeatureEnabled) return;
            try { controls.ApplyPose(value, orientation.Value); }
            catch (Exception error) { Report(error); }
        }
        private void Report(Exception error) { if (warnings++ < 6) Logger.LogWarning("HUD minimap: " + error); }
        private void RestoreControls()
        {
            try { controls.Restore(); }
            catch (Exception error) { Report(error); }
        }
        private bool InputAvailable()
        {
            var native = SceneSingleton<DynamicMap>.i;
            return FeatureEnabled && !DynamicMap.mapMaximized &&
                CameraStateManager.cameraMode == CameraMode.cockpit && LiveMapControls.ControlledAircraft() != null &&
                native != null && native.isActiveAndEnabled && !zoomIn.Capturing && !zoomOut.Capturing && !MapHoldInput.IsBlocked();
        }
        private void StartInput() => input.Start(InputAvailable, () => zoomIn.Rows, () => zoomOut.Rows, () => consumeBindings.Value, () => holdThreshold.Value,
            (inward, source) => (inward ? zoomIn : zoomOut).LogFired(source), Report);
        private void CancelCapture() { zoomIn?.CancelCapture(); zoomOut?.CancelCapture(); }
        private void OnEnable() { if (harmony != null) StartInput(); }
        private void OnDisable() { CancelCapture(); input.Dispose(); RestoreControls(); }
        private void OnDestroy()
        {
            CancelCapture(); input.Dispose(); RestoreControls(); harmony?.UnpatchSelf(); Instance = null;
        }
    }
    [HarmonyPatch(typeof(DynamicMap), "Update")]
    internal static class MapUpdatePatch
    {
        private static void Prefix(DynamicMap __instance) => Plugin.Instance?.BeforeMapUpdate(__instance);
    }
    [HarmonyPatch(typeof(DynamicMap), "CenterMinimizedMap")]
    internal static class MapCenterPatch
    {
        private static void Postfix(DynamicMap __instance) => Plugin.Instance?.AfterMapCenter(__instance);
    }
}
