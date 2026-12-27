using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NuclearHold
{
    // Cockpit screen part of the display: while the hold is on, the fuel, heat and throttle gauges of
    // the screen's StatusGauges panel give their place to a HOLD panel with both targets. The HOLD
    // panel is a child of StatusGauges, so it turns and scales with it (the Darkreach, Alkyon and Ibis
    // turn it 90 degrees). StatusGauges.Refresh keeps writing to the hidden gauges, which is harmless.
    // Every path that ends the display (hold off, setting off, aircraft change, error) puts back
    // exactly the gauges it hid.
    internal static class PanelDisplay
    {
        private static HoldPanel? panel;
        private static StatusGauges? gauges;
        private static StatusGauges? unusable;
        private static Aircraft? gaugesAircraft;
        private static float nextLook;
        private static float failedOnTime = float.NaN;

        internal static void Tick()
        {
            try { Run(); }
            catch
            {
                // Off until the hold is switched on again, with the stock gauges back.
                failedOnTime = Hold.OnTime;
                try { panel?.Dispose(); } catch { }
                panel = null;
                throw;
            }
        }

        private static void Run()
        {
            if (failedOnTime == Hold.OnTime) return;
            var aircraft = HoldView.ShownAircraft();
            if (aircraft == null || !Plugin.Instance!.ShowPanel.Value)
            {
                panel?.Restore();
                return;
            }
            if (gaugesAircraft != aircraft)
            {
                panel?.Dispose();
                panel = null;
                gauges = null;
                gaugesAircraft = aircraft;
                nextLook = 0f;
            }
            if (gauges == null)
            {
                // Destroyed with its screen, or not initialized yet; the CI-22 Cricket has none.
                if (panel != null) { panel.Dispose(); panel = null; }
                if (Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + 1f;
                gauges = Find(aircraft);
                if (gauges == null) return;
            }
            if (gauges == unusable) return;
            if (panel == null)
            {
                panel = HoldPanel.Create(gauges);
                if (panel == null)
                {
                    unusable = gauges;
                    Plugin.Log?.LogWarning($"Cockpit screen panel '{gauges.name}' of {aircraft.name} has no fuel, heat or throttle gauge; HUD display only.");
                    return;
                }
            }
            HudReadouts.Refresh(); // the HUD altitude readout gives the unit
            panel.Show();
            panel.Update();
        }

        // The cockpit screen is not under the aircraft's own hierarchy, so StatusGauges are found by
        // the aircraft they were initialized for.
        private static readonly List<KeyValuePair<StatusGauges, Aircraft>> Known = new List<KeyValuePair<StatusGauges, Aircraft>>();

        internal static void Initialized(StatusGauges value, Aircraft aircraft)
        {
            Known.RemoveAll(pair => pair.Key == null || pair.Value == null || pair.Key == value);
            if (value != null && aircraft != null) Known.Add(new KeyValuePair<StatusGauges, Aircraft>(value, aircraft));
        }

        private static StatusGauges? Find(Aircraft aircraft)
        {
            foreach (var pair in Known)
                if (pair.Key != null && pair.Value == aircraft) return pair.Key;
            return null;
        }
    }

    [HarmonyPatch(typeof(StatusGauges), nameof(StatusGauges.Initialize))]
    internal static class StatusGaugesInitializePatch
    {
        private static void Postfix(StatusGauges __instance, Aircraft aircraft)
        {
            try { PanelDisplay.Initialized(__instance, aircraft); }
            catch (System.Exception error) { Plugin.Report("cockpit panel registry", error); }
        }
    }

    internal sealed class HoldPanel
    {
        private static readonly string[] GaugeNames = { "Fuel", "IRGauge", "Throttle" };
        private static readonly Vector3[] Corners = new Vector3[4];

        private readonly GameObject?[] hidden;
        private readonly bool[] restore;
        private bool hiding;
        private readonly RectTransform root;
        private readonly HoldMesh mesh;
        private readonly TMP_Text colorSource;
        private readonly TextMeshProUGUI tab, headingLabel, headingValue, headingError, altitudeLabel, altitudeValue, altitudeError;
        private readonly AltitudeLabel altitudeValueText = new AltitudeLabel();

        // Layout in the HOLD panel's local space (centred on its area).
        private readonly Rect area, tabRect;
        private readonly bool wide;
        private readonly float title, big, small, advance, column;
        private readonly Vector2 headingCenter, altitudeCenter; // centre of the big value
        private readonly float labelOffset, errorOffset;
        private readonly Vector2 dividerA, dividerB;

        // What the mesh shows now.
        private int shownHeadingDirection = 99, shownAltitudeDirection = 99, shownHeadingChars, shownAltitudeChars;
        private bool shownHeadingFlash, shownAltitudeFlash;
        private Color32 shownColor;
        private int shownAltitudeError = int.MinValue;
        private bool shownAltitudeFeet;

        internal static HoldPanel? Create(StatusGauges gauges)
        {
            var parent = gauges.transform;
            var found = new GameObject?[GaugeNames.Length];
            bool any = false;
            for (int i = 0; i < GaugeNames.Length; i++)
            {
                var child = parent.Find(GaugeNames[i]);
                if (child == null) continue;
                found[i] = child.gameObject;
                any = true;
            }
            return any ? new HoldPanel(gauges, found) : null;
        }

        private HoldPanel(StatusGauges gauges, GameObject?[] found)
        {
            hidden = found;
            restore = new bool[found.Length];
            var parent = (RectTransform)gauges.transform;

            TMP_Text? gaugeTitle = null;
            foreach (var gauge in found)
                if (gaugeTitle == null && gauge != null) gaugeTitle = gauge.GetComponentInChildren<TextMeshProUGUI>(true);
            TMP_Text? keptText = null;
            foreach (Transform child in parent)
            {
                if (IsHidden(child.gameObject)) continue;
                keptText = child.GetComponentInChildren<TextMeshProUGUI>(true);
                if (keptText != null) break;
            }
            // Colour from a text that stays visible (Mass), so theme changes keep showing.
            colorSource = keptText ?? gaugeTitle ?? parent.GetComponentInChildren<TextMeshProUGUI>(true)
                ?? throw new System.InvalidOperationException("no text on the panel to take the font from");
            var sizeSource = gaugeTitle ?? colorSource;
            float parentScale = Mathf.Abs(parent.lossyScale.x);
            title = sizeSource.fontSize * (parentScale > 1e-6f ? Mathf.Abs(sizeSource.transform.lossyScale.x) / parentScale : 1f);
            if (title <= 1f) title = 26f;

            area = FindArea(parent);
            wide = area.width > area.height * 1.15f;

            root = DisplayObjects.Rect("NuclearHold.HoldPanel", parent);
            try
            {
                root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f, .5f);
                root.sizeDelta = area.size;
                root.localPosition = new Vector3(area.center.x, area.center.y, 0f);
                root.localRotation = Quaternion.identity;
                root.localScale = Vector3.one;
                // Stays active until the end of construction: TMP lays out text only on active objects.
                mesh = DisplayObjects.Mesh("Shapes", root);

                var font = colorSource.font;
                var material = colorSource.fontSharedMaterial;
                tab = Text("Tab", font, material, TextAlignmentOptions.Center);
                headingLabel = Text("HeadingLabel", font, material, TextAlignmentOptions.Center);
                headingValue = Text("Heading", font, material, TextAlignmentOptions.Center);
                headingError = Text("HeadingError", font, material, TextAlignmentOptions.Left);
                altitudeLabel = Text("AltitudeLabel", font, material, TextAlignmentOptions.Center);
                altitudeValue = Text("Altitude", font, material, TextAlignmentOptions.Center);
                altitudeError = Text("AltitudeError", font, material, TextAlignmentOptions.Left);

                // Monospaced font: one advance per character at size 1, from the laid-out glyphs.
                headingValue.fontSize = 100f;
                headingValue.text = "00000";
                headingValue.ForceMeshUpdate(true);
                var info = headingValue.textInfo;
                advance = info != null && info.characterCount >= 5 ? (info.characterInfo[4].xAdvance - info.characterInfo[0].origin) / 500f : .6f;
                if (advance < .3f || advance > 1.2f) advance = .6f;

                float w = area.width, h = area.height;
                var local = new Rect(-w * .5f, -h * .5f, w, h);
                float inset = title * .25f;
                float tabHeight = title * 1.3f, tabWidth = title * 3.9f;
                tabRect = new Rect(local.xMin + inset, local.yMax - inset - tabHeight, tabWidth, tabHeight);
                float contentTop = tabRect.yMin - title * .2f, contentBottom = local.yMin;
                float section;
                if (wide)
                {
                    section = contentTop - contentBottom;
                    column = w * .5f;
                    float x0 = local.xMin + column * .5f, x1 = local.xMax - column * .5f;
                    headingCenter = new Vector2(x0, contentTop - section * .45f);
                    altitudeCenter = new Vector2(x1, contentTop - section * .45f);
                    dividerA = new Vector2(0f, contentTop - section * .02f);
                    dividerB = new Vector2(0f, contentBottom + section * .05f);
                }
                else
                {
                    section = (contentTop - contentBottom) * .5f;
                    column = w;
                    headingCenter = new Vector2(0f, contentTop - section * .45f);
                    altitudeCenter = new Vector2(0f, contentTop - section - section * .45f);
                    dividerA = new Vector2(local.xMin + w * .1f, contentTop - section);
                    dividerB = new Vector2(local.xMax - w * .1f, contentTop - section);
                }
                labelOffset = section * .33f;
                errorOffset = -section * .33f;
                big = Mathf.Min(title * 3f, section * (wide ? .36f : .4f), column * .9f / (4f * advance));
                small = Mathf.Min(title * 1.1f, section * .16f);

                // Dark letters on the solid tab; bold so the thin face stays readable at this size.
                Place(tab, "HOLD", tabRect.center, title * .95f, tabRect.width);
                tab.fontStyle = FontStyles.Bold;
                tab.fontSizeMax = tab.fontSize;
                tab.fontSizeMin = title * .55f;
                tab.enableAutoSizing = true;
                Place(headingLabel, "HDG", headingCenter + new Vector2(0f, labelOffset), title * .9f, column);
                Place(altitudeLabel, "ALT", altitudeCenter + new Vector2(0f, labelOffset), title * .9f, column);
                Place(headingValue, "", headingCenter, big, column * .95f);
                Place(altitudeValue, "", altitudeCenter, big, column * .95f);
                altitudeValue.enableAutoSizing = true;
                altitudeValue.fontSizeMax = big;
                altitudeValue.fontSizeMin = big * .55f;
                Place(headingError, "", headingCenter + new Vector2(0f, errorOffset), small, column);
                Place(altitudeError, "", altitudeCenter + new Vector2(0f, errorOffset), small, column);
                root.gameObject.SetActive(false);
            }
            catch
            {
                DisplayObjects.Destroy(root);
                throw;
            }
        }

        private bool IsHidden(GameObject value)
        {
            foreach (var gauge in hidden) if (gauge == value) return true;
            return false;
        }

        // The part of the panel that the fuel, heat and throttle gauges occupy, in the panel's local
        // space: their drawn parts, centred between fuel and throttle, widened to the panel's frame
        // and kept clear of the parts that stay (mass, thrust-to-weight).
        private Rect FindArea(RectTransform parent)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            void Add(Vector3 world)
            {
                var p = parent.InverseTransformPoint(world);
                xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
            }
            foreach (var gauge in hidden)
            {
                if (gauge == null) continue;
                foreach (var graphic in gauge.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic is TMP_Text text)
                    {
                        // Text rectangles are wider than their words; use the words.
                        if (string.IsNullOrEmpty(text.text)) continue;
                        text.ForceMeshUpdate();
                        var bounds = text.textBounds;
                        if (bounds.size.x <= 0f) continue;
                        var t = text.transform;
                        Add(t.TransformPoint(bounds.min));
                        Add(t.TransformPoint(bounds.max));
                        Add(t.TransformPoint(new Vector3(bounds.min.x, bounds.max.y)));
                        Add(t.TransformPoint(new Vector3(bounds.max.x, bounds.min.y)));
                    }
                    else
                    {
                        graphic.rectTransform.GetWorldCorners(Corners);
                        foreach (var corner in Corners) Add(corner);
                    }
                }
            }
            if (xMin > xMax) throw new System.InvalidOperationException("the gauges have no drawn parts");
            var union = Rect.MinMaxRect(xMin, yMin, xMax, yMax);

            // Centre between fuel and throttle (titles of different length make the union lopsided).
            var fuel = hidden[0]; var throttle = hidden[2];
            if (fuel != null && throttle != null)
            {
                float middle = (parent.InverseTransformPoint(fuel.transform.position).x + parent.InverseTransformPoint(throttle.transform.position).x) * .5f;
                float half = Mathf.Max(middle - union.xMin, union.xMax - middle);
                union.xMin = middle - half; union.xMax = middle + half;
            }

            // Widen to the panel's frame when the panel's rectangle is its drawn frame (in the
            // FS-12 and FS-20 it is a small hidden rectangle; there the gauges' own area is used).
            var frame = parent.rect;
            float inset = title * .4f;
            var inner = Rect.MinMaxRect(frame.xMin + inset, frame.yMin + inset, frame.xMax - inset, frame.yMax - inset);
            var result = union;
            if (inner.width >= union.width * .8f && inner.height >= union.height * .8f && inner.Contains(union.center))
            {
                result.xMin = Mathf.Max(Mathf.Min(union.xMin, inner.xMin), inner.xMin);
                result.xMax = Mathf.Min(Mathf.Max(union.xMax, inner.xMax), inner.xMax);
                result.yMax = Mathf.Min(Mathf.Max(union.yMax, inner.yMax), inner.yMax);
                result.yMin = Mathf.Max(union.yMin, inner.yMin);
            }

            // Keep clear of every part that stays, cutting the side that loses the least.
            float gap = title * .3f;
            foreach (Transform child in parent)
            {
                if (IsHidden(child.gameObject) || !child.gameObject.activeSelf || !(child is RectTransform kept)) continue;
                if (kept.GetComponentInChildren<Graphic>(true) == null) continue;
                kept.GetWorldCorners(Corners);
                float kx0 = float.MaxValue, ky0 = float.MaxValue, kx1 = float.MinValue, ky1 = float.MinValue;
                foreach (var corner in Corners)
                {
                    var p = parent.InverseTransformPoint(corner);
                    kx0 = Mathf.Min(kx0, p.x); kx1 = Mathf.Max(kx1, p.x); ky0 = Mathf.Min(ky0, p.y); ky1 = Mathf.Max(ky1, p.y);
                }
                var k = Rect.MinMaxRect(kx0 - gap, ky0 - gap, kx1 + gap, ky1 + gap);
                if (!k.Overlaps(result)) continue;
                var cuts = new List<Rect>(4)
                {
                    Rect.MinMaxRect(result.xMin, result.yMin, k.xMin, result.yMax),
                    Rect.MinMaxRect(k.xMax, result.yMin, result.xMax, result.yMax),
                    Rect.MinMaxRect(result.xMin, result.yMin, result.xMax, k.yMin),
                    Rect.MinMaxRect(result.xMin, k.yMax, result.xMax, result.yMax),
                };
                Rect best = default; float bestArea = 0f;
                foreach (var cut in cuts)
                {
                    float size = cut.width > 0f && cut.height > 0f ? cut.width * cut.height : 0f;
                    if (size > bestArea) { bestArea = size; best = cut; }
                }
                if (bestArea <= 0f) throw new System.InvalidOperationException("no room for the hold panel");
                result = best;
            }
            return result;
        }

        private TextMeshProUGUI Text(string name, TMP_FontAsset font, Material material, TextAlignmentOptions alignment)
        {
            var text = DisplayObjects.Rect(name, root).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSharedMaterial = material;
            text.alignment = alignment;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.raycastTarget = false;
            return text;
        }

        private static void Place(TextMeshProUGUI text, string value, Vector2 center, float size, float width)
        {
            text.text = value;
            text.fontSize = size;
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, size * 1.3f);
            rect.anchoredPosition = center;
        }

        internal void Show()
        {
            if (!hiding)
            {
                for (int i = 0; i < hidden.Length; i++) restore[i] = hidden[i] != null && hidden[i]!.activeSelf;
                hiding = true;
            }
            foreach (var gauge in hidden)
                if (gauge != null && gauge.activeSelf) gauge.SetActive(false);
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        internal void Restore()
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            if (!hiding) return;
            hiding = false;
            for (int i = 0; i < hidden.Length; i++)
                if (restore[i] && hidden[i] != null) hidden[i]!.SetActive(true);
        }

        internal void Dispose()
        {
            try { Restore(); }
            finally { DisplayObjects.Destroy(root); }
        }

        internal void Update()
        {
            Color color = colorSource.color;
            color.a = 1f;
            bool feet = HoldUnits.Feet();
            float headingError = Hold.HeadingError, altitudeError = Hold.AltitudeError;
            bool headingFlash = Hold.HeadingChangedTime >= Hold.OnTime && HoldView.Flashing(Hold.HeadingChangedTime);
            bool altitudeFlash = Hold.AltitudeChangedTime >= Hold.OnTime && HoldView.Flashing(Hold.AltitudeChangedTime);

            bool angle = HoldText.ShowAngle;
            DisplayObjects.SetText(tab, Hold.Route?.Tab ?? (Hold.Following ? "TF" : Hold.VectorMode ? "VEC" : "HOLD"));
            DisplayObjects.SetText(headingLabel, Hold.VectorMode ? "TRK" : "HDG");
            DisplayObjects.SetText(altitudeLabel, Hold.AvoidingTerrain ? "CLB" : Hold.Following ? "AGL" : angle ? "ANG" : "ALT");
            DisplayObjects.SetText(headingValue, HoldText.Heading(Hold.TargetHeading));
            DisplayObjects.SetText(altitudeValue, angle ? HoldText.Elevation() : altitudeValueText.Get(Hold.DisplayAltitude, feet, false));

            // How far the aircraft still is from each target, and to which side; nothing when on target.
            int headingDegrees = HoldText.RoundDegrees(headingError);
            int headingDirection = headingDegrees < 1 ? 0 : headingError > 0f ? 1 : -1;
            string headingText = headingDirection == 0 ? "" : HoldText.DegreesText(headingDegrees);
            int altitudeDirection = angle || Mathf.Abs(altitudeError) < 10f ? 0 : altitudeError > 0f ? 1 : -1;
            DisplayObjects.SetText(this.headingError, headingText);
            int altitudeChars = SetAltitudeError(altitudeDirection == 0 ? -1 : Mathf.RoundToInt(Mathf.Abs(altitudeError) * (feet ? 3.28084f : 1f)), feet);

            var dark = new Color(0f, 0f, 0f, 1f);
            SetColor(tab, dark);
            SetColor(headingLabel, new Color(color.r, color.g, color.b, .8f));
            SetColor(altitudeLabel, new Color(color.r, color.g, color.b, .8f));
            SetColor(headingValue, headingFlash ? dark : color);
            SetColor(altitudeValue, altitudeFlash ? dark : color);
            SetColor(this.headingError, color);
            SetColor(this.altitudeError, color);

            Color32 color32 = color;
            if (headingDirection == shownHeadingDirection && altitudeDirection == shownAltitudeDirection
                && headingText.Length == shownHeadingChars && altitudeChars == shownAltitudeChars
                && headingFlash == shownHeadingFlash && altitudeFlash == shownAltitudeFlash && color32.Equals(shownColor)) return;
            shownHeadingDirection = headingDirection; shownAltitudeDirection = altitudeDirection;
            shownHeadingChars = headingText.Length; shownAltitudeChars = altitudeChars;
            shownHeadingFlash = headingFlash; shownAltitudeFlash = altitudeFlash; shownColor = color32;

            mesh.Begin();
            mesh.Box(tabRect, color32);
            var faint = color32; faint.a = (byte)(255 * .4f);
            mesh.Line(dividerA, dividerB, Mathf.Max(1f, title * .1f), faint);
            if (headingFlash) mesh.Box(ValueRect(headingCenter), color32);
            if (altitudeFlash) mesh.Box(ValueRect(altitudeCenter), color32);
            ErrorLine(this.headingError, headingCenter, headingDirection, headingText.Length, false, color32);
            ErrorLine(this.altitudeError, altitudeCenter, altitudeDirection, altitudeChars, true, color32);
            mesh.End();
        }

        // The altitude still to go in whole display units (TMP formats it without a new string);
        // -1 clears the line. Returns the number of characters shown.
        private int SetAltitudeError(int value, bool feet)
        {
            if (value != shownAltitudeError || feet != shownAltitudeFeet)
            {
                shownAltitudeError = value;
                shownAltitudeFeet = feet;
                if (value < 0) altitudeError.SetText("");
                else altitudeError.SetText(feet ? "{0:0}ft" : "{0:0}m", value);
            }
            if (value < 0) return 0;
            int digits = 1;
            for (int rest = value / 10; rest > 0; rest /= 10) digits++;
            return digits + (feet ? 2 : 1);
        }

        private static void SetColor(TMP_Text text, Color color)
        {
            if (text.color != color) text.color = color;
        }

        private Rect ValueRect(Vector2 center)
        {
            float width = Mathf.Min(column * .94f, big * advance * 5f + big * .3f), height = big * 1.05f;
            return new Rect(center.x - width * .5f, center.y - height * .5f, width, height);
        }

        // A filled triangle (right/left for heading, up/down for altitude) and the amount, centred as a group.
        private void ErrorLine(TextMeshProUGUI text, Vector2 valueCenter, int direction, int chars, bool vertical, Color32 color)
        {
            if (direction == 0) return;
            float size = small;
            float arrow = size * .55f, gap = size * .3f;
            float width = arrow + gap + chars * advance * size;
            var center = valueCenter + new Vector2(0f, errorOffset);
            float left = center.x - width * .5f;
            float y = center.y + size * .02f;
            var rect = text.rectTransform;
            rect.pivot = new Vector2(0f, .5f);
            rect.sizeDelta = new Vector2(chars * advance * size + size, size * 1.3f);
            rect.anchoredPosition = new Vector2(left + arrow + gap, center.y);
            float a = arrow, x = left;
            if (!vertical)
            {
                if (direction > 0) mesh.Triangle(new Vector2(x, y - a * .5f), new Vector2(x, y + a * .5f), new Vector2(x + a * .8f, y), color);
                else mesh.Triangle(new Vector2(x + a * .8f, y - a * .5f), new Vector2(x + a * .8f, y + a * .5f), new Vector2(x, y), color);
            }
            else
            {
                if (direction > 0) mesh.Triangle(new Vector2(x, y - a * .4f), new Vector2(x + a, y - a * .4f), new Vector2(x + a * .5f, y + a * .45f), color);
                else mesh.Triangle(new Vector2(x, y + a * .4f), new Vector2(x + a, y + a * .4f), new Vector2(x + a * .5f, y - a * .45f), color);
            }
        }
    }
}
