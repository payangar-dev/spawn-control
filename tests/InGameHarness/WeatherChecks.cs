using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using WeatherRegistry;

namespace SpawnControl.InGameHarness
{
    /// <summary>
    /// Weather candidates (scenario "weather_candidates"): every moon's weather list right before and right after
    /// SpawnControl's handler of WeatherRegistry's SetupFinished, checked once the lobby is ready (DawnLib knows every
    /// weather key by then); the weathers drawn for the scenario's moon; the lists put back at the menu and before the
    /// next lobby's WeatherRegistry rebuild.
    /// </summary>
    [HarmonyPatch]
    internal static class WeatherChecks
    {
        private const string SpawnControlId = "payangar.spawncontrol";

        private readonly struct Entry
        {
            public Entry(int type, int variable1, int variable2, Color color)
            {
                Type = type;
                Variable1 = variable1;
                Variable2 = variable2;
                Color = color;
            }

            public int Type { get; }
            public int Variable1 { get; }
            public int Variable2 { get; }
            public Color Color { get; }

            public override string ToString() => $"{Keys.Weather(Type)} {Variable1}/{Variable2}{(Color == Color.black ? "" : " " + Color)}";
        }

        private sealed class MoonList
        {
            public RandomWeatherWithVariables[] Array;
            public List<Entry> Entries;
        }

        private static Dictionary<SelectableLevel, MoonList> before;
        private static Dictionary<SelectableLevel, MoonList> after;

        /// <summary>The "before" lists of each lobby checked so far.</summary>
        private static readonly Dictionary<int, Dictionary<SelectableLevel, MoonList>> LobbyBefore = new Dictionary<int, Dictionary<SelectableLevel, MoonList>>();

        /// <summary>Weather types drawn or landed with on the scenario's moon, with where they were seen.</summary>
        private static readonly List<(int type, string seen)> Seen = new List<(int, string)>();

        private static bool Active => Checks.Scenario?.Expect.WeatherCandidates != null;

        public static void Init()
        {
            if (Active)
            {
                EventManager.WeatherChanged.AddListener(OnWeatherChanged);
            }
        }

        /// <summary>SpawnControl's handler of SetupFinished is about to run: WeatherRegistry rebuilt every list just before.</summary>
        public static void BeforeSetup() => Guard("weather lists before SpawnControl", () => before = Active ? Capture() : null);

        /// <summary>SpawnControl's handler ran: WeatherRegistry draws from these lists right after.</summary>
        public static void AfterSetup() => Guard("weather lists after SpawnControl", () => after = Active ? Capture() : null);

        /// <summary>Driver, lobby ready (host): checks the lists of this lobby's setup and what WeatherRegistry draws from.</summary>
        public static void CheckLobby(int lobby)
        {
            if (!Active)
            {
                return;
            }
            Guard("weather lists", () =>
            {
                var prefix = $"lobby {lobby + 1}";
                if (before == null || after == null)
                {
                    Report.Fail($"{prefix}: SpawnControl's handler of WeatherRegistry's setup was not seen");
                    return;
                }
                var moon = Moon();
                var wanted = Wanted(prefix);
                if (moon == null || wanted == null)
                {
                    return;
                }
                var moved = before.Keys.Where(l => l != moon && !ReferenceEquals(before[l].Array, after.TryGetValue(l, out var a) ? a.Array : null)).Select(Keys.Moon).ToList();
                Report.Check(moved.Count == 0, $"{prefix}: SpawnControl left the other moons' weather lists alone", Report.Join(moved));

                var expected = ExpectedList(moon, wanted);
                var written = after[moon].Entries;
                Report.Info($"{prefix}: {Checks.Scenario.Moon} weather list from WeatherRegistry: {Report.Join(before[moon].Entries)}; written by SpawnControl: {Report.Join(written)}.");
                Report.Check(written.SequenceEqual(expected) && !ReferenceEquals(after[moon].Array, before[moon].Array),
                    $"{prefix}: {Checks.Scenario.Moon} weather list is the config's (kept entries with their values, added ones by key with values of the first moon listing them, else WeatherRegistry's)",
                    "expected " + Report.Join(expected));
                var twice = written.Where(e => e.Type >= 0).GroupBy(e => e.Type).Where(g => g.Count() > 1 && before[moon].Entries.Count(e => e.Type == g.Key) < g.Count()).Select(g => Keys.Weather(g.Key)).ToList();
                Report.Check(twice.Count == 0, $"{prefix}: no weather added twice to {Checks.Scenario.Moon}", Report.Join(twice));

                CheckWeightedList(prefix, moon, wanted);

                if (LobbyBefore.TryGetValue(0, out var first) && lobby > 0)
                {
                    var differ = before.Keys.Where(l => first.ContainsKey(l) && !Types(first[l]).SequenceEqual(Types(before[l]))).Select(Keys.Moon).ToList();
                    Report.Check(differ.Count == 0, $"{prefix}: WeatherRegistry rebuilt every moon's weather list as in lobby 1, without the weathers SpawnControl added", Report.Join(differ));
                }
                LobbyBefore[lobby] = before;
            });
        }

        /// <summary>Driver, end of the run: every weather drawn or landed with on the moon was a candidate or clear weather.</summary>
        public static void CheckDraws()
        {
            if (!Active)
            {
                return;
            }
            Guard("weathers drawn", () =>
            {
                var allowed = new HashSet<int>((Wanted("draws") ?? new List<int>()).Append(-1));
                var outside = Seen.Where(s => !allowed.Contains(s.type)).Select(s => $"{Keys.Weather(s.type)} ({s.seen})").ToList();
                Report.Check(Seen.Count > 0 && outside.Count == 0,
                    $"{Seen.Count} weather(s) drawn or landed with on {Checks.Scenario.Moon}, all candidates or clear: {Report.Join(Seen.Select(s => $"{Keys.Weather(s.type)} ({s.seen})"))}",
                    Seen.Count == 0 ? "none seen" : "outside the candidates: " + Report.Join(outside));
            });
        }

        /// <summary>Checks.BeforeApply, first landing of a day: the day's weather on the moon.</summary>
        public static void RecordLanding(SelectableLevel level)
        {
            if (Active && Keys.Comparer.Equals(Keys.Moon(level), Checks.Scenario.Moon))
            {
                Seen.Add(((int)level.currentWeather, Checks.Day + " landing"));
            }
        }

        private static void OnWeatherChanged((SelectableLevel level, Weather weather) change)
        {
            if (change.level != null && change.weather != null && Keys.Comparer.Equals(Keys.Moon(change.level), Checks.Scenario.Moon))
            {
                Seen.Add(((int)change.weather.VanillaWeatherType, "drawn, " + Checks.Day));
            }
        }

        /// <summary>After SpawnControl's restore at the menu: every moon has the very list WeatherRegistry set up for the lobby left.</summary>
        [HarmonyPatch(typeof(MenuManager), "Start")]
        [HarmonyPostfix]
        [HarmonyAfter(SpawnControlId)]
        private static void AfterMenuStart() => Guard("weather lists at the menu", () =>
        {
            if (Active && before != null)
            {
                var notBack = before.Where(l => !ReferenceEquals(l.Key.randomWeathers, l.Value.Array)).Select(l => Keys.Moon(l.Key) ?? l.Key.name).ToList();
                Report.Check(notBack.Count == 0, $"{Checks.Day}: at the menu, every moon has WeatherRegistry's weather list of the lobby back", Report.Join(notBack));
            }
        });

        /// <summary>
        /// After SpawnControl's prefix, before WeatherRegistry's postfix rebuilds the lists: no moon holds a list SpawnControl
        /// wrote (other mods may have set their own since the menu, so the lists are not compared with the lobby's).
        /// </summary>
        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        [HarmonyAfter(SpawnControlId)]
        private static void BeforeTerminalStart() => Guard("weather lists before WeatherRegistry's rebuild", () =>
        {
            if (Active && before != null && after != null)
            {
                var written = after.Where(l => !ReferenceEquals(l.Value.Array, before.TryGetValue(l.Key, out var b) ? b.Array : null) && ReferenceEquals(l.Key.randomWeathers, l.Value.Array))
                    .Select(l => Keys.Moon(l.Key) ?? l.Key.name).ToList();
                Report.Check(written.Count == 0, $"{Checks.Day}: before WeatherRegistry rebuilds the weather lists, no moon holds one SpawnControl wrote", Report.Join(written));
            }
        });

        /// <summary>
        /// The weighted list WeatherRegistry's draw picks the moon's weather from (WeightsManager.GetPlanetWeightedList, used
        /// by its Registry and Hybrid algorithms). Not sampled: its Random() makes a new unseeded System.Random per call and
        /// logs every pick (MrovLib WeightHandler). A candidate in it with a weight above 0 can be drawn.
        /// </summary>
        private static void CheckWeightedList(string prefix, SelectableLevel moon, List<int> wanted)
        {
            var weighted = WeatherManager.GetPlanetWeightedList(moon);
            var types = weighted.Keys.Select(w => (int)w.VanillaWeatherType).OrderBy(t => t).ToList();
            var allowed = wanted.Append(-1).Distinct().OrderBy(t => t).ToList();
            Report.Check(types.SequenceEqual(allowed), $"{prefix}: WeatherRegistry draws {Checks.Scenario.Moon}'s weather among clear weather and the candidates only",
                "draws among " + Report.Join(types.Select(Keys.Weather)));
            var weights = weighted.Keys.ToDictionary(w => (int)w.VanillaWeatherType, w => weighted.Get(w));
            var sum = Math.Max(1, weights.Values.Sum());
            Report.Info($"{prefix}: WeatherRegistry's chances on {Checks.Scenario.Moon}: {Report.Join(weights.Select(w => $"{Keys.Weather(w.Key)} {100f * w.Value / sum:0.#}%"))}.");
            foreach (var type in wanted)
            {
                if (weights.TryGetValue(type, out var weight) && weight > 0)
                {
                    Report.Pass($"{prefix}: {Keys.Weather(type)} can come up in WeatherRegistry's draw for {Checks.Scenario.Moon} (weight {weight} of {sum})");
                }
                else
                {
                    Report.Info($"{prefix}: {Keys.Weather(type)} has no weight on {Checks.Scenario.Moon} in WeatherRegistry's config: never drawn there.");
                }
            }
        }

        /// <summary>
        /// What SpawnControl must write on the moon: its own entries of a candidate or of clear weather, in place, then the
        /// candidates it lacks by key, with the values of the first moon listing them (by key, moons without one last),
        /// else WeatherRegistry's defaults.
        /// </summary>
        private static List<Entry> ExpectedList(SelectableLevel moon, List<int> wanted)
        {
            var result = before[moon].Entries.Where(e => e.Type < 0 || wanted.Contains(e.Type)).ToList();
            var sources = before.Keys.OrderBy(l => Keys.Moon(l) == null).ThenBy(l => Keys.Moon(l) ?? l.name, StringComparer.Ordinal).ToList();
            foreach (var type in wanted.Where(t => result.All(e => e.Type != t)).OrderBy(Keys.Weather, StringComparer.Ordinal))
            {
                var source = sources.FirstOrDefault(l => before[l].Entries.Any(e => e.Type == type));
                if (source != null)
                {
                    var entry = before[source].Entries.First(e => e.Type == type);
                    result.Add(entry);
                    Report.Info($"{Checks.Scenario.Moon} gets {Keys.Weather(type)} with the values of {Keys.Moon(source) ?? source.name}: {entry}.");
                }
                else
                {
                    var defaults = WeatherManager.WeathersDictionary.TryGetValue((LevelWeatherType)type, out var weather) && weather?.Effect != null
                        ? (weather.Effect.DefaultVariable1, weather.Effect.DefaultVariable2) : (0, 0);
                    result.Add(new Entry(type, defaults.Item1, defaults.Item2, Color.black));
                    Report.Info($"{Checks.Scenario.Moon} gets {Keys.Weather(type)}, listed by no moon, with WeatherRegistry's values {defaults.Item1}/{defaults.Item2}.");
                }
            }
            return result;
        }

        /// <summary>The candidates' types; null (and a failure) when one is not installed.</summary>
        private static List<int> Wanted(string prefix)
        {
            var keys = Checks.Scenario.Expect.WeatherCandidates;
            var missing = keys.Where(k => Keys.WeatherType(k) == null).ToList();
            if (missing.Count > 0)
            {
                Report.Fail($"{prefix}: the scenario's weather candidates must be installed: {Report.Join(missing)}");
                return null;
            }
            return keys.Select(k => Keys.WeatherType(k).Value).Where(t => t >= 0).Distinct().ToList();
        }

        private static SelectableLevel Moon()
        {
            var moon = before.Keys.FirstOrDefault(l => Keys.Comparer.Equals(Keys.Moon(l), Checks.Scenario.Moon));
            if (moon == null)
            {
                Report.Fail($"no moon has the key {Checks.Scenario.Moon}");
            }
            return moon;
        }

        private static Dictionary<SelectableLevel, MoonList> Capture() =>
            StartOfRound.Instance.levels.Where(l => l != null).Distinct().ToDictionary(l => l, l => new MoonList
            {
                Array = l.randomWeathers,
                Entries = (l.randomWeathers ?? Array.Empty<RandomWeatherWithVariables>()).Where(e => e != null)
                    .Select(e => new Entry((int)e.weatherType, e.weatherVariable, e.weatherVariable2, e.weatherVariableColor)).ToList(),
            });

        private static IEnumerable<int> Types(MoonList list) => list.Entries.Select(e => e.Type).OrderBy(t => t);

        private static void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Report.Fail($"{Checks.Day}: harness error in {what}: {e}");
            }
        }
    }

    /// <summary>
    /// Brackets SpawnControl's handler of WeatherRegistry's SetupFinished (a plain method it registers as a listener, not
    /// a Harmony patch). Skipped when SpawnControl has no such handler.
    /// </summary>
    [HarmonyPatch]
    internal static class WeatherSetupPatch
    {
        private const string Handler = "SpawnControl.Landing.WeatherCandidates:OnSetupFinished";

        private static bool Prepare() => AccessTools.Method(Handler) != null;

        private static MethodBase TargetMethod() => AccessTools.Method(Handler);

        private static void Prefix() => WeatherChecks.BeforeSetup();

        private static void Postfix() => WeatherChecks.AfterSetup();
    }
}
