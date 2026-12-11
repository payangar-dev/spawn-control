using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>A rule set for how enemies are counted against their limits. Selected by the config's "mode".</summary>
    public interface ISpawnMode
    {
        /// <summary>Value of "mode" in the config.</summary>
        string Name { get; }

        /// <summary>Whether an enemy that spawned <paramref name="spawnedToday"/> times today can no longer be drawn.</summary>
        bool HasReachedMax(int spawnedToday, int maxPerDay);
    }

    /// <summary>The game's own rules: the daily maximum counts every spawn of the day, alive or dead.</summary>
    public sealed class VanillaSpawnMode : ISpawnMode
    {
        public const string ModeName = "vanilla";

        public string Name => ModeName;

        public bool HasReachedMax(int spawnedToday, int maxPerDay) => spawnedToday >= maxPerDay;
    }

    public static class SpawnModes
    {
        private static readonly Dictionary<string, ISpawnMode> ByName = new Dictionary<string, ISpawnMode>
        {
            [VanillaSpawnMode.ModeName] = new VanillaSpawnMode(),
        };

        public static IEnumerable<string> Names => ByName.Keys;

        public static ISpawnMode? Find(string name) => ByName.TryGetValue(name, out var mode) ? mode : null;
    }
}
