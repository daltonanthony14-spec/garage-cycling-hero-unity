// GPU benchmark for the tablet. Start the app with:  adb shell am start -n com.garagecyclinghero.ride/com.unity3d.player.UnityPlayerGameActivity --es bench 1
// (or press B in the editor). It parks the rider at a few spots on the climb and turns parts of the scene off one at a time,
// logging the median GPU and CPU frame time of each case to logcat as "GCH BENCH". Nothing changes in a normal ride.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GCH
{
    public sealed class Bench : MonoBehaviour
    {
        public RideController Ctl;
        readonly FrameTiming[] ft = new FrameTiming[1];

        public static bool Requested()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                using var intent = act.Call<AndroidJavaObject>("getIntent");
                return !string.IsNullOrEmpty(intent.Call<string>("getStringExtra", "bench"));
            }
            catch (Exception e) { Debug.Log("GCH BENCH intent check failed: " + e.Message); }
#endif
            return false;
        }

        public void Run() => StartCoroutine(Go());

        static void Log(string s) => Debug.Log("GCH BENCH " + s);

        IEnumerator Go()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var cam = Camera.main;
            GameObject Find(string path) { var t = GameObject.Find(path); return t; }
            var world = Find("World");
            var parts = new Dictionary<string, GameObject>();
            foreach (Transform c in world.transform) parts[c.name] = c.gameObject;
            var hud = Find("HUD"); var grain = Find("Grain");
            var bike = Find("Bike");

            long tris = 0; int meshes = 0;
            foreach (var mf in world.GetComponentsInChildren<MeshFilter>()) { tris += mf.sharedMesh.triangles.Length / 3; meshes++; }
            var fol = world.GetComponentInChildren<Foliage>();
            Log($"scene: {meshes} meshes, {tris / 1000}k static triangles, {fol?.Count ?? 0} plants; screen {Screen.width}x{Screen.height}, render scale {urp?.renderScale}, HDR {urp?.supportsHDR}, {SystemInfo.graphicsDeviceName} / {SystemInfo.graphicsDeviceType}");

            Ctl.Ride.paused = true;
            if (Ctl.Res) Ctl.Res.Locked = true;
            if (urp) urp.renderScale = 0.8f;
            yield return new WaitForSecondsRealtime(8);   // let the GPU clock settle before the first number
            var cases = new List<(string name, Action on, Action off)>
            {
                ("baseline", null, null),
                ("no grain", () => Set(grain, false), () => Set(grain, true)),
                ("no HUD", () => Set(hud, false), () => Set(hud, true)),
                ("no sky", () => { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.7f, 0.85f); }, () => cam.clearFlags = CameraClearFlags.Skybox),
                ("no forest", () => SetPart(parts, "Forest", false), () => SetPart(parts, "Forest", true)),
                ("no near terrain", () => SetPart(parts, "Terrain (lidar 4 m)", false), () => SetPart(parts, "Terrain (lidar 4 m)", true)),
                ("no far terrain", () => SetPart(parts, "Terrain (far hills)", false), () => SetPart(parts, "Terrain (far hills)", true)),
                ("no bike", () => Set(bike, false), () => Set(bike, true)),
                ("HDR off", () => urp.supportsHDR = false, () => urp.supportsHDR = true),
                ("scale 0.6", () => urp.renderScale = 0.6f, () => urp.renderScale = 0.8f),
                ("scale 0.7", () => urp.renderScale = 0.7f, () => urp.renderScale = 0.8f),
                ("scale 1.0", () => urp.renderScale = 1.0f, () => urp.renderScale = 0.8f),
                ("bare (HDR off, no grain, no sky)", () => { urp.supportsHDR = false; Set(grain, false); cam.clearFlags = CameraClearFlags.SolidColor; },
                                                      () => { urp.supportsHDR = true; Set(grain, true); cam.clearFlags = CameraClearFlags.Skybox; }),
            };
            foreach (double s in new[] { 520.0, 2930.0, 4130.0 })
            {
                Ctl.Ride.JumpTo(s);
                yield return new WaitForSecondsRealtime(3);
                foreach (var c in cases)
                {
                    c.on?.Invoke();
                    yield return Measure(s, c.name);
                    c.off?.Invoke();
                }
            }
            Log("done");
            if (Ctl.Res) Ctl.Res.Locked = false;
            Ctl.Ride.paused = false;
        }

        static void Set(GameObject g, bool on) { if (g) g.SetActive(on); }
        static void SetPart(Dictionary<string, GameObject> p, string n, bool on) { if (p.TryGetValue(n, out var g)) g.SetActive(on); }

        IEnumerator Measure(double s, string name)
        {
            yield return new WaitForSecondsRealtime(1.5f);
            var gpu = new List<double>(); var cpu = new List<double>(); int frames = 0; float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 3)
            {
                yield return null; frames++;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { gpu.Add(ft[0].gpuFrameTime); cpu.Add(ft[0].cpuMainThreadFrameTime); }
            }
            gpu.Sort(); cpu.Sort();
            double Med(List<double> l) => l.Count == 0 ? -1 : l[l.Count / 2];
            Log($"s={s:0} {name,-34} GPU {Med(gpu):0.0} ms   CPU {Med(cpu):0.0} ms   {frames / (Time.realtimeSinceStartup - t0):0} fps");
        }
    }
}
