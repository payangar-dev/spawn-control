using System;
using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.InGameHarness
{
    /// <summary>One value SpawnControl changed at landing: what it was, and how to read it now.</summary>
    internal sealed class Change
    {
        public Change(string what, string before, Func<string> now)
        {
            What = what;
            Before = before;
            Now = now;
        }

        /// <summary>Stable name of the value, the same from one landing to the next.</summary>
        public string What { get; }

        /// <summary>The game's value, before SpawnControl applied the config.</summary>
        public string Before { get; }

        public Func<string> Now { get; }

        public override string ToString() => $"{What}: {Before} -> {Now()}";
    }

    /// <summary>
    /// The spawn state of the current level held by object (list entries, EnemyType assets), so that the values
    /// SpawnControl changes can be told apart from what other mods change during the day, whatever they reorder.
    /// </summary>
    internal sealed class LandingState
    {
        private static readonly string[] PoolNames = { "inside", "outside", "daytime", "weeds" };

        private readonly RoundManager roundManager;
        private readonly SelectableLevel level;
        private readonly List<SpawnableEnemyWithRarity>[] lists;
        private readonly Dictionary<SpawnableEnemyWithRarity, int>[] rarities;
        private readonly Dictionary<string, string> fields;
        private readonly Dictionary<EnemyType, string> enemies = new Dictionary<EnemyType, string>();

        private LandingState(RoundManager roundManager)
        {
            this.roundManager = roundManager;
            level = roundManager.currentLevel;
            lists = new[] { level.Enemies, level.OutsideEnemies, level.DaytimeEnemies, roundManager.WeedEnemies };
            rarities = lists.Select(l => (l ?? new List<SpawnableEnemyWithRarity>()).Where(e => e != null).Distinct().ToDictionary(e => e, e => e.rarity)).ToArray();
            fields = Fields();
            foreach (var type in lists.Where(l => l != null).SelectMany(l => l).Where(e => e?.enemyType != null)
                .SelectMany(e => new[] { e.enemyType, Keys.Canonical(e.enemyType) }).Distinct())
            {
                enemies[type] = Values(type);
            }
        }

        public static LandingState Capture(RoundManager roundManager) => new LandingState(roundManager);

        /// <summary>Every value that differs now from the captured state, with a way to read it again later.</summary>
        public List<Change> ChangesSinceCapture()
        {
            var changes = new List<Change>();
            for (var pool = 0; pool < lists.Length; pool++)
            {
                var list = lists[pool];
                if (list == null)
                {
                    continue;
                }
                var seen = new Dictionary<string, int>(Keys.Comparer);
                foreach (var entry in list.Where(e => e != null))
                {
                    var key = Keys.Enemy(entry.enemyType);
                    seen.TryGetValue(key, out var occurrence);
                    seen[key] = occurrence + 1;
                    var name = PoolNames[pool];
                    if (!rarities[pool].TryGetValue(entry, out var before))
                    {
                        var owner = list;
                        var added = entry;
                        changes.Add(new Change($"{name} appended {key}", "absent", () => owner.Contains(added) ? $"present ({added.rarity})" : "absent"));
                    }
                    else if (entry.rarity != before)
                    {
                        var changed = entry;
                        changes.Add(new Change($"{name} {key}[{occurrence}]", before.ToString(), () => changed.rarity.ToString()));
                    }
                }
            }
            var now = Fields();
            foreach (var field in fields.Where(f => now[f.Key] != f.Value))
            {
                var name = field.Key;
                changes.Add(new Change(name, field.Value, () => Fields()[name]));
            }
            foreach (var enemy in enemies.Where(e => Values(e.Key) != e.Value))
            {
                var type = enemy.Key;
                changes.Add(new Change($"enemy {Keys.Enemy(type)} #{type.GetInstanceID()}", enemy.Value, () => Values(type)));
            }
            return changes;
        }

        private Dictionary<string, string> Fields()
        {
            var special = level.specialEnemyRarity;
            return new Dictionary<string, string>
            {
                ["power.inside"] = level.maxEnemyPowerCount.ToString(),
                ["power.outside"] = level.maxOutsideEnemyPowerCount.ToString(),
                ["power.daytime"] = level.maxDaytimeEnemyPowerCount.ToString(),
                ["wave_interval_hours"] = roundManager != null ? roundManager.hourTimeBetweenEnemySpawnBatches.ToString() : "no RoundManager",
                ["forced_enemy"] = special == null ? "none"
                    : $"{(special.overrideEnemy != null ? Keys.Enemy(special.overrideEnemy) : "none")} {special.percentageChance} #{special.GetHashCode()}",
            };
        }

        private static string Values(EnemyType type) => $"power {type.PowerLevel} max {type.MaxCount}";
    }
}
