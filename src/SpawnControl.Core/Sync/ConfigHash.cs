using System.Security.Cryptography;
using System.Text;

namespace SpawnControl.Core
{
    /// <summary>Fingerprint of the raw JSON config the host sends, so every machine can tell which config it applies.</summary>
    public static class ConfigHash
    {
        /// <summary>Lowercase hexadecimal SHA-256 of the UTF-8 text.</summary>
        public static string Of(string json)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(json));
                var hex = new StringBuilder(bytes.Length * 2);
                foreach (var b in bytes)
                {
                    hex.Append(b.ToString("x2"));
                }
                return hex.ToString();
            }
        }

        /// <summary>The start of a hash, enough to compare two logs by eye.</summary>
        public static string Short(string hash) => hash.Length <= 12 ? hash : hash.Substring(0, 12);
    }
}
