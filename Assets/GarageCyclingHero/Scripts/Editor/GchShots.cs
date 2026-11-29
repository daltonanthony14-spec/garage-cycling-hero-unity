// Editor screenshots of the ride without pressing Play: Garage Cycling Hero > Take Ride Screenshots.
// Batch: Unity.exe -batchmode -quit -projectPath . -executeMethod GCH.EditorTools.GchShots.Take   (Unity must be closed)
// Builds the world with tablet settings, parks the rider at a few spots on the climb and saves PNGs in Builds/Shots.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GCH.EditorTools
{
    public static class GchShots
    {
        public static readonly (double s, string name)[] Spots =
        {
            (180, "km0.18-gravel-road"), (470, "km0.47-loop-rejoin"), (497, "km0.50-junction"), (512, "km0.51-junction"), (520, "km0.52-curve-sign"), (1780, "km1.78-alder-corridor"),
            (2300, "km2.3-low-sun"), (2930, "km2.93-clearcut-powerline"), (4130, "km4.13-two-track"), (5300, "km5.3-red-rock"),
        };

        [MenuItem("Garage Cycling Hero/Take Ride Screenshots")]
        public static void Take()
        {
            EditorSceneManager.OpenScene("Assets/GarageCyclingHero/Scenes/RagingRiver.unity");
            PlayerPrefs.SetString("gch.gfx", "tablet");
            var go = Object.FindAnyObjectByType<RideController>().gameObject;
            var ctl = go.GetComponent<RideController>();
            ctl.Init();
            var fol = Object.FindAnyObjectByType<Foliage>();
            Directory.CreateDirectory("Builds/Shots");
            int W = 1536, H = 960;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            foreach (var (s, name) in Spots)
            {
                var cam = ctl.ShotAt(s);
                cam.targetTexture = rt;
                fol.Submit(cam, cam);
                cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes($"Builds/Shots/{name}.png", tex.EncodeToPNG());
                cam.targetTexture = null;
                Debug.Log($"GCH SHOT {name}");
            }
            Debug.Log("GCH SHOTS DONE");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }
    }
}
