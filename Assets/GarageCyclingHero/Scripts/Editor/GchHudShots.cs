// HUD screenshots in real Play mode: Garage Cycling Hero > Take HUD Screenshots.
// Batch: Unity.exe -batchmode -projectPath . -executeMethod GCH.EditorTools.GchHudShots.Take   (no -quit; it exits itself)
// Enters Play mode in RagingRiver, then captures default HUD, DATA on, ERG preview, pause menu into Builds/Shots/hud-*.png.
// The HUD canvas is switched to Screen Space - Camera only for each capture so it renders into the 1920x1200 texture.
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GCH.EditorTools
{
    [InitializeOnLoad]
    public static class GchHudShots
    {
        const string Flag = "gch.hudshots";
        static GchHudShots() { EditorApplication.playModeStateChanged += OnPlayMode; }

        [MenuItem("Garage Cycling Hero/Take HUD Screenshots")]
        public static void Take()
        {
            EditorSceneManager.OpenScene("Assets/GarageCyclingHero/Scenes/RagingRiver.unity");
            SessionState.SetBool(Flag, true);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag, false))
                new GameObject("HudShots").AddComponent<HudShotRunner>();
            if (s == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Flag, false))
            {
                SessionState.SetBool(Flag, false);
                Debug.Log("GCH HUD SHOTS DONE");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
        }
    }

    public sealed class HudShotRunner : MonoBehaviour
    {
        const int W = 1920, H = 1200;

        IEnumerator Start()
        {
            var ctl = FindAnyObjectByType<RideController>();
            bool dataWas = ctl.Hud.DataOn;
            ctl.Hud.DataOn = false; ctl.Hud.Workout = null;
            yield return new WaitForSecondsRealtime(4f);
            Shot(ctl, "hud-a-default");

            ctl.Hud.DataOn = true;
            yield return new WaitForSecondsRealtime(1.6f);
            Shot(ctl, "hud-b-data");

            ctl.Hud.DataOn = false; ctl.OnButton("ERGDEMO");
            yield return new WaitForSecondsRealtime(1.2f);
            Shot(ctl, "hud-c-erg");

            ctl.OnButton("PAUSE");
            yield return new WaitForSecondsRealtime(1.2f);
            Shot(ctl, "hud-d-pause");

            ctl.OnButton("PAUSE"); ctl.Hud.Workout = null; ctl.Hud.DataOn = dataWas;
            UnityEditor.EditorApplication.isPlaying = false;
        }

        void Shot(RideController ctl, string name)
        {
            var cam = Camera.main;
            var canvas = ctl.Hud.GetComponentInChildren<Canvas>();
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var oldMode = canvas.renderMode;
            cam.targetTexture = rt;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 0.2f;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
            Directory.CreateDirectory("Builds/Shots");
            File.WriteAllBytes($"Builds/Shots/{name}.png", tex.EncodeToPNG());
            canvas.renderMode = oldMode; canvas.worldCamera = null; cam.targetTexture = null;
            Destroy(rt); Destroy(tex);
            Debug.Log($"GCH HUD SHOT {name}");
        }
    }
}
