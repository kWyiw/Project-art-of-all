using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using UnityEngine;

namespace ProjectArtOfAll.Flow
{
    [Serializable]
    public sealed class LobbySeatSaveData
    {
        public int Index;
        public int Kind;
        public int Archetype;
        public int Difficulty;
        public bool Ready;
        public string CharacterId = string.Empty;
    }

    [Serializable]
    public sealed class CpuBrainSaveData
    {
        public int PlayerId;
        public int Archetype;
        public int Difficulty;
        public string RandomState = "0";
    }

    [Serializable]
    public sealed class GameSaveData
    {
        public int Version = GameSaveSystem.CurrentVersion;
        public bool IsFinished;
        public int WinnerPlayerId = -1;
        public string MapId = MapCatalog.SweetRingNewId;
        public int GameMode;
        public int HumanSeat;
        public bool UseFixedSeed;
        public string FixedMatchSeed = "0";
        public float ElapsedSeconds;
        public string SavedAtUtc = string.Empty;
        public List<LobbySeatSaveData> LobbySeats = new List<LobbySeatSaveData>();
        public List<CpuBrainSaveData> CpuBrains = new List<CpuBrainSaveData>();
        public MatchSnapshot Match;
    }

    /// <summary>
    /// 本地单槽位存档系统：
    /// 1) 桌面端打包版存档目录位于游戏数据目录下的 save 文件夹（Windows/Linux 为 *_Data/save，macOS 为 .app/Contents/save）；
    ///    编辑器下保持在工程根目录的 save 文件夹（避免污染 Assets/），移动端或不可写目录自动回退至 persistentDataPath/save；
    /// 2) save 文件夹中只保留 1 份存档文件（save.json）；
    /// 3) 仅保存每回合初始状态（上一回合结束时）及终局结束标记。
    /// </summary>
    public static class GameSaveSystem
    {
        public const int CurrentVersion = 1;
        public const string SaveFolderName = "save";
        public const string SaveFileName = "save.json";

        private static GameSaveData pendingLoadSave;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pendingLoadSave = null;
        }

        public static string DataDirectory
        {
            get
            {
                string dataPath = Application.dataPath;
                return string.IsNullOrEmpty(dataPath)
                    ? Directory.GetCurrentDirectory()
                    : dataPath;
            }
        }

        public static string PackageRootDirectory
        {
            get
            {
                string dataPath = Application.dataPath;
                if (string.IsNullOrEmpty(dataPath))
                {
                    return Directory.GetCurrentDirectory();
                }

                DirectoryInfo parent = Directory.GetParent(dataPath);
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
                if (parent != null &&
                    (string.Equals(parent.Name, "Contents", StringComparison.OrdinalIgnoreCase) ||
                     parent.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)))
                {
                    parent = parent.Parent;
                }
#endif
                return parent != null ? parent.FullName : dataPath;
            }
        }

        public static string SaveDirectoryPath
        {
            get
            {
#if (UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL) && !UNITY_EDITOR
                return Path.Combine(Application.persistentDataPath, SaveFolderName);
#elif UNITY_EDITOR
                return Path.Combine(PackageRootDirectory, SaveFolderName);
#else
                return Path.Combine(DataDirectory, SaveFolderName);
#endif
            }
        }

        public static string SaveFilePath => Path.Combine(SaveDirectoryPath, SaveFileName);

        private static string FallbackSaveDirectoryPath =>
            Path.Combine(Application.persistentDataPath, SaveFolderName);

        private static string FallbackSaveFilePath =>
            Path.Combine(FallbackSaveDirectoryPath, SaveFileName);

        private static string LegacySaveDirectoryPath
        {
            get
            {
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL
                return SaveDirectoryPath;
#else
                return Path.Combine(PackageRootDirectory, SaveFolderName);
#endif
            }
        }

        private static string LegacySaveFilePath =>
            Path.Combine(LegacySaveDirectoryPath, SaveFileName);

        public static bool HasPendingLoad => pendingLoadSave != null;

        public static void ClearPendingLoad()
        {
            pendingLoadSave = null;
        }

        public static bool TryConsumePendingLoad(out GameSaveData saveData)
        {
            saveData = pendingLoadSave;
            pendingLoadSave = null;
            return saveData != null && IsValidMatchSave(saveData);
        }

        public static bool HasResumableSave()
        {
            return TryLoadResumableSave(out _);
        }

        public static bool TryLoadResumableSave(out GameSaveData saveData)
        {
            saveData = null;

            // 先读取主目录（*_Data/save）、回退目录（persistentDataPath/save）与旧版根目录（<root>/save）中的最新有效存档
            // （含已通关存档），防止主目录写完通关档后其他位置的旧未通关档幽灵复活。
            string[] candidatePaths =
            {
                SaveFilePath,
                FallbackSaveFilePath,
                LegacySaveFilePath
            };

            GameSaveData latest = null;
            DateTime latestUtc = DateTime.MinValue;
            for (int index = 0; index < candidatePaths.Length; index++)
            {
                string path = candidatePaths[index];
                if (string.IsNullOrEmpty(path) || HasEarlierDuplicatePath(candidatePaths, index))
                {
                    continue;
                }

                GameSaveData candidate = TryReadValidSaveFrom(path, out DateTime candidateUtc);
                if (candidate == null)
                {
                    continue;
                }

                if (latest == null || candidateUtc > latestUtc)
                {
                    latest = candidate;
                    latestUtc = candidateUtc;
                }
            }

            if (!IsResumable(latest))
            {
                return false;
            }

            saveData = latest;
            return true;
        }

        private static bool HasEarlierDuplicatePath(string[] paths, int currentIndex)
        {
            string current = paths[currentIndex];
            for (int index = 0; index < currentIndex; index++)
            {
                if (string.Equals(paths[index], current, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static GameSaveData TryReadValidSaveFrom(string path, out DateTime savedUtc)
        {
            savedUtc = DateTime.MinValue;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return null;
                }

                GameSaveData parsed = JsonUtility.FromJson<GameSaveData>(json);
                if (!IsValidMatchSave(parsed))
                {
                    return null;
                }

                if (!DateTime.TryParse(
                        parsed.SavedAtUtc,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out savedUtc))
                {
                    savedUtc = File.GetLastWriteTimeUtc(path);
                }

                return parsed;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Save] Failed to read save file '" + path + "': " + exception.Message);
                return null;
            }
        }

        public static void PrepareResume(GameSaveData saveData)
        {
            if (!IsResumable(saveData))
            {
                throw new InvalidOperationException("Save data is missing or already finished.");
            }

            pendingLoadSave = saveData;
            GameMode mode = Enum.IsDefined(typeof(GameMode), saveData.GameMode)
                ? (GameMode)saveData.GameMode
                : GameMode.Normal;
            List<LobbySeatSaveData> seatsToRestore = saveData.LobbySeats;
            if (seatsToRestore == null || seatsToRestore.Count != LobbyState.SeatCount)
            {
                seatsToRestore = new List<LobbySeatSaveData>(LobbyState.SeatCount);
                int humanSeat = saveData.HumanSeat >= 0 && saveData.HumanSeat < LobbyState.SeatCount
                    ? saveData.HumanSeat
                    : 0;
                for (int index = 0; index < LobbyState.SeatCount; index++)
                {
                    seatsToRestore.Add(new LobbySeatSaveData
                    {
                        Kind = index == humanSeat ? (int)LobbySeatKind.LocalHuman : (int)LobbySeatKind.Cpu,
                        CharacterId = saveData.Match.Players[index].CharacterId ?? string.Empty,
                        Ready = true
                    });
                }
            }

            GameSession.RestoreForResume(mode, saveData.MapId, seatsToRestore);
        }

        public static bool SaveMatch(GameSaveData saveData)
        {
            if (saveData == null || saveData.Match == null)
            {
                return false;
            }

            saveData.Version = CurrentVersion;
            saveData.SavedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);

            string json = JsonUtility.ToJson(saveData, true);
            string primaryDir = SaveDirectoryPath;
            string fallbackDir = FallbackSaveDirectoryPath;
            string legacyDir = LegacySaveDirectoryPath;
            bool distinctFallback = !string.Equals(primaryDir, fallbackDir, StringComparison.OrdinalIgnoreCase);
            bool distinctLegacyFromPrimary = !string.Equals(primaryDir, legacyDir, StringComparison.OrdinalIgnoreCase);
            bool distinctLegacyFromFallback = !string.Equals(fallbackDir, legacyDir, StringComparison.OrdinalIgnoreCase);

            if (TryWriteSaveToDirectory(primaryDir, json, out Exception primaryError))
            {
                if (distinctFallback)
                {
                    TryDeleteStaleFile(FallbackSaveFilePath);
                }

                if (distinctLegacyFromPrimary && distinctLegacyFromFallback)
                {
                    TryCleanupLegacySave(legacyDir, LegacySaveFilePath);
                }

                return true;
            }

            // 安装目录无写权限（如 Windows Program Files / macOS App Translocation）时自动回退至用户数据目录，防止静默丢档。
            if (distinctFallback &&
                TryWriteSaveToDirectory(fallbackDir, json, out Exception fallbackError))
            {
                if (distinctLegacyFromPrimary && distinctLegacyFromFallback)
                {
                    TryCleanupLegacySave(legacyDir, LegacySaveFilePath);
                }

                Debug.LogWarning(
                    "[Save] Primary save directory not writable (" + primaryError.Message +
                    "); saved to fallback path: " + fallbackDir);
                return true;
            }

            Debug.LogError("[Save] Failed to write save file: " + primaryError.Message);
            return false;
        }

        private static void TryDeleteStaleFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception)
            {
                // 忽略旧档清理失败，读档侧仍会按时间戳优先取主目录最新存档。
            }
        }

        private static void TryCleanupLegacySave(string legacyDir, string legacyFilePath)
        {
            TryDeleteStaleFile(legacyFilePath);
            try
            {
                if (!string.IsNullOrEmpty(legacyDir) &&
                    Directory.Exists(legacyDir) &&
                    Directory.GetFileSystemEntries(legacyDir).Length == 0)
                {
                    Directory.Delete(legacyDir, false);
                }
            }
            catch (Exception)
            {
                // 忽略旧空目录清理失败。
            }
        }

        private static bool TryWriteSaveToDirectory(string dir, string json, out Exception error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(dir);
                string targetPath = Path.Combine(dir, SaveFileName);
                string tempPath = targetPath + ".tmp";
                File.WriteAllText(tempPath, json);
                File.Copy(tempPath, targetPath, overwrite: true);
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }

                CleanupExtraFiles(dir, SaveFileName);
                return true;
            }
            catch (Exception exception)
            {
                error = exception;
                return false;
            }
        }

        private static void CleanupExtraFiles(string directory, string keepFileName)
        {
            try
            {
                string[] files = Directory.GetFiles(directory);
                for (int index = 0; index < files.Length; index++)
                {
                    string file = files[index];
                    string name = Path.GetFileName(file);
                    if (!string.Equals(name, keepFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[Save] Cleanup extra files skipped: " + exception.Message);
            }
        }

        private static bool IsResumable(GameSaveData saveData)
        {
            if (!IsValidMatchSave(saveData))
            {
                return false;
            }

            if (saveData.IsFinished ||
                saveData.WinnerPlayerId >= 0 ||
                saveData.Match.WinnerPlayerId >= 0 ||
                saveData.Match.Phase == (int)MatchPhase.Finished)
            {
                return false;
            }

            return true;
        }

        private static bool IsValidMatchSave(GameSaveData saveData)
        {
            if (saveData == null ||
                saveData.Version != CurrentVersion ||
                saveData.Match == null ||
                string.IsNullOrEmpty(saveData.MapId) ||
                MapCatalog.Get(saveData.MapId) == null)
            {
                return false;
            }

            MatchSnapshot match = saveData.Match;
            if (match.Players == null ||
                match.Players.Count != 4 ||
                !Enum.IsDefined(typeof(MatchPhase), match.Phase) ||
                !TryParseUInt64(match.Seed) ||
                !TryParseUInt64(match.RandomState) ||
                !TryParseUInt64(match.ShopRandomState) ||
                !TryParseUInt64(match.RewardRandomState) ||
                !TryParseUInt64(match.CombatRandomState) ||
                !TryParseUInt64(match.EventRandomState) ||
                !TryParseUInt64(match.MonsterRandomState))
            {
                return false;
            }

            for (int playerIndex = 0; playerIndex < match.Players.Count; playerIndex++)
            {
                MatchPlayerSnapshot player = match.Players[playerIndex];
                if (player == null ||
                    player.Id != playerIndex ||
                    !AreSlotsValid(player.BagSlots) ||
                    !AreSlotsValid(player.BattleSlots))
                {
                    return false;
                }
            }

            if (saveData.LobbySeats != null && saveData.LobbySeats.Count != 0)
            {
                if (saveData.LobbySeats.Count != LobbyState.SeatCount)
                {
                    return false;
                }

                bool hasAnyOccupied = false;
                for (int index = 0; index < saveData.LobbySeats.Count; index++)
                {
                    LobbySeatSaveData seat = saveData.LobbySeats[index];
                    if (seat == null || !Enum.IsDefined(typeof(LobbySeatKind), seat.Kind))
                    {
                        return false;
                    }

                    if (seat.Kind != (int)LobbySeatKind.Empty)
                    {
                        hasAnyOccupied = true;
                    }
                }

                if (!hasAnyOccupied)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AreSlotsValid(List<CardSlotSnapshot> slots)
        {
            if (slots == null)
            {
                return true;
            }

            for (int index = 0; index < slots.Count; index++)
            {
                CardSlotSnapshot slot = slots[index];
                if (slot == null ||
                    slot.Column < 0 ||
                    slot.Uid < 0 ||
                    string.IsNullOrEmpty(slot.CardId) ||
                    !CardDatabase.Instance.TryGet(slot.CardId, out _))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryParseUInt64(string text)
        {
            return !string.IsNullOrEmpty(text) &&
                   ulong.TryParse(
                       text,
                       NumberStyles.Integer,
                       CultureInfo.InvariantCulture,
                       out _);
        }
    }
}
