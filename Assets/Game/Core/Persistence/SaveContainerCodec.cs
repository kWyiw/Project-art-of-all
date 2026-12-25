using System;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ProjectArtOfAll.Core.Persistence
{
    public enum SaveDecodeStatus
    {
        Ok = 0,
        EmptyData = 1,
        InvalidFormat = 2,
        UnsupportedVersion = 3,
        TamperedOrCorrupted = 4
    }

    /// <summary>
    /// 存档加密二进制容器编解码器（Encrypt-then-MAC）：
    /// [Magic "PASV" 4B][Version 1B][Flags 1B][Reserved 2B][Random IV 16B][AES-256-CBC Ciphertext][HMAC-SHA256 32B]
    /// 仅在校验完整头部与密文的 HMAC-SHA256 后才执行解密与解压，杜绝篡改与明文降级。
    /// </summary>
    public static class SaveContainerCodec
    {
        public const byte CurrentContainerVersion = 1;
        public const int MaxContainerBytes = 2 * 1024 * 1024;
        public const int MaxDecompressedBytes = 4 * 1024 * 1024;

        private const int MagicLength = 4;
        private const int VersionOffset = 4;
        private const int FlagsOffset = 5;
        private const int ReservedOffset = 6;
        private const int IvOffset = 8;
        private const int IvLength = 16;
        private const int HeaderLength = IvOffset + IvLength; // 24 bytes
        private const int AesBlockSize = 16;
        private const int MacLength = 32;
        private const byte FlagGZipCompressed = 0x01;

        private static readonly byte[] MagicBytes = { 0x50, 0x41, 0x53, 0x56 }; // "PASV"
        private static readonly UTF8Encoding Utf8Strict = new UTF8Encoding(false, true);

        // 将密钥种子拆散并经位移/异或还原后再域分离派生，避免二进制中出现单一明文密钥串。
        private static readonly uint[] SeedSegmentA = { 0x6A4F91C3U, 0xB82E5D71U, 0x39C1A48FU, 0xD573602AU };
        private static readonly uint[] SeedSegmentB = { 0x4E81C39DU, 0x91B62F44U, 0xF20D7E5BU, 0x18A49C67U };
        private static readonly byte[] EncryptionDomain =
        {
            0x70, 0x61, 0x6F, 0x61, 0x2E, 0x73, 0x61, 0x76, 0x65, 0x2E, 0x61, 0x65, 0x73, 0x2E, 0x76, 0x31
        };
        private static readonly byte[] AuthenticationDomain =
        {
            0x70, 0x61, 0x6F, 0x61, 0x2E, 0x73, 0x61, 0x76, 0x65, 0x2E, 0x6D, 0x61, 0x63, 0x2E, 0x76, 0x31
        };

        private static readonly byte[] EncryptionKey = DeriveSubKey(EncryptionDomain);
        private static readonly byte[] AuthenticationKey = DeriveSubKey(AuthenticationDomain);

        public static bool LooksLikeContainer(byte[] data)
        {
            if (data == null || data.Length < MagicLength)
            {
                return false;
            }

            return data[0] == MagicBytes[0] &&
                   data[1] == MagicBytes[1] &&
                   data[2] == MagicBytes[2] &&
                   data[3] == MagicBytes[3];
        }

        public static byte[] Encode(string jsonPayload, bool compress = true)
        {
            if (string.IsNullOrEmpty(jsonPayload))
            {
                throw new ArgumentException("Save JSON payload must not be empty.", nameof(jsonPayload));
            }

            byte[] rawUtf8 = Utf8Strict.GetBytes(jsonPayload);
            if (rawUtf8.Length > MaxDecompressedBytes)
            {
                throw new InvalidOperationException("Save payload exceeds maximum allowed size.");
            }

            byte[] plainPayload = compress ? CompressGZip(rawUtf8) : rawUtf8;
            byte flags = compress ? FlagGZipCompressed : (byte)0x00;

            byte[] iv = new byte[IvLength];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(iv);
            }

            byte[] ciphertext;
            using (Aes aes = Aes.Create())
            {
                if (aes == null)
                {
                    throw new InvalidOperationException("AES provider is unavailable on this platform.");
                }

                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = EncryptionKey;
                aes.IV = iv;

                using (MemoryStream cipherStream = new MemoryStream())
                {
                    using (ICryptoTransform encryptor = aes.CreateEncryptor())
                    using (CryptoStream cryptoStream = new CryptoStream(cipherStream, encryptor, CryptoStreamMode.Write))
                    {
                        cryptoStream.Write(plainPayload, 0, plainPayload.Length);
                        cryptoStream.FlushFinalBlock();
                    }

                    ciphertext = cipherStream.ToArray();
                }
            }

            int macOffset = HeaderLength + ciphertext.Length;
            int totalLength = macOffset + MacLength;
            if (totalLength > MaxContainerBytes)
            {
                throw new InvalidOperationException("Encrypted save container exceeds maximum allowed size.");
            }

            byte[] container = new byte[totalLength];
            Buffer.BlockCopy(MagicBytes, 0, container, 0, MagicLength);
            container[VersionOffset] = CurrentContainerVersion;
            container[FlagsOffset] = flags;
            container[ReservedOffset] = 0x00;
            container[ReservedOffset + 1] = 0x00;
            Buffer.BlockCopy(iv, 0, container, IvOffset, IvLength);
            Buffer.BlockCopy(ciphertext, 0, container, HeaderLength, ciphertext.Length);

            using (HMACSHA256 hmac = new HMACSHA256(AuthenticationKey))
            {
                byte[] tag = hmac.ComputeHash(container, 0, macOffset);
                Buffer.BlockCopy(tag, 0, container, macOffset, MacLength);
            }

            return container;
        }

        public static SaveDecodeStatus TryDecode(byte[] containerBytes, out string jsonPayload)
        {
            jsonPayload = null;
            if (containerBytes == null || containerBytes.Length == 0)
            {
                return SaveDecodeStatus.EmptyData;
            }

            if (containerBytes.Length > MaxContainerBytes)
            {
                return SaveDecodeStatus.TamperedOrCorrupted;
            }

            if (!LooksLikeContainer(containerBytes))
            {
                return SaveDecodeStatus.InvalidFormat;
            }

            if (containerBytes.Length < HeaderLength + AesBlockSize + MacLength)
            {
                return SaveDecodeStatus.InvalidFormat;
            }

            byte version = containerBytes[VersionOffset];
            if (version != CurrentContainerVersion)
            {
                return SaveDecodeStatus.UnsupportedVersion;
            }

            byte flags = containerBytes[FlagsOffset];
            if ((flags & ~FlagGZipCompressed) != 0)
            {
                return SaveDecodeStatus.InvalidFormat;
            }

            if (containerBytes[ReservedOffset] != 0x00 || containerBytes[ReservedOffset + 1] != 0x00)
            {
                return SaveDecodeStatus.InvalidFormat;
            }

            int macOffset = containerBytes.Length - MacLength;
            int cipherLength = macOffset - HeaderLength;
            if (cipherLength < AesBlockSize || (cipherLength % AesBlockSize) != 0)
            {
                return SaveDecodeStatus.InvalidFormat;
            }

            // 先验 HMAC（覆盖完整头部、IV 与密文），失败则立即拒绝，绝不进入解密。
            byte[] expectedMac;
            using (HMACSHA256 hmac = new HMACSHA256(AuthenticationKey))
            {
                expectedMac = hmac.ComputeHash(containerBytes, 0, macOffset);
            }

            if (!FixedTimeEquals(containerBytes, macOffset, expectedMac, 0, MacLength))
            {
                return SaveDecodeStatus.TamperedOrCorrupted;
            }

            byte[] iv = new byte[IvLength];
            Buffer.BlockCopy(containerBytes, IvOffset, iv, 0, IvLength);

            byte[] decrypted;
            try
            {
                using (Aes aes = Aes.Create())
                {
                    if (aes == null)
                    {
                        return SaveDecodeStatus.TamperedOrCorrupted;
                    }

                    aes.KeySize = 256;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = EncryptionKey;
                    aes.IV = iv;

                    using (MemoryStream inputStream = new MemoryStream(containerBytes, HeaderLength, cipherLength, writable: false))
                    using (ICryptoTransform decryptor = aes.CreateDecryptor())
                    using (CryptoStream cryptoStream = new CryptoStream(inputStream, decryptor, CryptoStreamMode.Read))
                    using (MemoryStream outputStream = new MemoryStream())
                    {
                        if (!TryCopyBounded(cryptoStream, outputStream, MaxDecompressedBytes))
                        {
                            return SaveDecodeStatus.TamperedOrCorrupted;
                        }

                        decrypted = outputStream.ToArray();
                    }
                }
            }
            catch (CryptographicException)
            {
                return SaveDecodeStatus.TamperedOrCorrupted;
            }
            catch (IOException)
            {
                return SaveDecodeStatus.TamperedOrCorrupted;
            }

            byte[] utf8Bytes;
            if ((flags & FlagGZipCompressed) != 0)
            {
                if (!TryDecompressGZipBounded(decrypted, MaxDecompressedBytes, out utf8Bytes))
                {
                    return SaveDecodeStatus.TamperedOrCorrupted;
                }
            }
            else
            {
                utf8Bytes = decrypted;
            }

            try
            {
                string decoded = Utf8Strict.GetString(utf8Bytes);
                if (string.IsNullOrWhiteSpace(decoded))
                {
                    return SaveDecodeStatus.TamperedOrCorrupted;
                }

                jsonPayload = decoded;
                return SaveDecodeStatus.Ok;
            }
            catch (DecoderFallbackException)
            {
                return SaveDecodeStatus.TamperedOrCorrupted;
            }
        }

        private static byte[] CompressGZip(byte[] raw)
        {
            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
                {
                    gzip.Write(raw, 0, raw.Length);
                }

                return output.ToArray();
            }
        }

        private static bool TryDecompressGZipBounded(byte[] compressed, int maxBytes, out byte[] decompressed)
        {
            decompressed = null;
            try
            {
                using (MemoryStream input = new MemoryStream(compressed, writable: false))
                using (GZipStream gzip = new GZipStream(input, CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream())
                {
                    if (!TryCopyBounded(gzip, output, maxBytes))
                    {
                        return false;
                    }

                    decompressed = output.ToArray();
                    return true;
                }
            }
            catch (InvalidDataException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static bool TryCopyBounded(Stream source, Stream destination, int maxBytes)
        {
            byte[] buffer = new byte[4096];
            int total = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    return false;
                }

                destination.Write(buffer, 0, read);
            }

            return true;
        }

        private static bool FixedTimeEquals(
            byte[] left,
            int leftOffset,
            byte[] right,
            int rightOffset,
            int length)
        {
            if (left == null || right == null ||
                leftOffset < 0 || rightOffset < 0 ||
                length <= 0 ||
                leftOffset + length > left.Length ||
                rightOffset + length > right.Length)
            {
                return false;
            }

            int diff = 0;
            for (int index = 0; index < length; index++)
            {
                diff |= left[leftOffset + index] ^ right[rightOffset + index];
            }

            return diff == 0;
        }

        private static byte[] DeriveSubKey(byte[] domain)
        {
            byte[] rootMaterial = BuildRootMaterial();
            byte[] combined = new byte[rootMaterial.Length + domain.Length];
            Buffer.BlockCopy(rootMaterial, 0, combined, 0, rootMaterial.Length);
            Buffer.BlockCopy(domain, 0, combined, rootMaterial.Length, domain.Length);

            using (SHA256 sha = SHA256.Create())
            {
                return sha.ComputeHash(combined);
            }
        }

        private static byte[] BuildRootMaterial()
        {
            byte[] root = new byte[32];
            uint salt = 0x9E3779B9U;
            for (int i = 0; i < 4; i++)
            {
                uint a = RotateLeft(SeedSegmentA[i] ^ (salt * (uint)(i + 1)), 5 + i * 3);
                uint b = RotateLeft(SeedSegmentB[i] ^ 0xA5A55A5AU, 11 + i * 2);
                uint mixed0 = a ^ (b * 0x45D9F3BU);
                uint mixed1 = RotateLeft(b + a, 13) ^ 0x27D4EB2DU;
                WriteUInt32BigEndian(root, i * 8, mixed0);
                WriteUInt32BigEndian(root, i * 8 + 4, mixed1);
            }

            return root;
        }

        private static uint RotateLeft(uint value, int shift)
        {
            int s = shift & 31;
            return (value << s) | (value >> (32 - s));
        }

        private static void WriteUInt32BigEndian(byte[] target, int offset, uint value)
        {
            target[offset] = (byte)(value >> 24);
            target[offset + 1] = (byte)(value >> 16);
            target[offset + 2] = (byte)(value >> 8);
            target[offset + 3] = (byte)value;
        }
    }
}
