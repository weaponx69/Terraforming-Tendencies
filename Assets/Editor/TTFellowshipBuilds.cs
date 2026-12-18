using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class TTFellowshipBuilds
{
    // TT_FELLOWSHIP_OUT lets a build go to a staging folder (e.g. .../Linux_new) without touching the live folder.
    static string Suffix => System.Environment.GetEnvironmentVariable("TT_FELLOWSHIP_SUFFIX") ?? "";

    public static string OutRoot
    {
        get
        {
            var env = System.Environment.GetEnvironmentVariable("TT_FELLOWSHIP_OUT");
            return string.IsNullOrEmpty(env) ? "/home/brian/UnityProjects/tt-fellowship-builds" : env.TrimEnd('/');
        }
    }

    static string[] GetScenes()
    {
        var enabled = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        if (enabled.Length == 0) enabled = new[] { "Assets/MainGame.unity" };
        return enabled;
    }

    static void RunBuild(BuildTarget target, string locationPath)
    {
        string dir = Path.GetDirectoryName(locationPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var opts = new BuildPlayerOptions
        {
            scenes = GetScenes(),
            locationPathName = locationPath,
            target = target,
            options = BuildOptions.None,
        };
        Debug.Log($"TTBUILD starting {target} -> {locationPath} (scenes: {string.Join(", ", opts.scenes)})");
        BuildReport report = BuildPipeline.BuildPlayer(opts);
        var s = report.summary;
        Debug.Log($"TTBUILD {target} result={s.result} size={s.totalSize} errors={s.totalErrors} warnings={s.totalWarnings} time={s.totalTime}");
        foreach (var step in report.steps)
            foreach (var m in step.messages)
                if (m.type == LogType.Error || m.type == LogType.Exception)
                    Debug.LogError("TTBUILD ERR " + m.content);
        bool ok = s.result == BuildResult.Succeeded;
        if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
    }

    public static void BuildWindows() => RunBuild(BuildTarget.StandaloneWindows64, OutRoot + "/Windows" + Suffix + "/TerraformingTendencies.exe");
    public static void BuildMacOS()   => RunBuild(BuildTarget.StandaloneOSX,       OutRoot + "/macOS" + Suffix + "/TerraformingTendencies.app");
    public static void BuildLinux()   => RunBuild(BuildTarget.StandaloneLinux64,   OutRoot + "/Linux" + Suffix + "/TerraformingTendencies.x86_64");
}
