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

        /// <summary>
        /// Second part of the inside pool's two-part combos and of two-part override keys: an interior or a weather,
        /// unknown only when it is neither.
        /// </summary>
        public ISet<string> InteriorsOrWeathers { get; } = new SortedSet<string>(ContentKeys.Comparer);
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
            || rule.InteriorModifiers.Values.Concat(rule.WeatherModifiers.Values).Any(m => m.Operation != ModifierOperation.Multiply && m.Value > 0);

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
                foreach (var settings in moon.Value.Weathers.Values.Append(moon.Value))
                {
                    if (settings.ForcedEnemy?.Enemy is string forced)
                    {
                        refs.Enemies.Add(forced);
                    }
                }
                refs.Weathers.UnionWith(moon.Value.Weathers.Keys);
                refs.Weathers.UnionWith(moon.Value.WeatherCandidates ?? Enumerable.Empty<string>());
            }
            foreach (var enemy in config.Enemies)
            {
                refs.Enemies.Add(enemy.Key);
                AddOverrideKeys(refs, enemy.Value.Overrides.Keys);
                foreach (var rule in enemy.Value.Pools)
                {
                    AddOverrideKeys(refs, rule.Value.HoursOverrides.Keys);
                    foreach (var moon in rule.Value.Moons.Keys.Where(m => m != ContentKeys.AnyMoon))
                    {
                        refs.Moons.Add(moon);
                    }
                    refs.Interiors.UnionWith(rule.Value.InteriorModifiers.Keys);
                    refs.Weathers.UnionWith(rule.Value.WeatherModifiers.Keys);
                    foreach (var combo in rule.Value.Combos.Keys)
                    {
                        var parts = combo.Split(ContentKeys.ComboSeparator);
                        refs.Moons.Add(parts[0]);
                        if (parts.Length == 3)
                        {
                            refs.Interiors.Add(parts[1]);
                            refs.Weathers.Add(parts[2]);
                        }
                        else
                        {
                            (rule.Key.UsesInteriorContext() ? refs.InteriorsOrWeathers : refs.Weathers).Add(parts[1]);
                        }
                    }
                }
            }
            return refs;
        }

        /// <summary>
        /// Keys of "overrides": "weather", "moon|interior" or "moon|weather" (the second part an interior or a weather),
        /// "moon|interior|weather".
        /// </summary>
        private static void AddOverrideKeys(ContentReferences refs, IEnumerable<string> keys)
        {
            foreach (var key in keys)
            {
                var parts = key.Split(ContentKeys.ComboSeparator);
                switch (parts.Length)
                {
                    case 1:
                        refs.Weathers.Add(parts[0]);
                        break;
                    case 2:
                        refs.Moons.Add(parts[0]);
                        refs.InteriorsOrWeathers.Add(parts[1]);
                        break;
                    default:
                        refs.Moons.Add(parts[0]);
                        refs.Interiors.Add(parts[1]);
                        refs.Weathers.Add(parts[2]);
                        break;
                }
            }
        }
    }
}
