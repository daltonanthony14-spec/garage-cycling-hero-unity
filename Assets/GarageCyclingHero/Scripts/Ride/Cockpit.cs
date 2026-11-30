// Cockpit view: flat MTB bars, stem, the top of the front tyre and two gloved hands. No arms or body.
using UnityEngine;

namespace GCH
{
    public static class Cockpit
    {
        public static Transform Build(Transform bike, Material mat, out Transform steer)
        {
            // steering assembly turns about the head tube axis (head angle ~64°)
            var pivot = new GameObject("Steering").transform; pivot.SetParent(bike, false);
            pivot.localPosition = new Vector3(0, 0.98f, 0.40f);
            steer = pivot;

            // Modelled cockpit (Blender, Art/Blender/cockpit_mtb.py -> Resources/Models/MTB_Cockpit.fbx), built in bike space.
            // MTB_Steering (bars, stem, fork, tyre, computer, gloves) turns with the pivot; MTB_Frame stays with the bike.
            var model = Resources.Load<GameObject>("Models/MTB_Cockpit");
            if (model != null)
            {
                var inst = Object.Instantiate(model, bike, false); inst.name = "Cockpit model";
                inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.Euler(0, 180, 0);   // FBX import turns the Blender (+Y forward) parts to face -z inst.transform.localScale = Vector3.one;
                var renderers = inst.GetComponentsInChildren<MeshRenderer>(true);
                foreach (var r in renderers)
                {
                    r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                }
                var st = inst.transform.Find("MTB_Steering");
                if (st != null) { st.SetParent(pivot, true); return st; }
                return inst.transform;
            }

            var mk = new MeshKit(); var rnd = new System.Random(3);
            Color alloy = new Color(0.10f, 0.10f, 0.11f), grip = new Color(0.05f, 0.05f, 0.05f);
            Color glove = new Color(0.13f, 0.13f, 0.14f), glovePanel = new Color(0.26f, 0.27f, 0.28f), tab = new Color(0.32f, 0.30f, 0.28f);
            Vector3 O = -pivot.localPosition;   // build in bike space, offset into the pivot's space

            // stem and bars (slight rise and backsweep)
            mk.Beam(O + new Vector3(0, 0.98f, 0.40f), O + new Vector3(0, 1.00f, 0.49f), 0.045f, alloy);
            mk.Beam(O + new Vector3(0, 0.96f, 0.40f), O + new Vector3(0, 1.02f, 0.38f), 0.04f, alloy);   // steerer cap
            Vector3 Bar(float x) { float ax = Mathf.Abs(x); return O + new Vector3(x, 1.0f + 0.03f * GchMath.SmoothF(0.05f, 0.2f, ax), 0.495f - 0.03f * GchMath.SmoothF(0.1f, 0.39f, ax)); }
            for (int i = -10; i < 10; i++) mk.Beam(Bar(i * 0.039f), Bar((i + 1) * 0.039f), i >= -2 && i < 2 ? 0.036f : 0.026f, alloy);
            foreach (int sgn in new[] { -1, 1 })
            {
                mk.Beam(Bar(sgn * 0.255f), Bar(sgn * 0.39f), 0.036f, grip);                       // grip
                mk.Beam(Bar(sgn * 0.21f) + new Vector3(0, 0.01f, 0), Bar(sgn * 0.21f) + new Vector3(sgn * 0.02f, 0.0f, 0.09f), 0.012f, alloy); // brake lever
                // glove: back of the hand over the grip, four fingers wrapping the front, thumb underneath, cuff behind
                Vector3 g = Bar(sgn * 0.325f);
                mk.Blob(g + new Vector3(0, 0.028f, -0.012f), new Vector3(0.052f, 0.026f, 0.046f), glove, rnd, 0.15f);
                mk.Blob(g + new Vector3(sgn * 0.004f, 0.036f, -0.018f), new Vector3(0.034f, 0.012f, 0.03f), glovePanel, rnd, 0.1f);
                for (int f = 0; f < 4; f++)
                {
                    float fx = sgn * (0.287f + f * 0.023f);
                    Vector3 k0 = Bar(fx) + new Vector3(0, 0.03f, 0.012f), k1 = Bar(fx) + new Vector3(0, 0.012f, 0.032f), k2 = Bar(fx) + new Vector3(0, -0.016f, 0.024f);
                    mk.Beam(k0, k1, 0.021f, glove); mk.Beam(k1, k2, 0.019f, glove);
                }
                mk.Beam(Bar(sgn * 0.275f) + new Vector3(0, -0.004f, -0.02f), Bar(sgn * 0.262f) + new Vector3(0, -0.018f, 0.018f), 0.022f, glove);   // thumb
                mk.Blob(g + new Vector3(-sgn * 0.01f, 0.04f, -0.07f), new Vector3(0.045f, 0.034f, 0.05f), glove * 0.9f, rnd, 0.1f);              // cuff
                mk.Beam(g + new Vector3(-sgn * 0.03f, 0.068f, -0.075f), g + new Vector3(sgn * 0.02f, 0.07f, -0.065f), 0.012f, tab);               // velcro tab
            }
            // top of the front tyre (29 x 2.4, tan sidewalls) and the fork crown
            {
                float R = 0.37f, tube = 0.055f; Vector3 axle = O + new Vector3(0, R, 0.74f);
                Color tread = new Color(0.09f, 0.085f, 0.08f), wall = new Color(0.42f, 0.32f, 0.22f);
                int seg = 18, ring = 8; int start = mk.v.Count;
                for (int i = 0; i <= seg; i++)
                {
                    float a = Mathf.Lerp(Mathf.PI * 0.2f, Mathf.PI * 0.8f, i / (float)seg);   // upper arc only
                    Vector3 c = axle + new Vector3(0, Mathf.Sin(a) * R, Mathf.Cos(a) * R), radial = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a));
                    for (int j = 0; j <= ring; j++)
                    {
                        float b = j * Mathf.PI * 2 / ring; Vector3 nn = radial * Mathf.Cos(b) + Vector3.right * Mathf.Sin(b);
                        mk.Add(c + nn * tube, nn, Mathf.Abs(Mathf.Sin(b)) > 0.85f ? wall : tread);
                    }
                }
                for (int i = 0; i < seg; i++) for (int j = 0; j < ring; j++)
                {
                    int a = start + i * (ring + 1) + j, b = a + 1, c = a + ring + 1, d = c + 1;
                    Vector3 o = mk.n[a]; mk.Tri(a, b, c, o); mk.Tri(b, d, c, o);
                }
                mk.Beam(O + new Vector3(0, 0.80f, 0.55f), O + new Vector3(0, 0.98f, 0.42f), 0.07f, alloy);
                foreach (int sgn in new[] { -1, 1 }) mk.Beam(O + new Vector3(sgn * 0.065f, 0.80f, 0.55f), O + new Vector3(sgn * 0.065f, 0.55f, 0.66f), 0.038f, new Color(0.15f, 0.15f, 0.16f));
            }
            var go = new GameObject("Bars and gloves"); go.transform.SetParent(pivot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mk.ToMesh("cockpit");
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            return go.transform;
        }
    }
}
