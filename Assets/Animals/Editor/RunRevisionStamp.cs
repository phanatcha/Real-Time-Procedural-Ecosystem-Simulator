using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Boreal.Animals.Editor
{
    // Stamps recordings with the Git commit (+dirty when uncommitted) in the Editor and bakes the same revision into a
    // temporary Resources TextAsset during player builds so standalone players stamp metadata.json without needing Git.
    [InitializeOnLoad]
    public sealed class RunRevisionStamp : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public const string BuildAssetPath = "Assets/Animals/Resources/" + SimulationRunRecorder.BuildRevisionResource + ".txt";

        public int callbackOrder => 0;

        static RunRevisionStamp()
        {
            SimulationRunRecorder.RevisionProvider = ReadRevision;
            EditorApplication.delayCall += CleanupLeftoverBuildAsset;
        }

        static void CleanupLeftoverBuildAsset()
        {
            if (!BuildPipeline.isBuildingPlayer && File.Exists(BuildAssetPath))
            {
                RemoveBuildAsset();
            }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            // Read Git state before writing the temporary asset so BuildRevision.txt never marks a clean tree +dirty.
            string revision = ReadRevision();
            WriteBuildAsset(revision);
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            RemoveBuildAsset();
        }

        public static void WriteBuildAsset(string revision)
        {
            string value = string.IsNullOrWhiteSpace(revision) ? "unrecorded" : revision.Trim();
            string directory = Path.GetDirectoryName(BuildAssetPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(BuildAssetPath, value, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(BuildAssetPath, ImportAssetOptions.ForceSynchronousImport);
        }

        public static void RemoveBuildAsset()
        {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(BuildAssetPath) != null || File.Exists(BuildAssetPath))
            {
                AssetDatabase.DeleteAsset(BuildAssetPath);
            }
        }

        public static string ReadRevision()
        {
            try
            {
                string revision = Git("rev-parse HEAD");
                if (string.IsNullOrEmpty(revision)) return "unrecorded";
                return revision + (string.IsNullOrEmpty(Git("status --porcelain")) ? "" : "+dirty");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Could not stamp the recording revision: " + e.Message);
                return "unrecorded";
            }
        }

        static string Git(string arguments)
        {
            using (var process = Process.Start(new ProcessStartInfo("git", arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(Application.dataPath), UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            }))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(3000)) { process.Kill(); throw new IOException("Git timed out."); }
                if (process.ExitCode != 0) throw new IOException("Git could not read the project revision.");
                return output.GetAwaiter().GetResult().Trim();
            }
        }
    }
}
