// Procedural surface textures, made at startup (nothing large is stored in git).
// Colours follow the Nov 28 ride notes: cool grey river-rock gravel low down, reddish crushed rock higher,
// two tyre tracks with a moss / grass strip between them, yellow maple and alder leaves.
using UnityEngine;

namespace GCH
{
    public static class Textures
    {
        static Color Mix(Color a, Color b, float t) => Color.LerpUnclamped(a, b, t);

        /// <summary>Forest road, 5 m across (u) by 12 m along (v). Neutral grey: the ribbon's vertex colour tints it grey or reddish.</summary>
        public static Texture2D ForestRoad(bool tablet)
        {
            int W = tablet ? 128 : 256, H = tablet ? 256 : 512;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "ForestRoad", wrapMode = TextureWrapMode.Repeat, anisoLevel = tablet ? 2 : 4 };
            var px = new Color32[W * H];
            var rnd = new System.Random(112826);
            Color stone = new Color(0.62f, 0.61f, 0.63f), dark = new Color(0.36f, 0.35f, 0.36f), dirt = new Color(0.40f, 0.34f, 0.28f);
            Color moss = new Color(0.30f, 0.38f, 0.18f), grass = new Color(0.46f, 0.44f, 0.26f);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                // tileable noise: sample on a torus-like wrap by using periodic coordinates
                double nu = u * 40, nv = v * 96;
                float n1 = (float)Noise.N2(nu * 0.25, nv * 0.25), n2 = (float)Noise.N2(nu * 1.3 + 7, nv * 1.3 - 3), n3 = (float)Noise.N2(nu * 4.1 - 11, nv * 4.1 + 5);
                float stoneMask = Mathf.Clamp01(0.5f + n3 * 1.6f);
                Color col = Mix(dark, stone, 0.6f + 0.25f * stoneMask + 0.1f * n2);   // low contrast: the photo detail brings the stones
                // the two wheel tracks: smoother, a bit darker and compacted
                float tr = Mathf.Min(Mathf.Abs(u - 0.27f), Mathf.Abs(u - 0.73f));
                float track = 1 - GchMath.SmoothF(0.05f, 0.11f, tr + n1 * 0.02f);
                col = Mix(col, dark * 1.05f, track * 0.45f);
                // centre strip: moss and dead grass where no wheels go
                float strip = 1 - GchMath.SmoothF(0.06f, 0.12f, Mathf.Abs(u - 0.5f) + n2 * 0.03f);
                float growth = Mathf.Clamp01(strip * (0.55f + n1 * 1.2f + n3 * 0.4f));
                col = Mix(col, Mix(moss, grass, Mathf.Clamp01(0.5f + n2)), growth);
                // edges: dirt and needles
                float edge = GchMath.SmoothF(0.36f, 0.48f, Mathf.Abs(u - 0.5f) + n1 * 0.03f);
                col = Mix(col, dirt, edge * 0.8f);
                px[y * W + x] = col;
            }
            // fallen leaves and the odd larger stone
            int leaves = tablet ? 110 : 360;
            for (int i = 0; i < leaves; i++)
            {
                float u = (float)rnd.NextDouble(), v = (float)rnd.NextDouble();
                bool onTrack = Mathf.Min(Mathf.Abs(u - 0.27f), Mathf.Abs(u - 0.73f)) < 0.07f;
                if (onTrack && rnd.NextDouble() < 0.7) continue;   // tyres sweep the tracks
                Color lc = rnd.NextDouble() < 0.6 ? new Color(0.74f, 0.56f, 0.16f) : rnd.NextDouble() < 0.5 ? new Color(0.60f, 0.36f, 0.12f) : new Color(0.46f, 0.34f, 0.17f);
                Ellipse(px, W, H, u * W, v * H, (1.2f + (float)rnd.NextDouble() * 2.2f) * W / 256f, (2f + (float)rnd.NextDouble() * 2.5f) * H / 512f, lc, (float)rnd.NextDouble() * 3.14f);
            }
            for (int i = 0; i < (tablet ? 120 : 400); i++)
            {
                float u = (float)rnd.NextDouble(), v = (float)rnd.NextDouble(); float g = 0.42f + 0.22f * (float)rnd.NextDouble();
                Ellipse(px, W, H, u * W, v * H, 1.0f + (float)rnd.NextDouble() * 1.6f, 1.0f + (float)rnd.NextDouble() * 1.6f, new Color(g, g * 0.98f, g * 1.02f), 0);
            }
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }

        /// <summary>Singletrack loam with roots, 1.6 m across by 8 m along.</summary>
        public static Texture2D Singletrack(bool tablet)
        {
            int W = tablet ? 64 : 128, H = tablet ? 256 : 512;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "Singletrack", wrapMode = TextureWrapMode.Repeat, anisoLevel = tablet ? 2 : 4 };
            var px = new Color32[W * H]; var rnd = new System.Random(9090);
            Color loam = new Color(0.24f, 0.17f, 0.11f), dryl = new Color(0.36f, 0.27f, 0.18f), needle = new Color(0.42f, 0.27f, 0.14f);
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                float n1 = (float)Noise.N2(u * 6, v * 30), n2 = (float)Noise.N2(u * 22 + 3, v * 110 - 9);
                float tread = 1 - GchMath.SmoothF(0.12f, 0.3f, Mathf.Abs(u - 0.5f));
                Color col = Mix(loam, dryl, Mathf.Clamp01(0.5f + n1 + 0.4f * n2) * (0.5f + 0.5f * tread));
                col = Mix(col, needle, Mathf.Clamp01((1 - tread) * (0.4f + n2)));
                px[y * W + x] = col;
            }
            for (int r = 0; r < (tablet ? 10 : 18); r++)   // roots across the tread
            {
                float y = (float)rnd.NextDouble() * H, ang = ((float)rnd.NextDouble() - 0.5f) * 0.9f, w = 1.5f + (float)rnd.NextDouble() * 2.5f;
                for (int x = 0; x < W; x++)
                {
                    float yy = y + Mathf.Tan(ang) * x + Mathf.Sin(x * 0.15f + r) * 3;
                    for (int k = -(int)w; k <= (int)w; k++)
                    {
                        int iy = ((int)yy + k + H) % H; float sh = 1 - Mathf.Abs(k) / (w + 1);
                        px[iy * W + x] = Mix(px[iy * W + x], new Color(0.45f, 0.33f, 0.24f) * (0.7f + 0.4f * sh), 0.85f);
                    }
                }
            }
            tex.SetPixels32(px); tex.Apply(true, true);
            return tex;
        }

        /// <summary>A tiny film-grain texture for the gritty HUD overlay.</summary>
        public static Texture2D Grain(int size = 128)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Grain", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            var px = new Color32[size * size]; var rnd = new System.Random(7);
            for (int i = 0; i < px.Length; i++) { byte g = (byte)rnd.Next(256); px[i] = new Color32(g, g, g, (byte)rnd.Next(0, 70)); }
            tex.SetPixels32(px); tex.Apply(false, true);
            return tex;
        }

        static void Ellipse(Color32[] px, int W, int H, float cx, float cy, float rx, float ry, Color col, float rot)
        {
            int r = Mathf.CeilToInt(Mathf.Max(rx, ry)) + 1; float cs = Mathf.Cos(rot), sn = Mathf.Sin(rot);
            for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
            {
                float a = (dx * cs + dy * sn) / rx, b = (-dx * sn + dy * cs) / ry; float d = a * a + b * b;
                if (d > 1) continue;
                int x = ((int)cx + dx + W) % W, y = ((int)cy + dy + H) % H;
                px[y * W + x] = Color.Lerp(px[y * W + x], col * (0.85f + 0.15f * (1 - d)), 0.9f);
            }
        }
    }
}
