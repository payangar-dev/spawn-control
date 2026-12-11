using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>An entry of a pool's enemy list: the enemy's key (null when it has none) and its weight.</summary>
    public readonly struct PoolEntry
    {
        public PoolEntry(string? enemy, int weight)
        {
            Enemy = enemy;
            Weight = weight;
        }

        public string? Enemy { get; }

        public int Weight { get; }

        public override string ToString() => $"{Enemy ?? "?"}:{Weight}";
    }

    /// <summary>New weights for a pool's list: one per existing entry, in the same order, then the entries to append.</summary>
    public sealed class PoolPlan
    {
        internal PoolPlan(IReadOnlyList<int> weights, IReadOnlyList<PoolEntry> appended)
        {
            Weights = weights;
            Appended = appended;
        }

        public IReadOnlyList<int> Weights { get; }

        public IReadOnlyList<PoolEntry> Appended { get; }
    }

    /// <summary>
    /// Applies the config to a pool's list without reordering it: existing entries keep their place
    /// and only their weight changes, enemies the config adds go at the end, sorted by key so that every
    /// machine builds the same list.
    /// </summary>
    public static class PoolPlanner
    {
        public static PoolPlan Plan(SpawnConfig config, Pool pool, string moon, string? context, IReadOnlyList<PoolEntry> gameEntries)
        {
            var exclusive = config.Moon(moon)?.Pool(pool)?.Exclusive ?? false;

            // An enemy listed several times weighs the sum of its entries. When the config decides its
            // weight, the first entry carries it and the others drop to 0, so the decided weight is the total.
            var gameWeights = new Dictionary<string, int>(ContentKeys.Comparer);
            foreach (var entry in gameEntries)
            {
                if (entry.Enemy != null)
                {
                    gameWeights.TryGetValue(entry.Enemy, out var sum);
                    gameWeights[entry.Enemy] = sum + entry.Weight;
                }
            }

            var weights = new int[gameEntries.Count];
            var seen = new HashSet<string>(ContentKeys.Comparer);
            for (var i = 0; i < gameEntries.Count; i++)
            {
                var entry = gameEntries[i];
                if (entry.Enemy == null)
                {
                    weights[i] = exclusive ? 0 : entry.Weight;
                    continue;
                }
                var rule = config.Enemy(entry.Enemy)?.Pool(pool);
                if (!WeightResolver.Overrides(rule, moon, context, exclusive))
                {
                    weights[i] = entry.Weight;
                }
                else
                {
                    weights[i] = seen.Add(entry.Enemy)
                        ? WeightResolver.Resolve(rule, moon, context, gameWeights[entry.Enemy], exclusive)
                        : 0;
                }
            }

            var appended = new List<PoolEntry>();
            foreach (var enemy in config.Enemies.OrderBy(e => e.Key, ContentKeys.Comparer))
            {
                var rule = enemy.Value.Pool(pool);
                if (rule == null || gameWeights.ContainsKey(enemy.Key))
                {
                    continue;
                }
                var weight = WeightResolver.Resolve(rule, moon, context, 0, exclusive);
                if (weight > 0)
                {
                    appended.Add(new PoolEntry(enemy.Key, weight));
                }
            }
            return new PoolPlan(weights, appended);
        }
    }
}
