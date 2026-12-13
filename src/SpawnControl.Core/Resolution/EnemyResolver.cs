namespace SpawnControl.Core
{
    /// <summary>
    /// Power, daily maximum and clock window of an enemy for the day: its "moon|weather" override, else its weather
    /// override, else its base value, field by field. Null keeps the game's value (no window for the hours).
    /// </summary>
    public static class EnemyResolver
    {
        public static float? Power(EnemyConfig enemy, string moon, string? weather)
        {
            var (combo, weatherOnly) = Layers(enemy, moon, weather);
            return combo?.Power ?? weatherOnly?.Power ?? enemy.Power;
        }

        public static int? MaxPerDay(EnemyConfig enemy, string moon, string? weather)
        {
            var (combo, weatherOnly) = Layers(enemy, moon, weather);
            return combo?.MaxPerDay ?? weatherOnly?.MaxPerDay ?? enemy.MaxPerDay;
        }

        public static TimeWindow? Hours(EnemyConfig enemy, string moon, string? weather)
        {
            var (combo, weatherOnly) = Layers(enemy, moon, weather);
            return combo?.Hours ?? weatherOnly?.Hours ?? enemy.Hours;
        }

        /// <summary>
        /// Clock window of an enemy drawn from <paramref name="pool"/> on <paramref name="moon"/>, the first chain that
        /// sets a value winning, where an explicit null means any time: the enemy's pool block ("moon|weather" override,
        /// weather override, the block's hours), then the moon's pool (<see cref="MoonResolver.Hours"/>), then the
        /// enemy's own chain (<see cref="Hours(EnemyConfig, string, string?)"/>). Null: any time.
        /// </summary>
        /// <param name="enemy">The enemy's settings, or null when the config does not name it: only the moon's pool applies.</param>
        public static TimeWindow? Hours(SpawnConfig config, EnemyConfig? enemy, Pool pool, string moon, string? weather)
        {
            var rule = enemy?.Pool(pool);
            var poolHours = (rule == null ? null : PoolHours(rule, moon, weather)) ?? MoonResolver.Hours(config, moon, weather, pool);
            if (poolHours != null)
            {
                return poolHours.Window;
            }
            return enemy == null ? null : Hours(enemy, moon, weather);
        }

        private static HoursSetting? PoolHours(EnemyPoolRule rule, string moon, string? weather)
        {
            if (weather != null)
            {
                if (rule.HoursOverrides.TryGetValue(ContentKeys.Combo(moon, weather), out var combo))
                {
                    return combo;
                }
                if (rule.HoursOverrides.TryGetValue(weather, out var weatherOnly))
                {
                    return weatherOnly;
                }
            }
            return rule.Hours;
        }

        private static (EnemyOverride? combo, EnemyOverride? weatherOnly) Layers(EnemyConfig enemy, string moon, string? weather)
        {
            if (weather == null)
            {
                return (null, null);
            }
            enemy.Overrides.TryGetValue(ContentKeys.Combo(moon, weather), out var combo);
            enemy.Overrides.TryGetValue(weather, out var weatherOnly);
            return (combo, weatherOnly);
        }
    }
}
