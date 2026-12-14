using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>Describes a pool's list and what changed in it, for the log.</summary>
    public static class PoolListDiff
    {
        /// <summary>"[a:x 5, ? 7]": every entry in order, "?" for an entry without a key.</summary>
        public static string Describe(IReadOnlyList<PoolEntry> entries) =>
            "[" + string.Join(", ", entries.Select(e => (e.Enemy ?? "?") + " " + e.Weight)) + "]";

        /// <summary>
        /// One item per change from <paramref name="before"/> to <paramref name="after"/>, compared by position:
        /// "a:x 5 -> 0" for a new weight, "+a:y 20" for an appended entry. An entry that moved or disappeared is
        /// reported as such: the mod never does it, so it points at a bug.
        /// </summary>
        public static IReadOnlyList<string> Changes(IReadOnlyList<PoolEntry> before, IReadOnlyList<PoolEntry> after)
        {
            var changes = new List<string>();
            for (var i = 0; i < before.Count; i++)
            {
                var old = before[i];
                if (i >= after.Count)
                {
                    changes.Add($"entry {i} ({old.Enemy ?? "?"}) removed");
                    continue;
                }
                var now = after[i];
                if (!ContentKeys.Comparer.Equals(old.Enemy, now.Enemy))
                {
                    changes.Add($"entry {i} changed from {old.Enemy ?? "?"} to {now.Enemy ?? "?"}");
                }
                else if (old.Weight != now.Weight)
                {
                    changes.Add($"{old.Enemy ?? "?"} {old.Weight} -> {now.Weight}");
                }
            }
            for (var i = before.Count; i < after.Count; i++)
            {
                changes.Add($"+{after[i].Enemy ?? "?"} {after[i].Weight}");
            }
            return changes;
        }
    }
}
