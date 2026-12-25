using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 非开发版打包后处理：自动清理输出目录中由 Unity Burst 生成的 *_BurstDebugInformation_DoNotShip 目录，
    /// 避免调试文本与本机工程路径随发布包分发（Development Build 保留）。
    /// </summary>
    public sealed class BuildCleanupPostprocessor : IPostprocessBuildWithReport
    {
        private const string BurstDebugFolderSuffix = "_BurstDebugInformation_DoNotShip";

        public int callbackOrder => 999;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null)
            {
                return;
            }

            BuildSummary summary = report.summary;
            if ((summary.options & BuildOptions.Development) != 0)
            {
                return;
            }

            string buildDir = ResolveBuildOutputDirectory(summary);
            if (string.IsNullOrEmpty(buildDir) || !Directory.Exists(buildDir))
            {
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (PathsEqual(buildDir, projectRoot))
            {
                return;
            }

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(buildDir);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BuildCleanup] Failed to enumerate build output directory '" + buildDir + "': " + ex.Message);
                return;
            }

            for (int index = 0; index < subDirs.Length; index++)
            {
                string dirPath = subDirs[index];
                string dirName = Path.GetFileName(dirPath);
                if (string.IsNullOrEmpty(dirName) ||
                    !dirName.EndsWith(BurstDebugFolderSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    Directory.Delete(dirPath, recursive: true);
                    Debug.Log("[BuildCleanup] Removed Burst debug folder -> " + dirPath);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[BuildCleanup] Failed to remove '" + dirPath + "': " + ex.Message);
                }
            }
        }

        private static string ResolveBuildOutputDirectory(BuildSummary summary)
        {
            string outputPath = summary.outputPath;
            if (string.IsNullOrEmpty(outputPath))
            {
                return null;
            }

            string normalized = outputPath.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);

            // macOS 的 outputPath 指向 .app 目录，Burst 会把 *_BurstDebugInformation_DoNotShip 放在 .app 同级目录。
            if (Directory.Exists(normalized) && summary.platform != BuildTarget.StandaloneOSX)
            {
                return normalized;
            }

            return Path.GetDirectoryName(normalized);
        }

        private static bool PathsEqual(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
            {
                return false;
            }

            string fullLeft = Path.GetFullPath(left).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            string fullRight = Path.GetFullPath(right).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            return string.Equals(fullLeft, fullRight, StringComparison.OrdinalIgnoreCase);
        }
    }
}
