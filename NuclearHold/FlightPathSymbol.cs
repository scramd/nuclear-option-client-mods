using UnityEngine;
using UnityEngine.UI;

namespace NuclearHold
{
    // Keep both stock markers in place. The game still owns their projection, visibility,
    // scale, colour and clipping. Only their artwork changes while Vector Hold is on.
    internal static class FlightPathSymbol
    {
        private static Texture2D? diamond;
        private static Sprite? sprite, previousOverride;
        private static Image? image;
        private static MeshRenderer? renderer;
        private static Material? original, replacement;
        private static float failedOnTime = float.NaN;

        internal static void Update(bool enabled)
        {
            try
            {
                if (!enabled || failedOnTime == Hold.OnTime)
                {
                    Restore();
                    return;
                }
                var hud = SceneSingleton<FlightHud>.i;
                var classic = hud != null && !PhysicalHud.Active ? hud.velocityVector : null;
                var physical = PhysicalHud.Active ? PhysicalHud.FlightPath : null;
                if (image != classic || renderer != physical) Restore();
                if (classic != null && image == null)
                {
                    var texture = Artwork();
                    if (sprite == null)
                        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                            new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
                    // Image.overrideSprite returns the regular sprite when no override is set.
                    previousOverride = classic.overrideSprite == classic.sprite ? null : classic.overrideSprite;
                    image = classic;
                    image.overrideSprite = sprite;
                }
                if (physical != null && renderer == null && physical.sharedMaterial != null)
                {
                    original = physical.sharedMaterial;
                    if (!original.HasProperty("_BaseMap")) return;
                    // A private copy leaves the game's shared material and live colour overrides intact.
                    replacement = new Material(original);
                    replacement.SetTexture("_BaseMap", Artwork());
                    renderer = physical;
                    renderer.sharedMaterial = replacement;
                }
            }
            catch (System.Exception error)
            {
                failedOnTime = Hold.OnTime;
                Restore();
                Plugin.Report("flight path symbol", error);
            }
        }

        private static void Restore()
        {
            if (image != null && image.overrideSprite == sprite) image.overrideSprite = previousOverride;
            image = null;
            previousOverride = null;
            if (renderer != null && renderer.sharedMaterial == replacement) renderer.sharedMaterial = original;
            if (replacement != null) Object.Destroy(replacement);
            renderer = null;
            replacement = original = null;
        }

        private static Texture2D Artwork()
        {
            if (diamond != null) return diamond;
            // Same footprint as the 256 px stock symbol. Diamond with three stems and a clear lower tip.
            const int size = 256;
            var pixels = new Color32[size * size];
            for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++)
            {
                float x = Mathf.Abs(col + .5f - size / 2);
                float y = row + .5f - size / 2;
                float edge = Mathf.Abs(x + Mathf.Abs(y) - 56f) * .707107f;
                if (x >= 56f && x < 126f) edge = Mathf.Min(edge, Mathf.Abs(y));
                if (y >= 56f && y < 126f) edge = Mathf.Min(edge, x);
                byte alpha = (byte)(255f * Mathf.Clamp01(4.5f - edge));
                pixels[row * size + col] = new Color32(255, 255, 255, alpha);
            }
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "NuclearHold.Vector", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return diamond = texture;
        }
    }
}
