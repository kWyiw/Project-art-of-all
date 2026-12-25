using System;
using System.IO;

namespace ProjectArtOfAll.Core.Persistence
{
    public enum SaveStoreReadOutcome
    {
        Ok = 0,
        RecoveredFromBackup = 1,
        NotFound = 2,
        Failed = 3
    }

    public delegate bool TryParseSaveBytes<T, TError>(byte[] data, out T value, out TError error);

    /// <summary>
    /// 崩溃安全的原子存档文件存储：
    /// 1) 写入临时文件并强制 Flush(true) 刷盘后再原子替换主存档；
    /// 2) 仅在现有主存档通过校验且需要保留备份时，才将其晋升为 .bak，防止损坏/被篡改的主档污染完好备份；
    /// 3) 终局存盘可关闭 keepBackup 并清理 .bak，防止已完成对局从旧备份幽灵复活；
    /// 4) 读档时主档校验通过直接返回（绝不误退回 .bak），仅当主档缺失或校验失败时尝试从 .bak 恢复。
    /// </summary>
    public static class AtomicSaveFileStore
    {
        public const string BackupExtension = ".bak";
        public const string TempExtension = ".tmp";

        public static string GetBackupFilePath(string primaryFilePath)
        {
            return string.IsNullOrEmpty(primaryFilePath)
                ? string.Empty
                : primaryFilePath + BackupExtension;
        }

        public static string GetTempFilePath(string primaryFilePath)
        {
            return string.IsNullOrEmpty(primaryFilePath)
                ? string.Empty
                : primaryFilePath + TempExtension;
        }

        public static bool TryWriteAtomic(
            string directory,
            string primaryFileName,
            byte[] payload,
            bool keepBackup,
            Func<byte[], bool> canPromoteExistingToBackup,
            out Exception error)
        {
            error = null;
            if (string.IsNullOrEmpty(directory))
            {
                error = new ArgumentException("Save directory must not be empty.", nameof(directory));
                return false;
            }

            if (string.IsNullOrEmpty(primaryFileName))
            {
                error = new ArgumentException("Primary file name must not be empty.", nameof(primaryFileName));
                return false;
            }

            if (payload == null || payload.Length == 0)
            {
                error = new ArgumentException("Save payload must not be empty.", nameof(payload));
                return false;
            }

            string targetPath = Path.Combine(directory, primaryFileName);
            string backupPath = GetBackupFilePath(targetPath);
            string tempPath = GetTempFilePath(targetPath);

            try
            {
                Directory.CreateDirectory(directory);
                WriteBytesFlushed(tempPath, payload);

                if (File.Exists(targetPath))
                {
                    bool shouldPromoteBackup = keepBackup &&
                        (canPromoteExistingToBackup == null ||
                         SafeCheckCanPromote(targetPath, canPromoteExistingToBackup));

                    ReplaceExistingTarget(tempPath, targetPath, backupPath, shouldPromoteBackup);

                    if (!keepBackup)
                    {
                        TryDeleteQuietly(backupPath);
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                    if (!keepBackup)
                    {
                        TryDeleteQuietly(backupPath);
                    }
                }

                return true;
            }
            catch (Exception exception)
            {
                error = exception;
                return false;
            }
            finally
            {
                TryDeleteQuietly(tempPath);
            }
        }

        public static bool TryReadWithBackup<T, TError>(
            string primaryFilePath,
            TryParseSaveBytes<T, TError> parser,
            out T value,
            out SaveStoreReadOutcome outcome,
            out TError primaryError,
            out TError backupError)
        {
            value = default(T);
            primaryError = default(TError);
            backupError = default(TError);

            if (string.IsNullOrEmpty(primaryFilePath) || parser == null)
            {
                outcome = SaveStoreReadOutcome.NotFound;
                return false;
            }

            string backupFilePath = GetBackupFilePath(primaryFilePath);
            bool primaryExists = File.Exists(primaryFilePath);
            bool backupExists = File.Exists(backupFilePath);

            if (!primaryExists && !backupExists)
            {
                outcome = SaveStoreReadOutcome.NotFound;
                return false;
            }

            if (primaryExists)
            {
                if (TryReadBytes(primaryFilePath, out byte[] primaryBytes) &&
                    parser(primaryBytes, out T parsedPrimary, out primaryError))
                {
                    value = parsedPrimary;
                    outcome = SaveStoreReadOutcome.Ok;
                    return true;
                }
            }

            if (backupExists)
            {
                if (TryReadBytes(backupFilePath, out byte[] backupBytes) &&
                    parser(backupBytes, out T parsedBackup, out backupError))
                {
                    value = parsedBackup;
                    outcome = SaveStoreReadOutcome.RecoveredFromBackup;
                    return true;
                }
            }

            outcome = SaveStoreReadOutcome.Failed;
            return false;
        }

        private static void WriteBytesFlushed(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(
                       path,
                       FileMode.Create,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 4096,
                       FileOptions.WriteThrough))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(flushToDisk: true);
            }
        }

        private static void ReplaceExistingTarget(
            string tempPath,
            string targetPath,
            string backupPath,
            bool promoteToBackup)
        {
            try
            {
                File.Replace(
                    tempPath,
                    targetPath,
                    promoteToBackup ? backupPath : null,
                    ignoreMetadataErrors: true);
                return;
            }
            catch (PlatformNotSupportedException)
            {
                // 某些非桌面文件系统不支持 File.Replace，走下方安全回退路径。
            }
            catch (IOException)
            {
                // 例如只读/被短暂占用的旧 .bak，尝试清理旧 .bak 后重试一次，再回退。
                if (promoteToBackup)
                {
                    TryDeleteQuietly(backupPath);
                    try
                    {
                        File.Replace(tempPath, targetPath, backupPath, ignoreMetadataErrors: true);
                        return;
                    }
                    catch (IOException)
                    {
                        // 交由下方回退逻辑处理。
                    }
                }
            }

            if (promoteToBackup)
            {
                string backupTempPath = backupPath + TempExtension;
                try
                {
                    byte[] existingBytes = File.ReadAllBytes(targetPath);
                    WriteBytesFlushed(backupTempPath, existingBytes);
                    TryDeleteQuietly(backupPath);
                    File.Move(backupTempPath, backupPath);
                }
                finally
                {
                    TryDeleteQuietly(backupTempPath);
                }
            }

            File.Delete(targetPath);
            File.Move(tempPath, targetPath);
        }

        private static bool SafeCheckCanPromote(string targetPath, Func<byte[], bool> predicate)
        {
            try
            {
                byte[] existingBytes = File.ReadAllBytes(targetPath);
                return existingBytes.Length > 0 && predicate(existingBytes);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool TryReadBytes(string path, out byte[] data)
        {
            data = null;
            try
            {
                data = File.ReadAllBytes(path);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void TryDeleteQuietly(string path)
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
                // 忽略清理失败，不影响主读写流程。
            }
        }
    }
}
