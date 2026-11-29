// Small procedural mesh helpers: vertex-coloured primitives for trees, brush, props and the cockpit.
using System.Collections.Generic;
using UnityEngine;

namespace GCH
{
    public sealed class MeshKit
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        /// <summary>Adds a triangle, wound so its face normal points along 'outward' (Unity's front face).</summary>
        public void Tri(int a, int b, int d, Vector3 outward)
        {
            Vector3 cr = Vector3.Cross(v[b] - v[a], v[d] - v[a]);
            if (Vector3.Dot(cr, outward) >= 0) { t.Add(a); t.Add(b); t.Add(d); } else { t.Add(a); t.Add(d); t.Add(b); }
        }

        public int Add(Vector3 p, Vector3 nn, Color col, Vector2 u = default) { v.Add(p); n.Add(nn); c.Add(col); uv.Add(u); return v.Count - 1; }

        /// <summary>A cone / frustum ring from radius r0 at y0 to r1 at y1 (r1 = 0 for a point).</summary>
        public void Frustum(Vector3 basePos, float r0, float r1, float h, int seg, Color c0, Color c1, float droop = 0, float jitter = 0, System.Random rnd = null)
        {
            int start = v.Count;
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2 / seg;
                float jr = rnd != null ? 1 + jitter * ((float)rnd.NextDouble() - 0.5f) : 1;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Vector3 p0 = basePos + dir * r0 * jr + Vector3.down * droop;
                Vector3 p1 = basePos + dir * r1 + Vector3.up * h;
                Vector3 nn = (dir * h + Vector3.up * (r0 - r1)).normalized;
                Add(p0, nn, c0); Add(p1, nn, c1);
            }
            for (int i = 0; i < seg; i++)
            {
                int a = start + i * 2, b = a + 1, d = a + 2, e = a + 3;
                Vector3 mid = (v[a] + v[e]) * 0.5f - basePos; mid.y = 0;
                Tri(a, b, d, mid); Tri(b, e, d, mid);
            }
        }

        /// <summary>A low-poly blob (squashed octahedron sphere) for leaf clusters and brush.</summary>
        public void Blob(Vector3 center, Vector3 size, Color col, System.Random rnd, float jitter = 0.25f)
        {
            int lat = 4, lon = 6; int start = v.Count;
            for (int i = 0; i <= lat; i++)
            {
                float th = Mathf.PI * i / lat;
                for (int j = 0; j <= lon; j++)
                {
                    float ph = 2 * Mathf.PI * j / lon;
                    Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float jr = 1 + jitter * ((float)rnd.NextDouble() - 0.5f);
                    if (j == lon) jr = 1;
                    Vector3 p = center + Vector3.Scale(d * jr, size);
                    float shade = 0.75f + 0.25f * d.y;
                    Add(p, d, col * shade);
                }
            }
            for (int i = 0; i < lat; i++) for (int j = 0; j < lon; j++)
            {
                int a = start + i * (lon + 1) + j, b = a + 1, d = a + lon + 1, e = d + 1;
                Vector3 o = (v[a] + v[e]) * 0.5f - center;
                Tri(a, b, d, o); Tri(b, e, d, o);
            }
        }

        /// <summary>A box between two points (for branches, lattice members, posts).</summary>
        public void Beam(Vector3 a, Vector3 b, float w, Color col)
        {
            if ((b - a).sqrMagnitude < 1e-8f || float.IsNaN(a.x + a.y + a.z + b.x + b.y + b.z)) return;   // a zero-length or bad beam would put NaNs in the mesh
            Vector3 dir = (b - a).normalized;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized * w * 0.5f;
            Vector3 up = Vector3.Cross(side, dir).normalized * w * 0.5f;
            Vector3[] corners = { side + up, -side + up, -side - up, side - up };
            for (int f = 0; f < 4; f++)
            {
                Vector3 c0 = corners[f], c1 = corners[(f + 1) % 4], nn = (c0 + c1).normalized;
                int i0 = Add(a + c0, nn, col), i1 = Add(a + c1, nn, col), i2 = Add(b + c0, nn, col), i3 = Add(b + c1, nn, col);
                Tri(i0, i1, i2, nn); Tri(i1, i3, i2, nn);
            }
        }

        /// <summary>A flat card (two-sided via the material), e.g. fern fronds and signs.</summary>
        public void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Color col, Color tip)
        {
            Vector3 nn = Vector3.Cross(p1 - p0, p3 - p0).normalized; if (nn.y < 0) nn = -nn;
            int a = Add(p0, nn, col, new Vector2(0, 0)), b = Add(p1, nn, col, new Vector2(1, 0)), d = Add(p2, nn, tip, new Vector2(1, 1)), e = Add(p3, nn, tip, new Vector2(0, 1));
            t.Add(a); t.Add(b); t.Add(d); t.Add(a); t.Add(d); t.Add(e);
        }

        public Mesh ToMesh(string name, bool recalcNormals = false)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            if (recalcNormals) m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
