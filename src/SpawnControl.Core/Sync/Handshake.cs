using System;
using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>
    /// What a joining client and the host must agree on: the mod, at the very same version, and then the host's config.
    /// </summary>
    /// <remarks>
    /// The mod version travels in the connection payload, the comma-separated text the game sends with a connection
    /// request (GameNetworkManager.SetConnectionDataBeforeConnecting: game version, then Steam id). Other mods append
    /// their own fields the same way (MoreCompany adds "maxslots:N"), and the game only reads the first two.
    /// </remarks>
    public static class Handshake
    {
        private const string TokenPrefix = "spawncontrol:";

        /// <summary>The field a client appends to its connection payload.</summary>
        public static string Token(string version) => TokenPrefix + version;

        /// <summary>The mod version a connection payload announces, or null when the client does not have the mod.</summary>
        public static string? ClientVersion(string payload) =>
            payload.Split(',')
                .Select(f => f.Trim())
                .FirstOrDefault(f => f.StartsWith(TokenPrefix, StringComparison.Ordinal))
                ?.Substring(TokenPrefix.Length);

        /// <summary>Why the host refuses a client announcing <paramref name="clientVersion"/>, or null to let it in.</summary>
        public static string? Refusal(string hostVersion, string? clientVersion)
        {
            if (clientVersion == null)
            {
                return $"This lobby requires the SpawnControl mod, version {hostVersion}, installed and enabled.";
            }
            return clientVersion == hostVersion
                ? null
                : $"SpawnControl version mismatch! Host: {hostVersion}. Yours: {clientVersion}.";
        }

        /// <summary>Stands for interiors the host could not list (DawnLib's registries not frozen yet): nothing to compare.</summary>
        private const string UnknownInteriors = "?";

        /// <summary>
        /// The fields of the config message the host sends: mod version, config hash, raw JSON, and the interiors of
        /// the config's tables the host has installed (null when it cannot tell yet).
        /// </summary>
        public static byte[] EncodeConfig(string version, string json, IEnumerable<string>? installedInteriors) =>
            SyncMessage.Encode(version, ConfigHash.Of(json), json, InteriorsField(installedInteriors));

        private static string InteriorsField(IEnumerable<string>? interiors) =>
            interiors == null ? UnknownInteriors : string.Join("\n", interiors.OrderBy(k => k, ContentKeys.Comparer));

        /// <summary>
        /// Why a client cannot follow the host's interior tables, or null. Each machine draws among the config's
        /// interiors it has installed: the host and the client must have the same ones, or they generate different
        /// buildings from the same seed. Null when either side could not tell.
        /// </summary>
        public static string? InteriorMismatch(string hostInteriors, IEnumerable<string>? localInteriors)
        {
            if (hostInteriors == UnknownInteriors || localInteriors == null)
            {
                return null;
            }
            var host = new HashSet<string>(hostInteriors.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries), ContentKeys.Comparer);
            var local = new HashSet<string>(localInteriors, ContentKeys.Comparer);
            var missing = host.Where(k => !local.Contains(k)).OrderBy(k => k, ContentKeys.Comparer).ToList();
            var extra = local.Where(k => !host.Contains(k)).OrderBy(k => k, ContentKeys.Comparer).ToList();
            if (missing.Count == 0 && extra.Count == 0)
            {
                return null;
            }
            var parts = new List<string>();
            if (missing.Count > 0)
            {
                parts.Add("missing here: " + string.Join(", ", missing));
            }
            if (extra.Count > 0)
            {
                parts.Add("not installed on the host: " + string.Join(", ", extra));
            }
            return $"SpawnControl: your interior mods differ from the host's ({string.Join("; ", parts)}).";
        }

        /// <summary>
        /// Reads the host's config message. Returns null and sets <paramref name="json"/>, <paramref name="hash"/>
        /// and <paramref name="interiors"/> (for <see cref="InteriorMismatch"/>) when the client can apply it;
        /// otherwise returns why it cannot follow the host.
        /// </summary>
        public static string? ReadConfig(string localVersion, byte[] payload, out string json, out string hash, out string interiors)
        {
            json = "";
            hash = "";
            interiors = UnknownInteriors;
            var fields = SyncMessage.Decode(payload, 4);
            if (fields == null)
            {
                return "SpawnControl could not read the host's config.";
            }
            if (fields[0] != localVersion)
            {
                return $"SpawnControl version mismatch! Host: {fields[0]}. Yours: {localVersion}.";
            }
            if (ConfigHash.Of(fields[2]) != fields[1])
            {
                return "SpawnControl received a damaged copy of the host's config.";
            }
            hash = fields[1];
            json = fields[2];
            interiors = fields[3];
            return null;
        }
    }
}
