using System;
using System.IO;

namespace SpawnControl.Core
{
    /// <summary>Validates the JSON config file name chosen in the BepInEx config.</summary>
    public static class ConfigFileName
    {
        public const string Default = "spawn-control.json";

        /// <summary>
        /// Returns the path of <paramref name="fileName"/> inside <paramref name="configDirectory"/>,
        /// or null when the name is not a plain ".json" file name (empty, holds a directory, wrong extension).
        /// </summary>
        public static string? Resolve(string configDirectory, string? fileName)
        {
            var name = fileName?.Trim();
            if (string.IsNullOrEmpty(name)
                || name!.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || name.IndexOfAny(new[] { '/', '\\' }) >= 0
                || name.Length <= ".json".Length
                || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return Path.Combine(configDirectory, name);
        }
    }
}
