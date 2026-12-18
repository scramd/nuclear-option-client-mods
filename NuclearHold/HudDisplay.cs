using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NuclearHold
{
    // HUD part of the display, while the hold is on: the target heading in a box beside the game's
    // heading number, a heading bug on the compass tape, and the target altitude in a box above the
    // game's climb-rate line. The boxes are new texts next to the game's readouts (same parent, font,
    // material, size and colour, copied every frame so the HUD text size and theme apply at once).
    // They die with the per-aircraft HUDExtras object and are built again for the next aircraft.
    internal static class HudDisplay
    {
        private static HudBox? heading, altitude;
        private static CompassBug? bug;
        private static float failedOnTime = float.NaN;

        internal static void Tick()
        {
            try { Run(); }
            catch
            {
                // Off until the hold is switched on again. Restore the stock marker too.
                failedOnTime = Hold.OnTime;
                try { Teardown(); } catch { }
                throw;
            }
        }

        private static void Run()
        {
            if (failedOnTime == Hold.OnTime) return;
            var aircraft = HoldView.ShownAircraft();
            bool visible = aircraft != null && Plugin.Instance!.ShowHud.Value;
            FlightPathSymbol.Update(visible && Hold.VectorMode);
            if (aircraft == null || !visible)
            {
                Hide();
                PhysicalHud.Hide();
                return;
            }
            if (PhysicalHud.Active)
            {
                Hide();
                PhysicalHud.Show(aircraft, HoldText.HudHeading(), HoldText.HudVertical(),
                    Flash(Hold.HeadingChangedTime), Flash(Hold.AltitudeChangedTime));
                return;
            }
            PhysicalHud.Hide();
            if (!HudReadouts.Refresh())
            {
                Hide();
                return;
            }
            var bearingText = HudReadouts.BearingText!;
            var climbText = HudReadouts.ClimbText!;
            var compass = HudReadouts.Compass!;
            if (heading == null || !heading.Matches(bearingText)) { heading?.Dispose(); heading = new HudBox(bearingText, "NuclearHold.TargetHeading", HudBox.Place.RightOf); }
            if (altitude == null || !altitude.Matches(climbText)) { altitude?.Dispose(); altitude = new HudBox(climbText, "NuclearHold.TargetAltitude", HudBox.Place.Above); }
            if (bug == null || !bug.Matches(compass)) { bug?.Dispose(); bug = new CompassBug(compass); }

            float pixel = HudReadouts.ReferencePixel();
            heading.Update(HoldText.HudHeading(), null, pixel, Flash(Hold.HeadingChangedTime));
            altitude.Update(HoldText.HudVertical(), HudReadouts.AltitudeText, pixel, Flash(Hold.AltitudeChangedTime));
            bug.Update(Hold.TargetHeading);
        }

        // 1 right after a target change, fading to 0.
        private static float Flash(float changedTime)
        {
            if (changedTime < Hold.OnTime) return 0f;
            float age = Time.unscaledTime - changedTime;
            return age < HoldView.FlashSeconds ? 1f - age / HoldView.FlashSeconds : 0f;
        }

        private static void Hide()
        {
            heading?.SetVisible(false);
            altitude?.SetVisible(false);
            bug?.SetVisible(false);
        }

        private static void Teardown()
        {
            FlightPathSymbol.Update(false);
            PhysicalHud.Hide();
            heading?.Dispose(); heading = null;
            altitude?.Dispose(); altitude = null;
            bug?.Dispose(); bug = null;
        }
    }

    // A text with an outline box, a sibling of one of the game's HUD readout texts.
    internal sealed class HudBox
    {
        internal enum Place { RightOf, Above }

        // Thin outline and tight padding, like the game's own HUD text box (the Chicane's RPM box).
        private const float StrokePixels = 1.2f, PadX = .2f, PadY = .2f, FlashAlpha = .4f;
        private readonly TextMeshProUGUI source;
        private readonly TextMeshProUGUI text;
        private readonly HoldMesh box;
        private readonly Place place;
        private string shownText = "";
        private float shownSize = -1f, shownPixel = -1f, shownFlash = -1f;
        private Color32 shownColor;
        private Vector3 shownSourcePosition, shownReference;
        private bool dirty = true;

        internal HudBox(TextMeshProUGUI source, string name, Place place)
        {
            this.source = source;
            this.place = place;
            var parent = source.transform.parent;
            box = DisplayObjects.Mesh(name + "Box", parent);
            text = DisplayObjects.Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            try
            {
                foreach (var rect in new[] { box.rectTransform, text.rectTransform })
                {
                    rect.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    var from = source.rectTransform;
                    rect.anchorMin = from.anchorMin; rect.anchorMax = from.anchorMax; rect.pivot = from.pivot;
                    rect.sizeDelta = from.sizeDelta; rect.localScale = from.localScale; rect.localRotation = from.localRotation;
                    rect.anchoredPosition3D = from.anchoredPosition3D;
                }
                // Box under the text, both right after the game's text.
                box.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
                text.transform.SetSiblingIndex(box.transform.GetSiblingIndex() + 1);
                text.raycastTarget = false;
                text.richText = false;
                text.enableWordWrapping = false;
                text.overflowMode = TextOverflowModes.Overflow;
                text.enableAutoSizing = false;
            }
            catch { Dispose(); throw; }
        }

        internal bool Matches(TextMeshProUGUI value) => source == value && text != null && box != null;

        internal void SetVisible(bool visible)
        {
            DisplayObjects.SetActive(text, visible);
            DisplayObjects.SetActive(box, visible);
        }

        internal void Update(string value, TextMeshProUGUI? lineBelow, float pixel, float flash)
        {
            SetVisible(true);
            // The game's style, copied every frame: the theme and the HUD text size change it live.
            if (text.font != source.font) { text.font = source.font; dirty = true; }
            if (text.fontSharedMaterial != source.fontSharedMaterial) text.fontSharedMaterial = source.fontSharedMaterial;
            if (text.fontStyle != source.fontStyle) { text.fontStyle = source.fontStyle; dirty = true; }
            if (text.alignment != source.alignment) { text.alignment = source.alignment; dirty = true; }
            if (text.characterSpacing != source.characterSpacing) { text.characterSpacing = source.characterSpacing; dirty = true; }
            text.color = source.color;
            if (text.fontSize != source.fontSize) text.fontSize = source.fontSize;
            if (!ReferenceEquals(value, shownText)) { text.text = value; shownText = value; dirty = true; }
            if (shownSize != text.fontSize) { shownSize = text.fontSize; dirty = true; }
            if (dirty)
            {
                text.ForceMeshUpdate();
                if (text.textBounds.size.x <= 0f) return; // not laid out yet (inactive HUD): try next frame
                dirty = false;
                shownPixel = -1f; // redraw the box
            }

            var sourcePosition = source.rectTransform.localPosition;
            var parent = source.rectTransform.parent;
            var reference = lineBelow != null && parent != null ? parent.InverseTransformPoint(lineBelow.rectTransform.position) : Vector3.zero;
            Color32 color = source.color;
            if (shownPixel != pixel || shownFlash != flash || !shownColor.Equals(color)
                || (sourcePosition - shownSourcePosition).sqrMagnitude > .01f || (reference - shownReference).sqrMagnitude > .01f)
            {
                shownPixel = pixel; shownFlash = flash; shownColor = color; shownSourcePosition = sourcePosition; shownReference = reference;
                Layout(lineBelow);
                Draw(pixel, flash, color);
            }
        }

        private void Layout(TextMeshProUGUI? lineBelow)
        {
            var rect = text.rectTransform;
            var from = source.rectTransform;
            float em = text.fontSize;
            Vector3 position = from.localPosition;
            if (place == Place.RightOf)
            {
                // Leave room for the VEC prefix on the ground-track target.
                float shift = text.textBounds.size.x + 2f * em;
                position += from.localRotation * new Vector3(shift * from.localScale.x, 0f, 0f);
            }
            else
            {
                // Above the climb-rate line by the HUD's own line spacing (climb rate to altitude), a bit
                // more so the box clears the climb-rate digits, and more again for a larger HUD text size.
                var parent = from.parent;
                Vector3 up = Vector3.up * (em * from.localScale.y);
                float line = em * from.localScale.y;
                if (lineBelow != null && parent != null)
                {
                    up = from.localPosition - parent.InverseTransformPoint(lineBelow.rectTransform.position);
                    up.z = 0f;
                    line = up.magnitude;
                }
                if (up.sqrMagnitude > 1e-6f)
                    position += up.normalized * Mathf.Max(line * 1.15f, em * from.localScale.y * 1.2f);
            }
            rect.localPosition = position;
            box.rectTransform.localPosition = position;
        }

        private void Draw(float pixel, float flash, Color32 color)
        {
            var bounds = text.textBounds;
            float em = text.fontSize;
            float scale = Mathf.Abs(text.rectTransform.lossyScale.x);
            float stroke = scale > 1e-6f ? Mathf.Max(1f, StrokePixels * pixel) / scale : em * .09f;
            var frame = new Rect(bounds.min.x - PadX * em, bounds.min.y - PadY * em, bounds.size.x + 2f * PadX * em, bounds.size.y + 2f * PadY * em);
            box.Begin();
            if (flash > 0f)
            {
                var fill = color;
                fill.a = (byte)(color.a * FlashAlpha * flash);
                box.Box(frame, fill);
            }
            box.Outline(frame, stroke, color);
            box.End();
        }

        internal void Dispose()
        {
            DisplayObjects.Destroy(text);
            DisplayObjects.Destroy(box);
        }
    }

    // Heading bug on the compass tape at the target heading, pinned to the tape's end when the target
    // is outside the visible part, so it shows which way the aircraft will turn.
    internal sealed class CompassBug
    {
        private const float StrokePixels = 1.5f;
        // Outline in reference pixels: x across the tape, y up from the tape's lower edge.
        private static readonly Vector2[] Shape =
        {
            new Vector2(-8f, -10f), new Vector2(-8f, 1f), new Vector2(-3f, 1f), new Vector2(0f, 6f),
            new Vector2(3f, 1f), new Vector2(8f, 1f), new Vector2(8f, -10f),
        };
        private readonly RawImage compass;
        private readonly HoldMesh mesh;
        private float shownWidth = -1f;
        private Color32 shownColor;

        internal CompassBug(RawImage compass)
        {
            this.compass = compass;
            mesh = DisplayObjects.Mesh("NuclearHold.HeadingBug", compass.transform);
            mesh.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            // A point on the tape's lower edge, moved along it; the outline is drawn around it.
            var rect = mesh.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0f);
            rect.pivot = new Vector2(.5f, 0f);
            rect.sizeDelta = Vector2.zero;
        }

        internal bool Matches(RawImage value) => compass == value && mesh != null;

        internal void SetVisible(bool visible) => DisplayObjects.SetActive(mesh, visible);

        internal void Update(float target)
        {
            SetVisible(true);
            float width = compass.rectTransform.rect.width;
            var uv = compass.uvRect;
            float half = uv.width * 180f;
            if (width <= 0f || half <= 0f) return;
            // FlightHud sets uvRect.x = (heading + 135) / 360 and width 0.25: the tape's middle is the heading.
            float center = uv.center.x * 360f - 180f;
            float unit = width / 400f;
            float x = Mathf.DeltaAngle(center, target) / half * width * .5f;
            float limit = width * .5f - (8f + StrokePixels) * unit;
            mesh.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(x, -limit, limit), 0f);

            Color32 color = compass.color;
            if (shownWidth == width && shownColor.Equals(color)) return;
            shownWidth = width; shownColor = color;
            mesh.Begin();
            float stroke = StrokePixels * unit;
            for (int i = 0; i < Shape.Length; i++)
                mesh.Line(Shape[i] * unit, Shape[(i + 1) % Shape.Length] * unit, stroke, color);
            mesh.End();
        }

        internal void Dispose() => DisplayObjects.Destroy(mesh);
    }
}
