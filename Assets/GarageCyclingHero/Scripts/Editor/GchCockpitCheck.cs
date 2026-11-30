// Batch check for the modelled cockpit: logs each part's bounds in bike space (x right, y up, z forward).
// Unity.exe -batchmode -quit -projectPath <proj> -executeMethod GCH.EditorTools.GchCockpitCheck.Run
using UnityEngine;

namespace GCH.EditorTools
{
    public static class GchCockpitCheck
    {
        public static void Run()
        {
            var model = Resources.Load<GameObject>("Models/MTB_Cockpit");
            if (model == null) { Debug.Log("GCH COCKPIT: model missing"); return; }
            var go = Object.Instantiate(model);
            go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                Debug.Log($"GCH COCKPIT node {t.name} pos {t.position:F3} rot {t.rotation.eulerAngles:F1} scale {t.lossyScale:F3}");
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
                Debug.Log($"GCH COCKPIT {r.name} bounds min {r.bounds.min:F3} max {r.bounds.max:F3} tris {r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3}");
            Object.DestroyImmediate(go);
        }
    }
}
