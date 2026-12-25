using System;
using System.IO;
using System.Text;
using ProjectArtOfAll.Core.Persistence;
using ProjectArtOfAll.Flow;
using UnityEditor;
using UnityEngine;

namespace ProjectArtOfAll.EditorTools
{
    /// <summary>
    /// 存档开发与排障工具：支持定位 Editor / 打包版存档目录、校验当前明文存档，
    /// 以及解密并校验发包版加密存档（save.dat / save.dat.bak）以排查玩家反馈。
    /// </summary>
    public static class SaveFileEditorTools
    {
        public static void OpenEditorSaveDirectory()
        {
            string dir = GameSaveSystem.SaveDirectoryPath;
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        public static void OpenReleaseSaveDirectory()
        {
            string dir = Path.Combine(Application.persistentDataPath, GameSaveSystem.SaveFolderName);
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        public static void ValidateEditorSave()
        {
            bool resumable = GameSaveSystem.TryLoadResumableSave(out GameSaveData data, out SaveLoadStatus status);
            if (resumable && data != null)
            {
                Debug.Log(string.Concat(
                    "[SaveTools] Editor save OK (status=", status,
                    ", path=", GameSaveSystem.SaveFilePath,
                    ", map=", data.MapId,
                    ", round=", data.Match != null ? data.Match.RoundNumber.ToString() : "?",
                    ", turn=", data.Match != null ? data.Match.TurnNumber.ToString() : "?",
                    ")"));
                return;
            }

            Debug.LogWarning(string.Concat(
                "[SaveTools] Editor save not resumable (status=", status,
                ", path=", GameSaveSystem.SaveFilePath, ")."));
        }

        public static void DecryptAndInspectReleaseSave()
        {
            string defaultDir = Path.Combine(Application.persistentDataPath, GameSaveSystem.SaveFolderName);
            if (!Directory.Exists(defaultDir))
            {
                defaultDir = GameSaveSystem.SaveDirectoryPath;
            }

            string selectedPath = EditorUtility.OpenFilePanel(
                "选择要解密检查的发包版存档 (save.dat / save.dat.bak)",
                defaultDir,
                string.Empty);
            if (string.IsNullOrEmpty(selectedPath) || !File.Exists(selectedPath))
            {
                return;
            }

            byte[] rawBytes;
            try
            {
                rawBytes = File.ReadAllBytes(selectedPath);
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("读取失败", exception.Message, "确定");
                return;
            }

            bool ok = GameSaveSystem.TryDecodeEncryptedContainer(
                rawBytes,
                out string rawJson,
                out GameSaveData parsed,
                out SaveLoadStatus status,
                out string validationReason);

            if (!ok)
            {
                string message = "校验失败，状态=" + status +
                                 (string.IsNullOrEmpty(validationReason) ? string.Empty : "\n原因: " + validationReason);
                Debug.LogWarning("[SaveTools] " + selectedPath + " -> " + message);
                EditorUtility.DisplayDialog("存档校验失败", message, "确定");
                return;
            }

            string prettyJson = JsonUtility.ToJson(parsed, prettyPrint: true);
            string summary = string.Concat(
                "状态: ", status,
                "\n版本: ", parsed.Version,
                "\n地图: ", parsed.MapId,
                "\n回合: R", parsed.Match.RoundNumber, " / T", parsed.Match.TurnNumber,
                "\n是否已结束: ", parsed.IsFinished,
                "\n保存时间(UTC): ", parsed.SavedAtUtc);

            Debug.Log("[SaveTools] Decrypted & verified '" + selectedPath + "':\n" + summary + "\n" + prettyJson);

            bool export = EditorUtility.DisplayDialog(
                "发包存档校验通过",
                summary + "\n\n是否导出格式化明文 JSON 用于排查？",
                "导出 JSON",
                "仅关闭");
            if (!export)
            {
                return;
            }

            string exportPath = EditorUtility.SaveFilePanel(
                "导出解密后的存档 JSON",
                Path.GetDirectoryName(selectedPath),
                Path.GetFileNameWithoutExtension(selectedPath) + ".decrypted.json",
                "json");
            if (!string.IsNullOrEmpty(exportPath))
            {
                File.WriteAllText(exportPath, prettyJson, new UTF8Encoding(false));
                EditorUtility.RevealInFinder(exportPath);
            }
        }
    }
}
