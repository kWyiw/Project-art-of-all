using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    public static class BuildMacPlayer
    {
        private const string DefaultOutputFolderName = "Project-Art-of-All-mac-20261207";
        private const string AppFileName = "Project-art-of-all.app";

        [MenuItem("Tools/Project Art of All/Build macOS Player")]
        public static void BuildFromMenu()
        {
            BuildInternal(exitOnComplete: false);
        }

        public static void BuildBatch()
        {
            BuildInternal(exitOnComplete: true);
        }

        private static void BuildInternal(bool exitOnComplete)
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string workspaceRoot = Directory.GetParent(projectRoot).FullName;
            string outputDir = Path.Combine(workspaceRoot, DefaultOutputFolderName);
            string outputAppPath = Path.Combine(outputDir, AppFileName);

            Directory.CreateDirectory(outputDir);

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled && !string.IsNullOrEmpty(scene.path))
                .Select(scene => scene.path)
                .ToArray();

            if (scenes.Length == 0)
            {
                Debug.LogError("[BuildMac] No enabled scenes in EditorBuildSettings.");
                if (exitOnComplete)
                {
                    EditorApplication.Exit(1);
                }

                return;
            }

            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
            EditorUserBuildSettings.SetPlatformSettings("OSXUniversal", "Architecture", "x64ARM64");

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputAppPath,
                targetGroup = BuildTargetGroup.Standalone,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };

            Debug.Log("[BuildMac] Starting macOS Universal (x64+ARM64, Mono) build -> " + outputAppPath);
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log(string.Format(
                "[BuildMac] Result={0} TotalErrors={1} TotalWarnings={2} TotalSizeMB={3:F2} Output={4}",
                summary.result,
                summary.totalErrors,
                summary.totalWarnings,
                summary.totalSize / (1024f * 1024f),
                summary.outputPath));

            if (exitOnComplete)
            {
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
        }
    }
}
