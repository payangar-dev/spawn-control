using System.Collections.Generic;
using System.Linq;
using SpawnControl.Content;
using SpawnControl.Core;

namespace SpawnControl.Spawning
{
    /// <summary>
    /// Today's rhythm settings, read by the wave hooks on the host: draws per wave, spawns per day, the weed budget
    /// and the enemies' clock windows. Set at landing from the config, cleared at the end of the day. While inactive
    /// (no landing applied, challenge moon, unknown moon), the hooks leave the game alone.
    /// </summary>
    internal static class WaveRules
    {
        /// <summary>Per pool, the clock window of each enemy that has one in that pool today.</summary>
        private static readonly Dictionary<EnemyType, (TimeWindow window, string key)>[] Windows =
            Pools.All.Select(_ => new Dictionary<EnemyType, (TimeWindow, string)>()).ToArray();

        private static readonly WaveCounter[] Counters = Pools.All.Select(_ => new WaveCounter(null)).ToArray();

        private static readonly PoolDayCounter[] DayCounters = Pools.All.Select(_ => new PoolDayCounter(null)).ToArray();

        /// <summary>Map seed and moon of the day the day counts belong to; null once the day ended.</summary>
        private static (int seed, string moon)? countedDay;

        public static bool Active { get; private set; }

        /// <summary>Moon key of today's landing, for the logs.</summary>
        public static string Moon { get; private set; }

        /// <summary>Today's weed budget, or null to keep the game's fixed budget.</summary>
        public static int? WeedBudget { get; private set; }

        public static bool HasWindows(Pool pool) => Windows[(int)pool].Count > 0;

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

        /// <param name="seed">StartOfRound.randomMapSeed: with the moon, tells a mid-day call from a new day.</param>
        /// <param name="lists">Each pool's list for today: an enemy's window is resolved for the pool it is drawn from.</param>
        public static void StartDay(SpawnConfig config, ContentIndex index, string moon, string interior, string weather, int seed,
            IEnumerable<(Pool pool, List<SpawnableEnemyWithRarity> list)> lists)
        {
            // RefreshEnemiesList can run again during the day (see LandingApplier.Apply): the same day keeps its counts.
            var sameDay = countedDay is (int s, string m) && s == seed && ContentKeys.Comparer.Equals(m, moon);
            var spawned = DayCounters.Select(c => sameDay ? c.Count : 0).ToArray();
            Clear();
            Moon = moon;
            foreach (var pool in Pools.All)
            {
                Counters[(int)pool] = new WaveCounter(MoonResolver.PerWave(config, moon, weather, pool));
                DayCounters[(int)pool] = new PoolDayCounter(MoonResolver.MaxPerDay(config, moon, weather, pool), spawned[(int)pool]);
            }
            countedDay = (seed, moon);
            WeedBudget = MoonResolver.Power(config, moon, weather, Pool.Weeds);
            foreach (var (pool, list) in lists)
            {
                foreach (var type in list.Where(e => e?.enemyType != null).Select(e => e.enemyType).Distinct())
                {
                    // A moon's pool window also applies to enemies the config does not name and to those DawnLib does not know (logged by name).
                    var key = index.EnemyKey(type);
                    var enemy = key != null ? config.Enemy(key) : null;
                    var hours = EnemyResolver.Hours(config, enemy, pool, moon, interior, weather);
                    if (hours != null)
                    {
                        Windows[(int)pool][type] = (hours, key ?? type.enemyName);
                    }
                }
            }
            Active = true;
        }

        /// <summary>Stops the rules; the day counts stay until <see cref="EndDay"/>, for a mid-day <see cref="StartDay"/>.</summary>
        public static void Clear()
        {
            Active = false;
            Moon = null;
            WeedBudget = null;
            foreach (var windows in Windows)
            {
                windows.Clear();
            }
            ResetReport();
            for (var i = 0; i < Counters.Length; i++)
            {
                Counters[i] = new WaveCounter(null);
                DayCounters[i] = new PoolDayCounter(null, DayCounters[i].Count);
            }
        }

        /// <summary>The day is over: stops the rules and forgets the day counts.</summary>
        public static void EndDay()
        {
            Clear();
            countedDay = null;
            for (var i = 0; i < DayCounters.Length; i++)
            {
                DayCounters[i] = new PoolDayCounter(null);
            }
        }

        public static WaveCounter Counter(Pool pool) => Counters[(int)pool];

        /// <summary>The pool's spawns since landing, against its max_per_day.</summary>
        public static PoolDayCounter DayCounter(Pool pool) => DayCounters[(int)pool];

        /// <summary>The enemy's clock window in the pool and its key (its name when it has none), or false when it may be drawn there at any time.</summary>
        public static bool TryGetWindow(Pool pool, EnemyType type, out TimeWindow window, out string key)
        {
            if (type != null && Windows[(int)pool].TryGetValue(type, out var found))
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
