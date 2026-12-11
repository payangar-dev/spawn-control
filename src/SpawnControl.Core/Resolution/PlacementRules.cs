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
        public static string? RefusalReason(Pool pool, Pool home, bool needsNest, bool crossPoolSupported)
        {
            // The game only plans nests for the outside pool (RoundManager.PredictAllOutsideEnemies).
            if (needsNest && pool != Pool.Outside)
            {
                return "it needs a nest, and the game only plans nests for the outside pool";
            }
            if (pool != home && !crossPoolSupported)
            {
                return $"it is a {home.JsonName()} enemy, and placing an enemy in another pool needs StarlancerAIFix";
            }
            return null;
        }
    }
}
