using System;
using UnityEngine;

namespace Transmogged
{
    // SPT 4.1's tag
    internal static partial class Art
    {
        public static readonly Color VioletDeep = new Color(0.36f, 0.14f, 0.72f, 1f);

        private static Sprite _glow;
        private static Sprite _hex;
        private static Sprite _corner;

        public static Sprite Glow => _glow ?? (_glow = SoftGlow(64));

        public static Sprite Hex => _hex ?? (_hex = Hexagon(15.5f, Violet, VioletDeep, VioletEdge));

        public static Sprite Corner => _corner ?? (_corner = Triangle(22));

        private static Sprite Triangle(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(y - x + 0.5f));
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite Hexagon(float apothem, Color top, Color bottom, Color rim)
        {
            int w = Mathf.CeilToInt(apothem * 2f / 0.866025f) + 2;
            int h = Mathf.CeilToInt(apothem * 2f) + 2;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                Color fill = Color.Lerp(bottom, top, (float)y / (h - 1));
                for (int x = 0; x < w; x++)
                {
                    float d = -HexDistance(x + 0.5f - w / 2f, y + 0.5f - h / 2f, apothem);
                    Color c = d < 1.6f ? Color.Lerp(rim, fill, Mathf.Clamp01(d - 0.6f)) : fill;
                    c.a *= Mathf.Clamp01(d + 0.5f);
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float HexDistance(float px, float py, float apothem)
        {
            const float kx = -0.866025404f, ky = 0.5f, kz = 0.577350269f;
            px = Math.Abs(px);
            py = Math.Abs(py);
            float dot = Math.Min(kx * px + ky * py, 0f);
            px -= 2f * dot * kx;
            py -= 2f * dot * ky;
            px -= Mathf.Clamp(px, -kz * apothem, kz * apothem);
            py -= apothem;
            return Mathf.Sqrt(px * px + py * py) * Math.Sign(py);
        }

        private static Sprite SoftGlow(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
