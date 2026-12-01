using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Boreal.Animals.Editor
{
    // Builds the standalone macOS desktop application (.app) from the enabled project scenes, either from the Editor
    // menu (Tools > Ecosystem > Build macOS Desktop App) or from batch mode (-executeMethod Boreal.Animals.Editor.DesktopBuild.BuildMacOS).
    // RunRevisionStamp automatically embeds the Git revision into Resources/BuildRevision.txt during the build and
    // removes it afterwards so the working tree stays clean.
    public static class DesktopBuild
    {
        public const string DefaultScenePath = "Assets/_Max/Scenes/Terrain.unity";
        public const string DefaultAppName = "Real-Time Procedural Ecosystem Simulator.app";

        public static string[] ResolveBuildScenes()
        {
            List<string> enabled = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene != null && scene.enabled && !string.IsNullOrEmpty(scene.path))
                {
                    enabled.Add(scene.path);
                }
            }
            if (enabled.Count == 0) enabled.Add(DefaultScenePath);
            return enabled.ToArray();
        }

        public static string DefaultOutputPath()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath) ?? ".";
            return Path.Combine(projectRoot, "Builds", DefaultAppName);
        }

        [MenuItem("Tools/Ecosystem/Build macOS Desktop App")]
        public static void BuildMacOSMenu()
        {
            BuildMacOSToPath(DefaultOutputPath(), exitWhenBatch: false);
        }

        // Batch-mode entry point: accepts an optional "-buildOutput <path>" command-line argument.
        public static void BuildMacOS()
        {
            string outputPath = ReadCommandLineOption("-buildOutput") ?? DefaultOutputPath();
            BuildMacOSToPath(outputPath, exitWhenBatch: Application.isBatchMode);
        }

        public static BuildResult BuildMacOSToPath(string outputPath, bool exitWhenBatch)
        {
            string fullOutput = Path.GetFullPath(outputPath);
            string parentDir = Path.GetDirectoryName(fullOutput);
            if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);

            string[] scenes = ResolveBuildScenes();
            Debug.Log($"Building macOS desktop app ({scenes.Length} scene(s): {string.Join(", ", scenes)}) -> {fullOutput}");

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = fullOutput,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result == BuildResult.Succeeded)
            {
                double megabytes = summary.totalSize / (1024.0 * 1024.0);
                Debug.Log($"macOS desktop build succeeded ({megabytes:0.0} MB, {summary.totalTime.TotalSeconds:0.0} s): {fullOutput}");
                if (exitWhenBatch) EditorApplication.Exit(0);
                return summary.result;
            }

            Debug.LogError($"macOS desktop build failed ({summary.result}, {summary.totalErrors} error(s)): {fullOutput}");
            if (exitWhenBatch) EditorApplication.Exit(1);
            return summary.result;
        }

        static string ReadCommandLineOption(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
