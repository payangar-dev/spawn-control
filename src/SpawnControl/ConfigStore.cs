using System;
using System.IO;
using SpawnControl.Core;

namespace SpawnControl
{
    /// <summary>
    /// The JSON config read from disk. Read again at each landing when the file changed, so it can be edited
    /// between two days. Anything wrong with it leaves the game untouched: no file, an empty file and a refused
    /// config all mean <see cref="SpawnConfig.Neutral"/>.
    /// </summary>
    internal static class ConfigStore
    {
        private static DateTime lastWrite;
        private static long lastLength = -1;
        private static bool lastExisted;
        private static bool loadedOnce;

        public static SpawnConfig Current { get; private set; } = SpawnConfig.Neutral;

        /// <summary>Reads the file again if it changed since the last call. Returns true when <see cref="Current"/> was replaced.</summary>
        public static bool Refresh()
        {
            var path = Plugin.JsonConfigPath;
            var file = new FileInfo(path);
            var exists = file.Exists;
            if (loadedOnce && exists == lastExisted && (!exists || (file.LastWriteTimeUtc == lastWrite && file.Length == lastLength)))
            {
                return false;
            }
            loadedOnce = true;
            lastExisted = exists;
            lastWrite = exists ? file.LastWriteTimeUtc : default;
            lastLength = exists ? file.Length : -1;
            Current = Load(path, exists);
            return true;
        }

        private static SpawnConfig Load(string path, bool exists)
        {
            if (!exists)
            {
                Log.Info($"No config file at {path}: the game is left untouched.");
                return SpawnConfig.Neutral;
            }
            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Often transient (the file is being saved or synced): read it again at the next call.
                loadedOnce = false;
                Log.Error($"Cannot read {path}: {e.Message}. The game is left untouched.");
                return SpawnConfig.Neutral;
            }
            if (json.Trim().Length == 0)
            {
                Log.Info($"{path} is empty: the game is left untouched.");
                return SpawnConfig.Neutral;
            }
            var result = ConfigParser.Parse(json);
            foreach (var issue in result.Issues)
            {
                if (issue.Severity == IssueSeverity.Error)
                {
                    Log.Error($"{Path.GetFileName(path)}: {issue}");
                }
                else
                {
                    Log.Warning($"{Path.GetFileName(path)}: {issue}");
                }
            }
            if (result.Config == null)
            {
                Log.Error($"{path} has errors and is refused as a whole: the game is left untouched.");
                return SpawnConfig.Neutral;
            }
            Log.Info($"Config loaded from {path}: {result.Config.Moons.Count} moon(s), {result.Config.Enemies.Count} enemy(ies).");
            return result.Config;
        }
    }
}
