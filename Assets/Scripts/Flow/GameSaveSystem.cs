using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ProjectArtOfAll.Core.Cards;
using ProjectArtOfAll.Core.Match;
using ProjectArtOfAll.Core.Persistence;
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

    public enum SaveLoadStatus
    {
        None = 0,
        Ok = 1,
        RecoveredFromBackup = 2,
        NotFound = 3,
        Finished = 4,
        TamperedOrCorrupted = 5,
        InvalidFormat = 6,
        UnsupportedVersion = 7,
        InvalidData = 8
    }

    /// <summary>
    /// 本地单槽位存档系统：
    /// 1) 打包版统一存于 Application.persistentDataPath/save，并强制使用 AES-256-CBC + HMAC-SHA256 加密容器（save.dat），
    ///    拒绝读取任何明文 save.json 以彻底杜绝降级绕过；
    /// 2) Unity Editor 下仍存于工程根目录 save/save.json（明文缩进 JSON），方便开发与排查；
    /// 3) 全环境统一走原子替换写入并维护 1 份 .bak 校验备份，主档断电损坏或被篡改时自动安全回退；
    ///    终局存档落盘后会清理 .bak，防止已完成对局从旧备份幽灵复活；
    /// 4) 仅保存每回合初始状态（上一回合结束时）及终局结束标记。
    /// </summary>
    public static class GameSaveSystem
    {
        public const int CurrentVersion = 1;
        public const string SaveFolderName = "save";
        public const string PlaintextSaveFileName = "save.json";
        public const string EncryptedSaveFileName = "save.dat";

#if UNITY_EDITOR
        public const bool UseEncryptedContainer = false;
        public const string SaveFileName = PlaintextSaveFileName;
#else
        public const bool UseEncryptedContainer = true;
        public const string SaveFileName = EncryptedSaveFileName;
#endif

        private static readonly UTF8Encoding Utf8Strict = new UTF8Encoding(false, true);

        private static GameSaveData pendingLoadSave;
        private static SaveLoadStatus lastLoadStatus = SaveLoadStatus.None;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pendingLoadSave = null;
            lastLoadStatus = SaveLoadStatus.None;
        }

        public static SaveLoadStatus LastLoadStatus => lastLoadStatus;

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
#if UNITY_EDITOR
                return Path.Combine(PackageRootDirectory, SaveFolderName);
#else
                return Path.Combine(Application.persistentDataPath, SaveFolderName);
#endif
            }
        }

        public static string SaveFilePath => Path.Combine(SaveDirectoryPath, SaveFileName);

        public static string BackupSaveFilePath => AtomicSaveFileStore.GetBackupFilePath(SaveFilePath);

        public static bool HasPendingLoad => pendingLoadSave != null;

        public static void ClearPendingLoad()
        {
            pendingLoadSave = null;
        }

        public static bool TryConsumePendingLoad(out GameSaveData saveData)
        {
            saveData = pendingLoadSave;
            pendingLoadSave = null;
            return saveData != null && IsValidMatchSave(saveData, out _);
        }

        public static bool HasResumableSave()
        {
            return TryLoadResumableSave(out _, out _);
        }

        public static bool TryLoadResumableSave(out GameSaveData saveData)
        {
            return TryLoadResumableSave(out saveData, out _);
        }

        public static bool TryLoadResumableSave(out GameSaveData saveData, out SaveLoadStatus status)
        {
            saveData = null;

            bool loaded = AtomicSaveFileStore.TryReadWithBackup<GameSaveData, SaveLoadStatus>(
                SaveFilePath,
                TryParseRuntimeSaveBytes,
                out GameSaveData candidate,
                out SaveStoreReadOutcome outcome,
                out SaveLoadStatus primaryError,
                out SaveLoadStatus backupError);

            if (!loaded)
            {
                if (outcome == SaveStoreReadOutcome.NotFound)
                {
                    status = SaveLoadStatus.NotFound;
                    lastLoadStatus = status;
                    return false;
                }

                status = primaryError != SaveLoadStatus.None
                    ? primaryError
                    : (backupError != SaveLoadStatus.None ? backupError : SaveLoadStatus.TamperedOrCorrupted);
                lastLoadStatus = status;
                Debug.LogWarning(
                    "[Save] Rejected save file '" + SaveFilePath + "' (status=" + status + ").");
                return false;
            }

            if (outcome == SaveStoreReadOutcome.RecoveredFromBackup)
            {
                Debug.LogWarning(
                    "[Save] Primary save '" + SaveFilePath + "' failed (" + primaryError +
                    "); recovered verified save from backup '" + BackupSaveFilePath + "'.");
            }

            if (IsFinishedSave(candidate))
            {
                status = SaveLoadStatus.Finished;
                lastLoadStatus = status;
                return false;
            }

            saveData = candidate;
            status = outcome == SaveStoreReadOutcome.RecoveredFromBackup
                ? SaveLoadStatus.RecoveredFromBackup
                : SaveLoadStatus.Ok;
            lastLoadStatus = status;
            return true;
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

            byte[] payload;
            try
            {
                payload = SerializeRuntimeBytes(saveData, UseEncryptedContainer);
            }
            catch (Exception exception)
            {
                Debug.LogError("[Save] Failed to serialize save file: " + exception.Message);
                return false;
            }

            bool isFinished = IsFinishedSave(saveData);
            bool written = AtomicSaveFileStore.TryWriteAtomic(
                SaveDirectoryPath,
                SaveFileName,
                payload,
                keepBackup: !isFinished,
                canPromoteExistingToBackup: CanPromoteExistingPrimaryToBackup,
                out Exception writeError);

            if (!written)
            {
                Debug.LogError(
                    "[Save] Failed to write save file '" + SaveFilePath + "': " +
                    (writeError != null ? writeError.Message : "Unknown I/O error"));
                return false;
            }

            return true;
        }

        /// <summary>供编辑器调试工具解密并校验发包版加密存档（save.dat）。</summary>
        public static bool TryDecodeEncryptedContainer(
            byte[] encryptedBytes,
            out string json,
            out GameSaveData saveData,
            out SaveLoadStatus status,
            out string validationReason)
        {
            json = null;
            saveData = null;
            validationReason = null;

            SaveDecodeStatus decodeStatus = SaveContainerCodec.TryDecode(encryptedBytes, out json);
            if (decodeStatus != SaveDecodeStatus.Ok)
            {
                status = MapDecodeStatus(decodeStatus);
                validationReason = "Container decode failed: " + decodeStatus;
                return false;
            }

            if (!TryDeserializeAndValidateJson(json, out saveData, out status, out validationReason))
            {
                return false;
            }

            status = IsFinishedSave(saveData) ? SaveLoadStatus.Finished : SaveLoadStatus.Ok;
            return true;
        }

        /// <summary>供编辑器调试工具校验并封装 JSON 为发包版加密存档字节。</summary>
        public static bool TryEncodeJsonToEncryptedContainer(
            string json,
            out byte[] encryptedBytes,
            out SaveLoadStatus status,
            out string validationReason)
        {
            encryptedBytes = null;
            if (!TryDeserializeAndValidateJson(json, out GameSaveData parsed, out status, out validationReason))
            {
                return false;
            }

            try
            {
                string compactJson = JsonUtility.ToJson(parsed, prettyPrint: false);
                encryptedBytes = SaveContainerCodec.Encode(compactJson, compress: true);
                status = SaveLoadStatus.Ok;
                return true;
            }
            catch (Exception exception)
            {
                status = SaveLoadStatus.InvalidData;
                validationReason = exception.Message;
                return false;
            }
        }

        private static byte[] SerializeRuntimeBytes(GameSaveData saveData, bool encrypted)
        {
            if (encrypted)
            {
                string compactJson = JsonUtility.ToJson(saveData, prettyPrint: false);
                return SaveContainerCodec.Encode(compactJson, compress: true);
            }

            string prettyJson = JsonUtility.ToJson(saveData, prettyPrint: true);
            return Utf8Strict.GetBytes(prettyJson);
        }

        private static bool CanPromoteExistingPrimaryToBackup(byte[] existingBytes)
        {
            return TryParseRuntimeSaveBytes(existingBytes, out _, out _);
        }

        private static bool TryParseRuntimeSaveBytes(
            byte[] data,
            out GameSaveData saveData,
            out SaveLoadStatus error)
        {
            saveData = null;
            error = SaveLoadStatus.None;

            if (data == null || data.Length == 0)
            {
                error = SaveLoadStatus.TamperedOrCorrupted;
                return false;
            }

            string json;
#if !UNITY_EDITOR
            SaveDecodeStatus decodeStatus = SaveContainerCodec.TryDecode(data, out json);
            if (decodeStatus != SaveDecodeStatus.Ok)
            {
                error = MapDecodeStatus(decodeStatus);
                return false;
            }
#else
            if (SaveContainerCodec.LooksLikeContainer(data))
            {
                error = SaveLoadStatus.InvalidFormat;
                return false;
            }

            try
            {
                // 允许编辑器下手动用记事本保存带 UTF-8 BOM 的 save.json。
                int offset = data.Length >= 3 &&
                             data[0] == 0xEF &&
                             data[1] == 0xBB &&
                             data[2] == 0xBF
                    ? 3
                    : 0;
                json = Utf8Strict.GetString(data, offset, data.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                error = SaveLoadStatus.TamperedOrCorrupted;
                return false;
            }
#endif

            if (!TryDeserializeAndValidateJson(json, out saveData, out error, out string reason))
            {
                if (!string.IsNullOrEmpty(reason))
                {
                    Debug.LogWarning("[Save] Save validation failed: " + reason);
                }

                return false;
            }

            error = SaveLoadStatus.Ok;
            return true;
        }

        private static bool TryDeserializeAndValidateJson(
            string json,
            out GameSaveData saveData,
            out SaveLoadStatus error,
            out string failureReason)
        {
            saveData = null;
            failureReason = null;
            error = SaveLoadStatus.None;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = SaveLoadStatus.TamperedOrCorrupted;
                failureReason = "JSON content is empty.";
                return false;
            }

            try
            {
                saveData = JsonUtility.FromJson<GameSaveData>(json);
            }
            catch (Exception exception)
            {
                saveData = null;
                error = SaveLoadStatus.TamperedOrCorrupted;
                failureReason = "JSON parse error: " + exception.Message;
                return false;
            }

            if (saveData == null)
            {
                error = SaveLoadStatus.InvalidData;
                failureReason = "Deserialized save object is null.";
                return false;
            }

            if (saveData.Version != CurrentVersion)
            {
                saveData = null;
                error = SaveLoadStatus.UnsupportedVersion;
                failureReason = "Unsupported save schema version.";
                return false;
            }

            if (!IsValidMatchSave(saveData, out failureReason))
            {
                saveData = null;
                error = SaveLoadStatus.InvalidData;
                return false;
            }

            error = SaveLoadStatus.Ok;
            return true;
        }

        private static SaveLoadStatus MapDecodeStatus(SaveDecodeStatus status)
        {
            switch (status)
            {
                case SaveDecodeStatus.Ok:
                    return SaveLoadStatus.Ok;
                case SaveDecodeStatus.InvalidFormat:
                    return SaveLoadStatus.InvalidFormat;
                case SaveDecodeStatus.UnsupportedVersion:
                    return SaveLoadStatus.UnsupportedVersion;
                default:
                    return SaveLoadStatus.TamperedOrCorrupted;
            }
        }

        private static bool IsFinishedSave(GameSaveData saveData)
        {
            return saveData == null ||
                   saveData.IsFinished ||
                   saveData.WinnerPlayerId >= 0 ||
                   saveData.Match == null ||
                   saveData.Match.WinnerPlayerId >= 0 ||
                   saveData.Match.Phase == (int)MatchPhase.Finished;
        }

        private static bool IsResumable(GameSaveData saveData)
        {
            return IsValidMatchSave(saveData, out _) && !IsFinishedSave(saveData);
        }

        private static bool IsValidMatchSave(GameSaveData saveData, out string failureReason)
        {
            failureReason = null;
            if (saveData == null)
            {
                failureReason = "Save data is null.";
                return false;
            }

            if (saveData.Version != CurrentVersion)
            {
                failureReason = "Save version mismatch.";
                return false;
            }

            if (string.IsNullOrEmpty(saveData.MapId) || MapCatalog.Get(saveData.MapId) == null)
            {
                failureReason = "Unknown MapId.";
                return false;
            }

            if (!Enum.IsDefined(typeof(GameMode), saveData.GameMode))
            {
                failureReason = "Undefined GameMode.";
                return false;
            }

            if (saveData.HumanSeat < -1 || saveData.HumanSeat >= LobbyState.SeatCount)
            {
                failureReason = "HumanSeat out of range.";
                return false;
            }

            if (float.IsNaN(saveData.ElapsedSeconds) ||
                float.IsInfinity(saveData.ElapsedSeconds) ||
                saveData.ElapsedSeconds < 0f)
            {
                failureReason = "ElapsedSeconds is invalid.";
                return false;
            }

            if (!string.IsNullOrEmpty(saveData.FixedMatchSeed) && !TryParseUInt64(saveData.FixedMatchSeed))
            {
                failureReason = "FixedMatchSeed is not a valid UInt64.";
                return false;
            }

            if (!MatchSnapshotValidator.IsValid(saveData.Match, CardDatabase.Instance, out failureReason))
            {
                return false;
            }

            if (saveData.LobbySeats != null && saveData.LobbySeats.Count != 0)
            {
                if (saveData.LobbySeats.Count != LobbyState.SeatCount)
                {
                    failureReason = "LobbySeats count must be 4.";
                    return false;
                }

                bool hasAnyOccupied = false;
                for (int index = 0; index < saveData.LobbySeats.Count; index++)
                {
                    LobbySeatSaveData seat = saveData.LobbySeats[index];
                    if (seat == null ||
                        !Enum.IsDefined(typeof(LobbySeatKind), seat.Kind) ||
                        !Enum.IsDefined(typeof(CpuArchetype), seat.Archetype) ||
                        !Enum.IsDefined(typeof(CpuDifficulty), seat.Difficulty))
                    {
                        failureReason = "LobbySeat entry contains invalid enum or null value.";
                        return false;
                    }

                    if (seat.Kind != (int)LobbySeatKind.Empty)
                    {
                        hasAnyOccupied = true;
                    }
                }

                if (!hasAnyOccupied)
                {
                    failureReason = "LobbySeats has no occupied seats.";
                    return false;
                }
            }

            if (saveData.CpuBrains != null)
            {
                for (int index = 0; index < saveData.CpuBrains.Count; index++)
                {
                    CpuBrainSaveData brain = saveData.CpuBrains[index];
                    if (brain == null ||
                        brain.PlayerId < 0 ||
                        brain.PlayerId >= LobbyState.SeatCount ||
                        !Enum.IsDefined(typeof(CpuArchetype), brain.Archetype) ||
                        !Enum.IsDefined(typeof(CpuDifficulty), brain.Difficulty) ||
                        !TryParseUInt64(brain.RandomState))
                    {
                        failureReason = "CpuBrain entry is invalid.";
                        return false;
                    }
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
