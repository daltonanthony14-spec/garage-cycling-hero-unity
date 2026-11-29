// Small math helpers ported 1:1 from the browser app (src/src.html) so the trail surfaces,
// bumps and corner speeds come out identical in Unity.
using System;

namespace GCH
{
    public static class GchMath
    {
        public const double TAU = Math.PI * 2;

        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double Clamp(double x, double a, double b) => Math.Max(a, Math.Min(b, x));
        public static double Smooth(double a, double b, double x)
        {
            double t = Clamp((x - a) / (b - a), 0, 1);
            return t * t * (3 - 2 * t);
        }
        public static double Exp(double x) => Math.Exp(x);
        /// <summary>GLSL-style smoothstep (0 at a, 1 at b). Not the same as Unity's Mathf.SmoothStep.</summary>
        public static float SmoothF(float a, float b, float x) => (float)Smooth(a, b, x);
    }

    /// <summary>mulberry32 PRNG, bit-for-bit the same as the JavaScript version.</summary>
    public sealed class Mulberry32
    {
        uint a;
        public Mulberry32(uint seed) { a = seed; }
        public double Next()
        {
            a = unchecked(a + 0x6D2B79F5u);
            uint t = unchecked((a ^ (a >> 15)) * (1u | a));
            t = unchecked((t + ((t ^ (t >> 7)) * (61u | t))) ^ t);
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    /// <summary>The browser app's gradient noise (seeded permutation from mulberry32(20261126)).</summary>
    public static class Noise
    {
        static readonly byte[] perm = new byte[512];
        static readonly int[] GX = { 1, -1, 1, -1, 1, -1, 0, 0 };
        static readonly int[] GY = { 1, 1, -1, -1, 0, 0, 1, -1 };

        static Noise()
        {
            var rand = new Mulberry32(20261126);
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--)
            {
                int j = (int)Math.Floor(rand.Next() * (i + 1));
                int t = p[i]; p[i] = p[j]; p[j] = t;
            }
            for (int i = 0; i < 512; i++) perm[i] = (byte)p[i & 255];
        }

        public static double N2(double x, double y)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y);
            int X = (int)fx, Y = (int)fy;
            x -= fx; y -= fy; X &= 255; Y &= 255;
            double u = x * x * x * (x * (x * 6 - 15) + 10), v = y * y * y * (y * (y * 6 - 15) + 10);
            int aa = perm[X + perm[Y]] & 7, ab = perm[X + perm[Y + 1]] & 7, ba = perm[X + 1 + perm[Y]] & 7, bb = perm[X + 1 + perm[Y + 1]] & 7;
            double n00 = GX[aa] * x + GY[aa] * y, n10 = GX[ba] * (x - 1) + GY[ba] * y, n01 = GX[ab] * x + GY[ab] * (y - 1), n11 = GX[bb] * (x - 1) + GY[bb] * (y - 1);
            return GchMath.Lerp(GchMath.Lerp(n00, n10, u), GchMath.Lerp(n01, n11, u), v);
        }

        public static double Fbm(double x, double y, int o)
        {
            double a = .5, f = 1, s = 0;
            for (int i = 0; i < o; i++) { s += a * N2(x * f, y * f); f *= 2.03; a *= .5; }
            return s;
        }
    }
}
