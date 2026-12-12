using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// The spawn state SpawnControl may touch on the current level, as field name to text, so that two moments
    /// can be compared field by field.
    /// </summary>
    internal sealed class Snapshot
    {
        private static readonly AccessTools.FieldRef<RoundManager, int> RushIndex =
            AccessTools.FieldRefAccess<RoundManager, int>("enemyRushIndex");

        private readonly SortedDictionary<string, string> fields = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, string> Fields => fields;

        /// <param name="withDayValues">Also the values the game sets anew each landing (RoundManager budgets, enemy rush).</param>
        public static Snapshot Take(RoundManager roundManager, bool withDayValues)
        {
            var snapshot = new Snapshot();
            var level = roundManager.currentLevel;
            var f = snapshot.fields;
            f["moon"] = Keys.Moon(level);
            snapshot.AddList("inside", level.Enemies);
            snapshot.AddList("outside", level.OutsideEnemies);
            snapshot.AddList("daytime", level.DaytimeEnemies);
            snapshot.AddList("weeds", roundManager.WeedEnemies);
            f["power.inside"] = level.maxEnemyPowerCount.ToString();
            f["power.outside"] = level.maxOutsideEnemyPowerCount.ToString();
            f["power.daytime"] = level.maxDaytimeEnemyPowerCount.ToString();
            f["wave_interval_hours"] = roundManager.hourTimeBetweenEnemySpawnBatches.ToString();
            var special = level.specialEnemyRarity;
            f["forced_enemy"] = special == null ? "none" : $"{(special.overrideEnemy != null ? Keys.Enemy(special.overrideEnemy) : "none")} {special.percentageChance}";
            if (withDayValues)
            {
                f["current.inside"] = roundManager.currentMaxInsidePower.ToString();
                f["current.outside"] = roundManager.currentMaxOutsidePower.ToString();
                f["rush"] = RushIndex(roundManager).ToString();
            }
            var types = new[] { level.Enemies, level.OutsideEnemies, level.DaytimeEnemies, roundManager.WeedEnemies }
                .Where(l => l != null).SelectMany(l => l).Where(e => e?.enemyType != null)
                .SelectMany(e => new[] { e.enemyType, Keys.Canonical(e.enemyType) }).Distinct();
            foreach (var type in types)
            {
                f[$"enemy {Keys.Enemy(type)} #{type.GetInstanceID()}"] = $"power {type.PowerLevel} max {type.MaxCount}";
            }
            return snapshot;
        }

        /// <summary>The enemy keys listed in any pool.</summary>
        public ISet<string> EnemyKeys() =>
            new HashSet<string>(fields.Where(f => f.Key.Contains("[")).Select(f => f.Value.Split(' ')[0]), Keys.Comparer);

        /// <summary>The total weight of an enemy's entries in a pool's list, or null when the list does not have it.</summary>
        public int? PoolWeight(string pool, string enemy)
        {
            int? total = null;
            foreach (var field in fields.Where(f => f.Key.StartsWith(pool + "[", StringComparison.Ordinal)))
            {
                // "key weight"; a key without DawnLib info is "?" + the enemy's name, which may hold spaces.
                var space = field.Value.LastIndexOf(' ');
                if (space > 0 && Keys.Comparer.Equals(field.Value.Substring(0, space), enemy) && int.TryParse(field.Value.Substring(space + 1), out var weight))
                {
                    total = (total ?? 0) + weight;
                }
            }
            return total;
        }

        /// <summary>"field: a -> b" for every field that differs, ignoring the fields <paramref name="ignore"/> selects.</summary>
        public List<string> Diff(Snapshot other, Func<string, bool> ignore = null)
        {
            var result = new List<string>();
            foreach (var key in fields.Keys.Union(other.fields.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                if (ignore != null && ignore(key))
                {
                    continue;
                }
                fields.TryGetValue(key, out var a);
                other.fields.TryGetValue(key, out var b);
                if (a != b)
                {
                    result.Add($"{key}: {a ?? "(absent)"} -> {b ?? "(absent)"}");
                }
            }
            return result;
        }

        private void AddList(string pool, List<SpawnableEnemyWithRarity> list)
        {
            if (list == null)
            {
                fields[pool + ".count"] = "null";
                return;
            }
            fields[pool + ".count"] = list.Count.ToString();
            for (var i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                fields[$"{pool}[{i:000}]"] = entry == null ? "null" : $"{Keys.Enemy(entry.enemyType)} {entry.rarity}";
            }
        }
    }
}
