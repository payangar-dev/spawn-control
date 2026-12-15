using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Dawn;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SpawnControl.Core;
using Unity.Netcode;

namespace SpawnControl.Content
{
    /// <summary>
    /// Writes spawn-control.discovery.json next to the config: what is installed, with the values observed, so
    /// that a config can be written for it. The file sets nothing. Written once per game start, on the host, in the
    /// lobby, as soon as DawnLib's registries are frozen and the game objects it reads exist. Writing it takes seconds
    /// on a large profile: never on a client, never during a landing.
    /// </summary>
    internal static class DiscoveryWriter
    {
        public const string FileName = "spawn-control.discovery.json";

        private static bool written;

        private static readonly string[] Limitations =
        {
            "Weights of enemies DawnLib does not weigh itself are the moon lists as they were when this file was written; mods that change them at landing (JPOG Genesis, Biodiversity and others) are not reflected.",
            "DawnLib weights are evaluated for every registered interior and weather, with the moon's routing price, as DawnLib does at landing. A weight function that reads other game state was evaluated with the state at writing time.",
            "Interior weights are SelectableLevel.dungeonFlowTypes (vanilla and DawnLib). LethalLevelLoader chooses interiors with its own rules when it is installed; those are not listed here.",
            "power and max_per_day are the values when this file was written; JLL applies per-moon values at landing that are not listed here.",
            "The weeds pool has one list for every moon and a power budget of 4 hardcoded in the game.",
        };

        /// <summary>Writes the file if this machine hosts, it was not written yet and everything it reads is ready. Never throws.</summary>
        public static void TryWrite()
        {
            var network = NetworkManager.Singleton;
            if (written || network == null || !network.IsServer)
            {
                return;
            }
            try
            {
                var index = ContentIndex.Get();
                if (index == null || RoundManager.Instance == null || StartOfRound.Instance == null || TimeOfDay.Instance == null
                    || !WeatherRegistryCompat.IsReady())
                {
                    return;
                }
                written = true;
                var started = DateTime.UtcNow;
                var path = Path.Combine(Paths.ConfigPath, FileName);
                File.WriteAllText(path, Build(index).ToString(Formatting.Indented));
                Log.Info($"Discovery written to {path} ({(DateTime.UtcNow - started).TotalSeconds:0.0} s).");
            }
            catch (Exception e)
            {
                written = true;
                Log.Error("Writing the discovery file failed: " + e);
            }
        }

        private static JObject Build(ContentIndex index)
        {
            var interiors = LethalContent.Dungeons.Values.OrderBy(d => d.Key.ToString(), ContentKeys.Comparer).ToList();
            // null stands for "no weather".
            var weathers = new List<DawnWeatherEffectInfo> { null };
            weathers.AddRange(LethalContent.Weathers.Values.OrderBy(w => w.Key.ToString(), ContentKeys.Comparer));
            var grid = new Grid(interiors, weathers);

            var unresolved = new SortedSet<string>(StringComparer.Ordinal);
            var root = new JObject
            {
                ["schema"] = "spawn-control-discovery",
                ["generated_by"] = $"{Plugin.Name} {PluginVersion.Value}",
                ["note"] = "What is installed, with the values observed. This file sets nothing: write settings in the config file.",
                ["limitations"] = new JArray(Limitations.Cast<object>().ToArray()),
                ["wave_interval_hours"] = RoundManager.Instance.hourTimeBetweenEnemySpawnBatches,
                ["enemies"] = Enemies(index),
                ["interiors"] = new JObject(interiors.Select(d => new JProperty(d.Key.ToString(), new JObject
                {
                    ["name"] = d.DungeonFlow != null ? d.DungeonFlow.name : null,
                    ["weighted_by_dawnlib"] = !d.ShouldSkipRespectOverride(),
                }))),
                ["weathers"] = Weathers(weathers),
                ["moons"] = new JObject(LethalContent.Moons.Values
                    .Where(m => m.Level != null)
                    .OrderBy(m => m.Key.ToString(), ContentKeys.Comparer)
                    .Select(m => new JProperty(m.Key.ToString(), Moon(index, m, grid, unresolved)))),
                ["weeds"] = List(index, RoundManager.Instance.WeedEnemies, "weeds", unresolved),
            };
            root["weather_registry"] = WeatherRegistryCompat.Describe();
            root["unresolved_enemies"] = new JArray(unresolved.Cast<object>().ToArray());
            return root;
        }

        private static JObject Enemies(ContentIndex index)
        {
            var result = new JObject();
            foreach (var info in index.EnemyInfos.OrderBy(i => i.Key.ToString(), ContentKeys.Comparer))
            {
                var type = ContentIndex.Canonical(info.EnemyType);
                var dynamic = !info.ShouldSkipRespectOverride();
                var dawnPools = new JArray();
                if (dynamic)
                {
                    foreach (var (pool, location) in Locations(info))
                    {
                        if (location != null)
                        {
                            dawnPools.Add(pool.JsonName());
                        }
                    }
                }
                result[info.Key.ToString()] = new JObject
                {
                    ["name"] = type.enemyName,
                    ["home_pool"] = ContentIndex.HomePool(type).JsonName(),
                    ["power"] = type.PowerLevel,
                    ["max_per_day"] = type.MaxCount,
                    ["needs_nest"] = type.requireNestObjectsToSpawn,
                    ["spawn_in_groups_of"] = type.spawnInGroupsOf,
                    ["weighted_by_dawnlib"] = dawnPools,
                };
            }
            return result;
        }

        private static JObject Weathers(List<DawnWeatherEffectInfo> weathers)
        {
            var result = new JObject();
            foreach (var weather in weathers)
            {
                result[Grid.WeatherKey(weather)] = new JObject
                {
                    ["name"] = weather == null ? "None" : weather.WeatherEffect?.name,
                };
            }
            return result;
        }

        private static JObject Moon(ContentIndex index, DawnMoonInfo moon, Grid grid, ISet<string> unresolved)
        {
            var level = moon.Level;
            var key = moon.Key.ToString();
            var forced = level.specialEnemyRarity;
            var pools = new JObject
            {
                ["inside"] = PoolWeights(index, moon, grid, Pool.Inside, level.Enemies, unresolved),
                ["outside"] = PoolWeights(index, moon, grid, Pool.Outside, level.OutsideEnemies, unresolved),
                ["daytime"] = PoolWeights(index, moon, grid, Pool.Daytime, level.DaytimeEnemies, unresolved),
            };
            return new JObject
            {
                ["name"] = level.PlanetName,
                ["power"] = new JObject
                {
                    ["inside"] = level.maxEnemyPowerCount,
                    ["outside"] = level.maxOutsideEnemyPowerCount,
                    ["daytime"] = level.maxDaytimeEnemyPowerCount,
                },
                ["forced_enemy"] = forced == null || forced.overrideEnemy == null
                    ? null
                    : new JObject
                    {
                        ["enemy"] = index.EnemyKey(forced.overrideEnemy) ?? "?" + forced.overrideEnemy.enemyName,
                        ["chance"] = forced.percentageChance,
                    },
                ["interiors"] = Interiors(moon, grid, unresolved),
                ["pools"] = pools,
            };
        }

        private static JObject Interiors(DawnMoonInfo moon, Grid grid, ISet<string> unresolved)
        {
            var result = new JObject();
            var flows = RoundManager.Instance.dungeonFlowTypes;
            foreach (var entry in moon.Level.dungeonFlowTypes ?? Array.Empty<IntWithRarity>())
            {
                var flow = entry.id >= 0 && entry.id < flows.Length ? flows[entry.id]?.dungeonFlow : null;
                var info = flow != null && flow.TryGetDawnInfo(out var found) ? found : null;
                if (info == null)
                {
                    unresolved.Add($"interior id {entry.id} ({(flow != null ? flow.name : "missing")}) on {moon.Key}");
                    continue;
                }
                var key = info.Key.ToString();
                result[key] = !info.ShouldSkipRespectOverride() && info.Weights != null
                    ? grid.ByWeather(moon, info.Weights)
                    : (JToken)(((int?)result[key] ?? 0) + entry.rarity);
            }
            return result;
        }

        /// <summary>
        /// The pool's weights on the moon: the list's own weight for each enemy, except enemies DawnLib weighs
        /// itself, whose weight function is evaluated over every interior and weather.
        /// </summary>
        private static JObject PoolWeights(ContentIndex index, DawnMoonInfo moon, Grid grid, Pool pool, List<SpawnableEnemyWithRarity> list, ISet<string> unresolved)
        {
            var result = new JObject();
            foreach (var entry in list ?? Enumerable.Empty<SpawnableEnemyWithRarity>())
            {
                if (entry?.enemyType == null)
                {
                    continue;
                }
                var key = index.EnemyKey(entry.enemyType);
                if (key == null)
                {
                    unresolved.Add($"{entry.enemyType.enemyName} ({pool.JsonName()} pool of {moon.Key})");
                    continue;
                }
                if (!IsDynamic(index.EnemyInfo(key), pool))
                {
                    result[key] = ((int?)result[key] ?? 0) + entry.rarity;
                }
            }
            foreach (var info in index.EnemyInfos)
            {
                if (!IsDynamic(info, pool))
                {
                    continue;
                }
                var weights = grid.ByInteriorAndWeather(moon, Location(info, pool).Weights);
                if (!(weights.Type == JTokenType.Integer && (long)weights == 0))
                {
                    result[info.Key.ToString()] = weights;
                }
            }
            return new JObject(result.Properties().OrderBy(p => p.Name, ContentKeys.Comparer));
        }

        private static JObject List(ContentIndex index, List<SpawnableEnemyWithRarity> list, string where, ISet<string> unresolved)
        {
            var result = new JObject();
            foreach (var entry in (list ?? Enumerable.Empty<SpawnableEnemyWithRarity>()).Where(e => e?.enemyType != null))
            {
                var key = index.EnemyKey(entry.enemyType);
                if (key == null)
                {
                    unresolved.Add($"{entry.enemyType.enemyName} ({where})");
                    continue;
                }
                result[key] = ((int?)result[key] ?? 0) + entry.rarity;
            }
            return result;
        }

        private static bool IsDynamic(DawnEnemyInfo info, Pool pool) =>
            info != null && !info.ShouldSkipRespectOverride() && Location(info, pool) != null;

        private static DawnEnemyLocationInfo Location(DawnEnemyInfo info, Pool pool) => pool switch
        {
            Pool.Inside => info.Inside,
            Pool.Outside => info.Outside,
            Pool.Daytime => info.Daytime,
            _ => null,
        };

        private static IEnumerable<(Pool, DawnEnemyLocationInfo)> Locations(DawnEnemyInfo info)
        {
            yield return (Pool.Inside, info.Inside);
            yield return (Pool.Outside, info.Outside);
            yield return (Pool.Daytime, info.Daytime);
        }

        /// <summary>Evaluates DawnLib weight tables the way DawnLib does at landing (EnemyRegistrationHandler.UpdateEnemyWeightsOnLevel).</summary>
        private sealed class Grid
        {
            private readonly List<DawnDungeonInfo> interiors;
            private readonly List<DawnWeatherEffectInfo> weathers;
            private readonly List<string> interiorKeys;
            private readonly List<string> weatherKeys;

            public Grid(List<DawnDungeonInfo> interiors, List<DawnWeatherEffectInfo> weathers)
            {
                this.interiors = interiors;
                this.weathers = weathers;
                interiorKeys = interiors.Select(d => d.Key.ToString()).ToList();
                weatherKeys = weathers.Select(WeatherKey).ToList();
            }

            public static string WeatherKey(DawnWeatherEffectInfo weather) => weather == null ? ContentIndex.NoWeather : weather.Key.ToString();

            public JToken ByInteriorAndWeather(DawnMoonInfo moon, ProviderTable<int?, DawnMoonInfo, SpawnWeightContext> table)
            {
                try
                {
                    var price = moon.DawnPurchaseInfo.Cost.Provide();
                    var weights = new int[interiors.Count, weathers.Count];
                    for (var i = 0; i < interiors.Count; i++)
                    {
                        for (var w = 0; w < weathers.Count; w++)
                        {
                            weights[i, w] = Evaluate(moon, interiors[i], weathers[w], price, table);
                        }
                    }
                    return WeightGrid.Summarize(interiorKeys, weatherKeys, weights);
                }
                catch (Exception e)
                {
                    return "error: " + e.Message;
                }
            }

            /// <summary>DawnLib weighs interiors without an interior in the context (DungeonRegistrationHandler.UpdateDungeonWeightOnLevel).</summary>
            public JToken ByWeather(DawnMoonInfo moon, ProviderTable<int?, DawnMoonInfo, SpawnWeightContext> table)
            {
                try
                {
                    var price = moon.DawnPurchaseInfo.Cost.Provide();
                    var weights = new int[1, weathers.Count];
                    for (var w = 0; w < weathers.Count; w++)
                    {
                        weights[0, w] = Evaluate(moon, null, weathers[w], price, table);
                    }
                    return WeightGrid.Summarize(new[] { "*" }, weatherKeys, weights);
                }
                catch (Exception e)
                {
                    return "error: " + e.Message;
                }
            }

            private static int Evaluate(DawnMoonInfo moon, DawnDungeonInfo interior, DawnWeatherEffectInfo weather, int price,
                ProviderTable<int?, DawnMoonInfo, SpawnWeightContext> table)
            {
                var ctx = new SpawnWeightContext(moon, interior, weather).WithExtra(SpawnWeightExtraKeys.RoutingPriceKey, price);
                return Math.Max(0, table.GetFor(moon, in ctx).GetValueOrDefault());
            }
        }
    }
}
