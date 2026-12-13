using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Core;
using SpawnControl.Landing;
using SpawnControl.Spawning;

namespace SpawnControl.Patches
{
    /// <summary>
    /// Host only. The rhythm of the spawn waves: draws per wave, spawns per day, the weed budget and the enemies' clock
    /// windows.
    /// </summary>
    /// <remarks>
    /// A wave of a pool is one call of its wave method: PlotOutEnemiesForNextHour (inside), SpawnEnemiesOutside,
    /// SpawnDaytimeEnemiesOutside, SpawnWeedEnemies. The game calls them from BeginEnemySpawning (inside only) and
    /// AdvanceHourAndSpawnNewBatchOfEnemies; SpawnCycleFixes adds an early wave of the outside pools in its
    /// BeginEnemySpawning prefix, through the same methods. A draw is one call of the pool's draw method; each wave
    /// method stops at the first draw that returns false, which is how the maximum ends a wave.
    /// Everything changed for a call is put back in a finalizer, so it holds even when the call throws.
    /// </remarks>
    [HarmonyPatch]
    internal static class WavePatches
    {
        private delegate bool DaytimeDraw(RoundManager roundManager, float timeUpToCurrentHour);

        private static readonly DaytimeDraw SpawnRandomDaytimeEnemy =
            AccessTools.MethodDelegate<DaytimeDraw>(AccessTools.Method(typeof(RoundManager), "SpawnRandomDaytimeEnemy"));

        private static readonly AccessTools.FieldRef<RoundManager, int> CurrentHour =
            AccessTools.FieldRefAccess<RoundManager, int>("currentHour");

        /// <summary>Entries set to 0 because their enemy is out of its hours, with their weight, per pool.</summary>
        private static readonly List<(SpawnableEnemyWithRarity entry, int rarity)>[] Hidden =
            Pools.All.Select(_ => new List<(SpawnableEnemyWithRarity, int)>()).ToArray();

        /// <summary>The game's minimum and the one written in its place for the current call, per pool.</summary>
        private static readonly (int game, int raised)?[] RaisedMinimum = new (int, int)?[Pools.All.Count];

        /// <summary>Whether the current draw of the pool was refused by the maximum.</summary>
        private static readonly bool[] Blocked = new bool[Pools.All.Count];

        /// <summary>Individuals already spawned (or assigned to a vent) when the current draw of the pool started.</summary>
        private static readonly int[] IndividualsBefore = new int[Pools.All.Count];

        /// <summary>Time argument of the last daytime draw of the wave, reused for the extra draws.</summary>
        private static float? daytimeDrawTime;

        /// <summary>Weed power shift applied for the current weed draw.</summary>
        private static float weedShift;

        private static bool? clockHourWaves;

        // Inside: the wave plots the vents for the coming hours; each draw is evaluated at its vent's opening time.

        /// <summary>Runs after SpawnCycleFixes' prefix, which may raise the game's minimum for the end of the quota.</summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void BeforeInsideWave(RoundManager __instance)
        {
            if (StartWave(__instance, Pool.Inside))
            {
                RaiseMinimum(Pool.Inside, ref __instance.minEnemiesToSpawn);
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        [HarmonyFinalizer]
        private static void AfterInsideWave(RoundManager __instance) => RestoreMinimum(Pool.Inside, ref __instance.minEnemiesToSpawn);

        /// <summary>
        /// First, so that the maximum is checked before other prefixes act on the draw. A refused draw leaves the vent
        /// free and returns false, which SpawnCycleFixes' group postfix ignores.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool BeforeInsideDraw(RoundManager __instance, float spawnTime, ref bool __result)
        {
            if (!BeforeDraw(__instance, Pool.Inside, ref __result))
            {
                return false;
            }
            if (IsActive(__instance))
            {
                Hide(Pool.Inside, __instance.currentLevel.Enemies, spawnTime);
                HideNestless(__instance);
            }
            return true;
        }

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterInsideDraw(RoundManager __instance, bool __result) => AfterDraw(__instance, Pool.Inside, __result);

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyFinalizer]
        private static void FinallyInsideDraw() => ShowHidden(Pool.Inside);

        // Outside (night).

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void BeforeOutsideWave(RoundManager __instance)
        {
            if (StartWave(__instance, Pool.Outside))
            {
                RaiseMinimum(Pool.Outside, ref __instance.minOutsideEnemiesToSpawn);
                Hide(Pool.Outside, __instance.currentLevel.OutsideEnemies, DayTime());
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        [HarmonyFinalizer]
        private static void AfterOutsideWave(RoundManager __instance)
        {
            RestoreMinimum(Pool.Outside, ref __instance.minOutsideEnemiesToSpawn);
            ShowHidden(Pool.Outside);
        }

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomOutsideEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool BeforeOutsideDraw(RoundManager __instance, ref bool __result) => BeforeDraw(__instance, Pool.Outside, ref __result);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomOutsideEnemy")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterOutsideDraw(RoundManager __instance, bool __result) => AfterDraw(__instance, Pool.Outside, __result);

        /// <summary>
        /// The landing's prediction of the outside waves places the Old Bird nests (RoundManager.PredictAllOutsideEnemies).
        /// First, so that the minimum is in place before SpawnCycleFixes' prefix, which replaces the prediction and
        /// returns false. That prefix sets the minimum to the eclipse's on eclipsed days, over this one.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PredictAllOutsideEnemies))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void BeforeOutsidePrediction(RoundManager __instance)
        {
            if (IsActive(__instance))
            {
                RaiseMinimum(Pool.Outside, ref __instance.minOutsideEnemiesToSpawn);
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PredictAllOutsideEnemies))]
        [HarmonyFinalizer]
        private static void AfterOutsidePrediction(RoundManager __instance) => RestoreMinimum(Pool.Outside, ref __instance.minOutsideEnemiesToSpawn);

        // Daytime: the game's wave has no minimum, so the missing draws are made after it.

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void BeforeDaytimeWave(RoundManager __instance)
        {
            daytimeDrawTime = null;
            if (StartWave(__instance, Pool.Daytime))
            {
                Hide(Pool.Daytime, __instance.currentLevel.DaytimeEnemies, DayTime());
            }
        }

        /// <summary>
        /// Same conditions as the game's wave (SpawnDaytimeEnemiesOutside returns early with no list or a budget
        /// already exceeded). The draws go through the patched draw method, so the maximum and the counts apply.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyPostfix]
        private static void AfterDaytimeWave(RoundManager __instance)
        {
            if (!IsActive(__instance))
            {
                return;
            }
            var counter = WaveRules.Counter(Pool.Daytime);
            var missing = counter.MissingDraws(0);
            var level = __instance.currentLevel;
            if (missing <= 0 || level.DaytimeEnemies == null || level.DaytimeEnemies.Count == 0
                || __instance.currentDaytimeEnemyPower > level.maxDaytimeEnemyPowerCount)
            {
                return;
            }
            // The game passes lengthOfHours * currentHour (SpawnCycleFixes: the clock's hour): reuse what this wave passed.
            var hour = ClockHourWaves() ? __instance.timeScript.hour : CurrentHour(__instance);
            var time = daytimeDrawTime ?? __instance.timeScript.lengthOfHours * hour;
            Log.Debug($"daytime wave: {missing} more draw(s) for the minimum of {counter.MinimumDraws(0)}.");
            for (var i = 0; i < missing && counter.MissingDraws(0) > 0; i++)
            {
                if (!SpawnRandomDaytimeEnemy(__instance, time))
                {
                    break;
                }
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyFinalizer]
        private static void AfterDaytimeWaveFinally() => ShowHidden(Pool.Daytime);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomDaytimeEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool BeforeDaytimeDraw(RoundManager __instance, float timeUpToCurrentHour, ref bool __result)
        {
            daytimeDrawTime = timeUpToCurrentHour;
            return BeforeDraw(__instance, Pool.Daytime, ref __result);
        }

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomDaytimeEnemy")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterDaytimeDraw(RoundManager __instance, bool __result) => AfterDraw(__instance, Pool.Daytime, __result);

        // Weeds: no draws per wave (the game draws one or two at most); the budget replaces the game's literal 4.
        // SpawnCycleFixes and ButteryFixes transpile SpawnWeedEnemies and DawnLib IL-hooks SpawnRandomWeedEnemy,
        // so the budget is applied by shifting the power counter around the draw instead (see WeedBudget).

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnWeedEnemies))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void BeforeWeedWave(RoundManager __instance)
        {
            if (IsActive(__instance))
            {
                // SpawnWeedEnemies returns without drawing on most waves (too little mold): the summary only lists
                // the weed pool once it draws.
                WaveRules.Counter(Pool.Weeds).Reset();
                Hide(Pool.Weeds, __instance.WeedEnemies, DayTime());
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnWeedEnemies))]
        [HarmonyFinalizer]
        private static void AfterWeedWave() => ShowHidden(Pool.Weeds);

        /// <summary>The weed wave has no maximum per wave: only the pool's maximum per day refuses a draw.</summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static bool BeforeWeedDraw(RoundManager __instance, ref bool __result)
        {
            weedShift = 0f;
            if (!IsActive(__instance))
            {
                return true;
            }
            WaveRules.Ran[(int)Pool.Weeds] = true;
            if (!BeforeDraw(__instance, Pool.Weeds, ref __result))
            {
                return false;
            }
            if (WaveRules.WeedBudget is int budget)
            {
                weedShift = WeedBudget.PowerShift(budget);
                __instance.currentWeedEnemyPower += weedShift;
            }
            return true;
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterWeedDraw(RoundManager __instance, bool __result) => AfterDraw(__instance, Pool.Weeds, __result);

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyFinalizer]
        private static void FinallyWeedDraw(RoundManager __instance)
        {
            __instance.currentWeedEnemyPower -= weedShift;
            weedShift = 0f;
        }

        // One summary line per wave.

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.BeginEnemySpawning))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterFirstWave(RoundManager __instance) => LogWave(__instance);

        [HarmonyPatch(typeof(RoundManager), "AdvanceHourAndSpawnNewBatchOfEnemies")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterWave(RoundManager __instance) => LogWave(__instance);

        private static bool IsActive(RoundManager roundManager) => WaveRules.Active && roundManager.IsServer;

        /// <summary>
        /// Whether the waves read the clock's hour (TimeOfDay.hour) where the game reads RoundManager.currentHour:
        /// SpawnCycleFixes transpiles them so when its "Consistent Spawn Times" is on (default; read once, it needs a restart).
        /// </summary>
        private static bool ClockHourWaves()
        {
            if (clockHourWaves == null)
            {
                clockHourWaves = Chainloader.PluginInfos.TryGetValue(Dependencies.SpawnCycleFixes, out var info) && info.Instance != null
                    && (!info.Instance.Config.TryGetEntry<bool>("Miscellaneous", "Consistent Spawn Times", out var entry) || entry.Value);
            }
            return clockHourWaves.Value;
        }

        /// <summary>TimeOfDay.currentDayTime, or 0 without a TimeOfDay (Hide then leaves the list alone).</summary>
        private static float DayTime() => TimeOfDay.Instance != null ? TimeOfDay.Instance.currentDayTime : 0f;

        /// <summary>Starts a wave of the pool when the rules apply today. Returns whether they do.</summary>
        private static bool StartWave(RoundManager roundManager, Pool pool)
        {
            if (!IsActive(roundManager))
            {
                return false;
            }
            WaveRules.Counter(pool).Reset();
            WaveRules.Ran[(int)pool] = true;
            return true;
        }

        /// <summary>
        /// Raises the game's minimum field to the configured one for the call. The game's own value (eclipse,
        /// apparatus, end of quota) stays in place outside the call, so each wave takes the larger of the two.
        /// </summary>
        private static void RaiseMinimum(Pool pool, ref int field)
        {
            RaisedMinimum[(int)pool] = null;
            var minimum = WaveRules.Counter(pool).MinimumDraws(field);
            if (minimum == field)
            {
                return;
            }
            Log.Debug($"{pool.JsonName()} wave: minimum raised from {field} to {minimum}.");
            RaisedMinimum[(int)pool] = (field, minimum);
            field = minimum;
        }

        /// <summary>Puts the game's minimum back, unless something else wrote the field during the call.</summary>
        private static void RestoreMinimum(Pool pool, ref int field)
        {
            if (RaisedMinimum[(int)pool] is (int game, int raised) && field == raised)
            {
                field = game;
            }
            RaisedMinimum[(int)pool] = null;
        }

        /// <summary>
        /// Refuses the draw once the wave's maximum or the pool's maximum per day is reached; the game's wave loop
        /// stops on false.
        /// </summary>
        private static bool BeforeDraw(RoundManager roundManager, Pool pool, ref bool result)
        {
            Blocked[(int)pool] = false;
            if (!IsActive(roundManager))
            {
                return true;
            }
            var counter = WaveRules.Counter(pool);
            var day = WaveRules.DayCounter(pool);
            if (!counter.IsFull && !day.IsFull)
            {
                if (day.Max.HasValue)
                {
                    IndividualsBefore[(int)pool] = Individuals(roundManager, pool);
                }
                return true;
            }
            Blocked[(int)pool] = true;
            result = false;
            Log.Debug(counter.IsFull
                ? $"{pool.JsonName()} wave: maximum of {counter.Limits?.Max} draw(s) reached, draw refused."
                : $"{pool.JsonName()} pool: maximum of {day.Max} spawn(s) for the day reached, draw refused.");
            return false;
        }

        private static void AfterDraw(RoundManager roundManager, Pool pool, bool result)
        {
            if (!IsActive(roundManager) || Blocked[(int)pool])
            {
                return;
            }
            var counter = WaveRules.Counter(pool);
            if (result)
            {
                counter.Record();
            }
            else
            {
                counter.RecordFailure();
            }
            var day = WaveRules.DayCounter(pool);
            if (day.Max.HasValue)
            {
                day.Record(Individuals(roundManager, pool) - IndividualsBefore[(int)pool]);
            }
        }

        /// <summary>
        /// What a draw of the pool adds to, so that the difference across the draw counts each member of a group.
        /// RoundManager.SpawnedEnemies, to which an outside draw adds every enemy it spawns. Inside, also the occupied
        /// vents: an inside draw assigns its enemy to a vent, and SpawnCycleFixes' postfix, which runs before ours, fills
        /// more vents for a group. A postfix that frees the vent and spawns the enemy at once (Phenomena's locusts) moves
        /// it from one to the other, so it still counts once.
        /// </summary>
        private static int Individuals(RoundManager roundManager, Pool pool)
        {
            var count = roundManager.SpawnedEnemies.Count;
            if (pool != Pool.Inside)
            {
                return count;
            }
            foreach (var vent in roundManager.allEnemyVents)
            {
                if (vent != null && vent.occupied)
                {
                    count++;
                }
            }
            return count;
        }

        /// <summary>
        /// Sets to 0, for this call only, the weight of the entries whose enemy is out of its hours at
        /// <paramref name="dayTime"/>. The list keeps its order and every entry; the weights come back in the finalizer.
        /// </summary>
        private static void Hide(Pool pool, List<SpawnableEnemyWithRarity> list, float dayTime)
        {
            ShowHidden(pool);
            var time = TimeOfDay.Instance;
            if (!WaveRules.HasWindows(pool) || list == null || time == null || time.totalTime <= 0f)
            {
                return;
            }
            var clock = new DayClock(time.totalTime, time.numberOfHours);
            var hidden = Hidden[(int)pool];
            var keys = new List<string>();
            foreach (var entry in list)
            {
                if (entry == null || entry.rarity <= 0 || !WaveRules.TryGetWindow(pool, entry.enemyType, out var window, out var key)
                    || clock.IsAllowed(window, dayTime))
                {
                    continue;
                }
                hidden.Add((entry, entry.rarity));
                entry.rarity = 0;
                keys.Add(key);
                WaveRules.OutOfHours.Add(key);
            }
            if (keys.Count > 0)
            {
                Log.Debug($"{pool.JsonName()} draw at {ClockText(clock, dayTime)}: out of their hours: {string.Join(", ", keys.Distinct())}.");
            }
        }

        /// <summary>
        /// Sets to 0, for this inside draw only, the inside nest enemies that need a nest and have no inside nest left
        /// for them: drawn, they would remove themselves at their vent (EnemyAI.Start). The draw then goes to another
        /// enemy, on the host only, so every machine sees the same spawns. An enemy rush still draws its enemy.
        /// </summary>
        private static void HideNestless(RoundManager roundManager)
        {
            if (!InsideNests.Any)
            {
                return;
            }
            var hidden = Hidden[(int)Pool.Inside];
            foreach (var entry in roundManager.currentLevel.Enemies)
            {
                if (entry?.enemyType == null || entry.rarity <= 0)
                {
                    continue;
                }
                var type = ContentIndex.Canonical(entry.enemyType);
                if (!type.requireNestObjectsToSpawn || !InsideNests.Handles(type) || InsideNests.FreeInsideNests(roundManager, type) > 0)
                {
                    continue;
                }
                hidden.Add((entry, entry.rarity));
                entry.rarity = 0;
                Log.Debug($"inside draw: {type.enemyName} has no inside nest left, not drawn.");
            }
        }

        /// <summary>Gives the hidden entries their weight back, unless something else wrote it during the call.</summary>
        private static void ShowHidden(Pool pool)
        {
            var hidden = Hidden[(int)pool];
            foreach (var (entry, rarity) in hidden)
            {
                if (entry.rarity == 0)
                {
                    entry.rarity = rarity;
                }
            }
            hidden.Clear();
        }

        private static void LogWave(RoundManager roundManager)
        {
            if (!IsActive(roundManager))
            {
                return;
            }
            LandingApplier.ReportChangedValues();
            var pools = Pools.All.Where(p => WaveRules.Ran[(int)p])
                .Select(p => $"{p.JsonName()} {WaveRules.Counter(p).Summary()}" + (WaveRules.DayCounter(p).Max.HasValue ? ", " + WaveRules.DayCounter(p).Summary() : ""))
                .ToList();
            if (pools.Count > 0)
            {
                var time = TimeOfDay.Instance;
                var at = time != null && time.totalTime > 0f ? " at " + ClockText(new DayClock(time.totalTime, time.numberOfHours), time.currentDayTime) : "";
                var outOfHours = WaveRules.OutOfHours.Count > 0 ? $"; out of their hours: {string.Join(", ", WaveRules.OutOfHours)}" : "";
                Log.Info($"Wave{at} on {WaveRules.Moon}: {string.Join(", ", pools)}{outOfHours}.");
            }
            WaveRules.ResetReport();
        }

        private static string ClockText(DayClock clock, float dayTime)
        {
            var minute = clock.ClockMinuteAt(dayTime);
            return $"{minute / 60 % 24:00}:{minute % 60:00}";
        }
    }
}
