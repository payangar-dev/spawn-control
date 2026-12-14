using System;
using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>The four enemy spawn pools of a moon.</summary>
    public enum Pool
    {
        /// <summary>Enemies spawned from vents inside the interior.</summary>
        Inside,
        /// <summary>Night enemies spawned outside.</summary>
        Outside,
        /// <summary>Day enemies spawned outside.</summary>
        Daytime,
        /// <summary>Enemies born from weed (mold) patches, outside.</summary>
        Weeds,
    }

    public static class Pools
    {
        public static readonly IReadOnlyList<Pool> All = new[] { Pool.Inside, Pool.Outside, Pool.Daytime, Pool.Weeds };

        /// <summary>The key of the pool in the JSON config.</summary>
        public static string JsonName(this Pool pool) => pool switch
        {
            Pool.Inside => "inside",
            Pool.Outside => "outside",
            Pool.Daytime => "daytime",
            Pool.Weeds => "weeds",
            _ => throw new ArgumentOutOfRangeException(nameof(pool)),
        };

        public static bool TryParse(string name, out Pool pool)
        {
            foreach (var candidate in All)
            {
                if (candidate.JsonName() == name)
                {
                    pool = candidate;
                    return true;
                }
            }
            pool = default;
            return false;
        }

        /// <summary>
        /// Whether the interior weighs on the pool: only the inside pool takes interior modifiers and combos. The
        /// weather weighs on every pool.
        /// </summary>
        public static bool UsesInteriorContext(this Pool pool) => pool == Pool.Inside;
    }
}
