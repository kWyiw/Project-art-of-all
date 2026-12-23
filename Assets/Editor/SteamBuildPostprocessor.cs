using System;
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 桌面端打包后处理：自动将项目根目录的 steam_appid.txt 复制到构建数据目录
    /// （Windows/Linux 为 &lt;Executable&gt;_Data/，macOS 为 .app/Contents/），
    /// 并清理构建根目录遗留的 steam_appid.txt。
    /// 运行时由 SteamManager 读取并注入 SteamAppId 环境变量，避免污染构建根目录的同时保证脱离 Steam 启动也能正常初始化。
    /// </summary>
    public static class SteamBuildPostprocessor
    {
        private const string AppIdFileName = "steam_appid.txt";
        private const string FallbackAppId = "480";

        [PostProcessBuild(1)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.StandaloneWindows &&
                target != BuildTarget.StandaloneWindows64 &&
                target != BuildTarget.StandaloneOSX &&
                target != BuildTarget.StandaloneLinux64)
            {
                return;
            }

            if (string.IsNullOrEmpty(pathToBuiltProject))
            {
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string sourceFile = Path.Combine(projectRoot, AppIdFileName);
            string content = File.Exists(sourceFile)
                ? File.ReadAllText(sourceFile).Trim('\uFEFF', ' ', '\t', '\r', '\n')
                : FallbackAppId;
            if (string.IsNullOrEmpty(content))
            {
                content = FallbackAppId;
            }

            string normalizedBuiltPath = pathToBuiltProject.TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            string buildDir = Path.GetDirectoryName(normalizedBuiltPath);
            string dataDir = ResolveBuildDataDirectory(target, normalizedBuiltPath, buildDir);

            if (!string.IsNullOrEmpty(dataDir) && Directory.Exists(dataDir))
            {
                string destFile = Path.Combine(dataDir, AppIdFileName);
                File.WriteAllText(destFile, content + "\n");
                Debug.Log("[SteamBuild] Wrote steam_appid.txt -> " + destFile);
            }
            else
            {
                Debug.LogWarning(
                    "[SteamBuild] Could not locate build data directory for '" +
                    pathToBuiltProject + "'; skipped writing steam_appid.txt.");
                return;
            }

            // 覆盖已有目录增量打包时，清理旧版构建根目录遗留的 steam_appid.txt（绝不触碰工程根目录）。
            if (!string.IsNullOrEmpty(buildDir) &&
                !PathsEqual(buildDir, projectRoot) &&
                !PathsEqual(buildDir, dataDir))
            {
                string legacyRootFile = Path.Combine(buildDir, AppIdFileName);
                if (File.Exists(legacyRootFile))
                {
                    try
                    {
                        File.Delete(legacyRootFile);
                        Debug.Log("[SteamBuild] Removed legacy root steam_appid.txt -> " + legacyRootFile);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[SteamBuild] Failed to remove legacy root steam_appid.txt: " + ex.Message);
                    }
                }
            }
        }

        private static string ResolveBuildDataDirectory(
            BuildTarget target,
            string normalizedBuiltPath,
            string buildDir)
        {
            if (target == BuildTarget.StandaloneOSX)
            {
                if (normalizedBuiltPath.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(normalizedBuiltPath, "Contents");
                }

                string appBundleDir = normalizedBuiltPath + ".app";
                string appContentsDir = Path.Combine(appBundleDir, "Contents");
                if (Directory.Exists(appContentsDir))
                {
                    return appContentsDir;
                }

                return null;
            }

            if (string.IsNullOrEmpty(buildDir))
            {
                return null;
            }

            string executableBaseName = Path.GetFileNameWithoutExtension(normalizedBuiltPath);
            if (string.IsNullOrEmpty(executableBaseName))
            {
                return null;
            }

            return Path.Combine(buildDir, executableBaseName + "_Data");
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
