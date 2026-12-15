using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// Watches the game around SpawnControl's own patches and checks what it did against the scenario.
    /// </summary>
    /// <remarks>
    /// Each SpawnControl patch is bracketed by a harness patch ordered right before it (HarmonyBefore) and one
    /// right after it (HarmonyAfter), at the same priority, so the difference between the two is SpawnControl's
    /// doing alone. Draws refused by SpawnControl are seen through __runOriginal in the prefix after its own.
    /// </remarks>
    [HarmonyPatch]
    internal static class Checks
    {
        private const string SpawnControlId = "payangar.spawncontrol";

        private static readonly string[] PoolNames = { "inside", "outside", "daytime", "weeds" };
        private const int Inside = 0, Outside = 1, Daytime = 2, Weeds = 3;

        public static Scenario Scenario;

        private static Dictionary<string, ClockWindow> windows = new Dictionary<string, ClockWindow>(Keys.Comparer);

        /// <summary>"lobby L day D", prefix of the day's assertions.</summary>
        public static string Day = "before first day";

        public static int Lobby;

        public static bool DayEnded;

        public static bool ShipReady;

        public static bool Landed;

        /// <summary>The game's values at today's first landing, before SpawnControl applied the config.</summary>
        private static Snapshot dayBaseline;

        private static Snapshot firstBaseline;

        /// <summary>Enemy keys listed at the end of each lobby's last day so far.</summary>
        private static readonly Dictionary<int, ISet<string>> LobbyEnemyKeys = new Dictionary<int, ISet<string>>();

        private static readonly HashSet<int> CheckedLobbies = new HashSet<int>();

        private static Snapshot refreshBefore;

        private static LandingState landingState;

        /// <summary>What SpawnControl changed at today's landing.</summary>
        private static List<Change> dayChanges;

        /// <summary>What SpawnControl changed at the first landing, by name, with the game's value then.</summary>
        private static Dictionary<string, string> firstChanges;

        private static IntWithRarity[] floorTable;

        private static string floorTableText;

        private static readonly Dictionary<string, int> Spawns = new Dictionary<string, int>(Keys.Comparer);

        /// <summary>SpawnControl's RefreshEnemiesList postfix, timed between the harness's postfixes around it.</summary>
        private static readonly Stopwatch ApplyTimer = new Stopwatch();

        /// <summary>The landing hook took 14.6 s when it wrote the discovery file on a large profile; it takes well under a second otherwise.</summary>
        private const double MaxApplySeconds = 5;

        private sealed class Wave
        {
            public bool Open;
            public int GameMinimum;
            public int Minimum;
            public int Successes;
            public int Failures;
            public int Refused;
            public string Escape;
            public int[] Weights;
        }

        private static readonly Wave[] Waves = PoolNames.Select(_ => new Wave()).ToArray();

        private static int[] drawWeights;

        private static float weedPowerBefore;

        /// <summary>Individuals each pool spawned today (inside: enemies assigned to a vent), seen around its draws.</summary>
        private static readonly int[] PoolSpawns = new int[PoolNames.Length];

        /// <summary>The count <see cref="Individuals"/> gave when the pool's current draw started, or -1 when SpawnControl refused it.</summary>
        private static readonly int[] DrawStart = new int[PoolNames.Length];

        public static void Init(Scenario scenario)
        {
            Scenario = scenario;
            windows = (scenario.Expect.Hours ?? new Dictionary<string, string[]>())
                .ToDictionary(h => h.Key, h => ClockWindow.Parse(h.Value), Keys.Comparer);
        }

        /// <summary>
        /// Host, first lobby ready: SpawnControl wrote its discovery file in the lobby, before any landing (the runs start
        /// without one: run-scenario.sh refuses a profile that has it).
        /// </summary>
        public static void CheckDiscoveryWritten()
        {
            var path = Path.Combine(Paths.ConfigPath, "spawn-control.discovery.json");
            Report.Check(File.Exists(path), "the discovery file is written in the first lobby, before any landing", "no " + path);
        }

        public static void StartDay(int lobby, int day)
        {
            Lobby = lobby;
            Day = $"lobby {lobby + 1} day {day + 1}";
            DayEnded = false;
            ShipReady = false;
            Landed = false;
            dayBaseline = null;
            dayChanges = null;
            Spawns.Clear();
            foreach (var wave in Waves)
            {
                wave.Open = false;
            }
            for (var i = 0; i < PoolSpawns.Length; i++)
            {
                PoolSpawns[i] = 0;
                DrawStart[i] = -1;
            }
            nodes = null;
            outsideNestsBefore = 0;
            nestsAtStart = null;
            InsideBirds.Clear();
            StartedNestEnemies.Clear();
            insideBirdSpawns = 0;
            searchesEndedInside = 0;
        }

        // Landing: lists, budgets, forced enemy (RoundManager.RefreshEnemiesList, every machine).

        [HarmonyPatch(typeof(RoundManager), "RefreshEnemiesList")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeApply(RoundManager __instance) => Guard("before landing", () =>
        {
            refreshBefore = Snapshot.Take(__instance, true);
            landingState = LandingState.Capture(__instance);
            if (dayBaseline != null)
            {
                Report.Info($"{Day}: RefreshEnemiesList called again during the day.");
                ApplyTimer.Restart();
                return;
            }
            WeatherChecks.RecordLanding(__instance.currentLevel);
            dayBaseline = Snapshot.Take(__instance, false);
            Report.Info($"{Day}: landing on {Keys.Moon(__instance.currentLevel)}, weather {__instance.currentLevel.currentWeather}, game lists before SpawnControl: {Lists(__instance)}");
            if (firstBaseline == null)
            {
                firstBaseline = dayBaseline;
            }
            else
            {
                var drift = firstBaseline.Diff(dayBaseline);
                if (drift.Count > 0)
                {
                    Report.Info($"{Day}: the game's values at landing differ from the first landing in {drift.Count} field(s) (other mods or the game): {Report.Join(drift)}");
                }
            }
            ApplyTimer.Restart();
        });

        [HarmonyPatch(typeof(RoundManager), "RefreshEnemiesList")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterApply(RoundManager __instance) => Guard("after landing", () =>
        {
            var seconds = ApplyTimer.Elapsed.TotalSeconds;
            Report.Check(seconds < MaxApplySeconds, $"{Day}: SpawnControl's landing hook took {seconds:0.00} s, under {MaxApplySeconds} s (the discovery file is never written at landing)");
            Landed = true;
            var after = Snapshot.Take(__instance, true);
            var changes = landingState.ChangesSinceCapture();
            if (dayChanges == null)
            {
                dayChanges = changes;
                CheckDrift(changes);
                CheckSecondLobbyList(after);
            }
            if (Scenario.Neutral)
            {
                var diff = refreshBefore.Diff(after);
                Report.Check(diff.Count == 0 && changes.Count == 0, $"{Day}: neutral, SpawnControl left lists, budgets, wave interval, forced enemy and enemy values untouched at landing",
                    Report.Join(diff.Concat(changes.Select(c => c.ToString()))));
                return;
            }
            Report.Info($"{Day}: SpawnControl changed {changes.Count} value(s) at landing: {Report.Join(changes)}");
            Report.Info($"{Day}: lists after SpawnControl: {Lists(__instance)}");
            CheckLanding(__instance);
        });

        /// <summary>After the other mods' landing code (JLL writes power and maximum here) and SpawnControl's reassertion.</summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.FinishGeneratingNewLevelClientRpc))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterFinishGenerating(RoundManager __instance) => Guard("enemy values", () =>
        {
            var expected = Scenario.Expect.EnemyValues;
            if (expected == null || !Landed)
            {
                return;
            }
            var types = AllEntries(__instance).Select(e => e.enemyType).SelectMany(t => new[] { t, Keys.Canonical(t) }).Distinct().ToList();
            foreach (var enemy in expected)
            {
                var matching = types.Where(t => Keys.Comparer.Equals(Keys.Enemy(t), enemy.Key)).ToList();
                var wrong = matching
                    .Where(t => (enemy.Value.Power != null && Math.Abs(t.PowerLevel - enemy.Value.Power.Value) > 0.001f)
                        || (enemy.Value.Max != null && t.MaxCount != enemy.Value.Max.Value))
                    .Select(t => $"#{t.GetInstanceID()} power {t.PowerLevel} max {t.MaxCount}").ToList();
                Report.Check(matching.Count > 0 && wrong.Count == 0,
                    $"{Day}: {enemy.Key} power {enemy.Value.Power?.ToString() ?? "-"} max {enemy.Value.Max?.ToString() ?? "-"} on its {matching.Count} EnemyType object(s) once landed",
                    matching.Count == 0 ? "not listed in any pool" : Report.Join(wrong));
            }
        });

        /// <summary>
        /// Each landing, SpawnControl must change the same values, starting from the same game values: a value it
        /// failed to restore, or computed from its own output, shows up as a different "before" or a missing change.
        /// </summary>
        private static void CheckDrift(List<Change> changes)
        {
            var now = changes.ToDictionary(c => c.What, c => c.Before);
            if (firstChanges == null)
            {
                firstChanges = now;
                return;
            }
            var differ = firstChanges.Keys.Union(now.Keys)
                .Where(k => !firstChanges.TryGetValue(k, out var a) | !now.TryGetValue(k, out var b) || a != b)
                .ToList();
            string Describe(string k) => $"{k}: {(firstChanges.TryGetValue(k, out var a) ? a : "not changed")} -> {(now.TryGetValue(k, out var b) ? b : "not changed")}";
            // An enemy the game listed at the first landing and no longer lists (a second lobby on a moon whose lists
            // LethalLevelLoader rebuilds without the LethalLib enemies, Contracted's Whistleblower) is SpawnControl's
            // input, not drift: the config appends it instead of changing its entry. Only a lost entry is excused,
            // since SpawnControl never removes a game entry; a weight or a value it failed to restore is not.
            var byGame = differ.Where(LostByGame).ToList();
            if (byGame.Count > 0)
            {
                Report.Info($"{Day}: {byGame.Count} change(s) differ from the first landing because the game no longer lists the enemy in that pool: {Report.Join(byGame.Select(Describe))}");
            }
            var drift = differ.Except(byGame).Select(Describe).ToList();
            Report.Check(drift.Count == 0, $"{Day}: no drift, SpawnControl changed the same values from the same game values as at the first landing ({now.Count} now, {byGame.Count} for enemies the game no longer lists)", Report.Join(drift));
        }

        /// <summary>
        /// Whether a change name (see <see cref="LandingState"/>) is a list entry of an enemy the game listed in that
        /// pool at the first landing and no longer lists today.
        /// </summary>
        private static bool LostByGame(string what)
        {
            var space = what.IndexOf(' ');
            var pool = space > 0 ? what.Substring(0, space) : null;
            if (pool == null || !PoolNames.Contains(pool))
            {
                return false;
            }
            var rest = what.Substring(space + 1);
            const string appended = "appended ";
            var enemy = rest.StartsWith(appended, StringComparison.Ordinal) ? rest.Substring(appended.Length)
                : rest.EndsWith("]", StringComparison.Ordinal) && rest.LastIndexOf('[') > 0 ? rest.Substring(0, rest.LastIndexOf('['))
                : null;
            return enemy != null && firstBaseline.PoolWeight(pool, enemy) != null && dayBaseline.PoolWeight(pool, enemy) == null;
        }

        /// <summary>
        /// First landing of a later lobby: every enemy listed at the end of the first lobby's last day, and still listed
        /// by the game today, is listed once SpawnControl applied the config. Compared with the end of that day, not with
        /// its landings, because some mods take their own entries out during the day (Contracted removes its
        /// Whistleblower from the inside list). An enemy the game itself lost (LethalLevelLoader's content configuration
        /// drops LethalLib enemies in a second lobby) is only reported: the config appends it again when it weights it,
        /// which the weight checks verify.
        /// </summary>
        private static void CheckSecondLobbyList(Snapshot after)
        {
            if (Lobby == 0 || !CheckedLobbies.Add(Lobby) || !LobbyEnemyKeys.TryGetValue(0, out var first))
            {
                return;
            }
            var keys = after.EnemyKeys();
            var game = dayBaseline.EnemyKeys();
            var lethalLib = first.Where(k => k.StartsWith("lethallib:", StringComparison.OrdinalIgnoreCase)).ToList();
            var lost = first.Where(k => !game.Contains(k)).ToList();
            if (lost.Count > 0)
            {
                Report.Info($"{Day}: the game's lists lost {lost.Count} enemy(ies) of the first lobby; appended again by the config: {Report.Join(lost.Where(keys.Contains))}; "
                    + $"left out (no weight above 0 in the config): {Report.Join(lost.Where(k => !keys.Contains(k)))}");
            }
            // SpawnControl only edits weights and appends: an enemy the game lists today must still be listed after it.
            // One the game lost is only listed again if the config weights it, which the weight checks cover.
            var missing = first.Where(k => game.Contains(k) && !keys.Contains(k)).ToList();
            Report.Check(missing.Count == 0, $"{Day}: every enemy of the first lobby the game still lists is still listed after SpawnControl ({first.Count - lost.Count} of {first.Count}, LethalLib: {Report.Join(lethalLib)})",
                "missing " + Report.Join(missing));
        }

        private static void CheckLanding(RoundManager roundManager)
        {
            var expect = Scenario.Expect;
            var level = roundManager.currentLevel;
            var rush = Snapshot.Take(roundManager, true).Fields["rush"] != "-1";
            if (expect.Power != null)
            {
                foreach (var power in expect.Power)
                {
                    switch (power.Key)
                    {
                        case "inside":
                            Report.Check(level.maxEnemyPowerCount == power.Value, $"{Day}: inside power of the level {power.Value}", $"is {level.maxEnemyPowerCount}");
                            if (rush)
                            {
                                Report.Info($"{Day}: enemy rush today, inside budget kept at {roundManager.currentMaxInsidePower}.");
                            }
                            else
                            {
                                Report.Check(Math.Abs(roundManager.currentMaxInsidePower - power.Value) < 0.001f, $"{Day}: inside budget of the day {power.Value}", $"is {roundManager.currentMaxInsidePower}");
                            }
                            break;
                        case "outside":
                            Report.Check(level.maxOutsideEnemyPowerCount == power.Value, $"{Day}: outside power of the level {power.Value}", $"is {level.maxOutsideEnemyPowerCount}");
                            Report.Check(Math.Abs(roundManager.currentMaxOutsidePower - power.Value) < 0.001f, $"{Day}: outside budget of the day {power.Value}", $"is {roundManager.currentMaxOutsidePower}");
                            break;
                        case "daytime":
                            Report.Check(level.maxDaytimeEnemyPowerCount == power.Value, $"{Day}: daytime power of the level {power.Value}", $"is {level.maxDaytimeEnemyPowerCount}");
                            break;
                    }
                }
            }
            if (expect.WaveIntervalHours is int hours)
            {
                Report.Check(roundManager.hourTimeBetweenEnemySpawnBatches == hours, $"{Day}: {hours} hour(s) between waves", $"is {roundManager.hourTimeBetweenEnemySpawnBatches}");
            }
            foreach (var pool in expect.Weights ?? new Dictionary<string, Dictionary<string, int>>())
            {
                var list = List(roundManager, Array.IndexOf(PoolNames, pool.Key));
                foreach (var enemy in pool.Value)
                {
                    // An enemy listed several times weighs the sum of its entries: SpawnControl puts the weight on
                    // the first one and 0 on the others (PoolPlanner).
                    var entries = list.Where(e => e?.enemyType != null && Keys.Comparer.Equals(Keys.Enemy(e.enemyType), enemy.Key)).ToList();
                    var ok = entries.Sum(e => e.rarity) == enemy.Value;
                    Report.Check(ok, $"{Day}: {pool.Key} weight of {enemy.Key} is {enemy.Value}",
                        entries.Count == 0 ? "not listed" : "entries " + Report.Join(entries.Select(e => e.rarity)));
                }
            }
            foreach (var pool in expect.Exclusive ?? new List<string>())
            {
                var named = expect.Weights != null && expect.Weights.TryGetValue(pool, out var w) ? w : new Dictionary<string, int>();
                var others = List(roundManager, Array.IndexOf(PoolNames, pool))
                    .Where(e => e?.enemyType != null && !named.Keys.Contains(Keys.Enemy(e.enemyType), Keys.Comparer) && e.rarity != 0)
                    .Select(e => $"{Keys.Enemy(e.enemyType)} {e.rarity}").ToList();
                Report.Check(others.Count == 0, $"{Day}: exclusive {pool} pool, every other enemy at 0", Report.Join(others));
            }
            if (expect.ForcedEnemy != null)
            {
                var special = level.specialEnemyRarity;
                var key = special?.overrideEnemy != null ? Keys.Enemy(special.overrideEnemy) : "";
                var wanted = expect.ForcedEnemy.Enemy ?? "";
                var ok = Keys.Comparer.Equals(key, wanted) && (wanted.Length == 0 || Math.Abs(special.percentageChance - expect.ForcedEnemy.Chance) < 0.0001f);
                Report.Check(ok, $"{Day}: forced enemy {(wanted.Length == 0 ? "none" : $"{wanted} at {expect.ForcedEnemy.Chance}")}",
                    $"is {(key.Length == 0 ? "none" : $"{key} at {special.percentageChance}")}");
            }
        }

        // Interior: the table GenerateNewFloor draws from (every machine).

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeFloor(RoundManager __instance) => Guard("interior table", () =>
        {
            floorTable = __instance.currentLevel.dungeonFlowTypes;
            floorTableText = Table(__instance, floorTable);
            Report.Info($"{Day}: interior candidates before SpawnControl: {floorTableText}");
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterFloorTable(RoundManager __instance) => Guard("interior table", () =>
        {
            var table = __instance.currentLevel.dungeonFlowTypes;
            var text = Table(__instance, table);
            if (Scenario.Neutral)
            {
                Report.Check(ReferenceEquals(table, floorTable) && text == floorTableText, $"{Day}: neutral, interior candidates untouched", $"{floorTableText} -> {text}");
                return;
            }
            var expected = Scenario.Expect.Interiors;
            if (expected != null)
            {
                // Interiors at 0 are left out of the table: the game would never draw them.
                var wanted = string.Join(", ", expected.Where(e => e.Value > 0).OrderBy(e => e.Key, Keys.Comparer).Select(e => $"{e.Key} {e.Value}"));
                Report.Check(Keys.Comparer.Equals(text, wanted), $"{Day}: interior table is the config's, sorted by key ({wanted})", "is " + text);
            }
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        [HarmonyFinalizer]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterFloor(RoundManager __instance) => Guard("interior drawn", () =>
        {
            var runtime = __instance.dungeonGenerator;
            var drawn = Keys.Interior(runtime != null && runtime.Generator != null ? runtime.Generator.DungeonFlow : null);
            Report.Info($"{Day}: interior generated: {drawn}.");
            Report.Check(ReferenceEquals(__instance.currentLevel.dungeonFlowTypes, floorTable), $"{Day}: the level's interior table is put back after the draw");
            var expected = Scenario.Expect.Interiors;
            if (!Scenario.Neutral && expected != null)
            {
                Report.Check(expected.Any(e => Keys.Comparer.Equals(e.Key, drawn) && e.Value > 0),$"{Day}: generated interior {drawn} has a weight above 0 in the config's table");
            }
        });

        // Inside waves: PlotOutEnemiesForNextHour, one AssignRandomEnemyToVent per draw.

        /// <summary>Same priority as SpawnControl's prefix, which runs after SpawnCycleFixes' (it may raise the game's minimum).</summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeInsideWave(RoundManager __instance) => Guard("inside wave", () => OpenWave(__instance, Inside, __instance.minEnemiesToSpawn));

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterInsideWavePrefix(RoundManager __instance) => Guard("inside wave", () =>
        {
            var wave = Waves[Inside];
            wave.Minimum = __instance.minEnemiesToSpawn;
            var freeVents = __instance.allEnemyVents.Count(v => !v.occupied);
            if (__instance.currentEnemyPower >= __instance.currentMaxInsidePower)
            {
                wave.Escape = "inside budget already reached";
            }
            else if (freeVents < wave.Minimum)
            {
                wave.Escape = $"only {freeVents} free vent(s)";
            }
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterInsideWave() => Guard("inside wave", () => CloseWave(Inside));

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeInsideDraw(RoundManager __instance) => Guard("inside draw", () => drawWeights = Weights(__instance.currentLevel.Enemies));

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterInsideDrawPrefix(RoundManager __instance, float spawnTime, bool __runOriginal) => Guard("inside draw", () =>
        {
            StartDraw(Inside, __runOriginal);
            if (!__runOriginal)
            {
                Waves[Inside].Refused++;
                return;
            }
            CheckHidden(Inside, __instance.currentLevel.Enemies, drawWeights, spawnTime, "vent opening");
        });

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterInsideDraw(bool __result) => CountDraw(Inside, __result);

        // Outside waves.

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeOutsideWave(RoundManager __instance) => Guard("outside wave", () =>
        {
            OpenWave(__instance, Outside, __instance.minOutsideEnemiesToSpawn);
            Waves[Outside].Weights = Weights(__instance.currentLevel.OutsideEnemies);
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterOutsideWavePrefix(RoundManager __instance) => Guard("outside wave", () =>
        {
            var wave = Waves[Outside];
            wave.Minimum = __instance.minOutsideEnemiesToSpawn;
            if (__instance.currentOutsideEnemyPower > __instance.currentMaxOutsidePower)
            {
                wave.Escape = "outside budget already exceeded";
            }
            CheckHidden(Outside, __instance.currentLevel.OutsideEnemies, wave.Weights, TimeOfDay.Instance.currentDayTime, "wave");
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterOutsideWave() => Guard("outside wave", () => CloseWave(Outside));

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomOutsideEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterOutsideDrawPrefix(bool __runOriginal) => CountRefusal(Outside, __runOriginal);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomOutsideEnemy")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterOutsideDraw(bool __result) => CountDraw(Outside, __result);

        // Daytime waves: SpawnControl's postfix adds the draws the game's wave lacks for the minimum.

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeDaytimeWave(RoundManager __instance) => Guard("daytime wave", () =>
        {
            OpenWave(__instance, Daytime, 0);
            Waves[Daytime].Weights = Weights(__instance.currentLevel.DaytimeEnemies);
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterDaytimeWavePrefix(RoundManager __instance) => Guard("daytime wave", () =>
        {
            var level = __instance.currentLevel;
            if (level.DaytimeEnemies == null || level.DaytimeEnemies.Count == 0)
            {
                Waves[Daytime].Escape = "no daytime list";
            }
            CheckHidden(Daytime, level.DaytimeEnemies, Waves[Daytime].Weights, TimeOfDay.Instance.currentDayTime, "wave");
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnDaytimeEnemiesOutside))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterDaytimeWave(RoundManager __instance) => Guard("daytime wave", () =>
        {
            if (__instance.currentDaytimeEnemyPower > __instance.currentLevel.maxDaytimeEnemyPowerCount)
            {
                Waves[Daytime].Escape = Waves[Daytime].Escape ?? "daytime budget exceeded";
            }
            CloseWave(Daytime);
        });

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomDaytimeEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterDaytimeDrawPrefix(bool __runOriginal) => CountRefusal(Daytime, __runOriginal);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomDaytimeEnemy")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterDaytimeDraw(bool __result) => CountDraw(Daytime, __result);

        // Weeds: the budget is applied by shifting the power counter for the draw.

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnWeedEnemies))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeWeedWave(RoundManager __instance) => Guard("weed wave", () => Waves[Weeds].Weights = Weights(__instance.WeedEnemies));

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnWeedEnemies))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterWeedWavePrefix(RoundManager __instance) => Guard("weed wave", () =>
            CheckHidden(Weeds, __instance.WeedEnemies, Waves[Weeds].Weights, TimeOfDay.Instance.currentDayTime, "wave"));

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeWeedDraw(RoundManager __instance) => weedPowerBefore = __instance.currentWeedEnemyPower;

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterWeedDrawPrefix(RoundManager __instance, bool __runOriginal) => Guard("weed draw", () =>
        {
            if (!IsServer)
            {
                return;
            }
            StartDraw(Weeds, __runOriginal);
            if (!__runOriginal)
            {
                Report.Info($"{Day}: weed draw refused by SpawnControl.");
                return;
            }
            var shift = __instance.currentWeedEnemyPower - weedPowerBefore;
            var expected = Scenario.Neutral || Scenario.Expect.WeedsPower == null ? 0f : 4f - Scenario.Expect.WeedsPower.Value;
            if (Math.Abs(shift - expected) < 0.001f)
            {
                Report.Tally($"weed draw: power counter shifted by {expected} for the draw (budget {4f - expected})");
            }
            else
            {
                Report.Fail($"{Day}: weed draw: power counter shifted by {shift}, expected {expected}");
            }
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterWeedDraw(RoundManager __instance, bool __result) => Guard("weed draw", () =>
        {
            EndDraw(Weeds);
            if (IsServer)
            {
                Report.Info($"{Day}: weed draw {(__result ? "spawned" : "found nothing")}, weed power now {__instance.currentWeedEnemyPower}.");
            }
        });

        // Spawns and the end of the day.

        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyPostfix]
        private static void AfterEnemyStart(EnemyAI __instance) => Guard("spawn count", () =>
        {
            if (!IsServer || !Landed || __instance.enemyType == null)
            {
                return;
            }
            var key = Keys.Enemy(__instance.enemyType);
            Spawns.TryGetValue(key, out var count);
            Spawns[key] = count + 1;
            var time = TimeOfDay.Instance;
            var clock = time != null && time.totalTime > 0f ? ClockWindow.Text(ClockWindow.ClockMinute(time, time.currentDayTime)) : "?";
            Report.Info($"{Day}: spawned {key} at {clock} ({(__instance.isOutside ? "outside" : "inside")}).");
        });

        /// <summary>EndOfGame is the coroutine of the end of the day; SpawnControl restores the game in its postfix.</summary>
        [HarmonyPatch(typeof(StartOfRound), "EndOfGame")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterEndOfGame() => Guard("end of day", () =>
        {
            DayEnded = true;
            var roundManager = RoundManager.Instance;
            if (dayBaseline == null || roundManager == null)
            {
                Report.Fail($"{Day}: the day ended without a landing seen by the harness");
                return;
            }
            var changes = dayChanges ?? new List<Change>();
            var notRestored = changes.Where(c => c.Now() != c.Before).ToList();
            Report.Check(notRestored.Count == 0, $"{Day}: end of day, the {changes.Count} value(s) SpawnControl changed at landing are back to the game's", Report.Join(notRestored));
            var endOfDay = Snapshot.Take(roundManager, false);
            LobbyEnemyKeys[Lobby] = endOfDay.EnemyKeys();
            var diff = dayBaseline.Diff(endOfDay);
            if (diff.Count > 0)
            {
                Report.Info($"{Day}: end of day, {diff.Count} field(s) differ from the landing for other reasons (other mods or the game): {Report.Join(diff)}");
            }
            foreach (var max in Scenario.Expect.MaxSpawns ?? new Dictionary<string, int>())
            {
                Spawns.TryGetValue(max.Key, out var count);
                Report.Check(count <= max.Value, $"{Day}: {max.Key} spawned {count} time(s), at most {max.Value}");
            }
            foreach (var max in Scenario.Expect.PoolMaxPerDay ?? new Dictionary<string, int>())
            {
                Report.Info($"{Day}: {max.Key} pool spawned {PoolSpawns[Array.IndexOf(PoolNames, max.Key)]} individual(s) today, max per day {max.Value}.");
            }
            Report.Info($"{Day}: spawns: {Report.Join(Spawns.OrderBy(s => s.Key).Select(s => $"{s.Key} x{s.Value}"))}.");
            if (Scenario.Expect.InsideNests is InsideNestExpectations nests)
            {
                Report.Check(insideBirdSpawns >= nests.MinInsideSpawns, $"{Day}: {insideBirdSpawns} nest enemy(ies) spawned inside, at least {nests.MinInsideSpawns}");
                Report.Info($"{Day}: inside nest enemies ended {searchesEndedInside} search(es) inside, none took off.");
            }
            Report.FlushTallies(Day);
        });

        [HarmonyPatch(typeof(StartOfRound), "SetShipReadyToLand")]
        [HarmonyPostfix]
        private static void AfterShipReady() => ShipReady = true;

        // Inside nests (host): placed at landing after the outside ones, used by inside spawns only, no flight inside.

        private static (Vector3[] inside, Vector3[] outside)? nodes;

        private static int outsideNestsBefore;

        /// <summary>Nests of the starting enemy's type on each side, and its side, when its Start began.</summary>
        private static (int inside, int outside, bool spawnedInside)? nestsAtStart;

        /// <summary>Nest enemies alive inside, by key.</summary>
        private static readonly Dictionary<EnemyAI, string> InsideBirds = new Dictionary<EnemyAI, string>();

        private static int insideBirdSpawns;

        /// <summary>Nest enemies whose EnemyAI.Start ran today: the others have not taken their nest yet.</summary>
        private static readonly HashSet<EnemyAI> StartedNestEnemies = new HashSet<EnemyAI>();

        private static int searchesEndedInside;

        private static bool IsNestEnemy(EnemyType type) =>
            type != null && Scenario.Expect.InsideNests != null && Scenario.Expect.InsideNests.Enemies.Contains(Keys.Enemy(type), Keys.Comparer);

        /// <summary>Closer to an inside AI node than to an outside one, the test StarlancerAIFix uses.</summary>
        private static bool IsInside(Vector3 position)
        {
            if (nodes == null || nodes.Value.inside.Length == 0)
            {
                nodes = (GameObject.FindGameObjectsWithTag("AINode").Select(n => n.transform.position).ToArray(),
                    GameObject.FindGameObjectsWithTag("OutsideAINode").Select(n => n.transform.position).ToArray());
            }
            float Closest(Vector3[] points) => points.Length == 0 ? float.PositiveInfinity : points.Min(p => (p - position).sqrMagnitude);
            return Closest(nodes.Value.inside) < Closest(nodes.Value.outside);
        }

        /// <summary>
        /// Inside nests of an enemy not yet promised: minus the vents holding one waiting to spawn and the ones spawned
        /// inside whose Start (where they take their nest) has not run yet.
        /// </summary>
        private static int FreeInsideNests(RoundManager roundManager, string key)
        {
            bool Is(EnemyType type) => type != null && Keys.Comparer.Equals(Keys.Enemy(type), key);
            var free = Nests(roundManager, Is, inside: true).Count;
            free -= roundManager.allEnemyVents.Count(v => v != null && v.occupied && Is(v.enemyType));
            free -= roundManager.SpawnedEnemies.Count(e => e != null && Is(e.enemyType) && !StartedNestEnemies.Contains(e) && IsInside(e.transform.position));
            return free;
        }

        private static List<EnemyAINestSpawnObject> Nests(RoundManager roundManager, Func<EnemyType, bool> type, bool inside) =>
            roundManager.enemyNestSpawnObjects.Where(n => n != null && type(n.enemyType) && IsInside(n.transform.position) == inside).ToList();

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PredictAllOutsideEnemies))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeInsideNests(RoundManager __instance) => Guard("inside nests", () =>
        {
            if (Scenario.Expect.InsideNests != null && IsServer)
            {
                outsideNestsBefore = Nests(__instance, _ => true, inside: false).Count;
            }
        });

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PredictAllOutsideEnemies))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterInsideNests(RoundManager __instance) => Guard("inside nests", () =>
        {
            var expected = Scenario.Expect.InsideNests;
            if (expected == null || !IsServer)
            {
                return;
            }
            var inside = Nests(__instance, IsNestEnemy, inside: true);
            var outside = Nests(__instance, _ => true, inside: false).Count;
            Report.Info($"{Day}: inside nests: {Report.Join(inside.Select(n => $"{Keys.Enemy(n.enemyType)} at {n.transform.position}"))}; outside nests: {outside}.");
            Report.Check(inside.Count >= expected.MinPlaced, $"{Day}: {inside.Count} inside nest(s) placed at landing, at least {expected.MinPlaced}");
            var offMesh = inside.Where(n => !NavMesh.SamplePosition(n.transform.position, out _, 1f, NavMesh.AllAreas)).Select(n => n.transform.position).ToList();
            Report.Check(offMesh.Count == 0, $"{Day}: every inside nest stands on the inside navmesh", Report.Join(offMesh));
            Report.Check(outside == outsideNestsBefore, $"{Day}: the outside nests are left as the game placed them ({outsideNestsBefore})", $"now {outside}");
            var wrongTypes = Nests(__instance, t => !IsNestEnemy(t), inside: true).Select(n => Keys.Enemy(n.enemyType)).ToList();
            Report.Check(wrongTypes.Count == 0, $"{Day}: inside nests belong to the scenario's nest enemies only", Report.Join(wrongTypes));
        });

        /// <summary>Before SpawnControl shows the enemy only the nests of its side.</summary>
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore(SpawnControlId)]
        private static void BeforeNestEnemyStart(EnemyAI __instance) => Guard("nest enemy start", () =>
        {
            nestsAtStart = null;
            if (!IsServer || !IsNestEnemy(__instance.enemyType) || RoundManager.Instance == null)
            {
                return;
            }
            var type = __instance.enemyType;
            StartedNestEnemies.Add(__instance);
            nestsAtStart = (Nests(RoundManager.Instance, t => t == type, true).Count, Nests(RoundManager.Instance, t => t == type, false).Count, IsInside(__instance.transform.position));
        });

        /// <summary>After SpawnControl put the whole list back and StarlancerAIFix turned the AI to its side.</summary>
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterNestEnemyStart(EnemyAI __instance) => Guard("nest enemy start", () =>
        {
            if (nestsAtStart == null)
            {
                return;
            }
            var (insideBefore, outsideBefore, spawnedInside) = nestsAtStart.Value;
            nestsAtStart = null;
            var type = __instance.enemyType;
            var key = Keys.Enemy(type);
            var insideNow = Nests(RoundManager.Instance, t => t == type, true).Count;
            var outsideNow = Nests(RoundManager.Instance, t => t == type, false).Count;
            if (!spawnedInside)
            {
                Report.Check(insideNow == insideBefore, $"{Day}: {key} spawned outside and left the inside nests alone", $"{insideBefore} -> {insideNow}");
                return;
            }
            Report.Check(outsideNow == outsideBefore, $"{Day}: {key} spawned inside and used no outside nest", $"{outsideBefore} -> {outsideNow}");
            if (insideBefore == 0)
            {
                Report.Check(__instance.isEnemyDead, $"{Day}: {key} spawned inside with no inside nest left and is removed, as the game does without a nest");
                return;
            }
            var position = __instance.transform.position;
            Report.Check(insideNow == insideBefore - 1 && !__instance.isEnemyDead && !__instance.isOutside && IsInside(position),
                $"{Day}: {key} spawned inside, took an inside nest, is alive and runs its inside AI at {position}",
                $"inside nests {insideBefore} -> {insideNow}, dead {__instance.isEnemyDead}, isOutside {__instance.isOutside}, inside {IsInside(position)}");
            InsideBirds[__instance] = key;
            insideBirdSpawns++;
        });

        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.SwitchToBehaviourStateOnLocalClient))]
        [HarmonyPostfix]
        private static void AfterBehaviourSwitch(EnemyAI __instance, int stateIndex)
        {
            if (stateIndex == 2 && __instance is RadMechAI && InsideBirds.TryGetValue(__instance, out var key))
            {
                Report.Fail($"{Day}: {key} took off inside at {__instance.transform.position}");
            }
        }

        [HarmonyPatch(typeof(RadMechAI), nameof(RadMechAI.FinishedCurrentSearchRoutine))]
        [HarmonyPrefix]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterSearchEndedPrefix(RadMechAI __instance, bool __runOriginal) => Guard("inside flight", () =>
        {
            if (!InsideBirds.TryGetValue(__instance, out var key))
            {
                return;
            }
            searchesEndedInside++;
            Report.Check(!__runOriginal, $"{Day}: {key} ended a search inside and SpawnControl kept it from taking off");
        });

        /// <summary>Each wave (host): the inside nest enemies are still alive, inside, and on the ground.</summary>
        [HarmonyPatch(typeof(RoundManager), "AdvanceHourAndSpawnNewBatchOfEnemies")]
        [HarmonyPostfix]
        private static void AfterHourInsideBirds() => Guard("inside nest enemies", () =>
        {
            foreach (var bird in InsideBirds.ToList())
            {
                if (bird.Key == null)
                {
                    InsideBirds.Remove(bird.Key);
                    Report.Info($"{Day}: an inside {bird.Value} was removed by the game or a mod.");
                    continue;
                }
                var position = bird.Key.transform.position;
                if (!bird.Key.isEnemyDead && !bird.Key.isOutside && IsInside(position) && bird.Key.currentBehaviourStateIndex != 2)
                {
                    Report.Tally($"inside {bird.Value} still alive, inside and on the ground at a wave");
                }
                else
                {
                    Report.Fail($"{Day}: inside {bird.Value} at {position}: dead {bird.Key.isEnemyDead}, isOutside {bird.Key.isOutside}, inside {IsInside(position)}, state {bird.Key.currentBehaviourStateIndex}");
                }
            }
        });

        // Helpers.

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        private static void OpenWave(RoundManager roundManager, int pool, int gameMinimum)
        {
            var wave = Waves[pool];
            wave.Open = IsServer;
            wave.GameMinimum = wave.Minimum = gameMinimum;
            wave.Successes = wave.Failures = wave.Refused = 0;
            wave.Escape = null;
            wave.Weights = null;
        }

        /// <summary>The pool's max_per_day the scenario expects, or null.</summary>
        private static int? PoolMax(int pool) =>
            Scenario.Expect.PoolMaxPerDay != null && Scenario.Expect.PoolMaxPerDay.TryGetValue(PoolNames[pool], out var max) ? max : (int?)null;

        private static bool DayMaxReached(int pool) => PoolMax(pool) is int max && PoolSpawns[pool] >= max;

        /// <summary>
        /// What a draw adds to: RoundManager.SpawnedEnemies, plus the occupied vents inside (SpawnCycleFixes fills more
        /// vents for a group in its postfix; a mod that frees the vent and spawns at once moves the enemy between the two).
        /// </summary>
        private static int Individuals(int pool)
        {
            var roundManager = RoundManager.Instance;
            return roundManager.SpawnedEnemies.Count + (pool == Inside ? roundManager.allEnemyVents.Count(v => v != null && v.occupied) : 0);
        }

        /// <summary>
        /// After SpawnControl's draw prefix: a draw it lets run must find the pool under its max_per_day. Draws
        /// spawn on the host only.
        /// </summary>
        private static void StartDraw(int pool, bool runOriginal)
        {
            DrawStart[pool] = -1;
            if (!IsServer || !Landed || !runOriginal)
            {
                return;
            }
            if (PoolMax(pool) is int max)
            {
                Check(PoolSpawns[pool] < max, $"{PoolNames[pool]} draw allowed only while the pool is under its max per day of {max}", $"{PoolSpawns[pool]} already spawned");
            }
            DrawStart[pool] = Individuals(pool);
        }

        private static void EndDraw(int pool)
        {
            if (DrawStart[pool] >= 0)
            {
                PoolSpawns[pool] += Math.Max(0, Individuals(pool) - DrawStart[pool]);
                DrawStart[pool] = -1;
            }
        }

        private static void CountRefusal(int pool, bool runOriginal)
        {
            StartDraw(pool, runOriginal);
            if (!runOriginal && Waves[pool].Open)
            {
                Waves[pool].Refused++;
            }
        }

        private static void CountDraw(int pool, bool result)
        {
            EndDraw(pool);
            var wave = Waves[pool];
            if (!wave.Open)
            {
                return;
            }
            // A refused draw also ends here, with result false: it is counted once, as a refusal.
            if (result)
            {
                wave.Successes++;
            }
            else
            {
                wave.Failures++;
            }
        }

        private static void CloseWave(int pool)
        {
            var wave = Waves[pool];
            if (!wave.Open)
            {
                return;
            }
            wave.Open = false;
            var name = PoolNames[pool];
            var clock = TimeOfDay.Instance != null ? ClockWindow.Text(ClockWindow.ClockMinute(TimeOfDay.Instance, TimeOfDay.Instance.currentDayTime)) : "?";
            var summary = $"{name} wave at {clock}: {wave.Successes} draw(s), {wave.Failures - wave.Refused} empty, {wave.Refused} refused, minimum field {wave.GameMinimum} -> {wave.Minimum}"
                + (PoolMax(pool) is int dayMax ? $", {PoolSpawns[pool]}/{dayMax} today" : "");
            Report.Info($"{Day}: {summary}{(wave.Escape != null ? $" ({wave.Escape})" : "")}.");
            if (Scenario.Neutral)
            {
                Check(wave.Refused == 0, $"neutral, no {name} draw refused by SpawnControl", summary);
                Check(wave.Minimum == wave.GameMinimum, $"neutral, {name} minimum left to the game", summary);
                return;
            }
            if (Scenario.Expect.PerWave == null || !Scenario.Expect.PerWave.TryGetValue(name, out var limits))
            {
                Check(wave.Refused == 0 || DayMaxReached(pool), $"no {name} draw refused without per_wave, unless the pool reached its max per day", summary);
                return;
            }
            Check(wave.Successes <= limits[1], $"{name} draws per wave at most {limits[1]}", summary);
            var reachedMinimum = wave.Successes >= limits[0] || wave.Failures > wave.Refused || wave.Escape != null || DayMaxReached(pool);
            Check(reachedMinimum, $"{name} draws per wave at least {limits[0]} unless nothing could spawn", summary);
            if (pool == Inside || pool == Outside)
            {
                Check(wave.Minimum == Math.Max(wave.GameMinimum, limits[0]), $"{name} minimum field raised to the larger of the game's and the config's for the wave", summary);
            }
        }

        /// <summary>A repeated check: tallied when it passes, reported with its detail when it fails.</summary>
        private static void Check(bool ok, string what, string detail)
        {
            if (ok)
            {
                Report.Tally(what);
            }
            else
            {
                Report.Fail($"{Day}: {what}: {detail}");
            }
        }

        /// <summary>
        /// Compares the pool's weights before and after SpawnControl's prefix: the only changes allowed are an enemy with
        /// a clock window set to 0 while out of its window, and an inside nest enemy set to 0 with no inside nest left.
        /// </summary>
        private static void CheckHidden(int pool, List<SpawnableEnemyWithRarity> list, int[] before, float dayTime, string moment)
        {
            if (!IsServer || list == null || before == null || TimeOfDay.Instance == null)
            {
                return;
            }
            var minute = ClockWindow.ClockMinute(TimeOfDay.Instance, dayTime);
            for (var i = 0; i < list.Count && i < before.Length; i++)
            {
                var entry = list[i];
                if (entry?.enemyType == null)
                {
                    continue;
                }
                var key = Keys.Enemy(entry.enemyType);
                var window = default(ClockWindow);
                var hasWindow = !Scenario.Neutral && windows.TryGetValue(key, out window);
                var outOfHours = hasWindow && !window.Contains(minute);
                // An inside nest enemy with every inside nest promised is kept out of the draw (it would remove itself).
                var nestless = pool == Inside && Keys.Canonical(entry.enemyType).requireNestObjectsToSpawn && IsNestEnemy(entry.enemyType)
                    && FreeInsideNests(RoundManager.Instance, key) <= 0;
                var expected = outOfHours || nestless ? 0 : before[i];
                var what = $"{PoolNames[pool]} {key} at {ClockWindow.Text(minute)} ({moment}): weight {before[i]} -> {entry.rarity}";
                if (entry.rarity != expected)
                {
                    Report.Fail($"{Day}: {what}, expected {expected}{(nestless ? " (no inside nest left)" : hasWindow ? (outOfHours ? " (out of its hours)" : " (in its hours)") : "")}");
                }
                else if (nestless && before[i] > 0)
                {
                    Report.Tally($"{PoolNames[pool]} {key} hidden with no inside nest left");
                }
                else if (hasWindow && before[i] > 0)
                {
                    Report.Tally($"{PoolNames[pool]} {key} {(outOfHours ? "hidden out of its hours" : "kept in its hours")}");
                }
            }
        }

        private static int[] Weights(List<SpawnableEnemyWithRarity> list) => list?.Select(e => e?.rarity ?? 0).ToArray();

        private static List<SpawnableEnemyWithRarity> List(RoundManager roundManager, int pool)
        {
            var level = roundManager.currentLevel;
            switch (pool)
            {
                case Inside: return level.Enemies;
                case Outside: return level.OutsideEnemies;
                case Daytime: return level.DaytimeEnemies;
                case Weeds: return roundManager.WeedEnemies;
                default: throw new ArgumentOutOfRangeException(nameof(pool));
            }
        }

        private static IEnumerable<SpawnableEnemyWithRarity> AllEntries(RoundManager roundManager) =>
            Enumerable.Range(0, PoolNames.Length).Select(p => List(roundManager, p)).Where(l => l != null).SelectMany(l => l).Where(e => e?.enemyType != null);

        private static string Lists(RoundManager roundManager) =>
            string.Join(" | ", Enumerable.Range(0, PoolNames.Length).Select(p =>
                $"{PoolNames[p]}: {Report.Join((List(roundManager, p) ?? new List<SpawnableEnemyWithRarity>()).Select(e => $"{Keys.Enemy(e?.enemyType)} {e?.rarity}"))}"));

        private static string Table(RoundManager roundManager, IntWithRarity[] table) =>
            table == null ? "null" : Report.Join(table.Select(t => t == null ? "null" : $"{Keys.Interior(roundManager, t.id)} {t.rarity}"));

        private static void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Report.Fail($"{Day}: harness error in {what}: {e}");
            }
        }
    }
}
