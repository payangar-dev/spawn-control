using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

// Fields are set by the JSON deserializer.
#pragma warning disable CS0649

namespace SpawnControl.InGameHarness
{
    /// <summary>What to play and what to expect, read from scenario.json next to the harness DLL.</summary>
    internal sealed class Scenario
    {
        [JsonProperty("name")] public string Name = "unnamed";

        /// <summary>DawnLib key of the moon to route to before each day.</summary>
        [JsonProperty("moon")] public string Moon = "lethal_company:experimentation";

        /// <summary>WeatherRegistry name of the weather forced on the moon before each lever pull, or null.</summary>
        [JsonProperty("weather")] public string Weather;

        /// <summary>Mold iterations forced on the moon before each lever pull (0: leave the game's).</summary>
        [JsonProperty("mold_iterations")] public int MoldIterations;

        /// <summary>TimeOfDay.globalTimeSpeedMultiplier while landed.</summary>
        [JsonProperty("time_speed")] public float TimeSpeed = 10f;

        [JsonProperty("days")] public int Days = 1;

        /// <summary>Days played in a second lobby hosted after going back to the menu (0: no second lobby).</summary>
        [JsonProperty("second_lobby_days")] public int SecondLobbyDays;

        /// <summary>Real minutes after which a landed day is ended with the lever.</summary>
        [JsonProperty("day_timeout_minutes")] public float DayTimeoutMinutes = 6f;

        /// <summary>Real minutes after game start after which the harness gives up and quits.</summary>
        [JsonProperty("timeout_minutes")] public float TimeoutMinutes = 30f;

        /// <summary>BepInEx GUIDs of the plugins the scenario needs (checked at start), or null.</summary>
        [JsonProperty("require_plugins")] public List<string> RequirePlugins;

        /// <summary>No config: SpawnControl must leave every list, budget, interior table and wave untouched.</summary>
        [JsonProperty("neutral")] public bool Neutral;

        [JsonProperty("expect")] public Expectations Expect = new Expectations();

        public static Scenario Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("Scenario file not found", path);
            }
            return JsonConvert.DeserializeObject<Scenario>(File.ReadAllText(path)) ?? throw new InvalidDataException("Empty scenario " + path);
        }
    }

    /// <summary>Values the config must produce on the scenario's moon. Every member is optional.</summary>
    internal sealed class Expectations
    {
        /// <summary>The interior table GenerateNewFloor draws from, interior key to weight, in the order SpawnControl sets it.</summary>
        [JsonProperty("interiors")] public Dictionary<string, int> Interiors;

        /// <summary>Power budgets per pool ("inside", "outside", "daytime") as written to the level.</summary>
        [JsonProperty("power")] public Dictionary<string, int> Power;

        /// <summary>Weed budget: the shift SpawnControl applies to currentWeedEnemyPower during a weed draw is 4 - this.</summary>
        [JsonProperty("weeds_power")] public int? WeedsPower;

        [JsonProperty("wave_interval_hours")] public int? WaveIntervalHours;

        /// <summary>Pool to [min, max] successful draws per wave.</summary>
        [JsonProperty("per_wave")] public Dictionary<string, int[]> PerWave;

        /// <summary>Pool to enemy key to the weight its entries must have after landing.</summary>
        [JsonProperty("weights")] public Dictionary<string, Dictionary<string, int>> Weights;

        /// <summary>Pools where every enemy not listed in <see cref="Weights"/> must be at 0.</summary>
        [JsonProperty("exclusive")] public List<string> Exclusive;

        /// <summary>The level's forced enemy after landing; an empty enemy means none.</summary>
        [JsonProperty("forced_enemy")] public ForcedEnemy ForcedEnemy;

        /// <summary>Enemy key to the power and daily maximum of its EnemyType objects after landing.</summary>
        [JsonProperty("enemy_values")] public Dictionary<string, EnemyValues> EnemyValues;

        /// <summary>Enemy key to its clock window ["HH:MM", "HH:MM"]: out of it, its weight is 0 while a draw runs.</summary>
        [JsonProperty("hours")] public Dictionary<string, string[]> Hours;

        /// <summary>Enemy key to the most spawns allowed in a day.</summary>
        [JsonProperty("max_spawns")] public Dictionary<string, int> MaxSpawns;

        /// <summary>Pool to its max_per_day: no draw of the pool may run once it spawned that many individuals today.</summary>
        [JsonProperty("pool_max_per_day")] public Dictionary<string, int> PoolMaxPerDay;

        /// <summary>Nest enemies the config places in the inside pool: inside nests at landing, inside spawns use them.</summary>
        [JsonProperty("inside_nests")] public InsideNestExpectations InsideNests;

        /// <summary>
        /// The weather keys the config lists in the scenario moon's weather_candidates, all installed: the moon's weather
        /// list SpawnControl writes, the weathers drawn for it, and the lists put back at the menu and before the next lobby.
        /// </summary>
        [JsonProperty("weather_candidates")] public List<string> WeatherCandidates;
    }

    internal sealed class InsideNestExpectations
    {
        /// <summary>Keys of the nest enemies weighted in the inside pool.</summary>
        [JsonProperty("enemies")] public List<string> Enemies = new List<string>();

        /// <summary>Fewest inside nests SpawnControl must place at each landing, all enemies together.</summary>
        [JsonProperty("min_placed")] public int MinPlaced = 1;

        /// <summary>Fewest of them that must spawn inside in a day.</summary>
        [JsonProperty("min_inside_spawns")] public int MinInsideSpawns;
    }

    internal sealed class ForcedEnemy
    {
        [JsonProperty("enemy")] public string Enemy;
        [JsonProperty("chance")] public float Chance;
    }

    internal sealed class EnemyValues
    {
        [JsonProperty("power")] public float? Power;
        [JsonProperty("max")] public int? Max;
    }

    /// <summary>A clock window as minutes of the HUD clock, counted from midnight of the day start and not wrapped.</summary>
    internal readonly struct ClockWindow
    {
        private const int DayStartMinute = 360;

        private ClockWindow(int from, int to)
        {
            From = from;
            To = to;
        }

        public int From { get; }

        public int To { get; }

        public static ClockWindow Parse(string[] hours)
        {
            if (hours == null || hours.Length != 2)
            {
                throw new FormatException("hours must be [\"HH:MM\", \"HH:MM\"]");
            }
            var from = Unwrap(Minutes(hours[0]));
            var to = Unwrap(Minutes(hours[1]));
            if (to <= from)
            {
                to += 24 * 60;
            }
            return new ClockWindow(from, to);
        }

        public bool Contains(int clockMinute) => clockMinute >= From && clockMinute < To;

        /// <summary>The minute the HUD shows (HUDManager.SetClock: (int)(normalized * 60 * numberOfHours) + 360), not wrapped.</summary>
        public static int ClockMinute(TimeOfDay time, float dayTime) =>
            (int)(dayTime / time.totalTime * (60f * time.numberOfHours)) + DayStartMinute;

        public static string Text(int minute) => $"{minute / 60 % 24:00}:{minute % 60:00}";

        private static int Minutes(string text)
        {
            var parts = text.Split(':');
            return int.Parse(parts[0]) * 60 + int.Parse(parts[1]);
        }

        private static int Unwrap(int minute) => minute < DayStartMinute ? minute + 24 * 60 : minute;
    }
}
