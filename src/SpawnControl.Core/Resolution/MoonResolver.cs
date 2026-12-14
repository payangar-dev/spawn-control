using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>Moon-level settings of the config. Interiors only depend on the moon, never on the weather.</summary>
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

        // Everything below resolves field by field: the moon's weather block for the day's weather, else the moon,
        // else null (the game's value). The weather is the one fixed in orbit for the landing.

        /// <summary>The moon's forced enemy: null keeps the game's, <see cref="ForcedEnemySetting.None"/> removes it.</summary>
        public static ForcedEnemySetting? ForcedEnemy(SpawnConfig config, string moon, string? weather) =>
            WeatherBlock(config, moon, weather)?.ForcedEnemy ?? config.Moon(moon)?.ForcedEnemy;

        /// <summary>The pool's power budget on the moon, or null to keep the game's.</summary>
        public static int? Power(SpawnConfig config, string moon, string? weather, Pool pool) =>
            WeatherBlock(config, moon, weather)?.Pool(pool)?.Power ?? config.Moon(moon)?.Pool(pool)?.Power;

        /// <summary>The pool's draws per wave on the moon, or null to keep the game's.</summary>
        public static PerWave? PerWave(SpawnConfig config, string moon, string? weather, Pool pool) =>
            WeatherBlock(config, moon, weather)?.Pool(pool)?.PerWave ?? config.Moon(moon)?.Pool(pool)?.PerWave;

        /// <summary>The pool's spawns allowed in the day, in individuals, or null for no limit.</summary>
        public static int? MaxPerDay(SpawnConfig config, string moon, string? weather, Pool pool) =>
            WeatherBlock(config, moon, weather)?.Pool(pool)?.MaxPerDay ?? config.Moon(moon)?.Pool(pool)?.MaxPerDay;

        /// <summary>Whether the pool keeps only the enemies the config weights on the moon.</summary>
        public static bool Exclusive(SpawnConfig config, string moon, string? weather, Pool pool) =>
            WeatherBlock(config, moon, weather)?.Pool(pool)?.Exclusive ?? config.Moon(moon)?.Pool(pool)?.Exclusive ?? false;

        /// <summary>
        /// The clock window of every enemy drawn from the pool on the moon: null when neither the weather block nor the
        /// moon sets one, <see cref="HoursSetting.AnyTime"/> when the one that wins is written null.
        /// </summary>
        public static HoursSetting? Hours(SpawnConfig config, string moon, string? weather, Pool pool) =>
            WeatherBlock(config, moon, weather)?.Pool(pool)?.Hours ?? config.Moon(moon)?.Pool(pool)?.Hours;

        /// <summary>Whole game hours between two spawn waves on the moon, or null to keep the game's.</summary>
        public static int? WaveIntervalHours(SpawnConfig config, string moon, string? weather) =>
            WeatherBlock(config, moon, weather)?.WaveIntervalHours ?? config.Moon(moon)?.WaveIntervalHours;

        /// <summary>The moon's settings for <paramref name="weather"/>, or null when it has none.</summary>
        public static MoonConfig? WeatherBlock(SpawnConfig config, string moon, string? weather) =>
            weather != null ? config.Moon(moon)?.Weather(weather) : null;
    }
}
