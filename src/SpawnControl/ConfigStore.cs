using System;
using System.IO;
using SpawnControl.Core;
using Unity.Netcode;

namespace SpawnControl
{
    /// <summary>
    /// The config that applies on this machine. The host (or a solo player) uses its own JSON file, read again when
    /// it changed each time the lever is pulled, so it can be edited between two days. A client uses the host's
    /// config only, never its own file (see <see cref="Network.ConfigSync"/>). Anything wrong with a config leaves
    /// the game untouched: no file, an empty file and a refused config all mean a neutral config.
    /// </summary>
    internal static class ConfigStore
    {
        private static readonly SpawnConfig Neutral = SpawnConfig.Neutral;

        private static DateTime lastWrite;
        private static long lastLength = -1;
        private static bool lastExisted;
        private static bool loadedOnce;

        private static SpawnConfig local = Neutral;
        private static SpawnConfig fromHost;
        private static string fromHostHash;

        /// <summary>Raw text of the local file as last read ("" when there is none), the text the host sends.</summary>
        public static string LocalJson { get; private set; } = "";

        /// <summary>True on a client of a host: only the host's config applies.</summary>
        public static bool FollowsHost
        {
            get
            {
                var network = NetworkManager.Singleton;
                return network != null && network.IsClient && !network.IsServer;
            }
        }

        /// <summary>
        /// The config to apply. A client that has not received the host's config yet gets a neutral one: a host
        /// without the mod never sends any, and the host sends its config before any landing message.
        /// </summary>
        public static SpawnConfig Current => FollowsHost ? fromHost ?? Neutral : local;

        /// <summary>Reads the local file again if it changed since the last call. Returns true when the local config was replaced.</summary>
        public static bool Refresh()
        {
            if (FollowsHost)
            {
                return false;
            }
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
            var json = Read(path, exists);
            LocalJson = json ?? "";
            local = json == null ? Neutral : Parse(json, Path.GetFileName(path), path, path);
            return true;
        }

        /// <summary>Applies the config the host sent, unless it is the one already applied (the host sends it at every landing).</summary>
        public static void UseHostConfig(string json, string hash)
        {
            if (fromHost != null && hash == fromHostHash)
            {
                return;
            }
            fromHost = Parse(json, "Host config", "The host's config", "the host");
            fromHostHash = hash;
        }

        /// <summary>Back to the local file once this machine is no longer a client of that host.</summary>
        public static void ForgetHostConfig()
        {
            fromHost = null;
            fromHostHash = null;
        }

        /// <summary>The file's text, or null when there is none to read (already reported).</summary>
        private static string Read(string path, bool exists)
        {
            if (!exists)
            {
                Log.Info($"No config file at {path}: the game is left untouched.");
                return null;
            }
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Often transient (the file is being saved or synced): read it again at the next call.
                loadedOnce = false;
                Log.Error($"Cannot read {path}: {e.Message}. The game is left untouched.");
                return null;
            }
        }

        /// <param name="label">Prefix of each reported issue.</param>
        /// <param name="subject">The config, as the subject of a sentence.</param>
        /// <param name="origin">Where the config comes from.</param>
        private static SpawnConfig Parse(string json, string label, string subject, string origin)
        {
            if (json.Trim().Length == 0)
            {
                Log.Info($"{subject} is empty: the game is left untouched.");
                return Neutral;
            }
            var result = ConfigParser.Parse(json);
            foreach (var issue in result.Issues)
            {
                if (issue.Severity == IssueSeverity.Error)
                {
                    Log.Error($"{label}: {issue}");
                }
                else
                {
                    Log.Warning($"{label}: {issue}");
                }
            }
            if (result.Config == null)
            {
                Log.Error($"{subject} has errors and is refused as a whole: the game is left untouched.");
                return Neutral;
            }
            Log.Info($"Config loaded from {origin}: {result.Config.Moons.Count} moon(s), {result.Config.Enemies.Count} enemy(ies), hash {ConfigHash.Short(ConfigHash.Of(json))}.");
            return result.Config;
        }
    }
}
