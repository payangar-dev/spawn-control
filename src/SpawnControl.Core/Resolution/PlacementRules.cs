namespace SpawnControl.Core
{
    /// <summary>Whether an enemy the config adds to a pool's list may go there.</summary>
    public static class PlacementRules
    {
        /// <summary>
        /// Why the enemy cannot be added to <paramref name="pool"/>, or null when it can.
        /// </summary>
        /// <param name="home">The pool the enemy belongs to (from its EnemyType flags).</param>
        /// <param name="needsNest">EnemyType.requireNestObjectsToSpawn: the enemy destroys itself without a nest.</param>
        /// <param name="crossPoolSupported">Whether StarlancerAIFix is loaded.</param>
        /// <param name="spawnsFromWeeds">EnemyType.spawnFromWeeds: see <see cref="IsHome"/>.</param>
        public static string? RefusalReason(Pool pool, Pool home, bool needsNest, bool crossPoolSupported, bool spawnsFromWeeds = false)
        {
            // Nests are planned for the outside pool by the game (RoundManager.PredictAllOutsideEnemies) and for the
            // inside pool by spawn-control; the daytime and weed waves have none.
            if (needsNest && (pool == Pool.Daytime || pool == Pool.Weeds))
            {
                return "it needs a nest, and nests are only planned for the outside and inside pools";
            }
            if (!IsHome(pool, home, spawnsFromWeeds) && !crossPoolSupported)
            {
                return needsNest
                    ? $"it is a {home.JsonName()} enemy that needs a nest, and placing it in another pool needs StarlancerAIFix"
                    : $"it is a {home.JsonName()} enemy, and placing an enemy in another pool needs StarlancerAIFix";
            }
            return null;
        }

        /// <summary>
        /// Whether <paramref name="pool"/> is one the enemy belongs to. An enemy that spawns from mold also belongs to
        /// the weeds pool, whatever pool its power is refunded to: the vanilla weed enemy (Bush Wolf) is flagged as an
        /// outside enemy, which EnemyAI.SubtractFromPowerLevel checks before spawnFromWeeds.
        /// </summary>
        public static bool IsHome(Pool pool, Pool home, bool spawnsFromWeeds) =>
            pool == home || (spawnsFromWeeds && pool == Pool.Weeds);
    }
}
