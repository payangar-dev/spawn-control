using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>
    /// The inside entry the game reads for the moon's forced enemy (RoundManager.AssignRandomEnemyToVent): at a chance
    /// of 1 the first entry holding the forced EnemyType, which is picked only when its weight is above 0; below 1 the
    /// last one, whose weight is replaced by the forced share and must be above 0 too. Other entries of the same enemy
    /// keep their own weight and are drawn on top of the forced share.
    /// </summary>
    public static class ForcedEnemyEntry
    {
        /// <param name="holdsForced">For each entry of the inside list, whether it holds the forced enemy's EnemyType.</param>
        /// <param name="chance">The forced enemy's chance.</param>
        /// <returns>The index of the entry the game reads, or null when no entry holds the forced enemy.</returns>
        public static int? Index(IReadOnlyList<bool> holdsForced, float chance)
        {
            int? found = null;
            for (var i = 0; i < holdsForced.Count; i++)
            {
                if (holdsForced[i])
                {
                    if (chance >= 1f)
                    {
                        return i;
                    }
                    found = i;
                }
            }
            return found;
        }
    }
}
