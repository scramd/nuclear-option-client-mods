using System;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NuclearHold
{
    // The 0.35 gauges use world-space text. Keep their references as the game sets
    // each aircraft up. The original HUD and the control loop need none of these hooks.
    internal static class PhysicalHud
    {
        private static TextMeshPro? bearing, climb;
        internal static TextMeshPro? Altitude { get; private set; }
        private static MeshRenderer? tape;
        internal static MeshRenderer? FlightPath { get; private set; }
        private static TextMeshPro? headingLabel, altitudeLabel, marker;
        private static string shownHeading = "", shownAltitude = "";

        internal static bool Active => (bearing != null && bearing.isActiveAndEnabled)
            || (climb != null && climb.isActiveAndEnabled);

        internal static void Install(Harmony harmony)
        {
            var game = typeof(Aircraft).Assembly;
            Bind("PhysicalBearing", "Initialize", nameof(OnBearing));
            Bind("PhysicalClimbrateGauge", "Initialize", nameof(OnClimb));
            Bind("PhysicalAltitudeGauge", "Initialize", nameof(OnAltitude));
            Bind("PhysicalHUDCenter", "UpdateFlightInstruments", nameof(OnTape));

            void Bind(string name, string method, string callback)
            {
                var type = game.GetType("NuclearOption.PhysicalHUD." + name);
                if (type == null) return;
                try
                {
                    harmony.Patch(AccessTools.DeclaredMethod(type, method),
                        postfix: new HarmonyMethod(typeof(PhysicalHud), callback));
                }
                catch (Exception error) { Plugin.Report("3D HUD " + name, error); }
            }
        }

        private static void OnBearing(TextMeshPro ___bearingDisplay) => bearing = ___bearingDisplay;
        private static void OnClimb(TextMeshPro ___climbRateDisplay) => climb = ___climbRateDisplay;
        private static void OnAltitude(TextMeshPro ___absAltDisplay) => Altitude = ___absAltDisplay;
        private static void OnTape(MeshRenderer ___compassTapeRenderer, MeshRenderer ___flightPathRenderer)
        {
            tape = ___compassTapeRenderer;
            FlightPath = ___flightPathRenderer;
        }

        internal static void Hide()
        {
            DisplayObjects.SetActive(headingLabel, false);
            DisplayObjects.SetActive(altitudeLabel, false);
            DisplayObjects.SetActive(marker, false);
        }

        internal static void Show(Aircraft aircraft, string heading, string altitude, float headingFlash, float altitudeFlash)
        {
            if (bearing != null && bearing.isActiveAndEnabled)
            {
                Label(ref headingLabel, bearing, "NuclearHold.TargetHeading", ref shownHeading, heading, headingFlash);
                // The compass displays 90 degrees, centred on the cockpit yaw.
                if (tape != null && tape.enabled && tape.gameObject.activeInHierarchy && aircraft.cockpit != null)
                {
                    var bounds = tape.localBounds;
                    float delta = Mathf.DeltaAngle(aircraft.cockpit.transform.eulerAngles.y, Hold.TargetHeading);
                    float x = bounds.center.x + Mathf.Clamp(delta / 45f, -.97f, .97f) * bounds.extents.x;
                    var point = tape.transform.TransformPoint(x, bounds.min.y, bounds.center.z);
                    var caret = Text(ref marker, bearing, "NuclearHold.HeadingBug", 0f);
                    DisplayObjects.SetText(caret, "^");
                    caret.transform.localPosition = bearing.transform.InverseTransformPoint(point) - Vector3.up * (.35f * Em(bearing));
                }
                else DisplayObjects.SetActive(marker, false);
            }
            else
            {
                DisplayObjects.SetActive(headingLabel, false);
                DisplayObjects.SetActive(marker, false);
            }
            if (climb != null && climb.isActiveAndEnabled)
                Label(ref altitudeLabel, climb, "NuclearHold.TargetAltitude", ref shownAltitude, altitude, altitudeFlash);
            else DisplayObjects.SetActive(altitudeLabel, false);
        }

        private static float Em(TextMeshPro source) => source.fontSize * (source.isOrthographic ? 1f : .1f);

        private static void Label(ref TextMeshPro? slot, TextMeshPro source, string name, ref string shown, string value, float flash)
        {
            bool newLabel = slot == null || slot.transform.parent != source.transform;
            var text = Text(ref slot, source, name, flash);
            if (newLabel || shown != value)
            {
                text.text = "[" + value + "]";
                shown = value;
            }
            var bounds = source.textBounds;
            float em = Em(source);
            if (source == bearing)
            {
                // RTB labels vary in width. Keep the left bracket clear of the bearing.
                float offset = Hold.Route != null ? text.preferredWidth * .5f + .6f * em
                    : (Hold.VectorMode ? 3.8f : 2.4f) * em;
                text.transform.localPosition = new Vector3(bounds.max.x + offset, bounds.center.y, 0);
            }
            else text.transform.localPosition = new Vector3(bounds.center.x, bounds.center.y + 1.4f * em, 0);
        }

        // A child inherits the gauge's scale, rotation, layer and visor movement.
        private static TextMeshPro Text(ref TextMeshPro? slot, TextMeshPro source, string name, float flash)
        {
            if (slot == null || slot.transform.parent != source.transform)
            {
                DisplayObjects.Destroy(slot);
                var rect = DisplayObjects.Rect(name, source.transform);
                slot = rect.gameObject.AddComponent<TextMeshPro>();
                slot.isOrthographic = source.isOrthographic;
                slot.alignment = TextAlignmentOptions.Center;
                slot.enableWordWrapping = false;
                slot.overflowMode = TextOverflowModes.Overflow;
                slot.richText = false;
                slot.renderer.sortingLayerID = source.renderer.sortingLayerID;
                slot.renderer.sortingOrder = source.renderer.sortingOrder;
            }
            DisplayObjects.SetActive(slot, true);
            if (slot.font != source.font) slot.font = source.font;
            if (slot.fontSharedMaterial != source.fontSharedMaterial) slot.fontSharedMaterial = source.fontSharedMaterial;
            slot.fontSize = source.fontSize * (1f + .12f * flash);
            slot.color = source.color;
            return slot;
        }
    }
}
