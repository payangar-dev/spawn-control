using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>
    /// Spawns of each enemy since the start of the day. The game resets its own count (EnemyType.numberSpawned)
    /// whenever another pool spawns for the first time in the day, so an enemy placed in two pools would get
    /// its daily maximum twice; this counter is only reset at the start of the day.
    /// </summary>
    public sealed class DailySpawnCounter<TEnemy> where TEnemy : notnull
    {
        private readonly Dictionary<TEnemy, int> counts;

        public DailySpawnCounter(IEqualityComparer<TEnemy>? comparer = null)
        {
            counts = new Dictionary<TEnemy, int>(comparer ?? EqualityComparer<TEnemy>.Default);
        }

        public void Reset() => counts.Clear();

        public void Record(TEnemy enemy, int spawned = 1)
        {
            counts.TryGetValue(enemy, out var count);
            counts[enemy] = count + spawned;
        }

        public int Get(TEnemy enemy) => counts.TryGetValue(enemy, out var count) ? count : 0;

        public bool HasReachedMax(ISpawnMode mode, TEnemy enemy, int maxPerDay) => mode.HasReachedMax(Get(enemy), maxPerDay);
    }
}
