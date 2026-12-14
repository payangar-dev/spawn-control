using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>
    /// Power, daily maximum and clock window of an enemy for the day, field by field: its override for the day's
    /// moon, interior and weather, from the most specific key to the least (see <see cref="OverrideKeys"/>), else its
    /// base value. Null keeps the game's value (no window for the hours).
    /// </summary>
    public static class EnemyResolver
    {
        /// <param name="interior">The day's interior, or null when unknown: interior keys are then skipped.</param>
        /// <param name="weather">The landing weather, or null when unknown: weather keys are then skipped.</param>
        public static float? Power(EnemyConfig enemy, string moon, string? interior, string? weather) =>
            Matching(enemy.Overrides, moon, interior, weather).Select(o => o.Power).FirstOrDefault(v => v != null) ?? enemy.Power;

        public static int? MaxPerDay(EnemyConfig enemy, string moon, string? interior, string? weather) =>
            Matching(enemy.Overrides, moon, interior, weather).Select(o => o.MaxPerDay).FirstOrDefault(v => v != null) ?? enemy.MaxPerDay;

        public static TimeWindow? Hours(EnemyConfig enemy, string moon, string? interior, string? weather) =>
            Matching(enemy.Overrides, moon, interior, weather).Select(o => o.Hours).FirstOrDefault(v => v != null) ?? enemy.Hours;

        /// <summary>
        /// Clock window of an enemy drawn from <paramref name="pool"/> on <paramref name="moon"/>, the first chain that
        /// sets a value winning, where an explicit null means any time: the enemy's pool block (its overrides in the
        /// order of <see cref="OverrideKeys"/>, then the block's hours), then the moon's pool
        /// (<see cref="MoonResolver.Hours"/>), then the enemy's own chain
        /// (<see cref="Hours(EnemyConfig, string, string?, string?)"/>). Null: any time.
        /// </summary>
        /// <param name="enemy">The enemy's settings, or null when the config does not name it: only the moon's pool applies.</param>
        public static TimeWindow? Hours(SpawnConfig config, EnemyConfig? enemy, Pool pool, string moon, string? interior, string? weather)
        {
            var rule = enemy?.Pool(pool);
            var poolHours = (rule == null ? null : Matching(rule.HoursOverrides, moon, interior, weather).FirstOrDefault() ?? rule.Hours)
                ?? MoonResolver.Hours(config, moon, weather, pool);
            if (poolHours != null)
            {
                return poolHours.Window;
            }
            return enemy == null ? null : Hours(enemy, moon, interior, weather);
        }

        /// <summary>
        /// The override keys that match the day, most specific first: "moon|interior|weather", "moon|interior",
        /// "moon|weather", "weather". A two-part key is looked up as an interior and as a weather: the keys of the two
        /// never collide.
        /// </summary>
        private static IEnumerable<string> OverrideKeys(string moon, string? interior, string? weather)
        {
            if (interior != null && weather != null)
            {
                yield return ContentKeys.Combo(moon, interior, weather);
            }
            if (interior != null)
            {
                yield return ContentKeys.Combo(moon, interior);
            }
            if (weather != null)
            {
                yield return ContentKeys.Combo(moon, weather);
                yield return weather;
            }
        }

        /// <summary>The overrides that match the day, most specific first.</summary>
        private static IEnumerable<T> Matching<T>(IReadOnlyDictionary<string, T> overrides, string moon, string? interior, string? weather)
        {
            foreach (var key in OverrideKeys(moon, interior, weather))
            {
                if (overrides.TryGetValue(key, out var value))
                {
                    yield return value;
                }
            }
        }
    }
}
