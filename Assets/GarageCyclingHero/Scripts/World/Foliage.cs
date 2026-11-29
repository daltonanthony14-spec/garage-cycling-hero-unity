// Trees, ferns and brush drawn with GPU instancing, grouped into 128 m cells and culled by distance and view.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GCH
{
    public sealed class Foliage : MonoBehaviour
    {
        const float CELL = 128;
        sealed class Batch { public Mesh mesh; public Vector3 center; public float reach; public Matrix4x4[] m; public List<Matrix4x4> tmp = new List<Matrix4x4>(); }
        readonly Dictionary<(int, int, Mesh), Batch> map = new Dictionary<(int, int, Mesh), Batch>();
        Batch[] batches;
        Material mat; RenderParams rp;
        public float TreeDistance = 700, SmallDistance = 240;
        readonly Plane[] planes = new Plane[6];
        public int Count { get; private set; }
        readonly HashSet<Mesh> small = new HashSet<Mesh>();

        public void Init(Material material, float treeDist, float smallDist)
        {
            mat = material; TreeDistance = treeDist; SmallDistance = smallDist;
            rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, layer = 0, lightProbeUsage = LightProbeUsage.Off };
        }

        public void MarkSmall(Mesh m) => small.Add(m);

        // far version of a plant mesh: a handful of cards instead of a full crown (the tablet is vertex-bound)
        readonly Dictionary<Mesh, Mesh> far = new Dictionary<Mesh, Mesh>();
        public float FarDistance = 110;
        public void SetFar(Mesh near, Mesh farMesh) => far[near] = farMesh;

        public void Add(Mesh mesh, Vector3 pos, float yawDeg, float scale)
        {
            var key = (Mathf.FloorToInt(pos.x / CELL), Mathf.FloorToInt(pos.z / CELL), mesh);
            if (!map.TryGetValue(key, out var b)) map[key] = b = new Batch { mesh = mesh, center = new Vector3((key.Item1 + 0.5f) * CELL, pos.y, (key.Item2 + 0.5f) * CELL) };
            b.tmp.Add(Matrix4x4.TRS(pos, Quaternion.Euler(0, yawDeg, 0), Vector3.one * scale));
            Count++;
        }

        public void Finish()
        {
            batches = new Batch[map.Count]; int i = 0;
            foreach (var b in map.Values)
            {
                b.m = b.tmp.ToArray(); b.tmp = null;
                float ymin = 1e9f, ymax = -1e9f; foreach (var m in b.m) { ymin = Mathf.Min(ymin, m.m13); ymax = Mathf.Max(ymax, m.m13); }
                b.center.y = (ymin + ymax) * 0.5f; b.reach = (ymax - ymin) * 0.5f + 40;
                batches[i++] = b;
            }
        }

        void LateUpdate() { if (Camera.main) Submit(Camera.main, null); }

        /// <summary>Queue the visible plant batches for this camera. The editor screenshot tool passes its camera explicitly.</summary>
        public void Submit(Camera cam, Camera only)
        {
            if (batches == null) return;
            rp.camera = only;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            Vector3 cp = cam.transform.position;
            foreach (var b in batches)
            {
                float lim = small.Contains(b.mesh) ? SmallDistance : TreeDistance;
                float dx = b.center.x - cp.x, dz = b.center.z - cp.z;
                if (dx * dx + dz * dz > (lim + CELL) * (lim + CELL)) continue;
                var bounds = new Bounds(b.center, new Vector3(CELL + 30, b.reach * 2 + 40, CELL + 30));
                if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
                Mesh mesh = b.mesh;
                if (far.TryGetValue(mesh, out var fm))
                {   // whole 128 m cell switches together, judged from its nearest edge
                    float nx = Mathf.Max(0, Mathf.Abs(dx) - CELL * 0.5f), nz = Mathf.Max(0, Mathf.Abs(dz) - CELL * 0.5f);
                    if (nx * nx + nz * nz > FarDistance * FarDistance) mesh = fm;
                }
                for (int start = 0; start < b.m.Length; start += 511)
                    Graphics.RenderMeshInstanced(rp, mesh, 0, b.m, Mathf.Min(511, b.m.Length - start), start);
            }
        }
    }

    /// <summary>
    /// The plant meshes, built from textured cards on the painted FoliageAtlas: Douglas fir and western hemlock
    /// (needle boughs in whorls over a long bare trunk with a few dead branches), red alder (white bark, bare twigs),
    /// bigleaf maple (yellow leaves), young replanted fir, sword fern and salmonberry / red-osier brush.
    /// </summary>
    public sealed class FoliageLibrary
    {
        public readonly Mesh Fir, Hemlock, Alder, Maple, YoungFir, Fern, Brush;
        public readonly Mesh FirFar, HemlockFar, AlderFar, MapleFar;
        static readonly Rect BoughUV = FoliageAtlas.Slot(0), TwigUV = FoliageAtlas.Slot(1), LeafUV = FoliageAtlas.Slot(2), FernUV = FoliageAtlas.Slot(3), BarkUV = FoliageAtlas.Slot(4);

        public FoliageLibrary()
        {
            Fir = Conifer(31, 4.6f, 13, 0.40f, 0.35f, new Color(0.95f, 1.0f, 0.95f), new Color(0.30f, 0.27f, 0.24f), 11);
            Hemlock = Conifer(27, 4.1f, 14, 0.34f, 0.6f, new Color(0.85f, 0.95f, 0.9f), new Color(0.33f, 0.29f, 0.26f), 12);
            YoungFir = Conifer(5, 1.7f, 8, 0.06f, 0.25f, new Color(1.05f, 1.1f, 0.95f), new Color(0.30f, 0.27f, 0.24f), 13);
            Alder = Deciduous(17, new Color(0.80f, 0.79f, 0.74f), TwigUV, 16, 0.30f, 21);
            Maple = Deciduous(16, new Color(0.40f, 0.44f, 0.30f), LeafUV, 18, 0.40f, 22);
            FirFar = Conifer(31, 4.6f, 6, 0.40f, 0.35f, new Color(0.95f, 1.0f, 0.95f), new Color(0.30f, 0.27f, 0.24f), 11, true);
            HemlockFar = Conifer(27, 4.1f, 6, 0.34f, 0.6f, new Color(0.85f, 0.95f, 0.9f), new Color(0.33f, 0.29f, 0.26f), 12, true);
            AlderFar = Deciduous(17, new Color(0.80f, 0.79f, 0.74f), TwigUV, 6, 0.30f, 21, 1.5f);
            MapleFar = Deciduous(16, new Color(0.40f, 0.44f, 0.30f), LeafUV, 7, 0.40f, 22, 1.5f);
            Fern = FernClump();
            Brush = BrushClump();
        }

        static float Rn(System.Random r) => (float)r.NextDouble();

        /// <summary>A textured card from base (a) toward tip, 'w' wide, with its flat side facing 'face'.</summary>
        static void Card(MeshKit mk, Vector3 a, Vector3 tip, Vector3 across, Vector3 nrm, Color cBase, Color cTip, Rect uv, float v0 = 0, float v1 = 1)
        {
            int i0 = mk.Add(a - across, nrm, cBase, new Vector2(uv.xMin, v0)), i1 = mk.Add(a + across, nrm, cBase, new Vector2(uv.xMax, v0));
            int i2 = mk.Add(tip + across, nrm, cTip, new Vector2(uv.xMax, v1)), i3 = mk.Add(tip - across, nrm, cTip, new Vector2(uv.xMin, v1));
            mk.t.Add(i0); mk.t.Add(i1); mk.t.Add(i2); mk.t.Add(i0); mk.t.Add(i2); mk.t.Add(i3);
        }

        static void Trunk(MeshKit mk, float r0, float r1, float h, int seg, Color c, float vRepeat)
        {
            int start = mk.v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg; Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float u = Mathf.Lerp(BarkUV.xMin + 0.002f, BarkUV.xMax - 0.002f, i / (float)seg);
                mk.Add(d * r0 + Vector3.down * 0.5f, d, c * 0.8f, new Vector2(u, 0));
                mk.Add(d * r1 + Vector3.up * h, d, c, new Vector2(u, Mathf.Min(1, vRepeat)));
            }
            for (int i = 0; i < seg; i++)
            {
                int a = start + i * 2, b = a + 1, d = a + 2, e = a + 3;
                Vector3 o = mk.v[a]; o.y = 0;
                mk.Tri(a, b, d, o); mk.Tri(b, e, d, o);
            }
        }

        // Conifer: whorls of drooping needle boughs from 'bare' x height to the top, a leader at the top,
        // and a few dead grey branches on the bare lower trunk (typical of second-growth PNW forest).
        static Mesh Conifer(float h, float r, int whorls, float bare, float droop, Color tint, Color bark, int seed, bool lowDetail = false)
        {
            var mk = new MeshKit(); var rnd = new System.Random(seed);
            Trunk(mk, h * 0.013f, h * 0.003f, h * 0.97f, lowDetail ? 3 : 6, bark, 1);
            float golden = 2.39996f; int idx = 0;
            for (int w = 0; w < whorls; w++)
            {
                float k = (w + 0.5f) / whorls;                       // 0 bottom of crown .. 1 top
                float y = Mathf.Lerp(h * bare, h * 0.96f, k);
                float L = r * Mathf.Pow(1 - k, 0.8f) * (0.8f + 0.35f * Rn(rnd)) + 0.35f;
                int n = lowDetail ? 3 : k > 0.8f ? 4 : 6;
                float shade = Mathf.Lerp(0.55f, 1.05f, Mathf.Pow(k, 0.7f));   // inner, lower crown is darker
                for (int j = 0; j < n; j++)
                {
                    float a = idx++ * golden;
                    Vector3 d = new Vector3(Mathf.Cos(a), -droop * (0.25f + 0.25f * Rn(rnd)), Mathf.Sin(a)).normalized;
                    Vector3 p0 = new Vector3(0, y, 0), tip = p0 + d * L + Vector3.down * droop * L * 0.25f;
                    Vector3 side = Vector3.Cross(Vector3.up, d).normalized;
                    float roll = (Rn(rnd) - 0.5f) * 1.2f;                 // boughs are flat sprays, tilted a bit at random
                    if (lowDetail) roll = 1.1f + (Rn(rnd) - 0.5f) * 0.4f;     // far cards stand up so they read from the side
                    Vector3 across = (side * Mathf.Cos(roll) + Vector3.up * Mathf.Sin(roll)) * L * (lowDetail ? 0.75f : 0.5f);
                    Vector3 nrm = (d * 0.7f + Vector3.up * 0.7f).normalized;
                    Color cb = tint * shade * 0.8f, ct = tint * shade;
                    cb.a = ct.a = 1;
                    Card(mk, p0 - d * 0.15f, tip, across, nrm, cb, ct, BoughUV);
                    // a second, upright card on every other bough fills the crown seen from the road
                    if (!lowDetail && (idx & 1) == 0) Card(mk, p0 - d * 0.1f, tip + Vector3.up * L * 0.1f, (Vector3.up * 0.8f + side * 0.2f) * L * 0.38f, nrm, cb * 0.9f, ct * 0.95f, BoughUV);
                }
            }
            // leader at the top: two crossed cards
            for (int j = 0; j < 2; j++)
            {
                Vector3 across = (j == 0 ? Vector3.right : Vector3.forward) * r * 0.16f;
                Card(mk, new Vector3(0, h * 0.86f, 0), new Vector3(0, h * 1.02f, 0), across, Vector3.up, tint, tint * 1.05f, BoughUV);
            }
            // dead lower branches: grey twig cards angled down a little
            int dead = bare > 0.2f && !lowDetail ? 7 : 0;
            for (int j = 0; j < dead; j++)
            {
                float a = Rn(rnd) * 6.283f, y = h * (0.12f + Rn(rnd) * (bare - 0.12f));
                Vector3 d = new Vector3(Mathf.Cos(a), -0.15f, Mathf.Sin(a)).normalized, p0 = new Vector3(0, y, 0);
                float L = 1.2f + Rn(rnd) * 1.4f;
                Vector3 across = Vector3.Cross(Vector3.up, d).normalized * L * 0.35f;
                Color g = new Color(0.62f, 0.60f, 0.56f);
                Card(mk, p0, p0 + d * L, across, (d + Vector3.up).normalized, g, g, TwigUV);
            }
            return mk.ToMesh("conifer");
        }

        // Deciduous tree: straight trunk, crown of twig cards (bare alder) or leaf cards (maple) pointing up and out.
        static Mesh Deciduous(float h, Color bark, Rect crownUV, int cards, float crownStart, int seed, float cardScale = 1)
        {
            var mk = new MeshKit(); var rnd = new System.Random(seed);
            Trunk(mk, h * 0.022f, h * 0.008f, h * 0.9f, cardScale > 1 ? 3 : 6, bark, 1);
            for (int i = 0; i < cards; i++)
            {
                float a = i * 2.39996f + Rn(rnd) * 0.5f, k = Rn(rnd);
                float y = h * Mathf.Lerp(crownStart + 0.1f, 0.88f, Mathf.Sqrt(k));
                Vector3 d = new Vector3(Mathf.Cos(a) * (0.55f + 0.3f * (1 - k)), 0.75f + 0.35f * k, Mathf.Sin(a) * (0.55f + 0.3f * (1 - k))).normalized;
                float L = h * (0.26f + 0.14f * Rn(rnd)) * (1.1f - 0.4f * k) * cardScale;
                Vector3 p0 = new Vector3(0, y, 0);
                Vector3 across = Vector3.Cross(d, new Vector3(Mathf.Sin(a), 0, -Mathf.Cos(a))).normalized * L * 0.42f;
                if (Rn(rnd) < 0.5f) across = Vector3.Cross(Vector3.up, d).normalized * L * 0.42f;
                Vector3 nrm = (new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) + Vector3.up).normalized;
                Color c = Color.white * (0.85f + 0.2f * k); c.a = 1;
                Card(mk, p0, p0 + d * L, across, nrm, c * 0.85f, c, crownUV);
            }
            return mk.ToMesh("deciduous");
        }

        // Sword fern: 12 arching fronds, each in two card segments so they curve over.
        static Mesh FernClump()
        {
            var mk = new MeshKit(); var rnd = new System.Random(5);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2 / 12 + Rn(rnd) * 0.4f, len = 0.8f + Rn(rnd) * 0.45f, rise = 0.55f + Rn(rnd) * 0.35f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), side = Vector3.Cross(Vector3.up, d) * 0.13f;
                Vector3 p0 = Vector3.zero, p1 = d * len * 0.42f + Vector3.up * len * rise, p2 = d * len + Vector3.up * len * rise * 0.55f;
                Color c0 = new Color(0.55f, 0.6f, 0.55f), c1 = new Color(0.8f, 0.8f, 0.78f);
                Vector3 n = (d * 0.4f + Vector3.up).normalized;
                Card(mk, p0, p1, side * 0.8f, n, c0, c1, FernUV, 0, 0.5f);
                Card(mk, p1, p2, side * 0.8f, n, c1, c1, FernUV, 0.5f, 1);
            }
            return mk.ToMesh("fern");
        }

        // Salmonberry / red-osier brush: upright twig cards tinted rust red.
        static Mesh BrushClump()
        {
            var mk = new MeshKit(); var rnd = new System.Random(6);
            for (int i = 0; i < 9; i++)
            {
                float a = i * 2.39996f, lean = 0.2f + Rn(rnd) * 0.35f, L = 1.1f + Rn(rnd) * 0.8f;
                Vector3 d = new Vector3(Mathf.Cos(a) * lean, 1, Mathf.Sin(a) * lean).normalized, p0 = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.15f;
                Vector3 across = Vector3.Cross(d, new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a))).normalized;
                if (i % 2 == 0) across = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                Color c = i % 3 == 0 ? new Color(0.95f, 0.62f, 0.52f) : i % 3 == 1 ? new Color(0.80f, 0.52f, 0.45f) : new Color(0.80f, 0.72f, 0.52f);   // dull rust, not neon
                Card(mk, p0, p0 + d * L, across * L * 0.45f, (d + Vector3.up).normalized, c * 0.8f, c, TwigUV);
            }
            return mk.ToMesh("brush");
        }
    }
}
