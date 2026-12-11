using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>Moon-level settings of the config.</summary>
    public static class MoonResolver
    {
        /// <summary>
        /// The interiors that can appear on <paramref name="moon"/> with their weight, sorted by key so that
        /// every machine draws from the same table. Null keeps the game's interiors. Interiors at 0 are left out.
        /// </summary>
        public static IReadOnlyList<KeyValuePair<string, int>>? Interiors(SpawnConfig config, string moon)
        {
            var table = config.Moon(moon)?.Interiors;
            return table?.Where(i => i.Value > 0).OrderBy(i => i.Key, ContentKeys.Comparer).ToList();
        }

        /// <summary>Every interior some moon's table of the config can draw (weight above 0).</summary>
        public static IEnumerable<string> ConfiguredInteriors(SpawnConfig config) =>
            config.Moons.Values
                .SelectMany(m => m.Interiors?.Where(i => i.Value > 0).Select(i => i.Key) ?? Enumerable.Empty<string>())
                .Distinct(ContentKeys.Comparer);

        /// <summary>The moon's forced enemy: null keeps the game's, <see cref="ForcedEnemySetting.None"/> removes it.</summary>
        public static ForcedEnemySetting? ForcedEnemy(SpawnConfig config, string moon) => config.Moon(moon)?.ForcedEnemy;

        /// <summary>The pool's power budget on the moon, or null to keep the game's.</summary>
        public static int? Power(SpawnConfig config, string moon, Pool pool) => config.Moon(moon)?.Pool(pool)?.Power;

        /// <summary>The pool's draws per wave on the moon, or null to keep the game's.</summary>
        public static PerWave? PerWave(SpawnConfig config, string moon, Pool pool) => config.Moon(moon)?.Pool(pool)?.PerWave;

        /// <summary>Whole game hours between two spawn waves on the moon, or null to keep the game's.</summary>
        public static int? WaveIntervalHours(SpawnConfig config, string moon) => config.Moon(moon)?.WaveIntervalHours;
    }
}
