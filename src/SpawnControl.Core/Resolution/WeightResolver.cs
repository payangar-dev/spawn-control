namespace SpawnControl.Core
{
    /// <summary>
    /// Weight of an enemy in a pool, for a moon and a context (the interior for the inside pool,
    /// the weather for the outside pools).
    /// </summary>
    /// <remarks>
    /// Precedence: a combo "moon|context" wins over everything. Otherwise the base is the weight for
    /// the moon, else for "*", else the game's weight (0 in an exclusive pool); then the context
    /// modifier, if any, applies to that base.
    /// </remarks>
    public static class WeightResolver
    {
        /// <param name="rule">The enemy's rule for the pool, or null when the config has none.</param>
        /// <param name="context">The interior or weather key, or null when unknown.</param>
        /// <param name="gameWeight">The weight the game computed (0 when the enemy is not in the pool's list).</param>
        /// <param name="exclusive">Whether the moon's pool is exclusive.</param>
        public static int Resolve(EnemyPoolRule? rule, string moon, string? context, int gameWeight, bool exclusive)
        {
            if (rule == null)
            {
                return exclusive ? 0 : gameWeight;
            }
            if (context != null && rule.Combos.TryGetValue(ContentKeys.Combo(moon, context), out var combo))
            {
                return combo;
            }
            var weight = exclusive ? 0 : gameWeight;
            if (rule.Moons.TryGetValue(moon, out var moonWeight) || rule.Moons.TryGetValue(ContentKeys.AnyMoon, out moonWeight))
            {
                weight = moonWeight;
            }
            if (context != null && rule.Modifiers.TryGetValue(context, out var modifier))
            {
                weight = modifier.Apply(weight);
            }
            return weight;
        }

        /// <summary>True when the config decides the enemy's weight rather than leaving the game's untouched.</summary>
        public static bool Overrides(EnemyPoolRule? rule, string moon, string? context, bool exclusive)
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
                || (context != null && (rule.Modifiers.ContainsKey(context) || rule.Combos.ContainsKey(ContentKeys.Combo(moon, context))));
        }
    }
}
