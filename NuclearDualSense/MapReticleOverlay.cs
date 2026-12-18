using UnityEngine;
using UnityEngine.UI;

namespace NuclearDualSense
{
    // A small aim mark in the middle of the expanded map for CenteredReticle mode. It is
    // the last child of DynamicMap.mapBackground, so it draws above the map image, and it
    // is hidden whenever the map is not expanded (NuclearMinimap mirrors active map graphics).
    internal static class MapReticleOverlay
    {
        // Size as a fraction of the expanded map's width, so it looks the same at every resolution.
        private const float BaseSize = 0.035f;
        // Opacity multiplier while the mouse owns the selection point.
        private const float MouseOwnedFade = 0.35f;

        private static GameObject? root;
        private static ReticleGraphic? graphic;
        private static Transform? parent;

        internal static void Update(Settings settings, bool padConnected, bool ownsSelection)
        {
            var map = SceneSingleton<DynamicMap>.i;
            var image = map != null ? map.mapBackground : null;
            bool visible = settings.Enabled.Value && settings.TouchpadEnabled.Value
                && settings.Mode.Value == CursorMode.CenteredReticle
                && padConnected && DynamicMap.mapMaximized && image != null;
            if (map == null || image == null || !visible)
            {
                Hide();
                return;
            }

            var background = image.transform;
            if (root == null || graphic == null || parent != background) Create(background);
            if (!root!.activeSelf) root.SetActive(true);
            // Maximize reparents the map image under the background after us; stay on top.
            if (root.transform.GetSiblingIndex() != background.childCount - 1) root.transform.SetAsLastSibling();

            var rect = (RectTransform)root.transform;
            rect.localPosition = Vector3.zero;
            float size = Mathf.Max(BaseSize * map.mapScaleMaximized * settings.ReticleSize.Value, 4f);
            if (rect.sizeDelta.x != size) rect.sizeDelta = new Vector2(size, size);

            float alpha = settings.ReticleOpacity.Value * (ownsSelection ? 1f : MouseOwnedFade);
            var color = new Color(1f, 1f, 1f, alpha);
            if (graphic!.color != color) graphic.color = color;
        }

        internal static void Hide()
        {
            if (root != null && root.activeSelf) root.SetActive(false);
        }

        private static void Create(Transform background)
        {
            if (root != null) Object.Destroy(root);
            root = new GameObject("NuclearDualSense Reticle", typeof(RectTransform));
            root.layer = background.gameObject.layer;
            root.transform.SetParent(background, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            graphic = root.AddComponent<ReticleGraphic>();
            graphic.raycastTarget = false;
            parent = background;
        }
    }

    // Four short ticks around a gap and a centre dot, each with a soft dark outline so it
    // reads on light and dark map areas.
    internal sealed class ReticleGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            float s = Mathf.Min(r.width, r.height);
            if (s <= 0f) return;
            float half = s * 0.5f;
            float thick = Mathf.Max(s * 0.07f, 1f);
            float gap = s * 0.2f;
            float outline = thick * 0.7f;
            var c = r.center;
            Color32 main = color;
            Color32 shadow = new Color(0f, 0f, 0f, color.a * 0.55f);

            for (int pass = 0; pass < 2; pass++)
            {
                float grow = pass == 0 ? outline : 0f;
                Color32 tint = pass == 0 ? shadow : main;
                float t = thick * 0.5f + grow;
                // left, right, bottom, top ticks
                Quad(vh, c.x - half - grow, c.y - t, c.x - gap + grow, c.y + t, tint);
                Quad(vh, c.x + gap - grow, c.y - t, c.x + half + grow, c.y + t, tint);
                Quad(vh, c.x - t, c.y - half - grow, c.x + t, c.y - gap + grow, tint);
                Quad(vh, c.x - t, c.y + gap - grow, c.x + t, c.y + half + grow, tint);
                // centre dot
                Quad(vh, c.x - t, c.y - t, c.x + t, c.y + t, tint);
            }
        }

        private static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1, Color32 tint)
        {
            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), tint, Vector2.zero);
            vh.AddVert(new Vector3(x0, y1), tint, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), tint, Vector2.zero);
            vh.AddVert(new Vector3(x1, y0), tint, Vector2.zero);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v + 2, v + 3, v);
        }
    }
}
