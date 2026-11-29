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

        void LateUpdate()
        {
            var cam = Camera.main; if (cam == null || batches == null) return;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            Vector3 cp = cam.transform.position;
            foreach (var b in batches)
            {
                float lim = small.Contains(b.mesh) ? SmallDistance : TreeDistance;
                float dx = b.center.x - cp.x, dz = b.center.z - cp.z;
                if (dx * dx + dz * dz > (lim + CELL) * (lim + CELL)) continue;
                var bounds = new Bounds(b.center, new Vector3(CELL + 30, b.reach * 2 + 40, CELL + 30));
                if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
                for (int start = 0; start < b.m.Length; start += 511)
                    Graphics.RenderMeshInstanced(rp, b.mesh, 0, b.m, Mathf.Min(511, b.m.Length - start), start);
            }
        }
    }

    /// <summary>The low-poly plant meshes: Douglas fir, western hemlock, red alder, bigleaf maple, young fir, sword fern, brush.</summary>
    public sealed class FoliageLibrary
    {
        public readonly Mesh Fir, Hemlock, Alder, Maple, YoungFir, Fern, Brush;

        public FoliageLibrary()
        {
            Fir = Conifer(31, 4.6f, 7, new Color(0.11f, 0.19f, 0.11f), new Color(0.20f, 0.29f, 0.16f), 11);
            Hemlock = Conifer(27, 4.0f, 8, new Color(0.10f, 0.17f, 0.12f), new Color(0.18f, 0.27f, 0.18f), 12, 0.9f);
            YoungFir = Conifer(5, 1.7f, 5, new Color(0.15f, 0.25f, 0.12f), new Color(0.26f, 0.37f, 0.17f), 13, 0.4f, 0.2f);
            Alder = Deciduous(17, new Color(0.74f, 0.73f, 0.69f), new Color(0.70f, 0.62f, 0.25f), 0.25f, 21);
            Maple = Deciduous(16, new Color(0.30f, 0.33f, 0.24f), new Color(0.86f, 0.67f, 0.18f), 0.55f, 22);
            Fern = FernClump();
            Brush = BrushClump();
        }

        static Mesh Conifer(float h, float r, int layers, Color dark, Color light, int seed, float droop = 0.6f, float trunkFrac = 0.18f)
        {
            var mk = new MeshKit(); var rnd = new System.Random(seed);
            float trunkR = h * 0.016f;
            mk.Frustum(Vector3.zero, trunkR, trunkR * 0.3f, h * 0.9f, 5, new Color(0.24f, 0.18f, 0.13f), new Color(0.28f, 0.21f, 0.15f));
            float start = h * trunkFrac;
            for (int i = 0; i < layers; i++)
            {
                float k = i / (float)layers;
                float y0 = Mathf.Lerp(start, h * 0.93f, k), len = (h - start) / layers * 1.7f;
                float rr = r * Mathf.Pow(1 - k, 0.9f) * (0.85f + 0.3f * (float)rnd.NextDouble());
                Color c0 = Color.Lerp(dark, light, k * 0.5f) * 0.75f, c1 = Color.Lerp(dark, light, 0.4f + k * 0.6f);
                mk.Frustum(new Vector3(0, y0, 0), rr, 0.05f, len, 7, c0, c1, droop * rr * 0.35f, 0.45f, rnd);
            }
            mk.Frustum(new Vector3(0, h * 0.9f, 0), r * 0.12f, 0, h * 0.12f, 5, light, light);
            return mk.ToMesh("conifer");
        }

        static Mesh Deciduous(float h, Color bark, Color leaf, float leafiness, int seed)
        {
            var mk = new MeshKit(); var rnd = new System.Random(seed);
            mk.Frustum(Vector3.zero, h * 0.02f, h * 0.008f, h * 0.85f, 5, bark * 0.85f, bark);
            for (int i = 0; i < 9; i++)
            {
                float y = h * (0.35f + 0.5f * (float)rnd.NextDouble()), a = (float)rnd.NextDouble() * Mathf.PI * 2, len = h * (0.18f + 0.15f * (float)rnd.NextDouble());
                Vector3 b0 = new Vector3(0, y, 0), b1 = b0 + new Vector3(Mathf.Cos(a) * len, len * 0.8f, Mathf.Sin(a) * len);
                mk.Beam(b0, b1, h * 0.008f, bark * 0.9f);
                if (rnd.NextDouble() < leafiness + 0.15f) mk.Blob(b1, new Vector3(1.6f, 1.2f, 1.6f) * (0.7f + (float)rnd.NextDouble() * 0.6f) * (h / 16), leaf * (0.85f + 0.3f * (float)rnd.NextDouble()), rnd);
            }
            if (leafiness > 0.4f) mk.Blob(new Vector3(0, h * 0.82f, 0), new Vector3(3.2f, 2.4f, 3.2f) * (h / 16), leaf, rnd);
            return mk.ToMesh("deciduous");
        }

        static Mesh FernClump()
        {
            var mk = new MeshKit(); var rnd = new System.Random(5);
            Color b = new Color(0.12f, 0.22f, 0.08f), t = new Color(0.25f, 0.38f, 0.12f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2 / 9 + (float)rnd.NextDouble() * 0.4f, len = 0.8f + (float)rnd.NextDouble() * 0.4f, w = 0.11f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)), s = Vector3.Cross(Vector3.up, d) * w;
                Vector3 p0 = Vector3.zero, p1 = d * len * 0.45f + Vector3.up * len * 0.55f, p2 = d * len + Vector3.up * len * 0.25f;
                mk.Quad(p0 - s * 0.4f, p0 + s * 0.4f, p1 + s, p1 - s, b, Color.Lerp(b, t, 0.6f));
                mk.Quad(p1 - s, p1 + s, p2 + s * 0.2f, p2 - s * 0.2f, Color.Lerp(b, t, 0.6f), t);
            }
            return mk.ToMesh("fern");
        }

        static Mesh BrushClump()
        {
            var mk = new MeshKit(); var rnd = new System.Random(6);
            Color[] cols = { new Color(0.45f, 0.20f, 0.14f), new Color(0.36f, 0.16f, 0.16f), new Color(0.50f, 0.36f, 0.20f), new Color(0.30f, 0.30f, 0.16f) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 c = new Vector3(((float)rnd.NextDouble() - 0.5f) * 1.2f, 0.45f + (float)rnd.NextDouble() * 0.3f, ((float)rnd.NextDouble() - 0.5f) * 1.2f);
                mk.Blob(c, new Vector3(0.7f, 0.55f, 0.7f), cols[i], rnd, 0.5f);
            }
            for (int i = 0; i < 10; i++)
            {
                float a = (float)rnd.NextDouble() * 6.28f;
                mk.Beam(Vector3.zero, new Vector3(Mathf.Cos(a) * 0.6f, 1.2f + (float)rnd.NextDouble() * 0.5f, Mathf.Sin(a) * 0.6f), 0.025f, new Color(0.35f, 0.12f, 0.10f));
            }
            return mk.ToMesh("brush");
        }
    }
}
