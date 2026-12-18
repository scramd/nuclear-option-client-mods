using System;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NuclearUnits
{
    // The 3D gauges first appeared in 0.35. Resolve them at startup so the same
    // DLL can still load on clients that only have the original HUD.
    internal static class PhysicalHudPatches
    {
        private const string Namespace = "NuclearOption.PhysicalHUD.";
        private static Func<bool> canUpdateText = null!;

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            var game = typeof(Aircraft).Assembly;
            var root = game.GetType(Namespace + "PhysicalHUDRoot");
            if (root == null) return;

            var getter = AccessTools.PropertyGetter(root, "CanUpdateText");
            if (getter == null)
            {
                log.LogWarning("3D HUD text update timing unavailable. Keeping stock 3D readings.");
                return;
            }
            canUpdateText = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), getter);

            Patch("PhysicalSpeedGauge", nameof(Speed));
            Patch("PhysicalAltitudeGauge", nameof(Altitude));
            Patch("PhysicalClimbrateGauge", nameof(ClimbRate));

            void Patch(string gauge, string callback)
            {
                try
                {
                    var type = game.GetType(Namespace + gauge, throwOnError: true);
                    var refresh = AccessTools.DeclaredMethod(type, "Refresh", Type.EmptyTypes);
                    harmony.Patch(refresh, postfix: new HarmonyMethod(typeof(PhysicalHudPatches), callback));
                    log.LogInfo($"Using saved units for {gauge}.");
                }
                catch (Exception error)
                {
                    log.LogWarning($"Keeping stock readings for {gauge}: {error}");
                }
            }
        }

        // Read the same raw measurements as the game. The original Refresh still
        // controls colors, warning sounds and the overspeed indicator.
        private static void Speed(Aircraft ___aircraft, TextMeshPro ___airspeedDisplay)
        {
            if (___aircraft.disabled || !canUpdateText()) return;
            var speed = ___aircraft.speed;
            var primary = HudUnitFormatter.FormatSpeed(speed, Plugin.Instance.SpeedGaugeAirspeed.Value);
            var secondary = HudUnitFormatter.FormatSecondarySpeed(speed, Plugin.Instance.HudSecondarySpeedUnit.Value, primary);
            LiftSpeedPair(___airspeedDisplay, secondary != null);
            ___airspeedDisplay.text = secondary == null ? primary
                : primary + (___airspeedDisplay.richText ? "\n<size=70%>" + secondary + "</size>" : "\n" + secondary);
        }

        // The extra line otherwise touches the angle of attack. TMP's world text uses
        // one tenth of the orthographic font scale. Move only this gauge's text.
        private static void LiftSpeedPair(TextMeshPro display, bool dual)
        {
            var rect = display.rectTransform;
            if (!display.TryGetComponent<HudSecondaryLayoutState>(out var state))
            {
                if (!dual) return;
                state = display.gameObject.AddComponent<HudSecondaryLayoutState>();
            }
            if (!dual)
            {
                if (state.HasOriginalAnchoredPosition) rect.anchoredPosition = state.OriginalAnchoredPosition;
                state.HasOriginalAnchoredPosition = false;
                return;
            }
            if (!state.HasOriginalAnchoredPosition)
            {
                state.OriginalAnchoredPosition = rect.anchoredPosition;
                state.HasOriginalAnchoredPosition = true;
            }
            float em = display.fontSize * (display.isOrthographic ? 1f : .1f);
            rect.anchoredPosition = state.OriginalAnchoredPosition + Vector2.up * (.35f * em * rect.localScale.y);
        }

        private static void Altitude(Aircraft ___aircraft, TextMeshPro ___radarAltDisplay, TextMeshPro ___absAltDisplay)
        {
            if (___aircraft.disabled || !canUpdateText()) return;
            ___radarAltDisplay.text = "R[" + HudUnitFormatter.FormatAltitude(___aircraft.radarAlt, Plugin.Instance.AltitudeHudRadarAlt.Value) + "]";
            ___absAltDisplay.text = HudUnitFormatter.FormatAltitude(___aircraft.transform.position.GlobalY(), Plugin.Instance.AltitudeHudAbsoluteAlt.Value);
        }

        private static void ClimbRate(Aircraft ___aircraft, TextMeshPro ___climbRateDisplay)
        {
            if (___aircraft.disabled || !canUpdateText()) return;
            var verticalSpeed = Vector3.Dot(___aircraft.CockpitRB().velocity, Vector3.up);
            ___climbRateDisplay.text = HudUnitFormatter.FormatClimbRate(verticalSpeed, Plugin.Instance.ClimbrateHudValue.Value);
        }
    }
}
