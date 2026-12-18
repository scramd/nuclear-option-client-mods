using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace NuclearNightVision
{
    // Toggle reads the current state from the night volume. During a fade both
    // volumes are enabled, so finish the previous switch before the game reads it.
    [HarmonyPatch(typeof(NightVision), nameof(NightVision.Toggle))]
    internal static class TogglePatch
    {
        private static void Prefix() => NightVisionFade.BeforeSwitch();
    }

    // Camera auto-NVG calls SetActive directly, bypassing Toggle.
    [HarmonyPatch(typeof(NightVision), "SetActive")]
    internal static class SetActivePatch
    {
        private static void Prefix(bool active) => NightVisionFade.BeforeSwitch(active);
    }

    [HarmonyPatch(typeof(NightVision), "Update")]
    internal static class NightVisionFade
    {
        private static readonly AccessTools.FieldRef<NightVision, Volume> NightVisionVolume =
            AccessTools.FieldRefAccess<NightVision, Volume>("postProcessing");

        private static NightVision? _owner;
        private static Volume? _nightVolume;
        private static Volume? _normalVolume;
        private static float _nightWeight = 1f;
        private static float _normalWeight = 1f;
        private static float _amount;
        private static bool _blending;
        private static bool _target;
        private static bool _failed;

        internal static void BeforeSwitch(bool? active = null)
        {
            // Forget the previous pair so the next update accepts this switch instantly.
            if (_blending && active != _target) Restore();
        }

        private static void Postfix(NightVision __instance)
        {
            if (_failed) return;
            try
            {
                Step(__instance);
            }
            catch (Exception exception)
            {
                _failed = true;
                Plugin.Log?.LogError("Night vision fade failed and is off until restart; the native switch still works: " + exception);
                Restore();
            }
        }

        private static void Step(NightVision nightVision)
        {
            var settings = Plugin.Instance;
            var level = NetworkSceneSingleton<LevelInfo>.i;
            Volume? nightVolume = NightVisionVolume(nightVision);
            Volume? normalVolume = level != null ? level.PostProcessing : null;
            if (settings == null || !settings.Enabled.Value || nightVolume == null || normalVolume == null)
            {
                Restore();
                return;
            }

            if (nightVision != _owner || nightVolume != _nightVolume || normalVolume != _normalVolume)
            {
                // New scene or new volumes: start at the current native state, without a fade.
                Restore();
                _owner = nightVision;
                _nightVolume = nightVolume;
                _normalVolume = normalVolume;
                _nightWeight = nightVolume.weight;
                _normalWeight = normalVolume.weight;
                _amount = nightVolume.enabled ? 1f : 0f;
                return;
            }

            if (!_blending) _target = nightVolume.enabled;
            _amount = FadeMath.Step(_amount, _target, Time.unscaledDeltaTime, settings.FadeInSeconds.Value, settings.FadeOutSeconds.Value);
            if (_amount == (_target ? 1f : 0f))
            {
                Finish();
                return;
            }

            float eased = FadeMath.Ease(_amount);
            _blending = true;
            nightVolume.enabled = true;
            normalVolume.enabled = true;
            nightVolume.weight = _nightWeight * eased;
            normalVolume.weight = _normalWeight * (1f - eased);
        }

        // Puts the native state back: the captured weights and the enabled flags native code set.
        private static void Finish()
        {
            if (!_blending) return;
            _blending = false;
            if (_nightVolume != null)
            {
                _nightVolume.weight = _nightWeight;
                _nightVolume.enabled = _target;
            }
            if (_normalVolume != null)
            {
                _normalVolume.weight = _normalWeight;
                _normalVolume.enabled = !_target;
            }
        }

        // Ends any fade now, as if it had finished, and forgets the tracked scene.
        internal static void Restore()
        {
            Finish();
            _owner = null;
            _nightVolume = null;
            _normalVolume = null;
        }
    }
}
