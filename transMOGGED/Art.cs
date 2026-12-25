using System;
using System.Collections.Generic;
using EFT;
using EFT.UI;
using UnityEngine;

namespace Transmogged
{
    internal static class Art
    {
        public static readonly Color Violet = new Color(0.72f, 0.45f, 1f, 1f);
        public static readonly Color VioletEdge = new Color(0.88f, 0.74f, 1f, 1f);

        private static Sprite _panel;

        public static Sprite Arrows
        {
            get
            {
                try
                {
                    return EFTHardSettings.Instance?.StaticIcons?.BarterSign;
                }
                catch
                {
                    return null;
                }
            }
        }

        public static Sprite Panel => _panel != null ? _panel : (_panel = Rounded(32, 32, 6,
            new Color(0.16f, 0.1f, 0.24f, 0.92f), new Color(0.08f, 0.06f, 0.12f, 0.92f), new Color(0.55f, 0.35f, 0.85f, 0.9f)));

        private static Sprite _outline;
        private static Sprite _corners;
        private static Sprite _hidden;
        private static Sprite _stripes;

        // an undiscovered item: its picture in black on the game's stripes, and a blacked out name
        public static readonly Color Silhouette = new Color(0f, 0f, 0f, 0.92f);
        public static readonly Color Redacted = new Color(0.36f, 0.37f, 0.37f, 1f);

        public static Sprite Stripes => _stripes != null ? _stripes : (_stripes = Diagonal(24));

        // how long the bars over the words of a name are, in letters
        public static List<float> Bars(string name)
        {
            string[] words = (name ?? "").Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            var bars = new List<float>();
            foreach (string word in words)
                bars.Add(Math.Max(word.Length, 2));
            if (bars.Count == 0)
                bars.Add(5f);
            return bars;
        }

        // the marks on items, drawn along the edge: every corner of an item already has something in it
        public static Sprite Outline => _outline != null ? _outline : (_outline = Mark(false));

        public static Sprite Corners => _corners != null ? _corners : (_corners = Mark(true));

        public static Sprite HiddenIcon => _hidden != null ? _hidden : (_hidden = NoEntry(96));

        // every pixel goes through these, and a call into the game for each is slow on SPT 5.0
        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        private static Color White(float alpha) => new Color { r = 1f, g = 1f, b = 1f, a = alpha };

        private static Color Mix(Color from, Color to, float t)
        {
            t = Clamp01(t);
            return new Color { r = from.r + (to.r - from.r) * t, g = from.g + (to.g - from.g) * t, b = from.b + (to.b - from.b) * t, a = from.a + (to.a - from.a) * t };
        }

        private static Sprite Diagonal(int size)
        {
            var tex = (new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear }).Keep();
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float across = Math.Abs((x + y) % size + 0.5f - size / 2f);
                    pixels[y * size + x] = White(Clamp01((size / 4f - across) * 0.7f + 0.5f));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200f, 0, SpriteMeshType.FullRect).Keep();
        }

        private static Sprite NoEntry(int size)
        {
            var tex = (new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }).Keep();
            var pixels = new Color[size * size];
            float half = size / 2f, radius = half - 8f, width = 3.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half, py = y + 0.5f - half;
                    float length = (float)Math.Sqrt(px * px + py * py);
                    float ring = Math.Abs(length - radius);
                    float slash = length < radius ? Math.Abs(px + py) * 0.7071f : float.MaxValue;
                    pixels[y * size + x] = White(Clamp01(width + 0.5f - Math.Min(ring, slash)));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f).Keep();
        }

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

        private static Sprite Rounded(int w, int h, int radius, Color top, Color bottom, Color rim)
        {
            var tex = (new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }).Keep();
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                Color fill = Mix(bottom, top, (float)y / (h - 1));
                for (int x = 0; x < w; x++)
                {
                    float d = EdgeDistance(x + 0.5f, y + 0.5f, w, h, radius);
                    float alpha = Clamp01(d + 0.5f);
                    Color c = d < 1.5f ? Mix(rim, fill, Clamp01(d - 0.5f)) : fill;
                    c.a *= alpha;
                    pixels[y * w + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            float b = radius + 1;
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b)).Keep();
        }

        private static float EdgeDistance(float x, float y, int w, int h, int r)
        {
            float dx = Math.Max(Math.Max(r - x, x - (w - r)), 0f);
            float dy = Math.Max(Math.Max(r - y, y - (h - r)), 0f);
            if (dx > 0f && dy > 0f)
                return r - (float)Math.Sqrt(dx * dx + dy * dy);
            return Math.Min(Math.Min(x, w - x), Math.Min(y, h - y));
        }
    }
}
