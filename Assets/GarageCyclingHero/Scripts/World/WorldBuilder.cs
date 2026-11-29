// Builds the Raging River world at startup from trail.json: lidar terrain, the gravel forest road (the climb),
// the singletrack descent, forest, verge brush, the clearcut with the powerline, signs, light and haze.
// Everything is generated in code so the repo stays small and the tablet loads one scene.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GCH
{
    public sealed class WorldBuilder
    {
        readonly Track tr;
        readonly bool tablet;
        readonly Transform root;
        readonly Shader shader;
        public Material TerrainMat, RoadMat, TrailMat, FoliageMat, SolidMat;
        public Foliage Foliage;

        public WorldBuilder(Track track, bool tabletQuality, Transform parent)
        {
            tr = track; tablet = tabletQuality; root = parent;
            shader = Resources.Load<Shader>("Shaders/GCH_VertexLit");
            if (shader == null) shader = Shader.Find("GCH/VertexLit");
        }

        Material Mat(string name, Texture tex = null, bool twoSided = false, float wrap = 0.35f)
        {
            var m = new Material(shader) { name = name, enableInstancing = true };
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Cull", twoSided ? 0 : 2); m.SetFloat("_Wrap", wrap);
            return m;
        }

        // photo detail tiles cut from the Nov 28 ride video (grey 0.5 = no change; the vertex colour sets the hue)
        static Material Detail(Material m, string a, string b, float perMetre, float strength, float fade)
        {
            m.SetTexture("_DetailA", Resources.Load<Texture2D>("Textures/" + a));
            m.SetTexture("_DetailB", Resources.Load<Texture2D>("Textures/" + b));
            m.SetFloat("_DetailScale", perMetre); m.SetFloat("_DetailStrength", strength); m.SetFloat("_DetailFade", fade);
            m.EnableKeyword("_DETAIL");
            return m;
        }

        public void Build()
        {
            TerrainMat = Detail(Mat("Terrain", null, false, 0.25f), "det_litter", "det_verge", 0.45f, 0.7f, tablet ? 35 : 55);
            RoadMat = Detail(Mat("ForestRoad", Textures.ForestRoad(tablet), true, 0.2f), "det_gravel", "det_gravel", 0.75f, 1.0f, tablet ? 30 : 45);
            TrailMat = Detail(Mat("Singletrack", Textures.Singletrack(tablet), true, 0.2f), "det_litter", "det_litter", 0.6f, 0.6f, 25);
            FoliageMat = Mat("Foliage", FoliageAtlas.Make(), true, 0.55f);
            FoliageMat.SetFloat("_Cutoff", 0.42f); FoliageMat.SetFloat("_Translucency", 0.7f);
            SolidMat = Mat("Solid", null, false, 0.3f);
            BuildNearTerrain();
            BuildFarTerrain();
            BuildRoadAndTrail();
            BuildFoliage();
            BuildProps();
        }

        GameObject MakeGO(string name, Mesh mesh, Material mat, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent ? parent : root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        // ---------------- terrain ----------------
        double nearestCutD2(double x, double z)
        {
            double best = 1e18;
            for (double s = Track.Clearcut[0]; s <= Track.Clearcut[1]; s += 25)
            {
                var T = tr.At(s); double dx = x - T.x, dz = z - T.z; best = System.Math.Min(best, dx * dx + dz * dz);
            }
            return best;
        }

        Color GroundColor(double x, double z, double h, float ny, double roadD, bool forestRoad)
        {
            float n1 = (float)Noise.N2(x / 37, z / 37), n2 = (float)Noise.N2(x / 9 + 13, z / 9 - 7);
            Color moss = new Color(0.17f, 0.23f, 0.11f), needles = new Color(0.25f, 0.19f, 0.12f), soil = new Color(0.22f, 0.19f, 0.16f);
            Color c = Color.Lerp(moss, needles, Mathf.Clamp01(0.5f + n1 * 1.2f + n2 * 0.4f));
            c = Color.Lerp(c, soil, Mathf.Clamp01((0.86f - ny) * 3));
            double cut = nearestCutD2(x, z);
            if (cut < 160 * 160)
            {
                float k = 1 - GchMath.SmoothF(90, 160, (float)System.Math.Sqrt(cut));
                Color dry = Color.Lerp(new Color(0.40f, 0.34f, 0.24f), new Color(0.27f, 0.30f, 0.17f), Mathf.Clamp01(0.5f + n2));
                c = Color.Lerp(c, dry, k);
            }
            double vergeIn = forestRoad ? Track.ForestRoadHalfWidth + 0.4 : 0.9, vergeOut = forestRoad ? 7 : 3;
            if (roadD < vergeOut)
            {
                float k = 1 - GchMath.SmoothF((float)vergeIn, (float)vergeOut, (float)roadD);
                // verge from the video: green clover and grass, dead straw-coloured grass, patches of rust-red brush
                Color brush = Color.Lerp(new Color(0.26f, 0.36f, 0.15f), new Color(0.46f, 0.41f, 0.27f), Mathf.Clamp01(0.3f + n2 * 1.5f));
                brush = Color.Lerp(brush, new Color(0.42f, 0.24f, 0.16f), Mathf.Clamp01(n1 * 2.5f - 0.6f));
                c = Color.Lerp(c, brush, k * 0.8f);
                // right at the road edge: the same dirt and spilled gravel as the edge of the road texture, so the seam disappears
                float edge = 1 - GchMath.SmoothF((float)vergeIn - 0.4f, (float)vergeIn + 0.9f, (float)roadD);
                c = Color.Lerp(c, new Color(0.38f, 0.33f, 0.28f), edge);
            }
            float frost = GchMath.SmoothF(560, 700, (float)h) * 0.12f;   // light frost on the verges up high
            c = Color.Lerp(c, new Color(0.7f, 0.72f, 0.74f), frost * Mathf.Clamp01(0.5f + n2));
            // alpha picks the photo detail: 1 = leaf litter / forest floor, 0 = green verge (clover, grass, ferns)
            float verge = roadD < vergeOut + 3 ? 1 - GchMath.SmoothF((float)vergeIn, (float)vergeOut + 3, (float)roadD) : 0;
            c.a = Mathf.Clamp01(1 - verge * Mathf.Clamp01(0.7f + n1));
            return c;
        }

        void BuildNearTerrain()
        {
            var D = tr.Near; int nx = D.nx, nz = D.nz; float st = D.step;
            int CH = 48;                                     // cells per chunk side (192 m)
            var H = new float[nx * nz]; var RD = new float[nx * nz]; var FR = new bool[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
            {
                double x = D.x0 + i * st, z = D.z0 + j * st;
                H[j * nx + i] = (float)tr.TerrainH(x, z);
                double d = tr.RoadQuery(x, z, out _, out double qs); RD[j * nx + i] = (float)d; FR[j * nx + i] = tr.OnForestRoad(qs);
            }
            var parent = new GameObject("Terrain (lidar 4 m)").transform; parent.SetParent(root, false);
            for (int cj = 0; cj < nz - 1; cj += CH)
            for (int ci = 0; ci < nx - 1; ci += CH)
            {
                int i1 = Mathf.Min(ci + CH, nx - 1), j1 = Mathf.Min(cj + CH, nz - 1);
                // chunks far from the trail use every second sample; every chunk also gets a coarse 16 m copy for distance
                float minD = 1e9f; for (int j = cj; j <= j1; j += 4) for (int i = ci; i <= i1; i += 4) minD = Mathf.Min(minD, RD[j * nx + i]);
                int stepI = minD > (tablet ? 120 : 220) ? 2 : 1;
                Mesh Chunk(int stp)
                {
                    var mk = new MeshKit();
                    int cols = (i1 - ci + stp - 1) / stp + 1, rows = (j1 - cj + stp - 1) / stp + 1;
                    for (int r = 0; r < rows; r++) for (int q = 0; q < cols; q++)
                    {
                        int i = Mathf.Min(ci + q * stp, i1), j = Mathf.Min(cj + r * stp, j1);
                        float h = H[j * nx + i];
                        int s2 = Mathf.Max(1, stp / 2);
                        float hl = H[j * nx + Mathf.Max(i - s2, 0)], hr = H[j * nx + Mathf.Min(i + s2, nx - 1)];
                        float hu = H[Mathf.Max(j - s2, 0) * nx + i], hd = H[Mathf.Min(j + s2, nz - 1) * nx + i];
                        // normal in Unity space (z flipped)
                        Vector3 nrm = new Vector3(-(hr - hl) / (2 * st * s2), 1, (hd - hu) / (2 * st * s2)).normalized;
                        double x = D.x0 + i * st, z = D.z0 + j * st;
                        mk.Add(Track.ToUnity(x, h, z), nrm, GroundColor(x, z, h, nrm.y, RD[j * nx + i], FR[j * nx + i]));
                    }
                    for (int r = 0; r < rows - 1; r++) for (int q = 0; q < cols - 1; q++)
                    {
                        int a = r * cols + q, b = a + 1, c = a + cols, d = c + 1;
                        mk.Tri(a, b, c, Vector3.up); mk.Tri(b, d, c, Vector3.up);
                    }
                    AddSkirt(mk, cols, rows, stp > 2 ? 10f : 4f);
                    return mk.ToMesh("terrain");
                }
                var near = MakeGO($"chunk {ci}_{cj}", Chunk(stepI), TerrainMat, parent);
                // chunks the road runs through keep full detail: a 16 m copy can't follow the road cut and covered the road
                if (minD < 40) continue;
                var far = MakeGO("coarse", Chunk(4), TerrainMat, near.transform);
                var lod = near.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(tablet ? 1.0f : 0.55f, new Renderer[] { near.GetComponent<MeshRenderer>() }), new LOD(0f, new Renderer[] { far.GetComponent<MeshRenderer>() }) });
                lod.RecalculateBounds();
            }
        }

        // a short downward lip on every chunk edge hides cracks between chunks of different detail
        static void AddSkirt(MeshKit mk, int cols, int rows, float depth)
        {
            Vector3 center = (mk.v[0] + mk.v[cols - 1] + mk.v[(rows - 1) * cols] + mk.v[rows * cols - 1]) * 0.25f;
            void Edge(int from, int count, int stride)
            {
                int prev = -1;
                for (int k = 0; k < count; k++)
                {
                    int top = from + k * stride; Vector3 p = mk.v[top];
                    int bot = mk.Add(p + Vector3.down * depth, mk.n[top], mk.c[top] * 0.8f);
                    if (prev >= 0)
                    {
                        int pt = from + (k - 1) * stride;
                        Vector3 outward = mk.v[top] - center; outward.y = 0;
                        mk.Tri(pt, top, prev, outward); mk.Tri(top, bot, prev, outward);
                    }
                    prev = bot;
                }
            }
            Edge(0, cols, 1); Edge((rows - 1) * cols, cols, 1); Edge(0, rows, cols); Edge(cols - 1, rows, cols);
        }

        void BuildFarTerrain()
        {
            var D = tr.Far; var N = tr.Near; int skip = tablet ? 3 : 2; float st = D.step * skip;
            int nx = (D.nx - 1) / skip + 1, nz = (D.nz - 1) / skip + 1;
            int CH = 50;
            var parent = new GameObject("Terrain (far hills)").transform; parent.SetParent(root, false);
            for (int cj = 0; cj < nz - 1; cj += CH)
            for (int ci = 0; ci < nx - 1; ci += CH)
            {
                int i1 = Mathf.Min(ci + CH, nx - 1), j1 = Mathf.Min(cj + CH, nz - 1), cols = i1 - ci + 1, rows = j1 - cj + 1;
                var mk = new MeshKit();
                for (int j = cj; j <= j1; j++) for (int i = ci; i <= i1; i++)
                {
                    double x = D.x0 + i * st, z = D.z0 + j * st;
                    double h = D.At(x, z);
                    double inside = System.Math.Min(System.Math.Min(x - N.x0, N.x1 - x), System.Math.Min(z - N.z0, N.z1 - z));
                    if (inside > 0) h -= System.Math.Min(8, inside * 0.2);   // tuck under the lidar patch
                    double hl = D.At(x - st, z), hr = D.At(x + st, z), hu = D.At(x, z - st), hd = D.At(x, z + st);
                    Vector3 nrm = new Vector3(-(float)(hr - hl) / (2 * st), 1, (float)(hd - hu) / (2 * st)).normalized;
                    float n1 = (float)Noise.N2(x / 400, z / 400);
                    Color c = Color.Lerp(new Color(0.11f, 0.17f, 0.10f), new Color(0.16f, 0.20f, 0.12f), Mathf.Clamp01(0.5f + n1));
                    c = Color.Lerp(c, new Color(0.30f, 0.28f, 0.22f), Mathf.Clamp01((0.8f - nrm.y) * 2));
                    mk.Add(Track.ToUnity(x, h, z), nrm, c);
                }
                for (int r = 0; r < rows - 1; r++) for (int q = 0; q < cols - 1; q++)
                {
                    int a = r * cols + q, b = a + 1, c = a + cols, d = c + 1;
                    mk.Tri(a, b, c, Vector3.up); mk.Tri(b, d, c, Vector3.up);
                }
                MakeGO($"far {ci}_{cj}", mk.ToMesh("far"), TerrainMat, parent);
            }
        }

        // ---------------- road and trail ----------------
        void BuildRoadAndTrail()
        {
            double L = tr.L, roadEnd = tr.ClimbEnd + 40;
            Ribbon("Gravel forest road (climb)", 0, roadEnd, Track.ForestRoadHalfWidth, 12, RoadMat, true);
            // The loop's last ~500 m comes back down the same forest road as the start of the climb (GPS within ~1 m),
            // so it gets no road of its own: a second gravel ribbon there overlapped the first one around 0.3 mi.
            // The singletrack runs on until it meets the road edge.
            Ribbon("Singletrack (descent)", roadEnd - 6, tr.RejoinS, 0.8, 8, TrailMat, false);
        }

        void Ribbon(string name, double s0, double s1, double hw, double tile, Material mat, bool road)
        {
            var mk = new MeshKit(); double step = tablet ? 3 : 2; int across = road ? 5 : 3;
            int rowsN = 0;
            for (double s = s0; ; s += step)
            {
                if (s > s1) s = s1;
                var T = tr.At(s);
                double rx = -T.dz, rz = T.dx;
                Color tint = Color.white;
                if (road)
                {   // cool grey river rock low down, reddish crushed rock above about km 3.4 (and wetter near the top)
                    float red = GchMath.SmoothF(3200, 3700, (float)tr.WrapS(s)) * (tr.WrapS(s) < L_half ? 1 : 0);
                    tint = Color.Lerp(new Color(0.70f, 0.69f, 0.72f), new Color(0.84f, 0.70f, 0.62f), red);
                    float wet = GchMath.SmoothF(5050, 5250, (float)tr.WrapS(s)) * (tr.WrapS(s) < L_half ? 1 : 0);
                    tint = Color.Lerp(tint, tint * 0.72f, wet);
                }
                for (int k = 0; k < across; k++)
                {
                    double f = k / (double)(across - 1) * 2 - 1;   // -1 .. 1 across
                    double o = f * hw, crown = road ? -0.06 * f * f : 0;
                    double x = T.x + rx * o, z = T.z + rz * o, h = T.h + 0.04 + crown;
                    mk.Add(Track.ToUnity(x, h, z), Vector3.up, tint, new Vector2((float)(f * 0.5 + 0.5), (float)(s / tile)));
                }
                rowsN++;
                if (s >= s1) break;
            }
            for (int r = 0; r < rowsN - 1; r++) for (int k = 0; k < across - 1; k++)
            {
                int a = r * across + k, b = a + 1, c = a + across, d = c + 1;
                mk.Tri(a, b, c, Vector3.up); mk.Tri(b, d, c, Vector3.up);
            }
            var mesh = mk.ToMesh(name); mesh.RecalculateNormals();
            MakeGO(name, mesh, mat);
        }
        double L_half => tr.L * 0.6;

        // ---------------- forest ----------------
        void BuildFoliage()
        {
            var lib = new FoliageLibrary();
            Foliage = new GameObject("Forest").AddComponent<Foliage>();
            Foliage.transform.SetParent(root, false);
            Foliage.Init(FoliageMat, tablet ? 420 : 750, tablet ? 160 : 260);
            Foliage.MarkSmall(lib.Fern); Foliage.MarkSmall(lib.Brush);
            Foliage.SetFar(lib.Fir, lib.FirFar); Foliage.SetFar(lib.Hemlock, lib.HemlockFar); Foliage.SetFar(lib.Alder, lib.AlderFar); Foliage.SetFar(lib.Maple, lib.MapleFar);
            Foliage.FarDistance = tablet ? 70 : 140;
            var rnd = new System.Random(20261128);
            double L = tr.L; double stepS = tablet ? 11 : 7;
            int perStep = tablet ? 5 : 7;
            for (double s = 0; s < L; s += stepS)
            {
                var T = tr.At(s); double rx = -T.dz, rz = T.dx;
                bool road = tr.OnForestRoad(s), cut = tr.InClearcut(s);
                double clear = road ? Track.ForestRoadHalfWidth + 1.8 : 2.2;
                for (int q = 0; q < perStep; q++)
                {
                    double side = rnd.NextDouble() < 0.5 ? -1 : 1;
                    double d = clear + System.Math.Pow(rnd.NextDouble(), 1.3) * 95;
                    double along = (rnd.NextDouble() - 0.5) * stepS;
                    var T2 = tr.At(s + along);
                    double x = T2.x + rx * side * d, z = T2.z + rz * side * d;
                    double rd = tr.RoadQuery(x, z, out _, out double qs);
                    double needClear = tr.OnForestRoad(qs) ? Track.ForestRoadHalfWidth + 1.8 : 2.2;
                    if (rd < needClear) continue;
                    double h = tr.TerrainH(x, z) - 0.15;
                    float yaw = (float)(rnd.NextDouble() * 360), sc = 0.7f + (float)rnd.NextDouble() * 0.55f;
                    Vector3 p = Track.ToUnity(x, h, z);
                    double pick = rnd.NextDouble();
                    if (cut && d < 170)
                    {   // replanted clearcut: 3-6 m firs, open sky, brush
                        if (pick < 0.55) Foliage.Add(lib.YoungFir, p, yaw, 0.6f + (float)rnd.NextDouble() * 0.6f);
                        else Foliage.Add(lib.Brush, p, yaw, 0.6f + (float)rnd.NextDouble() * 0.4f);
                        continue;
                    }
                    if (road && d < 30)
                    {   // lower road: red alder (white bark), bigleaf maple, Douglas fir, hemlock
                        if (pick < 0.34) Foliage.Add(lib.Alder, p, yaw, sc);
                        else if (pick < 0.48) Foliage.Add(lib.Maple, p, yaw, sc);
                        else if (pick < 0.80) Foliage.Add(lib.Fir, p, yaw, sc);
                        else Foliage.Add(lib.Hemlock, p, yaw, sc);
                    }
                    else
                    {
                        if (pick < 0.55) Foliage.Add(lib.Fir, p, yaw, sc);
                        else if (pick < 0.85) Foliage.Add(lib.Hemlock, p, yaw, sc);
                        else Foliage.Add(lib.Alder, p, yaw, sc);
                    }
                }
                // verge: sword ferns, salmonberry / red-osier brush, close to the road
                // understory between the verge and the trees: salmonberry, ferns and the odd young fir
                for (int q = 0; q < (tablet ? 3 : 5); q++)
                {
                    double side = rnd.NextDouble() < 0.5 ? -1 : 1, d = clear + 2 + rnd.NextDouble() * 16;
                    var T2 = tr.At(s + (rnd.NextDouble() - 0.5) * stepS);
                    double x = T2.x + rx * side * d, z = T2.z + rz * side * d;
                    double rd = tr.RoadQuery(x, z, out _, out double qs);
                    if (rd < (tr.OnForestRoad(qs) ? Track.ForestRoadHalfWidth + 2 : 1.5)) continue;
                    Vector3 p = Track.ToUnity(x, tr.TerrainH(x, z) - 0.05, z);
                    float yaw = (float)(rnd.NextDouble() * 360); double pick = rnd.NextDouble();
                    if (pick < 0.5) Foliage.Add(lib.Brush, p, yaw, 0.8f + (float)rnd.NextDouble() * 0.7f);
                    else if (pick < 0.85) Foliage.Add(lib.Fern, p, yaw, 0.9f + (float)rnd.NextDouble() * 0.5f);
                    else Foliage.Add(lib.YoungFir, p, yaw, 0.5f + (float)rnd.NextDouble() * 0.6f);
                }
                int verge = tablet ? 5 : 8;
                for (int q = 0; q < verge; q++)
                {
                    double side = rnd.NextDouble() < 0.5 ? -1 : 1;
                    double d = clear - 0.9 + rnd.NextDouble() * (road ? 6 : 4);
                    double along = (rnd.NextDouble() - 0.5) * stepS;
                    var T2 = tr.At(s + along);
                    double x = T2.x + rx * side * d, z = T2.z + rz * side * d;
                    double rd = tr.RoadQuery(x, z, out _, out double qs);
                    if (rd < (tr.OnForestRoad(qs) ? Track.ForestRoadHalfWidth + 0.5 : 0.95)) continue;
                    Vector3 p = Track.ToUnity(x, tr.TerrainH(x, z) - 0.05, z);
                    float yaw = (float)(rnd.NextDouble() * 360);
                    if (rnd.NextDouble() < (cut ? 0.25 : 0.62)) Foliage.Add(lib.Fern, p, yaw, 0.7f + (float)rnd.NextDouble() * 0.6f);
                    else Foliage.Add(lib.Brush, p, yaw, 0.5f + (float)rnd.NextDouble() * 0.4f);
                }
            }
            Foliage.Finish();
        }

        // ---------------- props: powerline in the clearcut, curve sign, marker posts ----------------
        void BuildProps()
        {
            var mk = new MeshKit();
            // powerline crossing the road at about km 2.93 (clip 202925)
            {
                var T = tr.At(2930); double rx = -T.dz, rz = T.dx;
                Vector3 A = Ground(T.x - rx * 34 + T.dx * 6, T.z - rz * 34 + T.dz * 6), B = Ground(T.x + rx * 300, T.z + rz * 300);
                Vector3 dir = (B - A); dir.y = 0; dir.Normalize();
                Tower(mk, A, dir); Tower(mk, B, dir);
                foreach (float off in new[] { -5.5f, 5.5f })
                    foreach (float hgt in new[] { 25f, 29f, 33f })
                        Wire(mk, A + Vector3.Cross(Vector3.up, dir) * off + Vector3.up * hgt, B + Vector3.Cross(Vector3.up, dir) * off + Vector3.up * hgt);
            }
            // yellow diamond curve sign at the bend near km 0.52, white marker posts along the road
            Sign(mk, 515, 1);
            for (double s = 400; s < tr.ClimbEnd; s += 600) Post(mk, s, s % 1200 < 600 ? 1 : -1);
            var go = MakeGO("Props", mk.ToMesh("props"), SolidMat);
        }

        Vector3 Ground(double x, double z) => Track.ToUnity(x, tr.TerrainH(x, z), z);

        void Tower(MeshKit mk, Vector3 b, Vector3 dir)
        {
            Color steel = new Color(0.55f, 0.56f, 0.58f);
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            float H = 36; Vector3[] baseC = { dir * 4 + side * 4, dir * 4 - side * 4, -dir * 4 - side * 4, -dir * 4 + side * 4 };
            Vector3 Leg(int i, float y) { float k = y / H; return b + baseC[i] * Mathf.Lerp(1, 0.22f, Mathf.Pow(k, 0.8f)) + Vector3.up * y; }
            for (int i = 0; i < 4; i++) mk.Beam(Leg(i, -1), Leg(i, H), 0.28f, steel);
            for (float y = 0; y < H - 2; y += 4)
                for (int i = 0; i < 4; i++) { mk.Beam(Leg(i, y), Leg((i + 1) % 4, y + 4), 0.1f, steel); mk.Beam(Leg(i, y + 4), Leg((i + 1) % 4, y), 0.1f, steel); mk.Beam(Leg(i, y), Leg((i + 1) % 4, y), 0.1f, steel); }
            foreach (float y in new[] { 25f, 29f, 33f })
            {
                float w = y == 29 ? 7.5f : 6f;
                Vector3 c = b + Vector3.up * y;
                mk.Beam(c - side * w, c + side * w, 0.25f, steel);
                mk.Beam(c - side * w, Leg(1, y - 3), 0.12f, steel); mk.Beam(c + side * w, Leg(0, y - 3), 0.12f, steel);
            }
        }

        void Wire(MeshKit mk, Vector3 a, Vector3 b)
        {
            Color c = new Color(0.2f, 0.2f, 0.22f); int n = 10; Vector3 prev = a;
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n; Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * 9 * 4 * t * (1 - t);
                mk.Beam(prev, p, 0.06f, c); prev = p;
            }
        }

        void Sign(MeshKit mk, double s, int side)
        {
            var T = tr.At(s); double rx = -T.dz, rz = T.dx, o = (Track.ForestRoadHalfWidth + 1.1) * side;
            Vector3 g = Ground(T.x + rx * o, T.z + rz * o);
            mk.Beam(g, g + Vector3.up * 2.1f, 0.07f, new Color(0.45f, 0.45f, 0.45f));
            Vector3 fwd = Track.ToUnity(T.dx, 0, T.dz).normalized, right = Vector3.Cross(Vector3.up, fwd);
            Vector3 c = g + Vector3.up * 2.1f - fwd * 0.05f; float r = 0.38f;
            Color y = new Color(0.95f, 0.78f, 0.1f);
            mk.Quad(c + right * r, c + Vector3.up * r, c - right * r, c - Vector3.up * r, y, y);
        }

        void Post(MeshKit mk, double s, int side)
        {
            var T = tr.At(s); double rx = -T.dz, rz = T.dx, o = (Track.ForestRoadHalfWidth + 0.8) * side;
            Vector3 g = Ground(T.x + rx * o, T.z + rz * o);
            mk.Beam(g + Vector3.down * 0.2f, g + Vector3.up * 1.0f, 0.1f, new Color(0.9f, 0.9f, 0.88f));
            mk.Beam(g + Vector3.up * 1.0f, g + Vector3.up * 1.2f, 0.1f, new Color(0.85f, 0.35f, 0.1f));
        }

        // ---------------- light, sky and haze ----------------
        public static Light SetupLighting(bool tablet)
        {
            // cold, clear late-November midday: sun only ~20° up, low in the south, strong backlight
            Light sun = RenderSettings.sun;
            if (sun == null) { foreach (var l in Object.FindObjectsByType<Light>()) if (l.type == LightType.Directional) { sun = l; break; } }
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            var sunGo = sun.gameObject;
            sun.type = LightType.Directional; sun.color = new Color(1.0f, 0.93f, 0.82f); sun.intensity = 1.5f;
            sun.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.Euler(20, 190, 0);
            RenderSettings.sun = sun;

            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight(new Color(0.30f, 0.33f, 0.34f));
            sh.AddDirectionalLight(Vector3.up, new Color(0.42f, 0.50f, 0.62f), 0.9f);
            sh.AddDirectionalLight(Vector3.down, new Color(0.10f, 0.09f, 0.07f), 0.6f);
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = sh;

            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.74f, 0.80f, 0.86f);
            RenderSettings.fogDensity = 0.0009f;   // aerial haze: the far ridges go soft and blue-grey
            return sun;
        }
    }
}
