using System.Collections.Generic;
using System.Linq;
using SpawnControl.Content;
using SpawnControl.Core;

namespace SpawnControl.Spawning
{
    /// <summary>
    /// Today's rhythm settings, read by the wave hooks on the host: draws per wave, the weed budget and the
    /// enemies' clock windows. Set at landing from the config, cleared at the end of the day. While inactive
    /// (no landing applied, challenge moon, unknown moon), the hooks leave the game alone.
    /// </summary>
    internal static class WaveRules
    {
        private static readonly Dictionary<EnemyType, (TimeWindow window, string key)> Windows =
            new Dictionary<EnemyType, (TimeWindow, string)>();

        private static readonly WaveCounter[] Counters = Pools.All.Select(_ => new WaveCounter(null)).ToArray();

        public static bool Active { get; private set; }

        /// <summary>Moon key of today's landing, for the logs.</summary>
        public static string Moon { get; private set; }

        /// <summary>Today's weed budget, or null to keep the game's fixed budget.</summary>
        public static int? WeedBudget { get; private set; }

        public static bool HasWindows => Windows.Count > 0;

        /// <summary>Pools that had a wave since the last wave summary.</summary>
        public static readonly bool[] Ran = new bool[Pools.All.Count];

        /// <summary>Enemies kept out of a draw by their clock window since the last wave summary.</summary>
        public static readonly SortedSet<string> OutOfHours = new SortedSet<string>(ContentKeys.Comparer);

        /// <summary>Forgets what the wave summary collected.</summary>
        public static void ResetReport()
        {
            for (var i = 0; i < Ran.Length; i++)
            {
                Ran[i] = false;
            }
            OutOfHours.Clear();
        }

        public static void StartDay(SpawnConfig config, ContentIndex index, string moon, IEnumerable<SpawnableEnemyWithRarity> entries)
        {
            Clear();
            Moon = moon;
            foreach (var pool in Pools.All)
            {
                Counters[(int)pool] = new WaveCounter(MoonResolver.PerWave(config, moon, pool));
            }
            WeedBudget = MoonResolver.Power(config, moon, Pool.Weeds);
            foreach (var type in entries.Where(e => e?.enemyType != null).Select(e => e.enemyType).Distinct())
            {
                var key = index.EnemyKey(type);
                var hours = key != null ? config.Enemy(key)?.Hours : null;
                if (hours != null)
                {
                    Windows[type] = (hours, key);
                }
            }
            Active = true;
        }

        public static void Clear()
        {
            Active = false;
            Moon = null;
            WeedBudget = null;
            Windows.Clear();
            ResetReport();
            for (var i = 0; i < Counters.Length; i++)
            {
                Counters[i] = new WaveCounter(null);
            }
        }

        public static WaveCounter Counter(Pool pool) => Counters[(int)pool];

        /// <summary>The enemy's clock window and key, or false when it may be drawn at any time.</summary>
        public static bool TryGetWindow(EnemyType type, out TimeWindow window, out string key)
        {
            if (type != null && Windows.TryGetValue(type, out var found))
            {
                (window, key) = found;
                return true;
            }
            window = null;
            key = null;
            return false;
        }
    }
}
