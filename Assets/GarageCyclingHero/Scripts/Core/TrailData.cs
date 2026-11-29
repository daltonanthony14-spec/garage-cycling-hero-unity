// trail.json from the browser repo (data/raging-river): the 10.44 km loop sampled every 4 m
// (x, z and lidar height) plus two base64 uint16 height grids (4 m near, 40 m far).
// Coordinates are the browser's three.js frame: x = east, z = south, metres from the trail centre.
using System;

namespace GCH
{
    [Serializable]
    public class DemJson
    {
        public float x0, z0, step;
        public int nx, nz;
        public float off, scale;
        public string b64;
    }

    [Serializable]
    public class TrailJson
    {
        public string name;
        public float L;
        public int NT;
        public float[] x, z, h;
        public DemJson near, far;
        public string src;
    }

    /// <summary>A decoded height grid with bilinear lookup (same as demAt in the browser).</summary>
    public sealed class Dem
    {
        public readonly float x0, z0, step, x1, z1;
        public readonly int nx, nz;
        public readonly float[] h;

        public Dem(DemJson o)
        {
            x0 = o.x0; z0 = o.z0; step = o.step; nx = o.nx; nz = o.nz;
            byte[] bin = Convert.FromBase64String(o.b64);
            h = new float[bin.Length / 2];
            for (int i = 0; i < h.Length; i++)
                h[i] = (bin[2 * i] | (bin[2 * i + 1] << 8)) / o.scale + o.off;
            x1 = x0 + (nx - 1) * step; z1 = z0 + (nz - 1) * step;
        }

        public double At(double x, double z)
        {
            double fx = GchMath.Clamp((x - x0) / step, 0, nx - 1.001), fz = GchMath.Clamp((z - z0) / step, 0, nz - 1.001);
            int ix = (int)Math.Floor(fx), iz = (int)Math.Floor(fz);
            double tx = fx - ix, tz = fz - iz; int i = iz * nx + ix;
            return GchMath.Lerp(GchMath.Lerp(h[i], h[i + 1], tx), GchMath.Lerp(h[i + nx], h[i + nx + 1], tx), tz);
        }
    }
}
