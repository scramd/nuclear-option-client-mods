using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NuclearDualSense
{
    // Add displacement before the game applies stick input, angle limits and Center.
    [HarmonyPatch(typeof(CameraOrbitState), "Inputs")]
    internal static class OrbitGesturePatch
    {
        private static readonly OrbitGesture Gesture = new OrbitGesture();

        internal static bool CanLook(Settings settings)
            => settings.SwipeLookEnabled.Value && CameraStateManager.cameraMode == CameraMode.orbit
                && GameManager.flightControlsEnabled && !Cursor.visible;

        private static void Prefix(CameraStateManager __0, ref float ___panView, ref float ___tiltView,
            ref float ___viewDistAdjust)
        {
            try
            {
                var settings = Plugin.Instance;
                if (settings == null || !settings.Enabled.Value || DynamicMap.mapMaximized || !CanLook(settings)
                    || !TouchpadMapController.InputAllowed() || __0.followingUnit == null
                    || !GameManager.IsLocalAircraft(__0.followingUnit)) return;

                var pad = DualSenseDevice.Sample();
                if (pad.ClickHeld || pad.Touches == 0) return;
                float zoom = Mathf.Min(__0.mainCamera.fieldOfView / 20f, 1f);
                var delta = Gesture.Update(Time.frameCount, pad.Touches, pad.Id0, pad.X0, pad.Y0, pad.Id1, pad.X1, pad.Y1);
                OrbitGesture.Apply(delta, settings.SwipeSensitivity.Value * zoom, PlayerSettings.viewInvertPitch,
                    settings.OrbitZoomSensitivity.Value, ref ___panView, ref ___tiltView, ref ___viewDistAdjust);
            }
            catch (System.Exception error) { Plugin.Report("orbit gestures", error); }
        }
    }

    // Expanded map only (DynamicMap.Update calls MapControls while maximized and not
    // jumping). Running first lets the game's code clamp and place the moved map.
    [HarmonyPatch(typeof(DynamicMap), "MapControls")]
    internal static class MapControlsPatch
    {
        private static void Prefix(DynamicMap __instance)
        {
            try { TouchpadMapController.ApplyGestures(__instance); }
            catch (System.Exception error) { Plugin.Report("touchpad map", error); }
        }
    }

    // The controller Select button picks the map icon nearest to Input.mousePosition. In
    // CenteredReticle mode, while the touchpad was used more recently than the mouse, it
    // picks the icon nearest to the reticle instead.
    [HarmonyPatch(typeof(DynamicMap), "SelectFromMap")]
    internal static class SelectFromMapPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var mouse = AccessTools.PropertyGetter(typeof(Input), nameof(Input.mousePosition));
            var replacement = AccessTools.Method(typeof(TouchpadMapController), nameof(TouchpadMapController.SelectionPoint));
            var list = instructions.ToList();
            int replaced = 0;
            foreach (var instruction in list)
            {
                if (!instruction.Calls(mouse)) continue;
                instruction.operand = replacement;
                replaced++;
            }
            if (replaced != 1)
            {
                Plugin.Log?.LogError($"DynamicMap.SelectFromMap reads the mouse position {replaced} times instead of once; Select keeps using the mouse.");
                return instructions;
            }
            return list;
        }
    }

    // Hide the reticle in the same frame the map closes, before NuclearMinimap's mirror
    // can copy it into the cockpit minimap.
    [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.Minimize))]
    internal static class MinimizePatch
    {
        private static void Postfix()
        {
            try { MapReticleOverlay.Hide(); }
            catch (System.Exception error) { Plugin.Report("reticle hide", error); }
        }
    }

    // The game's own per-frame camera code drives the frame work, because a plugin
    // component can be destroyed early on some clients while patches keep running.
    [HarmonyPatch(typeof(CameraStateManager), "LateUpdate")]
    internal static class CameraLateUpdatePatch
    {
        private static void Postfix() => Runner.Tick();
    }

    // USB HD haptics hooks: gun fire, airframe shake, camera shake (AoA/explosions) and hits.
    [HarmonyPatch(typeof(Gun), "SpawnBullet", new[] { typeof(float) })]
    internal static class GunSpawnBulletHapticsPatch
    {
        private static void Postfix(Gun __instance)
        {
            try
            {
                if (GameManager.GetLocalAircraft(out var local) && local != null && __instance.attachedUnit == local)
                    Haptics.HapticsController.OnGunFired();
            }
            catch (System.Exception error) { Plugin.Report("haptics gun hook", error); }
        }
    }

    [HarmonyPatch(typeof(Aircraft), nameof(Aircraft.ShakeAircraft), new[] { typeof(float), typeof(float) })]
    internal static class AircraftShakeHapticsPatch
    {
        private static void Postfix(Aircraft __instance, float lowFreqShake, float highFreqShake)
        {
            try
            {
                if (GameManager.GetLocalAircraft(out var local) && local != null && __instance == local)
                    Haptics.HapticsController.OnAircraftShake(lowFreqShake, highFreqShake);
            }
            catch (System.Exception error) { Plugin.Report("haptics aircraft shake", error); }
        }
    }

    [HarmonyPatch(typeof(CameraStateManager), nameof(CameraStateManager.ShakeCamera), new[] { typeof(float), typeof(float) })]
    internal static class CameraShakeHapticsPatch
    {
        private static void Postfix(CameraStateManager __instance, float lowFreqShake, float highFreqShake)
        {
            try
            {
                if (GameManager.GetLocalAircraft(out var local) && local != null && __instance.followingUnit == local)
                    Haptics.HapticsController.OnCameraShake(lowFreqShake, highFreqShake);
            }
            catch (System.Exception error) { Plugin.Report("haptics camera shake", error); }
        }
    }

    [HarmonyPatch(typeof(Aircraft), AircraftDamageHapticsPatch.DamageMethod, new[] { typeof(DamageableIndex), typeof(DamageInfo) })]
    internal static class AircraftDamageHapticsPatch
    {
        internal const string DamageMethod = "UserCode_RpcDamage_-234379461";

        // Mirage changes the generated name when the RPC signature changes. A missing
        // damage hook must not abort PatchAll before the controller HID hook is installed.
        private static bool Prepare()
        {
            if (AccessTools.Method(typeof(Aircraft), DamageMethod, new[] { typeof(DamageableIndex), typeof(DamageInfo) }) != null)
                return true;
            Plugin.Log?.LogWarning("Aircraft damage hook unavailable. Hit feedback is off.");
            return false;
        }

        private static void Prefix(Aircraft __instance, DamageInfo damageInfo)
        {
            try
            {
                if (!GameManager.GetLocalAircraft(out var local) || local == null || __instance != local) return;
                float hit = (damageInfo.blastDamage.Decompress() + damageInfo.pierceDamage.Decompress()) * 0.01f;
                if (hit > 0f) Haptics.HapticsController.OnImpact(hit);
            }
            catch (System.Exception error) { Plugin.Report("haptics damage hook", error); }
        }
    }
}
