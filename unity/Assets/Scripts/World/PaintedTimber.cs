// 12-08 (QO, GPT round 7 #6: "smooth cylindrical rails and square, flat-coloured uprights look provisional beside the carved
// shop timbers"): the island trim's timber colours (Generated/IslandTrim: farm logs and posts, town fence, stall, notice
// board) were one flat colour each. At runtime they get a small painted swatch: soft, tileable mottling that the pieces'
// own 0–1 UVs stretch along each piece's length (a rail stretches it ~20×, a post ~6×), so it reads as grain running the
// right way on cubes and cylinders alike. No edge bands (they would light up the ends of the logs). The colour's mean
// stays the same.
using System.Collections.Generic;
using UnityEngine;

namespace Lingmu.World
{
    public static class PaintedTimber
    {
        static readonly HashSet<string> Timber = new HashSet<string> { "Bridge cedar", "Cedar bark", "Honey bark", "Fence cedar" };
        static readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>();
        static Texture2D swatch;
        const int Size = 64;
        const float Mean = .873f;   // the swatch's average, divided back out of the colour

        // the painted copy of a flat timber material, or null for anything else (and for a copy already made)
        public static Material For(Material src)
        {
            if (!src || !Timber.Contains(src.name) || !src.HasProperty("_BaseMap") || src.GetTexture("_BaseMap")) return null;
            if (made.TryGetValue(src, out var m) && m) return m;
            m = new Material(src) { name = src.name + " (painted)" };
            m.SetTexture("_BaseMap", Swatch());
            m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureOffset("_BaseMap", Vector2.zero);
            var c = src.GetColor("_BaseColor");
            m.SetColor("_BaseColor", new Color(Mathf.Min(1, c.r / Mean), Mathf.Min(1, c.g / Mean), Mathf.Min(1, c.b / Mean), c.a));
            return made[src] = m;
        }

        public static void ApplyTo(Renderer r)
        {
            var mats = r.sharedMaterials; bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var painted = For(mats[i]);
                if (painted) { mats[i] = painted; changed = true; }
            }
            if (changed) r.sharedMaterials = mats;
        }

        // tileable value noise: a lattice of `cells` per side that wraps, smooth-stepped
        static float Lattice(int x, int y, int cells, int salt)
        {
            x = ((x % cells) + cells) % cells; y = ((y % cells) + cells) % cells;
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16;
            return (h & 0xffff) / 65535f;
        }
        static float Noise(float u, float v, int cells, int salt)
        {
            float x = u * cells, y = v * cells; int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Mathf.Lerp(Lattice(ix, iy, cells, salt), Lattice(ix + 1, iy, cells, salt), fx);
            float b = Mathf.Lerp(Lattice(ix, iy + 1, cells, salt), Lattice(ix + 1, iy + 1, cells, salt), fx);
            return Mathf.Lerp(a, b, fy);
        }

        static Texture2D Swatch()
        {
            if (swatch) return swatch;
            swatch = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "painted timber", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 2 };
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + .5f) / Size, v = (y + .5f) / Size;
                    // broad strokes, finer streaks, and a few darker seams (grain lines once stretched) 建议
                    float broad = Noise(u, v, 4, 11), fine = Noise(u, v, 9, 23), seam = Noise(u, v, 16, 37);
                    float line = Mathf.InverseLerp(.60f, .80f, seam); line = line * line * (3 - 2 * line);
                    float k = Mathf.Min(1, .74f + .24f * broad + .10f * fine - .12f * line);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(k * 255), 0, 255);
                    // a hint of warmth in the darker strokes, like a wash pooling in the grain
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((k - (1 - k) * .10f) * 255), 0, 255);
                    px[y * Size + x] = new Color32(g, g, b, 255);
                }
            swatch.SetPixels32(px); swatch.Apply(true, true);
            return swatch;
        }
    }
}
