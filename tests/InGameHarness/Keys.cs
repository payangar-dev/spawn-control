using System;
using System.Collections.Generic;
using Dawn;
using DunGen.Graph;

namespace SpawnControl.InGameHarness
{
    /// <summary>DawnLib keys of the game objects, resolved the way the config names them.</summary>
    internal static class Keys
    {
        public static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;

        private static Dictionary<EnemyType, string> enemyKeys;

        public static string Enemy(EnemyType type)
        {
            if (type == null)
            {
                return "null";
            }
            if (enemyKeys == null && LethalContent.Enemies.IsFrozen)
            {
                enemyKeys = new Dictionary<EnemyType, string>();
                foreach (var info in LethalContent.Enemies.Values)
                {
                    if (info.EnemyType == null)
                    {
                        continue;
                    }
                    enemyKeys[info.EnemyType] = info.Key.ToString();
                    var canonical = Canonical(info.EnemyType);
                    if (!enemyKeys.ContainsKey(canonical))
                    {
                        enemyKeys[canonical] = info.Key.ToString();
                    }
                }
            }
            if (enemyKeys != null && (enemyKeys.TryGetValue(type, out var key) || enemyKeys.TryGetValue(Canonical(type), out key)))
            {
                return key;
            }
            return "?" + type.enemyName;
        }

        /// <summary>The EnemyType the enemy's prefab carries.</summary>
        public static EnemyType Canonical(EnemyType type)
        {
            var ai = type.enemyPrefab != null ? type.enemyPrefab.GetComponent<EnemyAI>() : null;
            return ai != null && ai.enemyType != null ? ai.enemyType : type;
        }

        public static string Moon(SelectableLevel level) => level?.GetDawnInfo()?.Key.ToString();

        public static string Interior(DungeonFlow flow) =>
            flow == null ? "null" : flow.TryGetDawnInfo(out var info) ? info.Key.ToString() : "?" + flow.name;

        public static string Interior(RoundManager roundManager, int id) =>
            roundManager.dungeonFlowTypes != null && id >= 0 && id < roundManager.dungeonFlowTypes.Length
                ? Interior(roundManager.dungeonFlowTypes[id].dungeonFlow)
                : "?id" + id;
    }
}
