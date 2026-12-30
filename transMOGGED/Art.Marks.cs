using System;
using UnityEngine;

namespace Transmogged
{
    // the marks on transmogged items
    internal static partial class Art
    {
        private static Sprite _outline;
        private static Sprite _corners;

        // the marks on items, drawn along the edge: every corner of an item already has something in it
        public static Sprite Outline => _outline != null ? _outline : (_outline = Mark(false));

        public static Sprite Corners => _corners != null ? _corners : (_corners = Mark(true));

        // twice the size it's shown at, so it stays sharp above 1080p
        private static Sprite Mark(bool corners)
        {
            const int size = 72, border = 32;
            const float scale = 2f, line = 1.3f, thick = 2.2f, arm = 13f, glow = 9f;
            var tex = (new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }).Keep();
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Min(x + 0.5f, size - x - 0.5f) / scale, dy = Math.Min(y + 0.5f, size - y - 0.5f) / scale;
                    float edge = Math.Min(dx, dy);
                    float solid, soft;
                    if (corners)
                    {
                        solid = Clamp01((thick - edge) * scale + 0.5f) * Clamp01((arm - Math.Max(dx, dy)) * scale + 0.5f);
                        soft = Clamp01(1f - (float)Math.Sqrt(dx * dx + dy * dy) / (arm + 2f));
                        soft *= soft * 0.55f;
                    }
                    else
                    {
                        solid = Clamp01((line - edge) * scale + 0.5f);
                        soft = Clamp01(1f - edge / glow);
                        soft *= soft * 0.38f;
                    }
                    pixels[y * size + x] = White(Math.Max(solid, soft));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f * scale, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border)).Keep();
        }
    }
}
