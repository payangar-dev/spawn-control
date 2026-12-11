using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>
    /// The config's "aliases": a key written in the config stands for another key, for content whose key
    /// changed (a mod that switched library or renamed an enemy). One hop only: aliases are not chained.
    /// </summary>
    public static class Aliases
    {
        public static string Resolve(IReadOnlyDictionary<string, string> aliases, string key) =>
            aliases.TryGetValue(key, out var target) ? target : key;
    }
}
