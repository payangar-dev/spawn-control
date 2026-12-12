using System;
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

    /// <summary>An enemy the config gives a weight in a pool where it cannot go.</summary>
    public readonly struct RefusedPlacement
    {
        public RefusedPlacement(string enemy, int weight, string reason)
        {
            Enemy = enemy;
            Weight = weight;
            Reason = reason;
        }

        public string Enemy { get; }

        public int Weight { get; }

        public string Reason { get; }
    }

    /// <summary>New weights for a pool's list: one per existing entry, in the same order, then the entries to append.</summary>
    public sealed class PoolPlan
    {
        internal PoolPlan(IReadOnlyList<int> weights, IReadOnlyList<PoolEntry> appended, IReadOnlyList<RefusedPlacement> refused)
        {
            Weights = weights;
            Appended = appended;
            Refused = refused;
        }

        public IReadOnlyList<int> Weights { get; }

        public IReadOnlyList<PoolEntry> Appended { get; }

        /// <summary>Enemies the config would have appended but the placement check refused.</summary>
        public IReadOnlyList<RefusedPlacement> Refused { get; }

        /// <summary>The list as it will be: the existing entries with their new weights, then the appended ones.</summary>
        public IReadOnlyList<PoolEntry> Result(IReadOnlyList<PoolEntry> gameEntries) =>
            gameEntries.Select((e, i) => new PoolEntry(e.Enemy, Weights[i])).Concat(Appended).ToList();
    }

    /// <summary>
    /// Applies the config to a pool's list without reordering it: existing entries keep their place
    /// and only their weight changes, enemies the config adds go at the end, sorted by key so that every
    /// machine builds the same list.
    /// </summary>
    public static class PoolPlanner
    {
        /// <param name="refusal">
        /// Why an enemy the config adds cannot go in this pool, or null when it can (see <see cref="PlacementRules"/>).
        /// Only enemies the game does not list in the pool are checked: an entry the game put there stays the game's.
        /// </param>
        /// <param name="interior">The day's interior key, or null when unknown. Only the inside pool reads it.</param>
        /// <param name="weather">The day's weather key, or null when unknown.</param>
        public static PoolPlan Plan(SpawnConfig config, Pool pool, string moon, string? interior, string? weather, IReadOnlyList<PoolEntry> gameEntries,
            Func<string, string?>? refusal = null)
        {
            var exclusive = MoonResolver.Exclusive(config, moon, weather, pool);
            if (!pool.UsesInteriorContext())
            {
                interior = null;
            }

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
                if (!WeightResolver.Overrides(rule, moon, interior, weather, exclusive))
                {
                    weights[i] = entry.Weight;
                }
                else
                {
                    weights[i] = seen.Add(entry.Enemy)
                        ? WeightResolver.Resolve(rule, moon, interior, weather, gameWeights[entry.Enemy], exclusive)
                        : 0;
                }
            }

            var appended = new List<PoolEntry>();
            var refused = new List<RefusedPlacement>();
            foreach (var enemy in config.Enemies.OrderBy(e => e.Key, ContentKeys.Comparer))
            {
                var rule = enemy.Value.Pool(pool);
                if (rule == null || gameWeights.ContainsKey(enemy.Key))
                {
                    continue;
                }
                var weight = WeightResolver.Resolve(rule, moon, interior, weather, 0, exclusive);
                if (weight <= 0)
                {
                    continue;
                }
                var reason = refusal?.Invoke(enemy.Key);
                if (reason == null)
                {
                    appended.Add(new PoolEntry(enemy.Key, weight));
                }
                else
                {
                    refused.Add(new RefusedPlacement(enemy.Key, weight, reason));
                }
            }
            return new PoolPlan(weights, appended, refused);
        }
    }
}
