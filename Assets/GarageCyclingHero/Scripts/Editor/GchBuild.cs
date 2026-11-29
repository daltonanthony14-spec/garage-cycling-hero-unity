// Menu + batch-mode entry for the Android tablet build: Garage Cycling Hero > Build Android APK.
// Batch: Unity.exe -batchmode -quit -projectPath . -executeMethod GCH.EditorTools.GchBuild.Android
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GCH.EditorTools
{
    public static class GchBuild
    {
        public const string ApkPath = "Builds/Android/GarageCyclingHero.apk";

        [MenuItem("Garage Cycling Hero/Build Android APK")]
        public static void Android()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var t = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(t, "com.garagecyclinghero.ride");
            PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.enableFrameTimingStats = true;   // CPU/GPU ms in the HUD's FPS line

            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/GarageCyclingHero/Scenes/RagingRiver.unity" },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None,   // release build, so the frame rate is what a real install gets
            };
            BuildReport rep = BuildPipeline.BuildPlayer(opts);
            var s = rep.summary;
            Debug.Log($"GCH BUILD {s.result}: {s.outputPath}  {s.totalSize / 1048576.0:0.0} MB  in {s.totalTime.TotalMinutes:0.0} min, {s.totalErrors} errors");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
