using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NuclearHold
{
    // When the displays may show anything: the hold is on, for the local player's own live aircraft.
    internal static class HoldView
    {
        internal static Aircraft? ShownAircraft()
        {
            var settings = Plugin.Instance;
            if (settings == null || !settings.Enabled.Value || !Hold.Active) return null;
            var aircraft = Hold.Aircraft;
            if (aircraft == null || aircraft.disabled) return null;
            if (!GameManager.GetLocalAircraft(out var local) || local != aircraft) return null;
            return aircraft;
        }

        // Seconds since the last target change, for the short flash after a stick push or binding.
        internal const float FlashSeconds = 0.35f;
        internal static bool Flashing(float changedTime) => Time.unscaledTime - changedTime < FlashSeconds;
    }

    // The game's own HUD readouts for the current aircraft. The HUDExtras object that holds them is
    // created again for every aircraft, so the references are dropped when Unity destroys them.
    internal static class HudReadouts
    {
        private static readonly AccessTools.FieldRef<Bearing, TextMeshProUGUI> BearingTextRef = AccessTools.FieldRefAccess<Bearing, TextMeshProUGUI>("bearing");
        private static readonly AccessTools.FieldRef<Altitude, TextMeshProUGUI> AbsAltRef = AccessTools.FieldRefAccess<Altitude, TextMeshProUGUI>("absAlt");
        private static readonly AccessTools.FieldRef<Climbrate, TextMeshProUGUI> ClimbRateRef = AccessTools.FieldRefAccess<Climbrate, TextMeshProUGUI>("climbRate");
        private static readonly AccessTools.FieldRef<FlightHud, RawImage> CompassRef = AccessTools.FieldRefAccess<FlightHud, RawImage>("compass");

        internal static TextMeshProUGUI? BearingText { get; private set; }
        internal static TextMeshProUGUI? AltitudeText { get; private set; }
        internal static TextMeshProUGUI? ClimbText { get; private set; }
        internal static RawImage? Compass { get; private set; }
        private static float nextLook;

        // True when the heading and altitude readouts and the compass tape exist.
        internal static bool Refresh()
        {
            if (BearingText != null && AltitudeText != null && ClimbText != null && Compass != null) return true;
            if (Time.unscaledTime < nextLook) return false;
            nextLook = Time.unscaledTime + 0.5f;
            BearingText = AltitudeText = ClimbText = null;
            Compass = null;
            var hud = SceneSingleton<FlightHud>.i;
            if (hud == null) return false;
            Compass = CompassRef(hud);
            var center = hud.GetHUDCenter();
            if (center == null) return false;
            // Only the HUD's readouts: the helmet display's copies live under HMDCenter.
            var bearing = center.GetComponentInChildren<Bearing>(true);
            var altitude = center.GetComponentInChildren<Altitude>(true);
            var climb = center.GetComponentInChildren<Climbrate>(true);
            if (bearing != null) BearingText = BearingTextRef(bearing);
            if (altitude != null) AltitudeText = AbsAltRef(altitude);
            if (climb != null) ClimbText = ClimbRateRef(climb);
            return BearingText != null && AltitudeText != null && ClimbText != null && Compass != null;
        }

        // Screen pixels per reference pixel (1080p, the HUD's design size); the compass tape is 400 of them wide.
        internal static float ReferencePixel()
        {
            var compass = Compass;
            if (compass != null)
            {
                float width = compass.rectTransform.rect.width * Mathf.Abs(compass.rectTransform.lossyScale.x);
                if (width > 1f) return width / 400f;
            }
            return Screen.height / 1080f;
        }
    }

    // The altitude unit of the game's HUD altitude readout beside the hold's box. NuclearUnits can
    // change that readout's unit; reading the unit off the readout itself follows it and any other
    // mod without a dependency. Without a readout: NuclearUnits' setting when that plugin is alive,
    // else the game's unit system.
    internal static class HoldUnits
    {
        private const string UnitsGuid = "dev.dikka.nuclearunits";
        private static bool looked;
        private static BepInEx.BaseUnityPlugin? units;
        private static ConfigEntryBase? unitsEntry;
        private static int unitsOverride; // 0 game default, 1 metres, 2 feet

        internal static bool Feet()
        {
            TMP_Text? text = PhysicalHud.Active ? (TMP_Text?)PhysicalHud.Altitude : HudReadouts.AltitudeText;
            if (text != null)
            {
                var value = text.text;
                if (!string.IsNullOrEmpty(value))
                {
                    if (value.EndsWith("ft", StringComparison.Ordinal)) return true;
                    if (value.EndsWith("m", StringComparison.Ordinal)) return false;
                }
            }
            if (!looked) Look();
            // A destroyed NuclearUnits component has removed its patches, so the game default applies.
            if (units != null && unitsOverride != 0) return unitsOverride == 2;
            return PlayerSettings.unitSystem != PlayerSettings.UnitSystem.Metric;
        }

        private static void Look()
        {
            looked = true;
            if (!Chainloader.PluginInfos.TryGetValue(UnitsGuid, out var info) || (object)info.Instance == null) return;
            var config = info.Instance.Config;
            foreach (var pair in config)
            {
                if (pair.Key.Section != "Altitude HUD" || pair.Key.Key != "Absolute Altitude") continue;
                unitsEntry = pair.Value;
                break;
            }
            if (unitsEntry == null) return;
            units = info.Instance;
            ReadUnits();
            config.SettingChanged += (_, changed) => { if (changed.ChangedSetting == unitsEntry) ReadUnits(); };
        }

        private static void ReadUnits()
        {
            var name = Convert.ToString(unitsEntry?.BoxedValue, CultureInfo.InvariantCulture);
            unitsOverride = name == "Feet" ? 2 : name == "Meters" ? 1 : 0;
        }
    }

    // Cached display strings: a new string only when the shown value changes.
    internal static class HoldText
    {
        private static readonly string[] Headings = new string[360];
        private static readonly string[] Tracks = new string[360];
        private static readonly string[] Degrees = new string[181];
        private static int elevationTenths = int.MinValue;
        private static string elevationText = "";
        private static readonly AltitudeLabel HudAltitude = new AltitudeLabel();
        private static string? followTarget, climbTarget;
        private static string followText = "";
        private static string climbText = "";

        internal static bool ShowAngle => Hold.VectorMode && !Hold.AvoidingTerrain;

        internal static string HudHeading()
        {
            if (Hold.Route != null) return Hold.Route.Label;
            if (!Hold.VectorMode) return Heading(Hold.TargetHeading);
            int track = Mathf.RoundToInt(Hold.TargetHeading) % 360;
            return Tracks[track] ??= "VEC " + Heading(track);
        }

        internal static string Elevation()
        {
            int tenths = Mathf.RoundToInt(Hold.TargetElevation * 10f);
            if (elevationTenths == tenths) return elevationText;
            elevationTenths = tenths;
            return elevationText = (tenths / 10f).ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°";
        }

        internal static string HudVertical()
        {
            if (ShowAngle) return Elevation();
            string value = HudAltitude.Get(Hold.DisplayAltitude, HoldUnits.Feet(), true);
            if (!Hold.AvoidingTerrain)
            {
                if (!Hold.Following) return value;
                if (followTarget != value)
                {
                    followTarget = value;
                    followText = "TF " + value;
                }
                return followText;
            }
            if (climbTarget != value)
            {
                climbTarget = value;
                climbText = "CLB " + value;
            }
            return climbText;
        }

        // Three digits and the degree sign; the game's own readout writes "{heading:F0}°".
        internal static string Heading(float degrees)
        {
            int value = Mathf.RoundToInt(Mathf.Repeat(degrees, 360f)) % 360;
            return Headings[value] ??= value.ToString("000", CultureInfo.InvariantCulture) + "°";
        }

        internal static int RoundDegrees(float degrees) => Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(degrees)), 0, 180);

        internal static string DegreesText(int value) => Degrees[value] ??= value.ToString(CultureInfo.InvariantCulture) + "°";
    }

    // Altitude formatted like UnitConverter.AltitudeReading (F0, F1 below 10 m; feet F0), optionally without the unit.
    internal sealed class AltitudeLabel
    {
        private long key = long.MinValue;
        private string text = "";

        internal string Get(float metres, bool feet, bool unit)
        {
            float value = feet ? metres * 3.28084f : metres;
            bool tenth = !feet && Mathf.Abs(value) < 10f;
            long rounded = (long)Math.Round(tenth ? value * 10.0 : value, MidpointRounding.AwayFromZero);
            long next = rounded * 8 + (feet ? 1 : 0) + (unit ? 2 : 0) + (tenth ? 4 : 0);
            if (next == key) return text;
            key = next;
            string number = tenth ? (rounded / 10.0).ToString("F1") : rounded.ToString(CultureInfo.CurrentCulture);
            text = unit ? number + (feet ? "ft" : "m") : number;
            return text;
        }
    }

    // Untextured vector geometry in this Graphic's local space; rebuilt by its owner when it changes.
    internal sealed class HoldMesh : MaskableGraphic
    {
        private readonly List<UIVertex> vertices = new List<UIVertex>();
        private readonly List<int> indices = new List<int>();

        internal void Begin() { vertices.Clear(); indices.Clear(); }
        internal void End() => SetVerticesDirty();

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            if (vertices.Count > 0) helper.AddUIVertexStream(vertices, indices);
        }

        private int Vertex(Vector2 position, Color32 color)
        {
            var value = UIVertex.simpleVert;
            value.position = position;
            value.color = color;
            vertices.Add(value);
            return vertices.Count - 1;
        }

        internal void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            int i = Vertex(a, color); Vertex(b, color); Vertex(c, color);
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
        }

        internal void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color)
        {
            int i = Vertex(a, color); Vertex(b, color); Vertex(c, color); Vertex(d, color);
            indices.Add(i); indices.Add(i + 1); indices.Add(i + 2);
            indices.Add(i); indices.Add(i + 2); indices.Add(i + 3);
        }

        internal void Box(Rect rect, Color32 color) =>
            Quad(new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMax, rect.yMax), new Vector2(rect.xMax, rect.yMin), color);

        // Stroke drawn inside the rectangle.
        internal void Outline(Rect rect, float width, Color32 color)
        {
            Box(new Rect(rect.xMin, rect.yMin, rect.width, width), color);
            Box(new Rect(rect.xMin, rect.yMax - width, rect.width, width), color);
            Box(new Rect(rect.xMin, rect.yMin + width, width, rect.height - 2 * width), color);
            Box(new Rect(rect.xMax - width, rect.yMin + width, width, rect.height - 2 * width), color);
        }

        // Line with square ends that reach half a width past both points, so joined lines leave no gaps.
        internal void Line(Vector2 a, Vector2 b, float width, Color32 color)
        {
            var direction = b - a;
            if (direction.sqrMagnitude < 1e-8f) return;
            var along = direction.normalized * (width * .5f);
            var side = new Vector2(-along.y, along.x);
            Quad(a - along - side, a - along + side, b + along + side, b + along - side, color);
        }
    }

    internal static class DisplayObjects
    {
        internal static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            // A new GameObject does not take its parent's layer, and the cockpit screen's camera renders only the UI layer.
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static HoldMesh Mesh(string name, Transform parent)
        {
            var rect = Rect(name, parent);
            Stretch(rect);
            var mesh = rect.gameObject.AddComponent<HoldMesh>();
            mesh.raycastTarget = false;
            return mesh;
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.pivot = new Vector2(.5f, .5f);
        }

        internal static void SetActive(Component? component, bool active)
        {
            if (component != null && component.gameObject.activeSelf != active) component.gameObject.SetActive(active);
        }

        internal static void Destroy(Component? component)
        {
            if (component == null) return;
            component.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(component.gameObject);
        }

        internal static void SetText(TMP_Text text, string value)
        {
            if (!ReferenceEquals(text.text, value) && text.text != value) text.text = value;
        }
    }
}
