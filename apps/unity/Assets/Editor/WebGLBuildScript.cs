using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Spec-011: WebGL çıktısını güncel (254-float hand-only) kaynaklardan deterministik üretir.
// Batchmode: Unity -batchmode -quit -executeMethod WebGLBuildScript.Build
// Çıktı: apps/web/unity/WebGL/Build/WebGL.{data,wasm,framework.js,loader.js}
public static class WebGLBuildScript
{
    public static void Build()
    {
        string outDir = Environment.GetEnvironmentVariable("INOSENSE_WEBGL_OUT");
        if (string.IsNullOrEmpty(outDir))
            outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "web", "unity", "WebGL"));

        var scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();
        if (scenes.Length == 0)
            scenes = new[] { "Assets/_Inosense/Tracking/Scenes/TrackingSandbox.unity" };

        Debug.Log($"[WebGLBuildScript] scenes={string.Join(",", scenes)} out={outDir}");

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = outDir,
            target = BuildTarget.WebGL,
            targetGroup = BuildTargetGroup.WebGL,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        Debug.Log($"[WebGLBuildScript] result={summary.result} size={summary.totalSize} errors={summary.totalErrors}");

        EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
