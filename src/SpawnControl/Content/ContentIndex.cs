using System.Collections.Generic;
using System.Linq;
using Dawn;
using DunGen.Graph;
using SpawnControl.Core;

namespace SpawnControl.Content
{
    /// <summary>
    /// The installed content by DawnLib key, built from DawnLib's registries once they are frozen.
    /// Enemies are matched by object, never by display name: several EnemyType assets can share a name.
    /// </summary>
    internal sealed class ContentIndex
    {
        /// <summary>Key of the "no weather" context (DawnLib's WeatherKeys.None: no WeatherEffect stands for it).</summary>
        public static readonly string NoWeather = WeatherKeys.None.ToString();

        private static ContentIndex instance;

        private readonly Dictionary<EnemyType, string> enemyKeys = new Dictionary<EnemyType, string>();
        private readonly Dictionary<string, DawnEnemyInfo> enemies = new Dictionary<string, DawnEnemyInfo>(ContentKeys.Comparer);
        private readonly Dictionary<string, DungeonFlow> interiorFlows = new Dictionary<string, DungeonFlow>(ContentKeys.Comparer);

        private ContentIndex()
        {
            foreach (var info in LethalContent.Enemies.Values)
            {
                if (info.EnemyType == null)
                {
                    continue;
                }
                var key = info.Key.ToString();
                enemies[key] = info;
                enemyKeys[info.EnemyType] = key;
                var canonical = Canonical(info.EnemyType);
                if (!enemyKeys.ContainsKey(canonical))
                {
                    enemyKeys[canonical] = key;
                }
            }
            Moons = new SortedSet<string>(LethalContent.Moons.Values.Select(m => m.Key.ToString()), ContentKeys.Comparer);
            foreach (var info in LethalContent.Dungeons.Values)
            {
                interiorFlows[info.Key.ToString()] = info.DungeonFlow;
            }
            Interiors = new SortedSet<string>(interiorFlows.Keys, ContentKeys.Comparer);
            Weathers = new SortedSet<string>(LethalContent.Weathers.Values.Select(w => w.Key.ToString()).Append(NoWeather), ContentKeys.Comparer);
        }

        /// <summary>The index, or null while DawnLib's registries are not all frozen.</summary>
        public static ContentIndex Get()
        {
            if (instance == null && IsReady)
            {
                instance = new ContentIndex();
            }
            return instance;
        }

        private static bool IsReady =>
            LethalContent.Enemies.IsFrozen && LethalContent.Moons.IsFrozen
            && LethalContent.Dungeons.IsFrozen && LethalContent.Weathers.IsFrozen;

        public ISet<string> Moons { get; }

        public ISet<string> Interiors { get; }

        public ISet<string> Weathers { get; }

        public IEnumerable<DawnEnemyInfo> EnemyInfos => enemies.Values;

        public bool HasEnemy(string key) => enemies.ContainsKey(key);

        /// <summary>The DungeonFlow of an interior key, or null when no installed interior has it.</summary>
        public DungeonFlow InteriorFlow(string key) => interiorFlows.TryGetValue(key, out var flow) ? flow : null;

        public DawnEnemyInfo EnemyInfo(string key) => enemies.TryGetValue(key, out var info) ? info : null;

        /// <summary>The EnemyType the game spawns for <paramref name="key"/>: the one its prefab carries.</summary>
        public EnemyType EnemyType(string key) => enemies.TryGetValue(key, out var info) ? Canonical(info.EnemyType) : null;

        /// <summary>Key of a list entry's EnemyType, or null when DawnLib does not know it.</summary>
        public string EnemyKey(EnemyType type)
        {
            if (type == null)
            {
                return null;
            }
            if (enemyKeys.TryGetValue(type, out var key))
            {
                return key;
            }
            // A duplicate asset of a registered enemy: the prefab it spawns tells which one.
            return enemyKeys.TryGetValue(Canonical(type), out key) ? key : null;
        }

        public static string MoonKey(SelectableLevel level) => level?.GetDawnInfo()?.Key.ToString();

        public static string InteriorKey(DungeonFlow flow) =>
            flow != null && flow.TryGetDawnInfo(out var info) ? info.Key.ToString() : null;

        /// <summary>
        /// Key of the level's current weather, read like DawnLib does (TimeOfDay.effects indexed by the level's
        /// weather, which WeatherRegistry extends with its own weathers); null when the effect is unknown.
        /// </summary>
        public static string WeatherKey(SelectableLevel level) => WeatherKey(level.currentWeather);

        /// <summary>Key of a weather type, read from TimeOfDay.effects like <see cref="WeatherKey(SelectableLevel)"/>; null when the effect is unknown.</summary>
        public static string WeatherKey(LevelWeatherType weather)
        {
            var index = (int)weather;
            if (index < 0)
            {
                return NoWeather;
            }
            var effects = TimeOfDay.Instance != null ? TimeOfDay.Instance.effects : null;
            if (effects == null || index >= effects.Length || effects[index] == null)
            {
                return null;
            }
            return WeatherKey(effects[index]);
        }

        /// <summary>
        /// Looked up in the registry each time: DawnLib points its entries at the WeatherEffect objects of the
        /// current lobby (WeatherRegistrationHandler.AddWeathersToRegistry runs on every Terminal.Start).
        /// </summary>
        public static string WeatherKey(WeatherEffect effect)
        {
            if (effect == null)
            {
                return null;
            }
            foreach (var info in LethalContent.Weathers.Values)
            {
                if (info.WeatherEffect == effect)
                {
                    return info.Key.ToString();
                }
            }
            return null;
        }

        /// <summary>The EnemyType the enemy's prefab carries: the one the game counts and checks once it spawns.</summary>
        public static EnemyType Canonical(EnemyType type)
        {
            var ai = type.enemyPrefab != null ? type.enemyPrefab.GetComponent<EnemyAI>() : null;
            return ai != null && ai.enemyType != null ? ai.enemyType : type;
        }

        /// <summary>
        /// The pool the enemy belongs to, read from the same flags the game uses to refund its power when it dies
        /// (EnemyAI.SubtractFromPowerLevel: daytime, then outside, then weeds, else inside).
        /// </summary>
        public static Pool HomePool(EnemyType type)
        {
            if (type.isDaytimeEnemy)
            {
                return Pool.Daytime;
            }
            if (type.isOutsideEnemy)
            {
                return Pool.Outside;
            }
            return type.spawnFromWeeds ? Pool.Weeds : Pool.Inside;
        }

        /// <summary>
        /// Whether DawnLib rewrites this enemy's weights and handles its daily count itself
        /// (EnemyRegistrationHandler.UpdateEnemyWeightsOnLevel, StopDawnEnemyResetting).
        /// </summary>
        public static bool IsDawnHandled(EnemyType type)
        {
            var info = type.GetDawnInfo();
            return info != null && !info.ShouldSkipRespectOverride();
        }
    }
}
