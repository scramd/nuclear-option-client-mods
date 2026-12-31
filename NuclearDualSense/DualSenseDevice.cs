using System;
using System.Collections.Generic;
using Rewired;
using Rewired.ControllerExtensions;
using UnityEngine;

namespace NuclearDualSense
{
    // One frame of DualSense input, read once per frame.
    internal struct DualSenseSnapshot
    {
        // The USB reader supplies only touches, never gyro or trigger support.
        internal bool Connected => Extension != null;
        internal bool HasTouchpad => Connected || UsbTouches;
        internal bool UsbTouches;
        internal DualSenseExtension? Extension;
        internal int ConnectionEpoch;
        internal int Touches;
        internal int Id0, Id1;
        internal float X0, Y0, X1, Y1;
        internal bool ClickHeld;
        internal bool ClickPressed;
        // Rewired GetGyroscopeValue(): degrees turned since Rewired's previous update.
        internal Vector3 Gyro;
    }

    // Rewired's SonyDualSense hardware map is shared by the internal and DirectInput drivers.
    internal static class DualSenseDevice
    {
        private const float RescanInterval = 1f;
        private static readonly Guid SonyDualSense = new Guid("5286706d-19b4-4a45-b635-207ce78d8394");

        private static Joystick? joystick;
        private static DualSenseExtension? extension;
        private static int clickId = -1;
        private static bool clickWasHeld;
        private static float nextScan;
        private static int lastJoystickCount = -1;
        private static int frame = -1;
        private static DualSenseSnapshot snapshot;
        private static bool loggedNoClick;
        private static bool loggedClick;
        private static bool loggedGyro;
        private static bool eventsHooked;
        private static bool forceRescan;
        private static int connectionEpoch;
        private static readonly HashSet<string> LoggedDevices = new HashSet<string>();

        internal static DualSenseExtension? Extension => extension;

        internal static DualSenseSnapshot Sample()
        {
            if (frame == Time.frameCount) return snapshot;
            frame = Time.frameCount;
            snapshot = default;
            if (!ReInput.isReady)
            {
                Forget();
                return snapshot;
            }
            if (!eventsHooked)
            {
                eventsHooked = true;
                ReInput.ControllerConnectedEvent += OnControllerEvent;
                ReInput.ControllerDisconnectedEvent += OnControllerEvent;
                var config = ReInput.configuration;
                Plugin.Log?.LogInfo($"Rewired input: {config.windowsStandalonePrimaryInputSource}, enhanced devices: {config.enhancedDeviceSupport}, DualSense excluded: {config.enhancedDeviceSupportExcludedDeviceTypes?.Contains(Rewired.Config.EnhancedDeviceSupportDeviceType.SonyDualSense) == true}.");
            }

            int count = ReInput.controllers.joystickCount;
            if (forceRescan || (joystick != null && !joystick.isConnected) || count != lastJoystickCount
                || Time.unscaledTime >= nextScan)
            {
                forceRescan = false;
                lastJoystickCount = count;
                nextScan = Time.unscaledTime + RescanInterval;
                Scan();
            }
            if (joystick == null) return snapshot;

            bool held = clickId >= 0 && joystick.GetButtonById(clickId);
            snapshot.ClickHeld = held;
            snapshot.ClickPressed = held && !clickWasHeld;
            clickWasHeld = held;
            if (snapshot.ClickPressed && !loggedClick)
            {
                loggedClick = true;
                Plugin.Log?.LogInfo($"First DualSense touchpad click on button {clickId}.");
            }
            if (extension == null)
            {
                var settings = Plugin.Instance;
                if (settings != null && settings.Enabled.Value &&
                    (DynamicMap.mapMaximized ? settings.TouchpadEnabled.Value : OrbitGesturePatch.CanLook(settings)) &&
                    TouchpadMapController.InputAllowed() &&
                    joystick.hardwareIdentifier.StartsWith("WindowsDirectInput", StringComparison.OrdinalIgnoreCase) &&
                    UsbTouchReader.Sample(out var touch))
                {
                    snapshot.UsbTouches = true;
                    snapshot.Touches = touch.Count;
                    snapshot.Id0 = touch.Id0;
                    snapshot.Id1 = touch.Id1;
                    snapshot.X0 = touch.X0;
                    snapshot.X1 = touch.X1;
                    snapshot.Y0 = touch.Y0;
                    snapshot.Y1 = touch.Y1;
                }
                return snapshot;
            }

            snapshot.Extension = extension;
            snapshot.ConnectionEpoch = connectionEpoch;
            int max = Math.Min(extension.maxTouches, 2);
            for (int i = 0; i < max; i++)
            {
                if (!extension.IsTouching(i) || !extension.GetTouchPosition(i, out var position)) continue;
                int id = extension.GetTouchId(i);
                if (snapshot.Touches == 0)
                {
                    snapshot.Id0 = id;
                    snapshot.X0 = position.x;
                    snapshot.Y0 = position.y;
                }
                else
                {
                    snapshot.Id1 = id;
                    snapshot.X1 = position.x;
                    snapshot.Y1 = position.y;
                }
                snapshot.Touches++;
            }

            snapshot.Gyro = extension.GetGyroscopeValue();
            if (!loggedGyro && snapshot.Gyro != Vector3.zero) LogGyro(extension, snapshot.Gyro);
            return snapshot;
        }

        // Rewired's DualSense driver sums, over the reports since its last update, the raw
        // value times 2000/32767 (deg/s per count) times each report's sensor time step, with
        // x and y negated. The log line lets us confirm the axes and units on real hardware.
        private static void LogGyro(DualSenseExtension ext, Vector3 gyro)
        {
            loggedGyro = true;
            float dt = Time.unscaledDeltaTime;
            Vector3 rate = dt > 0f ? gyro / dt : Vector3.zero;
            Plugin.Log?.LogInfo($"First gyro reading: GetGyroscopeValue ({gyro.x:F4}, {gyro.y:F4}, {gyro.z:F4}) over frame {dt * 1000f:F1} ms "
                + $"= ({rate.x:F1}, {rate.y:F1}, {rate.z:F1}) deg/s if it is degrees per frame; GetLastGyroscopeValue {ext.GetLastGyroscopeValue()}, "
                + $"GetGyroscopeValueRaw {ext.GetGyroscopeValueRaw()}. Gyro head look reads +y as turn right and -x as tilt up.");
        }

        private static void OnControllerEvent(ControllerStatusChangedEventArgs args)
        {
            if (args.controllerType != ControllerType.Joystick) return;
            forceRescan = true;
            connectionEpoch++;
            Plugin.Log?.LogInfo($"Controller event: '{args.name}' (id {args.controllerId}); rescanning DualSense.");
        }

        private static void Forget()
        {
            joystick = null;
            extension = null;
            clickId = -1;
            clickWasHeld = false;
        }

        private static void Scan()
        {
            Joystick? found = null;
            DualSenseExtension? foundExtension = null;
            // Prefer a DualSense assigned to the game's player, then any connected one.
            var player = ReInput.players.GetPlayer(0);
            if (player != null) Find(player.controllers.Joysticks, ref found, ref foundExtension);
            if (found == null) Find(ReInput.controllers.Joysticks, ref found, ref foundExtension);

            if (!ReferenceEquals(found, joystick))
            {
                bool hadDevice = joystick != null;
                Forget();
                joystick = found;
                extension = foundExtension;
                connectionEpoch++;
                if (found != null)
                {
                    clickId = FindClickButton(found, out string description);
                    string key = $"{found.name}|{found.deviceInstanceGuid}|{extension != null}";
                    if (LoggedDevices.Add(key))
                    {
                        string features = extension != null ? $"touchpad up to {extension.maxTouches} fingers"
                            : "no DualSense extension, using USB for map gestures when available, no gyro or adaptive triggers";
                        Plugin.Log?.LogInfo($"DualSense found: '{found.name}' ({features}). {description}");
                    }
                    else
                        Plugin.Log?.LogInfo($"DualSense reconnected: '{found.name}'.");
                }
                else if (hadDevice)
                {
                    Plugin.Log?.LogInfo("DualSense disconnected.");
                }
            }
            else
            {
                extension = foundExtension;
            }
        }

        private static void Find(IList<Joystick> joysticks, ref Joystick? found, ref DualSenseExtension? foundExtension)
        {
            for (int i = 0; i < joysticks.Count && foundExtension == null; i++)
            {
                var candidate = joysticks[i];
                if (candidate == null || !candidate.isConnected) continue;
                var ext = candidate.GetExtension<DualSenseExtension>();
                if (ext == null && (found != null || candidate.hardwareTypeGuid != SonyDualSense)) continue;
                found = candidate;
                foundExtension = ext;
            }
        }

        // Rewired's DualSense definition names its touchpad click element; the exact name
        // comes from Rewired's controller data, so match it by words instead of a fixed ID.
        private static int FindClickButton(Joystick joy, out string description)
        {
            int best = -1;
            int bestScore = 0;
            string bestName = "";
            var names = new List<string>();
            var buttons = joy.ButtonElementIdentifiers;
            for (int i = 0; i < buttons.Count; i++)
            {
                var element = buttons[i];
                if (element == null) continue;
                string name = element.name ?? "";
                string lower = name.ToLowerInvariant();
                if (!lower.Contains("touch")) continue;
                names.Add(name);
                int score = lower.Contains("button") || lower.Contains("press") || lower.Contains("click") ? 2 : 1;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = element.id;
                    bestName = name;
                }
            }
            if (best >= 0)
            {
                description = $"Touchpad click: element '{bestName}' (id {best}); touch elements: {string.Join(", ", names)}.";
                return best;
            }
            description = "No touchpad click element found; clicking the touchpad does nothing.";
            if (!loggedNoClick)
            {
                loggedNoClick = true;
                var all = new List<string>();
                for (int i = 0; i < buttons.Count; i++)
                    if (buttons[i] != null) all.Add($"{buttons[i].name} ({buttons[i].id})");
                Plugin.Log?.LogWarning($"DualSense has no touchpad button element. Buttons: {string.Join(", ", all)}");
            }
            return -1;
        }
    }
}
