// The Raging River route: centre line, grades, surfaces, curvature, corner speed caps and trail bumps.
// Ported line for line from the browser app's MTB mode (src/src.html, "route" and "surfaces" sections).
// Everything here is in the browser's frame (x east, z south). Unity space is (x, h, -z): see ToUnity().
using System;
using System.Collections.Generic;

namespace GCH
{
    public struct TrackPoint
    {
        public double x, z, h, dx, dz, g;   // browser frame; (dx, dz) unit tangent
    }

    public struct Surface
    {
        public double crr, rough, grip;
    }

    public sealed class Track
    {
        public readonly string Name;
        public readonly double L, DS;
        public readonly int NT;
        public readonly float[] TX, TZ, TH, TG, TDX, TDZ, KAP, TRUF, TCRR, TGRIP, VCAP;
        public readonly double[] BS; public readonly float[] BM;   // bumps: position along the loop, magnitude
        public readonly double MinH, MaxH, Climb;
        public readonly Dem Near, Far;

        /// <summary>Summit of the climb (highest point of the loop), about km 5.2.</summary>
        public readonly double ClimbEnd;
        public const double StartS = 1;
        public const double ForestRoadHalfWidth = 2.5;          // the climb is a ~5 m gravel forest road
        public static readonly double[] Clearcut = { 2600, 3050 }; // replanted clearcut with the powerline (km 2.8)
        public const double Brake = 2.6;                         // m/s² braking into corners (MTB)

        public Track(TrailJson j)
        {
            Name = j.name; L = j.L; NT = j.NT; DS = L / NT;
            TX = new float[NT]; TZ = new float[NT]; TH = new float[NT]; TG = new float[NT]; TDX = new float[NT]; TDZ = new float[NT];
            for (int k = 0; k < NT; k++) { TX[k] = j.x[k]; TZ[k] = j.z[k]; TH[k] = j.h[k]; }
            for (int k = 0; k < NT; k++) { int a = (k + NT - 1) % NT, b = (k + 1) % NT; TG[k] = (float)((TH[b] - TH[a]) / (2 * DS)); }
            for (int k = 0; k < NT; k++)
            {
                int a = (k + NT - 1) % NT, b = (k + 1) % NT;
                double dx = TX[b] - TX[a], dz = TZ[b] - TZ[a], n = Math.Sqrt(dx * dx + dz * dz);
                TDX[k] = (float)(dx / n); TDZ[k] = (float)(dz / n);
            }
            double mn = 1e9, mx = -1e9, cl = 0; int hi = 0;
            for (int k = 0; k < NT; k++)
            {
                mn = Math.Min(mn, TH[k]); mx = Math.Max(mx, TH[k]);
                double d = TH[(k + 1) % NT] - TH[k]; if (d > 0) cl += d;
                if (TH[k] > TH[hi]) hi = k;
            }
            MinH = mn; MaxH = mx; Climb = cl; ClimbEnd = hi * DS;

            Near = new Dem(j.near); Far = new Dem(j.far);
            BuildRoadGrid();

            // surfaces: forest-road gravel on the climb and shared approach, PNW singletrack on the descent
            TRUF = new float[NT]; TCRR = new float[NT]; TGRIP = new float[NT];
            for (int k = 0; k < NT; k++)
            {
                double s = k * DS;
                if (OnForestRoad(s))
                {
                    double r = 0.4 + 0.25 * GchMath.Clamp(0.5 + Noise.N2(s / 45, 5.1) + 0.3 * Noise.N2(s / 11, 1.7), 0, 1);
                    TRUF[k] = (float)r; TCRR[k] = (float)(0.0125 + 0.004 * (r - 0.4)); TGRIP[k] = 0.55f;
                }
                else
                {
                    double r = 0.55 + 0.5 * GchMath.Clamp(0.5 + Noise.N2(s / 55, 7.7) + 0.35 * Noise.N2(s / 13, 2.1), 0, 1) + 0.25 * GchMath.Clamp(Math.Abs(TG[k]) * 4, 0, 1);
                    TRUF[k] = (float)r; TCRR[k] = (float)(0.016 + 0.010 * r); TGRIP[k] = (float)(0.6 - 0.12 * (r - 0.55));
                }
            }

            // signed curvature (1/m), smoothed over about ±8 m
            KAP = new float[NT];
            {
                var raw = new double[NT]; int hw = Math.Max(2, (int)Math.Round(8 / DS));
                for (int k = 0; k < NT; k++)
                {
                    int a = (k + NT - 2) % NT, b = (k + 2) % NT;
                    double dh = Math.Atan2(TDX[b], TDZ[b]) - Math.Atan2(TDX[a], TDZ[a]);
                    if (dh > Math.PI) dh -= GchMath.TAU; if (dh < -Math.PI) dh += GchMath.TAU;
                    raw[k] = dh / (4 * DS);
                }
                for (int k = 0; k < NT; k++)
                {
                    double sum = 0, w = 0;
                    for (int q = -hw; q <= hw; q++) { double ww = 1 - Math.Abs(q) / (double)(hw + 1); sum += raw[(k + q + NT) % NT] * ww; w += ww; }
                    KAP[k] = (float)(sum / w);
                }
            }

            // corner speed limit v = sqrt(grip g / curvature), 38 km/h sight-line cap, braking zones ahead of corners
            VCAP = new float[NT];
            for (int k = 0; k < NT; k++) VCAP[k] = (float)Math.Min(10.5, Math.Sqrt(TGRIP[k] * 9.81 / Math.Max(1e-4, Math.Abs(KAP[k]))));
            for (int pass = 0; pass < 2; pass++)
                for (int k = NT - 1; k >= 0; k--) { double nx = VCAP[(k + 1) % NT]; VCAP[k] = (float)Math.Min(VCAP[k], Math.Sqrt(nx * nx + 2 * Brake * DS)); }

            // roots and rocks on the trail, potholes and loose stones on the road
            var bs = new List<double>(); var bm = new List<float>();
            {
                var r = new Mulberry32(4242); double s = 3;
                while (s < L - 1)
                {
                    var sf = SurfAt(s);
                    double gap = GchMath.Lerp(9, 2.2, GchMath.Clamp((sf.rough - 0.55) / 0.7, 0, 1)) * (0.45 + r.Next());
                    double rv = r.Next();
                    double mag = (0.25 + 0.75 * rv * rv) * sf.rough;
                    bs.Add(s); bm.Add((float)mag); s += gap;
                }
            }
            BS = bs.ToArray(); BM = bm.ToArray();
        }

        public double WrapS(double s) => ((s % L) + L) % L;

        public double ArrAt(float[] A, double s)
        {
            double f = WrapS(s) / DS; int i = (int)Math.Floor(f) % NT; double t = f - Math.Floor(f);
            return GchMath.Lerp(A[i], A[(i + 1) % NT], t);
        }

        public TrackPoint At(double s)
        {
            s = WrapS(s); double f = s / DS; int i = (int)Math.Floor(f) % NT, j = (i + 1) % NT; double t = f - Math.Floor(f);
            var T = new TrackPoint();
            T.x = GchMath.Lerp(TX[i], TX[j], t); T.z = GchMath.Lerp(TZ[i], TZ[j], t);
            double dx = GchMath.Lerp(TDX[i], TDX[j], t), dz = GchMath.Lerp(TDZ[i], TDZ[j], t), n = Math.Sqrt(dx * dx + dz * dz);
            T.dx = dx / n; T.dz = dz / n;
            T.h = ArrAt(TH, s); T.g = ArrAt(TG, s);
            return T;
        }

        public Surface SurfAt(double s)
        {
            int k = (int)Math.Floor(WrapS(s) / DS) % NT;
            return new Surface { crr = TCRR[k], rough = TRUF[k], grip = TGRIP[k] };
        }

        public const double LoopRejoin = 500;   // the descent singletrack meets the forest road this far before the loop's end
        public bool OnForestRoad(double s) { s = WrapS(s); return s <= ClimbEnd + 40 || s >= L - LoopRejoin; }
        public bool InClearcut(double s) { s = WrapS(s); return s >= Clearcut[0] && s <= Clearcut[1]; }

        public string SurfaceName(double s)
        {
            if (OnForestRoad(s)) return "GRAVEL ROAD";
            double r = ArrAt(TRUF, s);
            return r > 1.05 ? "ROOTS, ROCK" : r > 0.8 ? "DIRT, ROOTY" : "DIRT, PACKED";
        }

        /// <summary>Calls fn(magnitude) for every bump with a &lt; pos &lt;= b along the loop (handles the wrap).</summary>
        public void BumpsCrossed(double a, double b, Action<float> fn)
        {
            a = WrapS(a); b = WrapS(b); if (a == b) return;
            if (b < a)
            {
                for (int i = LowerB(a); i < BS.Length; i++) if (BS[i] > a) fn(BM[i]);
                for (int i = 0; i < BS.Length && BS[i] <= b; i++) fn(BM[i]);
                return;
            }
            for (int i = LowerB(a); i < BS.Length && BS[i] <= b; i++) if (BS[i] > a) fn(BM[i]);
        }
        int LowerB(double x) { int lo = 0, hi = BS.Length; while (lo < hi) { int m = (lo + hi) >> 1; if (BS[m] < x) lo = m + 1; else hi = m; } return lo; }

        // ---------------- terrain ----------------
        const int CELL = 32, HOFF = 64; const double RQ_X = 760, RQ_Z = 1530;
        readonly Dictionary<int, List<int>> roadGrid = new Dictionary<int, List<int>>();
        static int RKey(int ix, int iz) => (ix + HOFF) * 1000 + (iz + HOFF);

        /// <summary>Where the descent singletrack reaches the edge of the climb road near the start (found from the GPS).</summary>
        public double RejoinS { get; private set; }

        void FindRejoin()
        {
            RejoinS = L - LoopRejoin;
            int kMax = (int)(700 / DS);
            for (int i = (int)((L - LoopRejoin - 150) / DS); i < NT; i++)
            {
                double best = 1e9;
                for (int k = 0; k < kMax; k++) best = Math.Min(best, (TX[i] - TX[k]) * (TX[i] - TX[k]) + (TZ[i] - TZ[k]) * (TZ[i] - TZ[k]));
                if (best < ForestRoadHalfWidth * ForestRoadHalfWidth) { RejoinS = i * DS; return; }
            }
        }

        void BuildRoadGrid()
        {
            FindRejoin();
            for (int i = 0; i < NT; i++)
            {
                // the loop's last stretch lies on the start of the climb road (within ~1 m but up to ~1 m higher or lower);
                // leave it out so terrain, verge and trees follow one road there instead of two
                if (i * DS > RejoinS) continue;
                int j = (i + 1) % NT;
                int x0 = (int)Math.Floor(Math.Min(TX[i], TX[j]) / CELL), x1 = (int)Math.Floor(Math.Max(TX[i], TX[j]) / CELL);
                int z0 = (int)Math.Floor(Math.Min(TZ[i], TZ[j]) / CELL), z1 = (int)Math.Floor(Math.Max(TZ[i], TZ[j]) / CELL);
                for (int a = x0; a <= x1; a++) for (int b = z0; b <= z1; b++)
                {
                    int k = RKey(a, b);
                    if (!roadGrid.TryGetValue(k, out var arr)) roadGrid[k] = arr = new List<int>();
                    arr.Add(i);
                }
            }
        }

        /// <summary>Distance from (x, z) to the centre line, plus the line's height and position there.</summary>
        public double RoadQuery(double x, double z, out double qh, out double qs)
        {
            qh = 0; qs = 0;
            if (Math.Abs(x) > RQ_X || Math.Abs(z) > RQ_Z) return 1e9;
            int cx = (int)Math.Floor(x / CELL), cz = (int)Math.Floor(z / CELL);
            double best = 1e18, bestKey = 1e18;
            for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++)
            {
                if (!roadGrid.TryGetValue(RKey(cx + a, cz + b), out var arr)) continue;
                for (int q = 0; q < arr.Count; q++)
                {
                    int i = arr[q], j = (i + 1) % NT;
                    double ex = TX[j] - TX[i], ez = TZ[j] - TZ[i], px = x - TX[i], pz = z - TZ[i];
                    double t = GchMath.Clamp((px * ex + pz * ez) / (ex * ex + ez * ez), 0, 1);
                    double ddx = px - ex * t, ddz = pz - ez * t, d2 = ddx * ddx + ddz * ddz;
                    // where the singletrack runs right beside the forest road (the junction near 0.3 mi) the road wins,
                    // otherwise the trail's slightly different height lifted the ground over the road
                    double key = Math.Sqrt(d2) + (OnForestRoad(i * DS) ? 0 : 3.5);
                    if (key < bestKey) { bestKey = key; best = d2; qh = GchMath.Lerp(TH[i], TH[j], t); qs = (i + t) * DS; }
                }
            }
            return best < 1e18 ? Math.Sqrt(best) : 1e9;
        }

        /// <summary>Lidar near the trail blended into the 1/3 arc-second DEM for the surrounding hills.</summary>
        public double Natural(double x, double z)
        {
            double far = Far.At(x, z);
            double e = Math.Min(Math.Min(x - Near.x0, Near.x1 - x), Math.Min(z - Near.z0, Near.z1 - z));
            if (e <= 0) return far;
            return GchMath.Lerp(far, Near.At(x, z), GchMath.Smooth(0, 60, e));
        }

        /// <summary>Ground height with the road / trail bench cut into the slope.</summary>
        public double TerrainH(double x, double z)
        {
            double nat = Natural(x, z), d = RoadQuery(x, z, out double qh, out double qs);
            if (d < 15)
            {
                bool fr = OnForestRoad(qs);
                return GchMath.Lerp(qh - 0.05, nat, GchMath.Smooth(fr ? ForestRoadHalfWidth + 0.7 : 1.6, fr ? 15 : 12, d));
            }
            return nat;
        }

        public static UnityEngine.Vector3 ToUnity(double x, double h, double z) => new UnityEngine.Vector3((float)x, (float)h, (float)-z);
    }
}
