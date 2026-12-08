using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace ProjectArtOfAll.Editor
{
    /// <summary>
    /// 桌面端打包后处理：自动将项目根目录的 steam_appid.txt 复制到输出可执行文件同级目录，
    /// 避免脱离 Steam 客户端直接启动打包版时因找不到 AppId 导致 SteamAPI.Init() 返回 false。
    /// </summary>
    public static class SteamBuildPostprocessor
    {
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
            string sourceFile = Path.Combine(projectRoot, "steam_appid.txt");
            string content = File.Exists(sourceFile)
                ? File.ReadAllText(sourceFile).Trim()
                : FallbackAppId;
            if (string.IsNullOrEmpty(content))
            {
                content = FallbackAppId;
            }

            string buildDir = Path.GetDirectoryName(pathToBuiltProject);
            if (!string.IsNullOrEmpty(buildDir) && Directory.Exists(buildDir))
            {
                string destFile = Path.Combine(buildDir, "steam_appid.txt");
                File.WriteAllText(destFile, content + "\n");
                Debug.Log("[SteamBuild] Wrote steam_appid.txt -> " + destFile);
            }

            if (target == BuildTarget.StandaloneOSX && pathToBuiltProject.EndsWith(".app"))
            {
                string contentsDir = Path.Combine(pathToBuiltProject, "Contents");
                if (Directory.Exists(contentsDir))
                {
                    string macDest = Path.Combine(contentsDir, "steam_appid.txt");
                    File.WriteAllText(macDest, content + "\n");
                    Debug.Log("[SteamBuild] Wrote steam_appid.txt -> " + macDest);
                }
            }
        }
    }
}
