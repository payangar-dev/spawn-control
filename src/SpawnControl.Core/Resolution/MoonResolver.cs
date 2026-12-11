using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>Moon-level settings of the config.</summary>
    public static class MoonResolver
    {
        /// <summary>
        /// The interiors that can appear on <paramref name="moon"/> with their weight, sorted by key so that
        /// every machine draws from the same table. Null keeps the game's interiors. Interiors at 0 are left out.
        /// </summary>
        public static IReadOnlyList<KeyValuePair<string, int>>? Interiors(SpawnConfig config, string moon)
        {
            var table = config.Moon(moon)?.Interiors;
            return table?.Where(i => i.Value > 0).OrderBy(i => i.Key, ContentKeys.Comparer).ToList();
        }

        /// <summary>The moon's forced enemy: null keeps the game's, <see cref="ForcedEnemySetting.None"/> removes it.</summary>
        public static ForcedEnemySetting? ForcedEnemy(SpawnConfig config, string moon) => config.Moon(moon)?.ForcedEnemy;
    }
}
