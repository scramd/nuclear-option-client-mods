using HarmonyLib;
using UnityEngine;

namespace NuclearDualSense
{
    // Gyro head look in the cockpit view. CameraCockpitState.UpdateState writes the native
    // look (right stick / mouse pan and tilt, or the head tracker's pose from
    // HeadTrackerManager.GetOffset) to cam.transform.localRotation every frame. The postfix
    // adds the gyro offset on top of that result: yaw about the cockpit's up axis, pitch about
    // the view's own right axis. The prefix puts the native rotation back first, because the
    // native code smooths from the camera's current local angles and must not see the offset.
    internal static class GyroHeadLook
    {
        private static readonly GyroLook Look = new GyroLook();
        private static CameraStateManager? appliedCam;
        private static Quaternion nativeRotation;
        private static Quaternion writtenRotation;
        private static bool toggled;
        private static bool wasHeld;
        private static float lastStep = -1f;
        private static bool loggedActive;
        private static GyroActivation lastMode;

        internal static void BeforeUpdate(CameraStateManager cam)
        {
            if (appliedCam == null) return;
            // Put the game's own rotation back only when nothing else changed the camera since.
            if (ReferenceEquals(appliedCam, cam) && cam != null && cam.transform.localRotation == writtenRotation)
                cam.transform.localRotation = nativeRotation;
            appliedCam = null;
        }

        internal static void AfterUpdate(CameraStateManager cam)
        {
            var settings = Plugin.Instance;
            // Pilot dead: UpdateState switched to the free camera; no live cockpit camera.
            if (settings == null || !settings.Enabled.Value || !settings.GyroEnabled.Value || cam == null
                || cam.currentState != cam.cockpitState || cam.followingUnit == null)
            {
                Forget();
                return;
            }

            float now = Time.unscaledTime;
            float dt = lastStep >= 0f ? Mathf.Min(now - lastStep, 0.1f) : 0f;
            lastStep = now;

            // Flight controls off (chat, text entry, spawn), the expanded map, or a menu: freeze
            // the gyro, but keep the current offset so the view does not jump.
            bool frozen = !GameManager.flightControlsEnabled || DynamicMap.mapMaximized || !TouchpadMapController.FocusedAndNotPaused();
            if (!frozen) Step(settings, dt);
            Apply(cam);
        }

        private static void Step(Settings settings, float dt)
        {
            var mode = settings.GyroActivation.Value;
            if (mode != lastMode)
            {
                lastMode = mode;
                toggled = false;
                wasHeld = false;
            }

            bool held = settings.GyroActivate.IsHeld();
            bool pressed = settings.GyroActivate.IsDown();
            bool active;
            switch (mode)
            {
                case GyroActivation.Toggle:
                    if (pressed)
                    {
                        toggled = !toggled;
                        if (toggled) Look.CancelRecenter();
                        else Look.Recenter();
                    }
                    active = toggled;
                    break;
                case GyroActivation.AlwaysOn:
                    active = true;
                    break;
                default:
                    if (held && !wasHeld) Look.CancelRecenter();
                    if (!held && wasHeld) Look.Recenter();
                    active = held;
                    break;
            }
            wasHeld = held;

            if (settings.GyroRecenter.IsDown()) Look.Recenter();
            var input = GameManager.playerInput;
            if (input != null && input.GetButtonDown("Center")) Look.Recenter();

            var pad = DualSenseDevice.Sample();
            float yawDelta = 0f, pitchDelta = 0f;
            if (pad.Connected && active)
            {
                // Rewired's GetGyroscopeValue is the rotation in degrees since its last update,
                // in Unity axes: +y turns right, +x tilts the front down.
                yawDelta = pad.Gyro.y;
                pitchDelta = -pad.Gyro.x;
            }
            var tuning = GyroMath.Resolve(settings.GyroPreset.Value, settings.GyroYawSensitivity.Value, settings.GyroPitchSensitivity.Value,
                settings.GyroMaxYaw.Value, settings.GyroMaxPitch.Value, settings.GyroSmoothing.Value, settings.GyroDeadzone.Value,
                settings.GyroRecenterTime.Value, settings.GyroInvertYaw.Value, settings.GyroInvertPitch.Value);
            Look.Step(active && pad.Connected, yawDelta, pitchDelta, dt, tuning);

            if (active && pad.Connected && !loggedActive)
            {
                loggedActive = true;
                Plugin.Log?.LogInfo($"Gyro head look active ({mode}, preset {settings.GyroPreset.Value}, TrackIR {(PlayerSettings.useTrackIR ? "on" : "off")}).");
            }
        }

        private static void Apply(CameraStateManager cam)
        {
            if (Look.Yaw == 0f && Look.Pitch == 0f) return;
            var transform = cam.transform;
            var native = transform.localRotation;
            var forward = native * Vector3.forward;
            float basePitchUp = Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f)) * Mathf.Rad2Deg;
            float pitch = GyroMath.LimitPitch(Look.Pitch, basePitchUp);
            // Unity: +x rotation looks down, so pitch up is a negative angle.
            var result = Quaternion.AngleAxis(Look.Yaw, Vector3.up) * native * Quaternion.AngleAxis(-pitch, Vector3.right);
            transform.localRotation = result;
            appliedCam = cam;
            nativeRotation = native;
            writtenRotation = transform.localRotation;
        }

        private static void Forget()
        {
            Look.Reset();
            toggled = false;
            wasHeld = false;
            lastStep = -1f;
        }
    }

    [HarmonyPatch(typeof(CameraCockpitState), nameof(CameraCockpitState.UpdateState))]
    internal static class GyroCockpitUpdatePatch
    {
        private static void Prefix(CameraStateManager cam)
        {
            try { GyroHeadLook.BeforeUpdate(cam); }
            catch (System.Exception error) { Plugin.Report("gyro head look", error); }
        }

        private static void Postfix(CameraStateManager cam)
        {
            try { GyroHeadLook.AfterUpdate(cam); }
            catch (System.Exception error) { Plugin.Report("gyro head look", error); }
        }
    }
}
