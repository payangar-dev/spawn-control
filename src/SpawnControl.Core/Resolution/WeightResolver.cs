namespace SpawnControl.Core
{
    /// <summary>
    /// Weight of an enemy in a pool, for a moon, the day's interior (inside pool only) and the day's weather.
    /// </summary>
    /// <remarks>
    /// Precedence: a matching combo wins over everything, the most specific first: "moon|interior|weather", then
    /// "moon|weather", then "moon|interior". Otherwise the base is the weight for the moon, else for "*", else the
    /// game's weight (0 in an exclusive pool); then the interior modifier, then the weather modifier, apply to it.
    /// </remarks>
    public static class WeightResolver
    {
        /// <param name="rule">The enemy's rule for the pool, or null when the config has none.</param>
        /// <param name="interior">The interior key for the inside pool; null for the outside pools or when unknown.</param>
        /// <param name="weather">The weather key, or null when unknown.</param>
        /// <param name="gameWeight">The weight the game computed (0 when the enemy is not in the pool's list).</param>
        /// <param name="exclusive">Whether the moon's pool is exclusive.</param>
        public static int Resolve(EnemyPoolRule? rule, string moon, string? interior, string? weather, int gameWeight, bool exclusive)
        {
            if (rule == null)
            {
                return exclusive ? 0 : gameWeight;
            }
            if (TryCombo(rule, moon, interior, weather, out var combo))
            {
                return combo;
            }
            var weight = exclusive ? 0 : gameWeight;
            if (rule.Moons.TryGetValue(moon, out var moonWeight) || rule.Moons.TryGetValue(ContentKeys.AnyMoon, out moonWeight))
            {
                weight = moonWeight;
            }
            if (interior != null && rule.InteriorModifiers.TryGetValue(interior, out var modifier))
            {
                weight = modifier.Apply(weight);
            }
            if (weather != null && rule.WeatherModifiers.TryGetValue(weather, out modifier))
            {
                weight = modifier.Apply(weight);
            }
            return weight;
        }

        /// <summary>True when the config decides the enemy's weight rather than leaving the game's untouched.</summary>
        public static bool Overrides(EnemyPoolRule? rule, string moon, string? interior, string? weather, bool exclusive)
        {
            if (exclusive)
            {
                return true;
            }
            if (rule == null)
            {
                return false;
            }
            return rule.Moons.ContainsKey(moon)
                || rule.Moons.ContainsKey(ContentKeys.AnyMoon)
                || (interior != null && rule.InteriorModifiers.ContainsKey(interior))
                || (weather != null && rule.WeatherModifiers.ContainsKey(weather))
                || TryCombo(rule, moon, interior, weather, out _);
        }

        private static bool TryCombo(EnemyPoolRule rule, string moon, string? interior, string? weather, out int weight)
        {
            weight = 0;
            return (interior != null && weather != null && rule.Combos.TryGetValue(ContentKeys.Combo(moon, interior, weather), out weight))
                || (weather != null && rule.Combos.TryGetValue(ContentKeys.Combo(moon, weather), out weight))
                || (interior != null && rule.Combos.TryGetValue(ContentKeys.Combo(moon, interior), out weight));
        }
    }
}
