using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Core;
using SpawnControl.Spawning;

namespace SpawnControl.Landing
{
    /// <summary>
    /// Applies the config to the game at landing, on every machine, and puts the game back at the end of the day.
    /// </summary>
    /// <remarks>
    /// The values the mod changes live in objects shared for the whole session (SelectableLevel, EnemyType,
    /// RoundManager) that the game never resets. Each landing starts from the game's values of that landing
    /// (the previous day is always restored first) and the config; nothing is computed from the mod's own output.
    /// </remarks>
    internal static class LandingApplier
    {
        private static readonly AccessTools.FieldRef<RoundManager, int> RushIndex =
            AccessTools.FieldRefAccess<RoundManager, int>("enemyRushIndex");

        private static readonly UndoLog Undo = new UndoLog();

        /// <summary>Enemies whose daily count is kept across pools today (see <see cref="SharedDailyCounts{TEnemy}"/>).</summary>
        internal static readonly SharedDailyCounts<EnemyType> SharedCounts = new SharedDailyCounts<EnemyType>();

        /// <summary>Power and daily maximum written today, checked again once the other mods' landing code ran.</summary>
        private static readonly List<(EnemyType type, string key, float? power, int? maxPerDay)> EnemyValues =
            new List<(EnemyType, string, float?, int?)>();

        /// <summary>Values already reported today as changed by another mod after landing, by enemy key and field.</summary>
        private static readonly HashSet<(string key, string field)> ReportedChanges = new HashSet<(string, string)>();

        private static SpawnConfig checkedConfig;

        /// <summary>Map seed, moon and weather of today's first landing; null once the day ended.</summary>
        private static (int seed, string moon, string weather)? landing;

        /// <summary>
        /// Loads the config and, on the host, writes the discovery file as soon as the content is known, in the lobby.
        /// Called more than once per lobby: every step does its work once.
        /// </summary>
        public static void Prepare()
        {
            DiscoveryWriter.TryWrite();
            ConfigStore.Refresh();
            var index = ContentIndex.Get();
            if (index != null)
            {
                CheckConfig(ConfigStore.Current, index);
            }
        }

        /// <summary>Called after RoundManager.RefreshEnemiesList, once the interior is generated.</summary>
        public static void Apply(RoundManager roundManager)
        {
            var leftOver = !Undo.IsEmpty;
            if (leftOver)
            {
                // The end of the previous day was missed, or a mod called RefreshEnemiesList again during the day
                // (HeavyItemSCPs does when SCP-427-1 spawns).
                Log.Info("Values the mod set earlier are still in place: putting them back before applying the config again.");
            }
            Restore(endOfDay: false);
            if (leftOver)
            {
                ResetGameBudgets(roundManager);
            }
            var index = ContentIndex.Get();
            if (index == null)
            {
                Log.Warning("DawnLib's registries are not frozen yet: the config is not applied to this landing.");
                return;
            }
            // Not read again here: the host read it when the lever was pulled and sent that very config to the clients.
            var config = ConfigStore.Current;
            CheckConfig(config, index);

            if (StartOfRound.Instance.isChallengeFile)
            {
                Log.Info("Challenge moon: enemy spawning is left to the game.");
                return;
            }
            var level = roundManager.currentLevel;
            var moon = ContentIndex.MoonKey(level);
            if (moon == null)
            {
                Log.Warning($"Moon \"{level.PlanetName}\" has no DawnLib key: the config is not applied to it.");
                return;
            }
            var interior = ContentIndex.InteriorKey(CurrentFlow(roundManager));
            var weather = LandingWeather(moon, ContentIndex.WeatherKey(level));
            Log.Debug($"Landing on {moon}, interior {interior ?? "unknown"}, weather {weather ?? "unknown"}.");
            // The weather is fixed in orbit and the same on every machine (StartOfRound.SetPlanetsWeather from the
            // seed, or WeatherRegistry's synced weathers): everything below follows the weather at landing, and a
            // weather change during the day replays nothing.
            if (MoonResolver.WeatherBlock(config, moon, weather) != null)
            {
                Log.Info($"Settings of {moon} for the weather {weather} apply today.");
            }

            var rushIndex = RushIndex(roundManager);
            var rushed = rushIndex >= 0 && rushIndex < level.Enemies.Count ? level.Enemies[rushIndex]?.enemyType : null;
            var rushedWeight = rushed != null ? level.Enemies[rushIndex].rarity : 0;

            var lists = new List<(Pool pool, List<SpawnableEnemyWithRarity> list)>
            {
                (Pool.Inside, level.Enemies),
                (Pool.Outside, level.OutsideEnemies),
                (Pool.Daytime, level.DaytimeEnemies),
                (Pool.Weeds, roundManager.WeedEnemies),
            };
            var crossPool = Dependencies.IsLoaded(Dependencies.StarlancerAIFix);
            var forcedEntry = ForcedEntry(level, index, config, moon, weather);
            var after = new Dictionary<Pool, IReadOnlyList<PoolEntry>>();
            foreach (var (pool, list) in lists.Where(l => l.list != null))
            {
                after[pool] = ApplyPool(index, config, pool, list, moon, interior, weather, crossPool, key => AppendedType(index, level, pool, key),
                    pool == Pool.Inside ? forcedEntry : null);
            }

            KeepEnemyRush(roundManager, index, rushIndex, rushed, rushedWeight);
            ApplyBudgets(roundManager, config, moon, weather, rushed != null);
            ApplyWaveInterval(roundManager, config, moon, weather);
            ApplyForcedEnemy(level, index, config, moon, weather);
            ApplyEnemyValues(index, config, moon, interior, weather, lists.Where(l => l.list != null).SelectMany(l => l.list));
            ShareDailyCounts(config, lists.Where(l => l.list != null).Select(l => l.list), index, after);
            StartWaves(config, index, moon, interior, weather, lists.Where(l => l.list != null));
            StartInsideNests(index, config, level, moon, crossPool);
        }

        /// <summary>
        /// The nest enemies (EnemyAI.Start handles nests for enemies flagged outside that have a nest prefab) the config
        /// gives an inside weight above 0 today: they get inside nests (see <see cref="InsideNests"/>). Every machine
        /// computes the same set, from the same config and list. Enemies the config does not weigh inside keep the game's
        /// behavior, and so does everything without StarlancerAIFix, which turns their AI to the inside.
        /// </summary>
        private static void StartInsideNests(ContentIndex index, SpawnConfig config, SelectableLevel level, string moon, bool crossPool)
        {
            var nestEnemies = level.Enemies
                .Where(e => e?.enemyType != null && e.rarity > 0)
                .Select(e => (key: index.EnemyKey(e.enemyType), type: ContentIndex.Canonical(e.enemyType)))
                .Where(e => e.key != null && config.Enemy(e.key)?.Pool(Pool.Inside)?.SetsWeights == true && e.type.isOutsideEnemy && e.type.nestSpawnPrefab != null)
                .ToList();
            if (nestEnemies.Count == 0)
            {
                return;
            }
            var keys = string.Join(", ", nestEnemies.Select(e => e.key).Distinct().OrderBy(k => k, ContentKeys.Comparer));
            if (!crossPool)
            {
                Log.Warning($"Inside pool on {moon}: {keys} need a nest and StarlancerAIFix to spawn inside; without it the game handles them as it would.");
                return;
            }
            InsideNests.StartDay(nestEnemies.Select(e => e.type));
            Log.Info($"Inside pool on {moon}: {keys} get inside nests today.");
        }

        /// <summary>
        /// Called after RoundManager.FinishGeneratingNewLevelClientRpc, once the other mods' landing code ran.
        /// JLL writes its per-moon power and maximum there (JLevelPropertyRegistry.ApplyLevelOverrides), after
        /// RefreshEnemiesList: the config is the host's word, so its values are written again.
        /// </summary>
        public static void Reassert()
        {
            foreach (var (type, key, power, maxPerDay) in EnemyValues)
            {
                if (type == null)
                {
                    continue;
                }
                if (power != null && type.PowerLevel != power.Value)
                {
                    Log.Info($"{key}: power was changed to {type.PowerLevel} by another mod at landing; set back to {power.Value}.");
                    type.PowerLevel = power.Value;
                }
                if (maxPerDay != null && type.MaxCount != maxPerDay.Value)
                {
                    Log.Info($"{key}: daily maximum was changed to {type.MaxCount} by another mod at landing; set back to {maxPerDay.Value}.");
                    type.MaxCount = maxPerDay.Value;
                }
            }
        }

        /// <summary>
        /// Host, after each wave: logs once per day a power or daily maximum that another mod wrote after landing
        /// (BarberFixes writes the Barber's maximum before every wave). The value is left as found.
        /// </summary>
        public static void ReportChangedValues()
        {
            foreach (var (type, key, power, maxPerDay) in EnemyValues)
            {
                if (type == null)
                {
                    continue;
                }
                if (power != null && type.PowerLevel != power.Value && ReportedChanges.Add((key, nameof(type.PowerLevel))))
                {
                    Log.Warning($"{key}: power was changed to {type.PowerLevel} by another mod during the day (config: {power.Value}).");
                }
                if (maxPerDay != null && type.MaxCount != maxPerDay.Value && ReportedChanges.Add((key, nameof(type.MaxCount))))
                {
                    Log.Warning($"{key}: daily maximum was changed to {type.MaxCount} by another mod during the day (config: {maxPerDay.Value}).");
                }
            }
        }

        /// <summary>Puts back everything the mod changed today. Called at the end of the day and when leaving the lobby.</summary>
        /// <param name="endOfDay">False when <see cref="Apply"/> starts over: the pools' day counts are kept for a mid-day call.</param>
        public static void Restore(bool endOfDay = true)
        {
            SharedCounts.Clear();
            EnemyValues.Clear();
            ReportedChanges.Clear();
            if (endOfDay)
            {
                WaveRules.EndDay();
                InsideNests.EndDay();
                landing = null;
            }
            else
            {
                WaveRules.Clear();
                InsideNests.Clear();
            }
            if (Undo.IsEmpty)
            {
                return;
            }
            Undo.Restore();
            Log.Debug("Game values restored.");
        }

        /// <summary>
        /// The weather of the day's landing. A mid-day call of <see cref="Apply"/> (same map seed and moon) keeps it,
        /// even when a weather mod has changed the moon's weather since: a weather change during the day replays nothing.
        /// </summary>
        private static string LandingWeather(string moon, string current)
        {
            var seed = StartOfRound.Instance.randomMapSeed;
            if (landing is { } day && day.seed == seed && ContentKeys.Comparer.Equals(day.moon, moon))
            {
                if (!ContentKeys.Comparer.Equals(day.weather ?? "", current ?? ""))
                {
                    Log.Info($"The weather changed to {current ?? "unknown"} during the day: the settings of the landing's weather ({day.weather ?? "unknown"}) stay.");
                }
                return day.weather;
            }
            landing = (seed, moon, current);
            return current;
        }

        /// <summary>The interior the dungeon generator was set to, or null before one is chosen.</summary>
        internal static DunGen.Graph.DungeonFlow CurrentFlow(RoundManager roundManager)
        {
            var runtime = roundManager.dungeonGenerator;
            return runtime != null && runtime.Generator != null ? runtime.Generator.DungeonFlow : null;
        }

        private static List<PoolEntry> Entries(ContentIndex index, List<SpawnableEnemyWithRarity> list) =>
            list.Select(e => new PoolEntry(e?.enemyType != null ? index.EnemyKey(e.enemyType) : null, e?.rarity ?? 0)).ToList();

        private static IReadOnlyList<PoolEntry> ApplyPool(ContentIndex index, SpawnConfig config, Pool pool,
            List<SpawnableEnemyWithRarity> list, string moon, string interior, string weather, bool crossPool, Func<string, EnemyType> appendedType,
            int? forcedEntry)
        {
            var before = Entries(index, list);
            var plan = PoolPlanner.Plan(config, pool, moon, interior, weather, before, key => Refusal(index, pool, key, crossPool), forcedEntry);
            for (var i = 0; i < before.Count; i++)
            {
                var entry = list[i];
                if (entry != null && entry.rarity != plan.Weights[i])
                {
                    Undo.Set(entry, nameof(entry.rarity), entry.rarity, plan.Weights[i], v => entry.rarity = v);
                }
            }
            foreach (var added in plan.Appended)
            {
                Undo.Append(list, new SpawnableEnemyWithRarity(appendedType(added.Enemy), added.Weight));
            }
            foreach (var refused in plan.Refused)
            {
                if (index.HasEnemy(refused.Enemy))
                {
                    Log.Warning($"{pool.JsonName()} pool on {moon}: {refused.Enemy} is not added ({refused.Reason}).");
                }
                else
                {
                    Log.Debug($"{pool.JsonName()} pool on {moon}: {refused.Enemy} is not added ({refused.Reason}).");
                }
            }

            var after = plan.Result(before);
            var changes = PoolListDiff.Changes(before, after);
            if (changes.Count > 0)
            {
                var context = (pool.UsesInteriorContext() ? (interior ?? "unknown interior") + ", " : "") + (weather ?? "unknown weather");
                Log.Info($"{pool.JsonName()} pool on {moon} ({context}): {string.Join(", ", changes)}.");
            }
            Log.Debug($"{pool.JsonName()} before: {PoolListDiff.Describe(before)}");
            Log.Debug($"{pool.JsonName()} after:  {(changes.Count == 0 ? "unchanged" : PoolListDiff.Describe(after))}");
            return after;
        }

        /// <summary>
        /// The EnemyType to append for <paramref name="key"/>. The inside and outside pools count spawns on their list
        /// entry's EnemyType (RoundManager.AssignRandomEnemyToVent, SpawnRandomOutsideEnemy): when the other of the two
        /// already lists the enemy, possibly as a duplicate asset, that very object is reused so the enemy keeps one
        /// daily count. The daytime and weed pools count on the prefab's EnemyType, which the index returns.
        /// </summary>
        private static EnemyType AppendedType(ContentIndex index, SelectableLevel level, Pool pool, string key)
        {
            var other = pool == Pool.Inside ? level.OutsideEnemies : pool == Pool.Outside ? level.Enemies : null;
            var listed = other?.FirstOrDefault(e => e?.enemyType != null && ContentKeys.Comparer.Equals(index.EnemyKey(e.enemyType), key))?.enemyType;
            return listed ?? index.EnemyType(key);
        }

        private static string Refusal(ContentIndex index, Pool pool, string key, bool crossPool)
        {
            var type = index.EnemyType(key);
            return type == null
                ? "no installed enemy has this key"
                : PlacementRules.RefusalReason(pool, ContentIndex.HomePool(type), type.requireNestObjectsToSpawn, crossPool, type.spawnFromWeeds);
        }

        /// <summary>
        /// The enemy rush is drawn by RefreshEnemiesList as an index into the inside list. The mod never reorders the
        /// list, so the index still points at the same enemy; it is looked up again by EnemyType all the same.
        /// </summary>
        private static void KeepEnemyRush(RoundManager roundManager, ContentIndex index, int rushIndex, EnemyType rushed, int weightBefore)
        {
            if (rushed == null)
            {
                return;
            }
            var enemies = roundManager.currentLevel.Enemies;
            var found = enemies.FindIndex(e => e != null && e.enemyType == rushed);
            if (found != rushIndex)
            {
                RushIndex(roundManager) = found;
            }
            var key = index.EnemyKey(rushed) ?? rushed.enemyName;
            Log.Debug($"Enemy rush on {key} today, inside list index {found}, inside budget {roundManager.currentMaxInsidePower}.");
            // The config's weight may sit on another entry of the enemy (PoolPlanner): look at its total.
            var rushKey = index.EnemyKey(rushed);
            var weightNow = found < 0 ? 0 : rushKey == null ? enemies[found].rarity
                : enemies.Where(e => e?.enemyType != null && ContentKeys.Comparer.Equals(index.EnemyKey(e.enemyType), rushKey)).Sum(e => e.rarity);
            if (found >= 0 && weightNow == 0 && weightBefore > 0)
            {
                Log.Info($"Enemy rush on {key} today: it spawns even though the config sets its inside weight to 0, as the game does for a rush.");
            }
        }

        /// <summary>
        /// Budgets live in the level (read again by the game at each landing and wave) and, for inside and outside,
        /// in RoundManager.currentMax*Power, which RefreshEnemiesList has just set for the day.
        /// </summary>
        private static void ApplyBudgets(RoundManager roundManager, SpawnConfig config, string moon, string weather, bool enemyRush)
        {
            var level = roundManager.currentLevel;
            var inside = MoonResolver.Power(config, moon, weather, Pool.Inside);
            if (inside != null)
            {
                Undo.Set(level, nameof(level.maxEnemyPowerCount), level.maxEnemyPowerCount, inside.Value, v => level.maxEnemyPowerCount = v);
                if (enemyRush)
                {
                    Log.Info($"inside power on {moon}: {inside.Value}, but the enemy rush keeps today's budget of {roundManager.currentMaxInsidePower}.");
                }
                else
                {
                    roundManager.currentMaxInsidePower = inside.Value;
                    Log.Info($"inside power on {moon}: {inside.Value}.");
                }
            }
            var outside = MoonResolver.Power(config, moon, weather, Pool.Outside);
            if (outside != null)
            {
                Undo.Set(level, nameof(level.maxOutsideEnemyPowerCount), level.maxOutsideEnemyPowerCount, outside.Value, v => level.maxOutsideEnemyPowerCount = v);
                roundManager.currentMaxOutsidePower = outside.Value;
                Log.Info($"outside power on {moon}: {outside.Value}.");
            }
            var daytime = MoonResolver.Power(config, moon, weather, Pool.Daytime);
            if (daytime != null)
            {
                // The daytime pool has no RoundManager budget: SpawnDaytimeEnemiesOutside reads the level's.
                Undo.Set(level, nameof(level.maxDaytimeEnemyPowerCount), level.maxDaytimeEnemyPowerCount, daytime.Value, v => level.maxDaytimeEnemyPowerCount = v);
                Log.Info($"daytime power on {moon}: {daytime.Value}.");
            }
        }

        /// <summary>
        /// RefreshEnemiesList set today's budgets from level values the mod had changed: set them again from the
        /// restored level, as it does (a rush keeps its own inside budget, a challenge moon is left alone).
        /// </summary>
        private static void ResetGameBudgets(RoundManager roundManager)
        {
            if (StartOfRound.Instance.isChallengeFile)
            {
                return;
            }
            var level = roundManager.currentLevel;
            if (RushIndex(roundManager) < 0)
            {
                roundManager.currentMaxInsidePower = level.maxEnemyPowerCount;
            }
            roundManager.currentMaxOutsidePower = level.maxOutsideEnemyPowerCount;
        }

        private static void ApplyWaveInterval(RoundManager roundManager, SpawnConfig config, string moon, string weather)
        {
            var hours = MoonResolver.WaveIntervalHours(config, moon, weather);
            if (hours == null)
            {
                return;
            }
            Undo.Set(roundManager, nameof(roundManager.hourTimeBetweenEnemySpawnBatches), roundManager.hourTimeBetweenEnemySpawnBatches, hours.Value, v =>
            {
                // RoundManager is destroyed with the lobby; a new one starts from its own default.
                if (roundManager != null)
                {
                    roundManager.hourTimeBetweenEnemySpawnBatches = v;
                }
            });
            Log.Info($"Waves on {moon}: every {hours.Value} hour(s).");
        }

        /// <summary>Hands today's draws per wave and per day, weed budget and clock windows to the wave hooks (host only).</summary>
        private static void StartWaves(SpawnConfig config, ContentIndex index, string moon, string interior, string weather,
            IEnumerable<(Pool pool, List<SpawnableEnemyWithRarity> list)> lists)
        {
            WaveRules.StartDay(config, index, moon, interior, weather, StartOfRound.Instance.randomMapSeed, lists);
            foreach (var pool in Pools.All)
            {
                if (MoonResolver.PerWave(config, moon, weather, pool) is PerWave perWave)
                {
                    Log.Info($"{pool.JsonName()} draws per wave on {moon}: {perWave}.");
                }
                if (MoonResolver.MaxPerDay(config, moon, weather, pool) is int maxPerDay)
                {
                    Log.Info($"{pool.JsonName()} spawns per day on {moon}: at most {maxPerDay}.");
                }
            }
            if (WaveRules.WeedBudget is int weeds)
            {
                Log.Info($"weeds power on {moon}: {weeds} (the game's is {WeedBudget.Vanilla}).");
            }
        }

        /// <summary>
        /// The game matches the forced enemy against the inside list by EnemyType (RoundManager.AssignRandomEnemyToVent),
        /// so it is set to the very object the list holds. The level's OverrideEnemyRarity is replaced, never edited,
        /// so no other level sharing it is affected.
        /// </summary>
        private static void ApplyForcedEnemy(SelectableLevel level, ContentIndex index, SpawnConfig config, string moon, string weather)
        {
            var setting = MoonResolver.ForcedEnemy(config, moon, weather);
            if (setting == null)
            {
                return;
            }
            var type = ForcedType(level, index, setting);
            if (setting.Enemy != null && type == null)
            {
                Log.Warning($"Forced enemy on {moon}: no installed enemy has the key {setting.Enemy}; the game's forced enemy is kept.");
                return;
            }
            var value = new OverrideEnemyRarity { overrideEnemy = type, percentageChance = type == null ? 0f : setting.Chance };
            Undo.Set(level, nameof(level.specialEnemyRarity), level.specialEnemyRarity, value, v => level.specialEnemyRarity = v);
            if (type == null)
            {
                Log.Info($"Forced enemy on {moon}: none.");
                return;
            }
            Log.Info($"Forced enemy on {moon}: {setting.Enemy}, chance {setting.Chance}.");
            var read = ForcedEnemyEntry.Index(HoldsType(level, type), setting.Chance);
            if (read == null || level.Enemies[read.Value].rarity <= 0)
            {
                Log.Warning($"Forced enemy on {moon}: {setting.Enemy} has no inside weight above 0 on the entry the game reads for it, so the game does not force it.");
            }
        }

        /// <summary>
        /// The inside entry the game will read for today's forced enemy, the config's or else the game's, so that the
        /// enemy's decided weight goes there. Taken before the config's enemies are appended: those have a single entry.
        /// </summary>
        private static int? ForcedEntry(SelectableLevel level, ContentIndex index, SpawnConfig config, string moon, string weather)
        {
            var setting = MoonResolver.ForcedEnemy(config, moon, weather);
            var type = setting != null ? ForcedType(level, index, setting) : null;
            if (setting?.Enemy != null && type == null)
            {
                // ApplyForcedEnemy keeps the game's forced enemy when no installed enemy has the config's key.
                setting = null;
            }
            if (setting == null)
            {
                type = level.specialEnemyRarity?.overrideEnemy;
            }
            var chance = setting?.Chance ?? level.specialEnemyRarity?.percentageChance ?? 0f;
            return type == null ? null : ForcedEnemyEntry.Index(HoldsType(level, type), chance);
        }

        /// <summary>
        /// The EnemyType the level's forced enemy is set to for the config's setting: the first inside entry's with that
        /// key, else the installed one; null when the setting removes the forced enemy or no installed enemy has the key.
        /// </summary>
        private static EnemyType ForcedType(SelectableLevel level, ContentIndex index, ForcedEnemySetting setting) =>
            setting.Enemy == null ? null : ListedType(level, index, setting.Enemy) ?? index.EnemyType(setting.Enemy);

        /// <summary>The EnemyType of the first inside entry with this key: the object the forced enemy is set to.</summary>
        private static EnemyType ListedType(SelectableLevel level, ContentIndex index, string key) =>
            level.Enemies.FirstOrDefault(e => e?.enemyType != null && ContentKeys.Comparer.Equals(index.EnemyKey(e.enemyType), key))?.enemyType;

        /// <summary>For each inside entry, whether it holds this very EnemyType, as the game compares them.</summary>
        private static List<bool> HoldsType(SelectableLevel level, EnemyType type) =>
            level.Enemies.Select(e => e != null && e.enemyType == type).ToList();

        /// <summary>
        /// Power and daily maximum are per enemy, with the overrides of the day's moon, interior and weather. Written to
        /// every EnemyType object of the enemy: the one its prefab carries (counted once spawned) and the ones today's
        /// lists hold (checked when drawing). Written on every machine, though only the host reads them; nothing reads
        /// them between the interior's generation and this postfix: the game's outside nest prediction and the inside
        /// one run right after RefreshEnemiesList (RoundManager.FinishGeneratingNewLevelClientRpc), the waves later.
        /// </summary>
        private static void ApplyEnemyValues(ContentIndex index, SpawnConfig config, string moon, string interior, string weather,
            IEnumerable<SpawnableEnemyWithRarity> entries)
        {
            var listed = entries.Where(e => e?.enemyType != null).Select(e => e.enemyType).Distinct().ToList();
            foreach (var enemy in config.Enemies.OrderBy(e => e.Key, ContentKeys.Comparer))
            {
                var power = EnemyResolver.Power(enemy.Value, moon, interior, weather);
                var maxPerDay = EnemyResolver.MaxPerDay(enemy.Value, moon, interior, weather);
                var info = power != null || maxPerDay != null ? index.EnemyInfo(enemy.Key) : null;
                if (info == null)
                {
                    continue;
                }
                var types = new HashSet<EnemyType> { ContentIndex.Canonical(info.EnemyType), info.EnemyType };
                types.UnionWith(listed.Where(t => ContentKeys.Comparer.Equals(index.EnemyKey(t), enemy.Key)));
                foreach (var type in types)
                {
                    if (power != null)
                    {
                        Undo.Set(type, nameof(type.PowerLevel), type.PowerLevel, power.Value, v => type.PowerLevel = v);
                    }
                    if (maxPerDay != null)
                    {
                        Undo.Set(type, nameof(type.MaxCount), type.MaxCount, maxPerDay.Value, v => type.MaxCount = v);
                    }
                    EnemyValues.Add((type, enemy.Key, power, maxPerDay));
                }
                Log.Info($"{enemy.Key}:" + (power != null ? $" power {power.Value}" : "") + (maxPerDay != null ? $" max per day {maxPerDay.Value}" : "") + ".");
            }
        }

        private static void ShareDailyCounts(SpawnConfig config, IEnumerable<List<SpawnableEnemyWithRarity>> lists, ContentIndex index,
            IReadOnlyDictionary<Pool, IReadOnlyList<PoolEntry>> after)
        {
            var keys = SharedDailyCounts<EnemyType>.SharedKeys(config, after);
            var types = lists.SelectMany(l => l)
                .Where(e => e?.enemyType != null && keys.Contains(index.EnemyKey(e.enemyType) ?? ""))
                // Daytime and weed spawns count on the prefab's EnemyType, which can be another asset than the entry's.
                .SelectMany(e => new[] { e.enemyType, ContentIndex.Canonical(e.enemyType) })
                .Where(t => !ContentIndex.IsDawnHandled(t))
                .Distinct()
                .ToList();
            SharedCounts.StartDay(types);
            if (keys.Count > 0)
            {
                Log.Info($"Spawning from several pools today, each counted once against its daily maximum: {string.Join(", ", keys.OrderBy(k => k, ContentKeys.Comparer))}.");
            }
        }

        /// <summary>Reports, once per config, the keys no installed content has and the placements StarlancerAIFix would need.</summary>
        private static void CheckConfig(SpawnConfig config, ContentIndex index)
        {
            if (ReferenceEquals(config, checkedConfig))
            {
                return;
            }
            checkedConfig = config;
            var refs = ConfigChecks.References(config);
            Report("enemy", refs.Enemies, index.HasEnemy);
            Report("moon", refs.Moons, index.Moons.Contains);
            Report("interior", refs.Interiors, index.Interiors.Contains);
            Report("weather", refs.Weathers, index.Weathers.Contains);
            Report("interior or weather", refs.InteriorsOrWeathers, k => index.Interiors.Contains(k) || index.Weathers.Contains(k));

            var crossPool = Dependencies.IsLoaded(Dependencies.StarlancerAIFix);
            foreach (var placement in ConfigChecks.CrossPoolPlacements(config, k => index.EnemyType(k) is EnemyType t ? ContentIndex.HomePool(t) : (Pool?)null,
                k => index.EnemyType(k) is EnemyType t && t.spawnFromWeeds))
            {
                if (crossPool)
                {
                    Log.Info($"Config: {placement} (StarlancerAIFix handles its AI and power there).");
                }
                else
                {
                    Log.Warning($"Config: {placement}: StarlancerAIFix is not installed, so the enemy is not added to that pool where the game does not already list it.");
                }
            }
        }

        private static void Report(string kind, IEnumerable<string> keys, Func<string, bool> known)
        {
            foreach (var key in keys.Where(k => !known(k)))
            {
                Log.Warning($"Config: no installed {kind} has the key \"{key}\"; the settings that use it do nothing. Installed keys are in {DiscoveryWriter.FileName}.");
            }
        }
    }
}
