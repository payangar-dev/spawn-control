using System;
using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>
    /// Keeps one daily spawn count for an enemy that spawns from several pools.
    /// </summary>
    /// <remarks>
    /// The game resets the daily count (EnemyType.numberSpawned) of every enemy of a pool's list when that pool
    /// spawns for the first time in the day (RoundManager.firstTimeSpawning* in AssignRandomEnemyToVent,
    /// SpawnRandomOutsideEnemy, SpawnRandomDaytimeEnemy, SpawnRandomWeedEnemy). An enemy in two pools would get
    /// its daily maximum twice. Shared enemies are reset only once, at the first spawn of any pool of the day,
    /// which also clears the counts RoundManager.PredictAllOutsideEnemies leaves behind at landing. DawnLib does
    /// the same for its own enemies (it skips that reset and resets them at the start of the round).
    /// </remarks>
    public sealed class SharedDailyCounts<TEnemy> where TEnemy : class
    {
        private readonly HashSet<TEnemy> shared = new HashSet<TEnemy>();
        private bool sharedReset;

        public bool HasShared => shared.Count > 0;

        /// <summary>Call at landing with the enemies whose count is shared across pools today.</summary>
        public void StartDay(IEnumerable<TEnemy> sharedEnemies)
        {
            shared.Clear();
            shared.UnionWith(sharedEnemies);
            sharedReset = false;
        }

        public void Clear() => StartDay(Enumerable.Empty<TEnemy>());

        /// <summary>
        /// The enemies to reset when a pool spawns for the first time today: the pool's enemies the game would
        /// reset, except shared ones, plus every shared enemy at the first such call of the day.
        /// </summary>
        /// <param name="resetByGame">Whether the game (with the mods that change it) resets this enemy at the pool's first spawn.</param>
        public IReadOnlyList<TEnemy> ToReset(IEnumerable<TEnemy> poolEnemies, Func<TEnemy, bool> resetByGame)
        {
            var result = poolEnemies.Where(e => !shared.Contains(e) && resetByGame(e)).Distinct().ToList();
            if (!sharedReset)
            {
                result.AddRange(shared);
                sharedReset = true;
            }
            return result;
        }

        /// <summary>
        /// Keys of the enemies to count once across pools: enemies the config names that keep a weight above 0
        /// in two pools or more of today's lists. Enemies the config does not name keep the game's behavior.
        /// </summary>
        public static ISet<string> SharedKeys(SpawnConfig config, IReadOnlyDictionary<Pool, IReadOnlyList<PoolEntry>> lists)
        {
            var pools = new Dictionary<string, HashSet<Pool>>(ContentKeys.Comparer);
            foreach (var list in lists)
            {
                foreach (var entry in list.Value)
                {
                    if (entry.Enemy == null || entry.Weight <= 0 || config.Enemy(entry.Enemy) == null)
                    {
                        continue;
                    }
                    if (!pools.TryGetValue(entry.Enemy, out var set))
                    {
                        pools[entry.Enemy] = set = new HashSet<Pool>();
                    }
                    set.Add(list.Key);
                }
            }
            return new HashSet<string>(pools.Where(p => p.Value.Count > 1).Select(p => p.Key), ContentKeys.Comparer);
        }
    }
}
