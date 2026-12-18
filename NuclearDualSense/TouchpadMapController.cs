using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.UI;
using UnityEngine;

namespace NuclearDualSense
{
    // Touchpad on the expanded map: click toggles the map, fingers move and zoom it.
    internal static class TouchpadMapController
    {
        // A physical mouse movement larger than this (pixels per frame) gives the
        // selection point back to the mouse.
        private const float MouseMoveThreshold = 2f;

        private static readonly TouchGesture Gesture = new TouchGesture();
        private static Func<float>? minimumZoom;
        private static AccessTools.FieldRef<DynamicMap, Vector2>? positionOffset;
        private static bool positionOffsetFailed;
        private static int gestureFrame = -1;
        private static float lastTouchTime = -1f;
        private static float lastMouseMoveTime = -1f;
        private static Vector3 lastMouse;
        private static bool haveMouse;
        private static bool loggedUsbPan, loggedUsbZoom;

        // CenteredReticle mode, the touchpad used more recently than the mouse: the
        // game's Select picks what is under the reticle instead of under the mouse.
        internal static bool ReticleOwnsSelection
        {
            get
            {
                var settings = Plugin.Instance;
                return settings != null && settings.Enabled.Value && settings.TouchpadEnabled.Value
                    && settings.Mode.Value == CursorMode.CenteredReticle
                    && DualSenseDevice.Sample().HasTouchpad
                    && lastTouchTime >= 0f && lastTouchTime >= lastMouseMoveTime;
            }
        }

        // Replaces Input.mousePosition in DynamicMap.SelectFromMap (the controller Select
        // button on the expanded map).
        internal static Vector3 SelectionPoint()
        {
            if (DynamicMap.mapMaximized && ReticleOwnsSelection)
            {
                var map = SceneSingleton<DynamicMap>.i;
                if (map != null && map.mapBackground != null) return map.mapBackground.transform.position;
            }
            return Input.mousePosition;
        }

        // From the DynamicMap.MapControls prefix: the map is expanded and not jumping. The
        // game's own code then clamps the offset to the map edges and places the map.
        internal static void ApplyGestures(DynamicMap map)
        {
            var settings = Plugin.Instance;
            bool stale = gestureFrame != Time.frameCount - 1;
            gestureFrame = Time.frameCount;
            if (stale) Gesture.Reset();
            if (settings == null || !settings.Enabled.Value || !settings.TouchpadEnabled.Value || !InputAllowed())
            {
                Gesture.Reset();
                return;
            }
            var pad = DualSenseDevice.Sample();
            if (!pad.HasTouchpad || pad.ClickHeld)
            {
                // A click presses the finger down and moves it a little; do not pan then.
                Gesture.Reset();
                return;
            }
            var frame = Gesture.Update(pad.Touches, pad.Id0, pad.X0, pad.Y0, pad.Id1, pad.X1, pad.Y1);
            if (pad.Touches == 0) return;
            lastTouchTime = Time.unscaledTime;
            if (pad.UsbTouches && !loggedUsbPan && frame.Fingers == 1 && (frame.PanX != 0f || frame.PanY != 0f))
            {
                loggedUsbPan = true;
                Plugin.Log?.LogInfo("First USB touchpad drag on the expanded map.");
            }
            if (pad.UsbTouches && !loggedUsbZoom && frame.Fingers == 2 && frame.ZoomRatio != 1f)
            {
                loggedUsbZoom = true;
                Plugin.Log?.LogInfo("First USB touchpad pinch on the expanded map.");
            }

            bool pointer = settings.Mode.Value == CursorMode.MousePointer;
            if (frame.Fingers == 1 && pointer)
            {
                MapMath.PointerPixels(frame.PanX, frame.PanY, settings.PointerSensitivity.Value, Screen.width, out float px, out float py);
                Win32Cursor.MoveBy(px, py);
                return;
            }
            if (frame.Fingers == 1 || (frame.Fingers == 2 && pointer)) Pan(map, frame, settings);
            if (frame.Fingers == 2 && frame.ZoomRatio != 1f)
            {
                float zoom = map.GetZoomLevel();
                minimumZoom ??= ResolveMinimumZoom();
                float next = MapMath.PinchZoom(zoom, frame.ZoomRatio, settings.ZoomSensitivity.Value, minimumZoom());
                if (next != zoom) map.SetZoomLevel(next);
            }
        }

        // A pinch bypasses MapControls' wheel clamp. Read MapPan's live setting if
        // installed, without requiring that DLL or loading another copy of it.
        private static Func<float> ResolveMinimumZoom()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "NuclearMapPan") continue;
                var method = assembly.GetType("NuclearMapPan.MapControlsPatch")?.GetMethod("MinimumZoom",
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (method?.ReturnType == typeof(float))
                    return (Func<float>)method.CreateDelegate(typeof(Func<float>));
            }
            return () => MapMath.MinZoom;
        }

        private static void Pan(DynamicMap map, GestureFrame frame, Settings settings)
        {
            if (frame.PanX == 0f && frame.PanY == 0f) return;
            var offset = PositionOffset();
            if (offset == null) return;
            MapMath.PanOffset(frame.PanX, frame.PanY, settings.PanSensitivity.Value, map.mapScaleMaximized, map.GetZoomLevel(),
                settings.InvertPan.Value, out float dx, out float dy);
            offset(map) += new Vector2(dx, dy);
        }

        // Once per frame from the shared tick.
        internal static void Tick(Settings settings)
        {
            TrackMouse();
            var pad = DualSenseDevice.Sample();
            if (!DynamicMap.mapMaximized)
            {
                Gesture.Reset();
                Win32Cursor.ResetRemainder();
            }
            if (pad.ClickPressed && settings.Enabled.Value && settings.TouchpadEnabled.Value && settings.ClickTogglesMap.Value)
                ToggleMap();
            MapReticleOverlay.Update(settings, pad.HasTouchpad, ReticleOwnsSelection);
        }

        private static void TrackMouse()
        {
            var mouse = Input.mousePosition;
            if (haveMouse && (mouse - lastMouse).sqrMagnitude > MouseMoveThreshold * MouseMoveThreshold)
            {
                // In MousePointer mode the touchpad moves the pointer itself; ownership
                // matters only for the reticle.
                var settings = Plugin.Instance;
                if (settings == null || settings.Mode.Value != CursorMode.MousePointer) lastMouseMoveTime = Time.unscaledTime;
            }
            lastMouse = mouse;
            haveMouse = true;
        }

        // Same rules as the game's Map key (ExtraUiInput.Update).
        private static void ToggleMap()
        {
            if (!InputAllowed() || LeaderboardMenu.IsOpen()) return;
            // The touchpad click may also be bound to the game's Map action; then the game
            // already toggled the map this frame.
            var player = GameManager.playerInput;
            if (player != null && player.GetButtonDown("Map")) return;

            if (GameManager.gameState == GameState.Editor)
            {
                var editor = SceneSingleton<MissionEditor>.i;
                if (editor != null && editor.Tabs != null)
                {
                    editor.Tabs.ToggleMapTab();
                    return;
                }
            }
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;
            if (!DynamicMap.mapMaximized)
            {
                if (!DynamicMap.AllowedToOpen) return;
                map.Maximize();
                lastTouchTime = Time.unscaledTime;
            }
            else
            {
                map.Minimize();
            }
        }

        internal static bool InputAllowed()
            => !InputFieldChecker.InsideInputField && FocusedAndNotPaused();

        // The game window has focus and no blocking menu (pause, leaderboard, aircraft selection)
        // is open. Note: AircraftSelectionMenu enables GameplayUI.menuCanvas and does not turn it
        // back off on spawn, so check GameplayUI.GameIsPaused / LeaderboardMenu / CursorFlags.
        internal static bool FocusedAndNotPaused()
        {
            if (!Application.isFocused) return false;
            if (GameplayUI.GameIsPaused || LeaderboardMenu.IsOpen()) return false;
            return !CursorManager.GetFlag(CursorFlags.GameMenu)
                && !CursorManager.GetFlag(CursorFlags.SelectionMenu);
        }

        private static AccessTools.FieldRef<DynamicMap, Vector2>? PositionOffset()
        {
            if (positionOffset != null || positionOffsetFailed) return positionOffset;
            try
            {
                positionOffset = AccessTools.FieldRefAccess<DynamicMap, Vector2>("positionOffset");
            }
            catch (System.Exception error)
            {
                positionOffsetFailed = true;
                Plugin.Report("map pan field DynamicMap.positionOffset", error);
            }
            return positionOffset;
        }
    }
}
