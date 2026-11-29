// Editor menu: Garage Cycling Hero > Create Ride Scene / Check physics against browser.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace GCH.EditorTools
{
    public static class GchMenu
    {
        const string ScenePath = "Assets/GarageCyclingHero/Scenes/RagingRiver.unity";
        const string SkyPath = "Assets/GarageCyclingHero/Sky.mat";

        [MenuItem("Garage Cycling Hero/Create Ride Scene")]
        public static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)); camGo.tag = "MainCamera";
            camGo.AddComponent<RideAudio>();
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(20, 190, 0);
            new GameObject("Ride").AddComponent<RideController>();

            var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural")) { name = "Sky" };
                AssetDatabase.CreateAsset(sky, SkyPath);
            }
            // clear late-November sky, low sun, thin haze
            sky.SetFloat("_SunSize", 0.035f); sky.SetFloat("_AtmosphereThickness", 0.75f);
            sky.SetColor("_SkyTint", new Color(0.42f, 0.55f, 0.78f)); sky.SetColor("_GroundColor", new Color(0.33f, 0.36f, 0.34f)); sky.SetFloat("_Exposure", 1.15f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky; RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes) if (s.path != ScenePath && s.path != "Assets/Scenes/SampleScene.unity") list.Add(s);
            EditorBuildSettings.scenes = list.ToArray();

            PlayerSettings.productName = "Garage Cycling Hero";
            PlayerSettings.companyName = "Garage Cycling Hero";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.garagecyclinghero.ride");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            AssetDatabase.SaveAssets();
            Debug.Log("GCH: ride scene created at " + ScenePath);
        }

        // reference times from Tools/physics_reference.js (the browser app's own code), seconds for 1 km
        static readonly double[,] Ref = { { 200, 1, 313.033 }, { 250, 2000, 482.483 }, { 150, 4000, 752.833 }, { 220, 6000, 108.950 }, { 180, 8500, 107.733 } };

        [MenuItem("Garage Cycling Hero/Check physics against browser")]
        public static string CheckPhysics()
        {
            var ta = Resources.Load<TextAsset>("Trails/raging-river");
            var track = new Track(JsonUtility.FromJson<TrailJson>(ta.text));
            var sb = new System.Text.StringBuilder(); bool ok = true;
            sb.AppendLine($"summit {track.ClimbEnd:0.0} m, climb {(track.TH[(int)System.Math.Round(track.ClimbEnd / track.DS)] - track.TH[0]) * 3.28084:0} ft");
            for (int i = 0; i < Ref.GetLength(0); i++)
            {
                double t = RidePhysics.RideConstantPower(track, new RideSettings(), Ref[i, 0], Ref[i, 1], 1000);
                double err = System.Math.Abs(t - Ref[i, 2]) / Ref[i, 2] * 100;
                ok &= err < 1;
                sb.AppendLine($"{Ref[i, 0]} W from {Ref[i, 1]} m: unity {t:0.000} s, browser {Ref[i, 2]:0.000} s, diff {err:0.000} %");
            }
            sb.Insert(0, ok ? "PHYSICS MATCH: PASS (all within 1 %)\n" : "PHYSICS MATCH: FAIL\n");
            if (ok) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            return sb.ToString();
        }
    }
}
