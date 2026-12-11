using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// Every assertion is one log line starting with "[HARNESS] PASS" or "[HARNESS] FAIL", so a run is judged by
    /// grepping the BepInEx log. Checks that run many times a day (one per wave or draw) are tallied and reported
    /// once per day through <see cref="Tally"/>; their failures are logged as they happen.
    /// </summary>
    internal static class Report
    {
        private static ManualLogSource log;
        private static readonly SortedDictionary<string, int> Tallies = new SortedDictionary<string, int>();

        public static int Passed { get; private set; }

        public static int Failed { get; private set; }

        public static void Init(ManualLogSource source) => log = source;

        public static void Pass(string what)
        {
            Passed++;
            log.LogInfo("[HARNESS] PASS " + what);
        }

        public static void Fail(string what)
        {
            Failed++;
            log.LogError("[HARNESS] FAIL " + what);
        }

        public static void Check(bool ok, string what, string detail = null)
        {
            if (ok)
            {
                Pass(what);
            }
            else
            {
                Fail(detail == null ? what : $"{what}: {detail}");
            }
        }

        public static void Info(string what) => log.LogInfo("[HARNESS] INFO " + what);

        /// <summary>Counts a repeated check that passed; reported by <see cref="FlushTallies"/>.</summary>
        public static void Tally(string what)
        {
            Tallies.TryGetValue(what, out var count);
            Tallies[what] = count + 1;
        }

        public static void FlushTallies(string context)
        {
            foreach (var tally in Tallies)
            {
                Pass($"{context}: {tally.Key} (x{tally.Value})");
            }
            Tallies.Clear();
        }

        public static string Join<T>(IEnumerable<T> items) => string.Join(", ", items.Select(i => i?.ToString() ?? "null"));
    }
}
