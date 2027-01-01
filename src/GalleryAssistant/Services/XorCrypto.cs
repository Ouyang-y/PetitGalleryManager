using System;
using System.IO;
using System.Text;

namespace GalleryAssistant.Services
{
    public sealed class DecodedImageFormat
    {
        public string Extension { get; set; }
        public string Name { get; set; }
        public bool IsComplete { get; set; }
    }

    public static class XorCrypto
    {
        public static bool TryParseUid(string text, out uint uid)
        {
            uid = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            return uint.TryParse(text.Trim(), out uid) && uid > 0;
        }

        public static byte[] GetKey(uint uid)
        {
            // Four-byte little-endian UID, exactly as used by the game/reference tool.
            return new[]
            {
                (byte)(uid & 0xFF),
                (byte)((uid >> 8) & 0xFF),
                (byte)((uid >> 16) & 0xFF),
                (byte)((uid >> 24) & 0xFF)
            };
        }

        public static byte[] Decrypt(byte[] data, byte[] key)
        {
            if (data == null) throw new ArgumentNullException("data");
            if (key == null || key.Length == 0) throw new ArgumentNullException("key");
            byte[] result = new byte[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                result[i] = (byte)(data[i] ^ key[i % key.Length]);
            }
            return result;
        }

        public static byte[] ReadAndDecrypt(string path, uint uid)
        {
            byte[] bytes = File.ReadAllBytes(path);
            return Decrypt(bytes, GetKey(uid));
        }

        /// <summary>
        /// Identifies the decoded image by its real signature. Matches the reference
        /// recovery tool: PNG and JPEG, with a structural completeness check.
        /// </summary>
        public static DecodedImageFormat DetectFormat(byte[] data)
        {
            if (data == null || data.Length < 4) return null;
            if (StartsWith(data, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            {
                byte[] trimmed = TrimTrailingZeros(data);
                bool complete = trimmed.Length >= 8 &&
                                trimmed[trimmed.Length - 8] == (byte)'I' &&
                                trimmed[trimmed.Length - 7] == (byte)'E' &&
                                trimmed[trimmed.Length - 6] == (byte)'N' &&
                                trimmed[trimmed.Length - 5] == (byte)'D';
                return new DecodedImageFormat { Extension = ".png", Name = "PNG", IsComplete = complete };
            }
            if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            {
                byte[] trimmed = TrimTrailingZeros(data);
                bool complete = trimmed.Length >= 2 &&
                                trimmed[trimmed.Length - 2] == 0xFF &&
                                trimmed[trimmed.Length - 1] == 0xD9;
                return new DecodedImageFormat { Extension = ".jpg", Name = "JPEG", IsComplete = complete };
            }
            return null;
        }

        private static bool StartsWith(byte[] data, byte[] signature)
        {
            if (data.Length < signature.Length) return false;
            for (int i = 0; i < signature.Length; i++)
            {
                if (data[i] != signature[i]) return false;
            }
            return true;
        }

        private static byte[] TrimTrailingZeros(byte[] data)
        {
            int end = data.Length;
            while (end > 0 && data[end - 1] == 0) end--;
            if (end == data.Length) return data;
            byte[] result = new byte[end];
            Buffer.BlockCopy(data, 0, result, 0, end);
            return result;
        }
    }
}
