using System;
using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>An enemy the config places in a pool other than its own.</summary>
    public readonly struct CrossPoolPlacement
    {
        public CrossPoolPlacement(string enemy, Pool home, Pool placedIn)
        {
            Enemy = enemy;
            Home = home;
            PlacedIn = placedIn;
        }

        public string Enemy { get; }

        public Pool Home { get; }

        public Pool PlacedIn { get; }

        public override string ToString() => $"{Enemy} ({Home.JsonName()} enemy) placed in {PlacedIn.JsonName()}";
    }

    /// <summary>Every content key the config refers to, by kind, for the game to report the ones it cannot find.</summary>
    public sealed class ContentReferences
    {
        public ISet<string> Enemies { get; } = new SortedSet<string>(ContentKeys.Comparer);

        public ISet<string> Moons { get; } = new SortedSet<string>(ContentKeys.Comparer);

        public ISet<string> Interiors { get; } = new SortedSet<string>(ContentKeys.Comparer);

        public ISet<string> Weathers { get; } = new SortedSet<string>(ContentKeys.Comparer);
    }

    /// <summary>Checks of the config that need to know the installed content.</summary>
    public static class ConfigChecks
    {
        /// <summary>
        /// Enemies the config gives a positive weight in a pool other than their home pool. Such a config
        /// needs StarlancerAIFix. Enemies whose home pool is unknown (<paramref name="homePool"/> returns
        /// null) are skipped.
        /// </summary>
        /// <param name="spawnsFromWeeds">Whether the enemy spawns from mold (see <see cref="PlacementRules.IsHome"/>); null: none does.</param>
        public static IReadOnlyList<CrossPoolPlacement> CrossPoolPlacements(SpawnConfig config, Func<string, Pool?> homePool, Func<string, bool>? spawnsFromWeeds = null)
        {
            var result = new List<CrossPoolPlacement>();
            foreach (var enemy in config.Enemies.OrderBy(e => e.Key, ContentKeys.Comparer))
            {
                var home = homePool(enemy.Key);
                if (home == null)
                {
                    continue;
                }
                foreach (var rule in enemy.Value.Pools.OrderBy(p => p.Key))
                {
                    if (!PlacementRules.IsHome(rule.Key, home.Value, spawnsFromWeeds?.Invoke(enemy.Key) ?? false) && Places(rule.Value))
                    {
                        result.Add(new CrossPoolPlacement(enemy.Key, home.Value, rule.Key));
                    }
                }
            }
            return result;
        }

        /// <summary>Whether a rule can give its enemy a positive weight where the game gave none.</summary>
        private static bool Places(EnemyPoolRule rule) =>
            rule.Moons.Values.Any(w => w > 0)
            || rule.Combos.Values.Any(w => w > 0)
            || rule.Modifiers.Values.Any(m => m.Operation != ModifierOperation.Multiply && m.Value > 0);

        public static ContentReferences References(SpawnConfig config)
        {
            var refs = new ContentReferences();
            foreach (var moon in config.Moons)
            {
                refs.Moons.Add(moon.Key);
                foreach (var interior in moon.Value.Interiors?.Keys ?? Enumerable.Empty<string>())
                {
                    refs.Interiors.Add(interior);
                }
                if (moon.Value.ForcedEnemy?.Enemy is string forced)
                {
                    refs.Enemies.Add(forced);
                }
            }
            foreach (var enemy in config.Enemies)
            {
                refs.Enemies.Add(enemy.Key);
                foreach (var rule in enemy.Value.Pools)
                {
                    var contexts = rule.Key.UsesInteriorContext() ? refs.Interiors : refs.Weathers;
                    foreach (var moon in rule.Value.Moons.Keys.Where(m => m != ContentKeys.AnyMoon))
                    {
                        refs.Moons.Add(moon);
                    }
                    foreach (var context in rule.Value.Modifiers.Keys)
                    {
                        contexts.Add(context);
                    }
                    foreach (var combo in rule.Value.Combos.Keys)
                    {
                        var parts = combo.Split(ContentKeys.ComboSeparator);
                        refs.Moons.Add(parts[0]);
                        contexts.Add(parts[1]);
                    }
                }
            }
            return refs;
        }
    }
}
