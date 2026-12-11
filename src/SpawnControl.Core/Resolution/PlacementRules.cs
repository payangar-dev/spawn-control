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
            // The game only plans nests for the outside pool (RoundManager.PredictAllOutsideEnemies).
            if (needsNest && pool != Pool.Outside)
            {
                return "it needs a nest, and the game only plans nests for the outside pool";
            }
            if (!IsHome(pool, home, spawnsFromWeeds) && !crossPoolSupported)
            {
                return $"it is a {home.JsonName()} enemy, and placing an enemy in another pool needs StarlancerAIFix";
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
