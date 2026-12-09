// SPIKE: throwaway proof that a mod can take over enemy spawn lists and interior choice.
// FIXME: fake. Hardcoded paths, name-based lookup, no network sync, no validation.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace SpawnControlSpike
{
    public class SpikeConfig
    {
        // Rule keys: "moon|context", "moon", "*|context", "*". Context = interior flow name (inside) or weather name (outside, daytime).
        public Dictionary<string, Dictionary<string, int>> inside = new();
        public Dictionary<string, Dictionary<string, int>> outside = new();
        public Dictionary<string, Dictionary<string, int>> daytime = new();
        public Dictionary<string, string> forceInterior = new();
        public Dictionary<string, float> insidePower = new();
        public int hoursBetweenWaves = 0;
        public Dictionary<string, int> minInsidePerWave = new();
        public Dictionary<string, int> minOutsidePerWave = new();
    }

    [BepInPlugin("payangar.spawncontrol.spike", "SpawnControlSpike", "0.0.1")]
    [BepInDependency("com.github.teamxiaolan.dawnlib", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("mrov.WeatherRegistry", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("imabatby.lethallevelloader", BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static SpikeConfig Cfg;
        static string cfgPath;
        static bool dumped;

        static readonly AccessTools.FieldRef<RoundManager, int> RushIndex =
            AccessTools.FieldRefAccess<RoundManager, int>("enemyRushIndex");

        void Awake()
        {
            Log = Logger;
            cfgPath = Path.Combine(Paths.ConfigPath, "SpawnControlSpike.json");
            LoadConfig();
            new Harmony("payangar.spawncontrol.spike").PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo("[SCS] loaded, config " + cfgPath);
        }

        internal static void LoadConfig()
        {
            if (!File.Exists(cfgPath))
            {
                Log.LogWarning("[SCS] no config, nothing will be overridden");
                Cfg = new SpikeConfig();
                return;
            }
            Cfg = JsonConvert.DeserializeObject<SpikeConfig>(File.ReadAllText(cfgPath)) ?? new SpikeConfig();
        }

        internal static string Norm(string s) =>
            new string((s ?? "").Where(char.IsLetter).ToArray()).ToLowerInvariant();

        internal static string MoonKey(SelectableLevel l) => Norm(l.PlanetName);

        internal static string InteriorKey(RoundManager rm)
        {
            var flow = rm.dungeonGenerator?.Generator?.DungeonFlow;
            return flow ? Norm(flow.name) : "unknown";
        }

        internal static string WeatherKey(SelectableLevel l)
        {
            try { return Norm(WeatherRegistry.WeatherManager.GetCurrentWeatherName(l, true)); }
            catch (Exception e) { Log.LogWarning("[SCS] WeatherRegistry failed: " + e.Message); }
            return Norm(l.currentWeather.ToString());
        }

        internal static Dictionary<string, int> Resolve(Dictionary<string, Dictionary<string, int>> rules, string moon, string ctx, out string hit)
        {
            foreach (var k in new[] { moon + "|" + ctx, moon, "*|" + ctx, "*" })
            {
                if (rules.TryGetValue(k, out var r)) { hit = k; return r; }
            }
            hit = null;
            return null;
        }

        // Enemy lookup by EnemyType.enemyName (normalized) or DawnLib key ("namespace:key").
        static Dictionary<string, EnemyType> enemyIndex;

        internal static EnemyType FindEnemy(string name)
        {
            if (enemyIndex == null)
            {
                enemyIndex = new Dictionary<string, EnemyType>();
                foreach (var et in Resources.FindObjectsOfTypeAll<EnemyType>())
                {
                    var k = Norm(et.enemyName);
                    if (!enemyIndex.ContainsKey(k)) enemyIndex[k] = et;
                }
                try
                {
                    foreach (var info in Dawn.LethalContent.Enemies.Values)
                        enemyIndex[info.Key.ToString().ToLowerInvariant()] = info.EnemyType;
                }
                catch (Exception e) { Log.LogWarning("[SCS] DawnLib registry failed: " + e.Message); }
            }
            enemyIndex.TryGetValue(name.Contains(":") ? name.ToLowerInvariant() : Norm(name), out var found);
            return found;
        }

        internal static string Describe(List<SpawnableEnemyWithRarity> list) =>
            string.Join(", ", list.Select(e => (e.enemyType ? e.enemyType.enemyName : "null") + ":" + e.rarity));

        internal static string Signature(List<SpawnableEnemyWithRarity> list) =>
            string.Join("/", list.Select(e => e.enemyType ? e.enemyType.enemyName : "null")).GetHashCode().ToString("X8");

        internal static void LogLists(string stage, SelectableLevel l)
        {
            Log.LogInfo($"[SCS] {stage} INSIDE  sig={Signature(l.Enemies)} [{Describe(l.Enemies)}]");
            Log.LogInfo($"[SCS] {stage} OUTSIDE sig={Signature(l.OutsideEnemies)} [{Describe(l.OutsideEnemies)}]");
            Log.LogInfo($"[SCS] {stage} DAYTIME sig={Signature(l.DaytimeEnemies)} [{Describe(l.DaytimeEnemies)}]");
        }

        static void Rebuild(string pool, List<SpawnableEnemyWithRarity> list, Dictionary<string, int> rule, string hit)
        {
            var built = new List<SpawnableEnemyWithRarity>();
            // Sorted by name so every machine builds the same order from the same config.
            foreach (var kv in rule.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var et = FindEnemy(kv.Key);
                if (et == null) { Log.LogWarning($"[SCS] {pool}: enemy '{kv.Key}' not found"); continue; }
                built.Add(new SpawnableEnemyWithRarity(et, kv.Value));
            }
            list.Clear();
            list.AddRange(built);
            Log.LogInfo($"[SCS] {pool}: rule '{hit}' applied, {built.Count} entries");
        }

        internal static void Apply(RoundManager rm)
        {
            var l = rm.currentLevel;
            string moon = MoonKey(l), interior = InteriorKey(rm), weather = WeatherKey(l);
            Log.LogInfo($"[SCS] context host={rm.IsServer} moon={moon} interior={interior} (type {rm.currentDungeonType}) weather={weather} vanillaWeather={l.currentWeather}");
            LogLists("BEFORE", l);

            int rush = RushIndex(rm);
            EnemyType rushed = rush >= 0 && rush < l.Enemies.Count ? l.Enemies[rush].enemyType : null;

            var r = Resolve(Cfg.inside, moon, interior, out var hit);
            if (r != null) Rebuild("inside", l.Enemies, r, hit);
            r = Resolve(Cfg.outside, moon, weather, out hit);
            if (r != null) Rebuild("outside", l.OutsideEnemies, r, hit);
            r = Resolve(Cfg.daytime, moon, weather, out hit);
            if (r != null) Rebuild("daytime", l.DaytimeEnemies, r, hit);

            if (rushed != null)
            {
                RushIndex(rm) = l.Enemies.FindIndex(e => e.enemyType == rushed);
                Log.LogInfo($"[SCS] enemy rush on {rushed.enemyName}, index remapped to {RushIndex(rm)}");
            }
            if (Cfg.insidePower.TryGetValue(moon, out var p) || Cfg.insidePower.TryGetValue("*", out p))
            {
                rm.currentMaxInsidePower = p;
                Log.LogInfo($"[SCS] inside power cap set to {p}");
            }
            if (Cfg.hoursBetweenWaves > 0)
            {
                rm.hourTimeBetweenEnemySpawnBatches = Cfg.hoursBetweenWaves;
                Log.LogInfo($"[SCS] hours between waves set to {Cfg.hoursBetweenWaves}");
            }
            LogLists("AFTER", l);
        }

        internal static void DumpDiscovery(RoundManager rm)
        {
            if (dumped) return;
            dumped = true;
            var sb = new StringBuilder();
            sb.AppendLine("# EnemyType objects (Resources)");
            foreach (var et in Resources.FindObjectsOfTypeAll<EnemyType>().OrderBy(e => e.enemyName))
                sb.AppendLine($"{et.enemyName}\tpower={et.PowerLevel}\tmax={et.MaxCount}\toutside={et.isOutsideEnemy}\tdaytime={et.isDaytimeEnemy}");
            try
            {
                sb.AppendLine("# DawnLib enemies");
                foreach (var i in Dawn.LethalContent.Enemies.Values) sb.AppendLine($"{i.Key}\t{(i.EnemyType ? i.EnemyType.enemyName : "null")}");
                sb.AppendLine("# DawnLib dungeons");
                foreach (var i in Dawn.LethalContent.Dungeons.Values) sb.AppendLine($"{i.Key}\t{(i.DungeonFlow ? i.DungeonFlow.name : "null")}");
                sb.AppendLine("# DawnLib moons");
                foreach (var i in Dawn.LethalContent.Moons.Values) sb.AppendLine($"{i.Key}\t{(i.Level ? i.Level.PlanetName : "null")}");
            }
            catch (Exception e) { sb.AppendLine("DawnLib failed: " + e); }
            try
            {
                sb.AppendLine("# WeatherRegistry weathers");
                foreach (var w in WeatherRegistry.WeatherManager.Weathers) sb.AppendLine($"{w.Name}\t{w.VanillaWeatherType}");
            }
            catch (Exception e) { sb.AppendLine("WeatherRegistry failed: " + e); }
            sb.AppendLine("# RoundManager.dungeonFlowTypes");
            for (int i = 0; i < rm.dungeonFlowTypes.Length; i++)
                sb.AppendLine($"{i}\t{(rm.dungeonFlowTypes[i]?.dungeonFlow ? rm.dungeonFlowTypes[i].dungeonFlow.name : "null")}");
            var path = Path.Combine(Paths.BepInExRootPath, "SpawnControlSpike-discovery.txt");
            File.WriteAllText(path, sb.ToString());
            Log.LogInfo("[SCS] discovery written to " + path);
        }
    }

    [HarmonyPatch]
    static class Patches
    {
        // Rebuild lists right after vanilla RefreshEnemiesList (runs on every machine), before Type05's Priority.Last postfix.
        [HarmonyPostfix, HarmonyPriority(Priority.High)]
        [HarmonyPatch(typeof(RoundManager), "RefreshEnemiesList")]
        static void RefreshPostfix(RoundManager __instance)
        {
            try
            {
                Plugin.LoadConfig();
                Plugin.DumpDiscovery(__instance);
                Plugin.Apply(__instance);
            }
            catch (Exception e) { Plugin.Log.LogError("[SCS] apply failed: " + e); }
        }

        // Proof that nothing rewrote the lists between our postfix and the first spawn.
        [HarmonyPrefix, HarmonyPriority(Priority.First)]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.BeginEnemySpawning))]
        static void BeginPrefix(RoundManager __instance)
        {
            Plugin.LogLists("AT-FIRST-SPAWN", __instance.currentLevel);
            Plugin.Log.LogInfo($"[SCS] begin spawning: vents={__instance.allEnemyVents?.Length} levelInsidePower={__instance.currentLevel.maxEnemyPowerCount} capInside={__instance.currentMaxInsidePower} capOutside={__instance.currentMaxOutsidePower} interval={__instance.hourTimeBetweenEnemySpawnBatches}");
        }

        static int MinFor(Dictionary<string, int> map, SelectableLevel l) =>
            map.TryGetValue(Plugin.MoonKey(l), out var v) || map.TryGetValue("*", out v) ? v : -1;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        static void PlotPrefix(RoundManager __instance)
        {
            int m = MinFor(Plugin.Cfg.minInsidePerWave, __instance.currentLevel);
            if (m > __instance.minEnemiesToSpawn) __instance.minEnemiesToSpawn = m;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PlotOutEnemiesForNextHour))]
        static void PlotPostfix(RoundManager __instance) =>
            Plugin.Log.LogInfo($"[SCS] inside wave planned: {__instance.enemySpawnTimes.Count} spawn(s), min={__instance.minEnemiesToSpawn} power={__instance.currentEnemyPower}/{__instance.currentMaxInsidePower} blocked={__instance.cannotSpawnMoreInsideEnemies} day={TimeOfDay.Instance.currentDayTime:F0}");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemiesOutside))]
        static void OutsidePrefix(RoundManager __instance)
        {
            int m = MinFor(Plugin.Cfg.minOutsidePerWave, __instance.currentLevel);
            if (m > __instance.minOutsideEnemiesToSpawn) __instance.minOutsideEnemiesToSpawn = m;
            Plugin.Log.LogInfo($"[SCS] outside wave: min={__instance.minOutsideEnemiesToSpawn} power={__instance.currentOutsideEnemyPower}/{__instance.currentMaxOutsidePower} day={TimeOfDay.Instance.currentDayTime:F0}");
        }

        [HarmonyPrefix, HarmonyPriority(Priority.Last)]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        static void FloorPrefix(RoundManager __instance)
        {
            try
            {
                var l = __instance.currentLevel;
                string Show() => l.dungeonFlowTypes == null ? "none" : string.Join(", ",
                    l.dungeonFlowTypes.Select(d => (d.id < __instance.dungeonFlowTypes.Length ? __instance.dungeonFlowTypes[d.id].dungeonFlow.name : "?" + d.id) + ":" + d.rarity));
                Plugin.Log.LogInfo($"[SCS] interior candidates host={__instance.IsServer} moon={Plugin.MoonKey(l)}: {Show()}");
                if (!Plugin.Cfg.forceInterior.TryGetValue(Plugin.MoonKey(l), out var want)) return;
                int id = Array.FindIndex(__instance.dungeonFlowTypes, t => t?.dungeonFlow && Plugin.Norm(t.dungeonFlow.name) == Plugin.Norm(want));
                if (id < 0) { Plugin.Log.LogWarning($"[SCS] forced interior '{want}' not found"); return; }
                var amb = l.dungeonFlowTypes?.FirstOrDefault(d => d.id == id)?.overrideLevelAmbience;
                l.dungeonFlowTypes = new[] { new IntWithRarity(id, 100, amb) };
                Plugin.Log.LogInfo($"[SCS] interior forced to {want} (id {id}): {Show()}");
            }
            catch (Exception e) { Plugin.Log.LogError("[SCS] interior failed: " + e); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        static void FloorPostfix(RoundManager __instance) =>
            Plugin.Log.LogInfo($"[SCS] interior generated: type {__instance.currentDungeonType} flow {Plugin.InteriorKey(__instance)}");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        static void AssignPostfix(RoundManager __instance, EnemyVent vent, bool __result)
        {
            if (!__result || vent == null) return;
            Plugin.Log.LogInfo($"[SCS] host vent pick index {vent.enemyTypeIndex} = {vent.enemyType?.enemyName} at {vent.spawnTime:F0}");
        }

        // Client side: which enemy the client resolves for the index the host sent.
        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyVent), nameof(EnemyVent.SyncVentSpawnTimeClientRpc))]
        static void VentRpcPrefix(int time, int enemyIndex)
        {
            var rm = RoundManager.Instance;
            if (rm == null || rm.IsServer) return;
            var list = rm.currentLevel.Enemies;
            var name = enemyIndex >= 0 && enemyIndex < list.Count ? list[enemyIndex].enemyType?.enemyName : "OUT OF RANGE";
            Plugin.Log.LogInfo($"[SCS] client vent sync index {enemyIndex} = {name} at {time}");
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        static void EnemyStartPostfix(EnemyAI __instance)
        {
            var t = TimeOfDay.Instance;
            Plugin.Log.LogInfo($"[SCS] spawned {__instance.enemyType?.enemyName} outside={__instance.isOutside} daytime={t?.currentDayTime:F0} hour={t?.hour}");
        }
    }
}
