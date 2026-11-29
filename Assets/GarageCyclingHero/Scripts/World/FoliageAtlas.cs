// Painted foliage atlas for the card-based trees and plants, made at startup (no image files in git).
// Five 256 x 512 slots side by side; on every card v runs from the branch base (0) to its tip (1).
//   0 Douglas-fir / hemlock bough (needle sprays)   1 bare alder / salmonberry twigs with a few yellow leaves
//   2 bigleaf maple twig with big yellow leaves       3 sword-fern frond                                      4 bark (opaque)
// Alpha is cut out by the shader (_Cutoff); the mips keep their coverage so distant trees do not thin out.
using UnityEngine;

namespace GCH
{
    public static class FoliageAtlas
    {
        public const int Slots = 5;
        public static Rect Slot(int i) => new Rect(i / (float)Slots, 0, 1f / Slots, 1);
        const int SW = 256, SH = 512, W = SW * Slots;

        static Color[] px; static float[] al;
        static System.Random rnd;
        static float R => (float)rnd.NextDouble();

        public static Texture2D Make()
        {
            px = new Color[W * SH]; al = new float[W * SH]; rnd = new System.Random(4242);
            Bough(0); Twigs(1, false); Twigs(2, true); Fern(3); Bark(4);
            // fill the clear pixels with each slot's average leaf colour so the mips do not fringe dark
            for (int s = 0; s < Slots; s++)
            {
                Color sum = Color.black; float n = 0;
                for (int y = 0; y < SH; y++) for (int x = s * SW; x < (s + 1) * SW; x++) { int i = y * W + x; if (al[i] > 0.5f) { sum += px[i]; n++; } }
                Color avg = n > 0 ? sum / n : Color.gray;
                for (int y = 0; y < SH; y++) for (int x = s * SW; x < (s + 1) * SW; x++) { int i = y * W + x; px[i] = Color.Lerp(avg, px[i], Mathf.Clamp01(al[i] * 2)); }
            }
            var tex = new Texture2D(W, SH, TextureFormat.RGBA32, true) { name = "FoliageAtlas", wrapMode = TextureWrapMode.Clamp, anisoLevel = 1 };
            var c32 = new Color32[W * SH];
            for (int i = 0; i < c32.Length; i++) { var c = px[i]; c.a = al[i]; c32[i] = c; }
            tex.SetPixels32(c32); tex.Apply(true, false);
            // keep alpha coverage in the smaller mips (box-filtered alpha drops below the cutoff otherwise)
            for (int m = 1; m < tex.mipmapCount; m++)
            {
                var p = tex.GetPixels32(m); float boost = 1 + 0.45f * m;
                for (int i = 0; i < p.Length; i++) p[i].a = (byte)Mathf.Min(255, p[i].a * boost);
                tex.SetPixels32(p, m);
            }
            tex.Apply(false, true);
            px = null; al = null;
            return tex;
        }

        // ---- painting primitives (slot-local pixels, y up from the branch base) ----
        static void Dot(int slot, float x, float y, float r, Color c)
        {
            int x0 = Mathf.FloorToInt(x - r - 1), x1 = Mathf.CeilToInt(x + r + 1), y0 = Mathf.FloorToInt(y - r - 1), y1 = Mathf.CeilToInt(y + r + 1);
            for (int yy = Mathf.Max(0, y0); yy <= Mathf.Min(SH - 1, y1); yy++)
            for (int xx = Mathf.Max(0, x0); xx <= Mathf.Min(SW - 1, x1); xx++)
            {
                float d = Mathf.Sqrt((xx - x) * (xx - x) + (yy - y) * (yy - y));
                float k = Mathf.Clamp01(r + 0.5f - d); if (k <= 0) continue;
                int i = yy * W + slot * SW + xx;
                px[i] = Color.Lerp(px[i], c, k); al[i] = Mathf.Max(al[i], k);
            }
        }

        static void Line(int slot, Vector2 a, Vector2 b, float r0, float r1, Color c0, Color c1)
        {
            float len = (b - a).magnitude; int n = Mathf.Max(2, Mathf.CeilToInt(len / 0.7f));
            for (int i = 0; i <= n; i++) { float t = i / (float)n; Vector2 p = Vector2.Lerp(a, b, t); Dot(slot, p.x, p.y, Mathf.Lerp(r0, r1, t), Color.Lerp(c0, c1, t)); }
        }

        static void Leaf(int slot, Vector2 at, Vector2 dir, float len, float wid, Color c)
        {
            Vector2 side = new Vector2(-dir.y, dir.x);
            int n = Mathf.CeilToInt(len);
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n, w = wid * Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.8f));
                Vector2 p = at + dir * len * t;
                Line(slot, p - side * w, p + side * w, 0.8f, 0.8f, c * (0.9f + 0.2f * t), c * (0.8f + 0.2f * t));
            }
        }

        static Vector2 Rot(Vector2 d, float ang) => new Vector2(d.x * Mathf.Cos(ang) - d.y * Mathf.Sin(ang), d.x * Mathf.Sin(ang) + d.y * Mathf.Cos(ang));

        // ---- slots ----
        static void Bough(int s)
        {
            // a flat, slightly drooping Douglas-fir spray: main stem, side shoots, dense short needles
            Color stem = new Color(0.28f, 0.22f, 0.15f), dark = new Color(0.10f, 0.19f, 0.10f), mid = new Color(0.17f, 0.30f, 0.14f), tip = new Color(0.30f, 0.44f, 0.20f);
            Line(s, new Vector2(SW * 0.5f, 4), new Vector2(SW * 0.5f, SH - 10), 3.5f, 1f, stem, stem);
            for (float y = 18; y < SH - 20; y += 9 + R * 6)
            {
                float t = y / SH, env = Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f)) * (SW * 0.46f);   // widest a bit past the middle
                for (int side = -1; side <= 1; side += 2)
                {
                    float L = env * (0.75f + 0.35f * R);
                    Vector2 o = new Vector2(SW * 0.5f, y), d = new Vector2(side * 0.82f, 0.57f + 0.15f * R).normalized;
                    Vector2 e = o + d * L;
                    Line(s, o, e, 1.6f, 0.6f, stem, stem);
                    int n = Mathf.CeilToInt(L / 2.2f);
                    for (int k = 0; k < n; k++)
                    {
                        float u = (k + R) / n; Vector2 p = Vector2.Lerp(o, e, u);
                        Color c = Color.Lerp(Color.Lerp(dark, mid, R), tip, u * u * 0.9f);
                        Vector2 nd = new Vector2(-d.y, d.x);
                        float nl = 5 + 4 * R;
                        Line(s, p, p + (nd + d * 0.6f).normalized * nl, 1.1f, 0.6f, c, c);
                        Line(s, p, p + (-nd + d * 0.6f).normalized * nl, 1.1f, 0.6f, c, c);
                    }
                }
            }
            for (float y = SH * 0.85f; y < SH - 6; y += 3) { Color c = Color.Lerp(mid, tip, R); Line(s, new Vector2(SW * 0.5f, y), new Vector2(SW * 0.5f + (R - 0.5f) * 18, y + 6), 1.1f, 0.6f, c, c); }
        }

        static void Twigs(int s, bool leafy)
        {
            Color bark = leafy ? new Color(0.30f, 0.27f, 0.20f) : new Color(0.42f, 0.36f, 0.32f);
            Color[] leaves = { new Color(0.86f, 0.66f, 0.16f), new Color(0.78f, 0.52f, 0.12f), new Color(0.62f, 0.56f, 0.20f), new Color(0.55f, 0.36f, 0.12f) };
            void Branch(Vector2 o, Vector2 d, float len, float r, int depth)
            {
                Vector2 e = o + d * len;
                Line(s, o, e, r, r * 0.65f, bark, bark * 1.1f);
                if (depth == 0 || len < 10)
                {
                    if (R < (leafy ? 1f : 0.18f))
                        for (int k = 0; k < (leafy ? 3 : 1); k++)
                            Leaf(s, e, Rot(d, (R - 0.5f) * 2.4f), leafy ? 22 + R * 14 : 10 + R * 5, leafy ? 10 + R * 6 : 4, leaves[rnd.Next(leaves.Length)]);
                    return;
                }
                int kids = 2 + (R < 0.4f ? 1 : 0);
                for (int k = 0; k < kids; k++)
                {
                    float t = 0.35f + 0.6f * R, ang = (k % 2 == 0 ? 1 : -1) * (0.35f + 0.45f * R);
                    Vector2 nd = Rot(d, ang); nd.y = Mathf.Max(nd.y, 0.15f); nd.Normalize();
                    Branch(o + d * len * t, nd, len * (0.45f + 0.2f * R), r * 0.7f, depth - 1);
                }
            }
            Branch(new Vector2(SW * 0.5f, 2), Vector2.up, SH * 0.55f, 5f, 4);
            Branch(new Vector2(SW * 0.5f, SH * 0.5f), new Vector2(0.15f, 1).normalized, SH * 0.45f, 3f, 3);
        }

        static void Fern(int s)
        {
            Color stem = new Color(0.22f, 0.30f, 0.12f), dark = new Color(0.10f, 0.22f, 0.07f), light = new Color(0.22f, 0.38f, 0.11f);
            Line(s, new Vector2(SW * 0.5f, 2), new Vector2(SW * 0.5f, SH - 6), 3f, 1f, stem, stem);
            for (float y = 30; y < SH - 10; y += 13)
            {
                float t = y / SH, L = SW * 0.42f * Mathf.Sin(Mathf.PI * Mathf.Min(1, t * 1.1f + 0.05f)) * (0.9f + 0.2f * R);
                for (int side = -1; side <= 1; side += 2)
                    Leaf(s, new Vector2(SW * 0.5f, y), new Vector2(side, 0.32f).normalized, L, 6.5f, Color.Lerp(dark, light, R * 0.7f + t * 0.3f));
            }
        }

        static void Bark(int s)
        {
            for (int y = 0; y < SH; y++) for (int x = 0; x < SW; x++)
            {
                float u = x / (float)SW, v = y / (float)SH;
                float n = (float)Noise.N2(u * 8, v * 3) * 0.6f + (float)Noise.N2(u * 30, v * 6) * 0.4f;
                float ridge = Mathf.Abs(Mathf.Sin(u * 40 + (float)Noise.N2(u * 4, v * 8) * 3));
                float g = 0.75f + 0.25f * n - 0.25f * Mathf.Pow(1 - ridge, 4);
                int i = y * W + s * SW + x; px[i] = new Color(g, g, g); al[i] = 1;
            }
        }
    }
}
