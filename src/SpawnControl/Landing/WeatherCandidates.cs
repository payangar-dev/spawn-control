using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dawn;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Core;
using UnityEngine;

namespace SpawnControl.Landing
{
    /// <summary>
    /// Writes each moon's weather list (SelectableLevel.randomWeathers) from the config's "weather_candidates", for the
    /// whole lobby, on every machine.
    /// </summary>
    /// <remarks>
    /// WeatherRegistry rebuilds every moon's list in its Terminal.Start postfix, then fires SetupFinished, then draws the
    /// weathers (host) or applies the host's synced ones (client) (StartupManager.Init). The lists are photographed at
    /// SetupFinished and the config's written right then, before that draw; every later write starts from the photo.
    /// Only the host draws; a client reads the list for the landing's weather values (RoundManager.SetToCurrentLevelWeather),
    /// so it writes the same lists from the host's config. The lists are put back before WeatherRegistry rebuilds them at
    /// the next Terminal.Start (it keeps a vanilla weather it finds in a list) and when leaving the lobby, never at the end
    /// of a day: WeatherRegistry draws the next day's weathers from them in StartOfRound.EndOfGame.
    /// </remarks>
    internal static class WeatherCandidates
    {
        private sealed class MoonList
        {
            public SelectableLevel Level;

            /// <summary>DawnLib key of the moon, looked up at each write; null when it has none.</summary>
            public string Moon;
            public RandomWeatherWithVariables[] Original;
            public List<(int type, WeatherValues values)> Entries;

            /// <summary>The list the mod wrote, while it is the one it last wrote; null when the moon has its own.</summary>
            public RandomWeatherWithVariables[] Written;

            /// <summary>The last line logged for the moon, so that a write logs only what changed.</summary>
            public string Report;
        }

        private static readonly Color DefaultColor = Color.black;

        /// <summary>Every moon's list as WeatherRegistry set it up for the lobby; null before its setup and after a restore.</summary>
        private static List<MoonList> moons;

        /// <summary>The weather key of each type the last write used.</summary>
        private static Dictionary<int, string> keysUsed;

        /// <summary>WeatherRegistry's SetupFinished, every machine: photographs the lists and writes the config's.</summary>
        public static void OnSetupFinished()
        {
            try
            {
                Restore();
                // The host reads its file here too: the lists WeatherRegistry draws from right after are then those of the
                // config it sends to the players who join.
                ConfigStore.Refresh();
                TakeSnapshot();
                Log.Debug($"Weather lists of {moons.Count} moon(s) photographed at WeatherRegistry's setup; DawnLib's weather registry is {(LethalContent.Weathers.IsFrozen ? "frozen" : "not frozen yet")}.");
                Apply();
            }
            catch (Exception e)
            {
                Log.Error("Setting the weather candidates up failed, every moon keeps WeatherRegistry's weather list: " + e);
                moons = null;
            }
        }

        /// <summary>
        /// Writes every moon's list again from the photo and the config that applies now. Called at WeatherRegistry's setup,
        /// by the host when the lever is pulled, and by a client each time it receives the host's config.
        /// </summary>
        public static void Apply()
        {
            if (moons == null || TimeOfDay.Instance == null)
            {
                return;
            }
            try
            {
                // The weekly challenge is left to the game, like the rest of the config.
                var config = StartOfRound.Instance != null && StartOfRound.Instance.isChallengeFile ? SpawnConfig.Neutral : ConfigStore.Current;
                var keys = KeysByType();
                keysUsed = keys;
                var installed = keys.Where(k => k.Key >= 0)
                    .GroupBy(k => k.Value, ContentKeys.Comparer)
                    .Select(g => g.OrderBy(k => k.Key).First())
                    .ToDictionary(k => k.Value, k => new InstalledWeather(k.Value, k.Key, Defaults(k.Key)), ContentKeys.Comparer);
                foreach (var moon in moons)
                {
                    moon.Moon = ContentIndex.MoonKey(moon.Level);
                }
                var lobby = moons
                    .Select(m => new MoonWeathers(m.Moon, m.Level.name, m.Entries.Select(e => new WeatherEntry(keys.TryGetValue(e.type, out var key) ? key : null, e.type, e.values)).ToList()))
                    .ToList();
                var plans = WeatherListPlanner.Plan(config, lobby, installed);
                for (var i = 0; i < moons.Count; i++)
                {
                    Write(moons[i], plans.TryGetValue(i, out var plan) ? plan : null);
                }
            }
            catch (Exception e)
            {
                Log.Error("Writing the weather candidates failed, every moon gets its own weather list back: " + e);
                moons.ForEach(PutBack);
            }
        }

        /// <summary>
        /// DawnLib froze its weather registry (first lobby, after every Terminal.Start patch): the keys of the weathers it did
        /// not know at WeatherRegistry's setup were predicted. Writes the lists again if DawnLib registered other keys.
        /// </summary>
        public static void AfterDawnLibWeathersFrozen()
        {
            if (moons == null || keysUsed == null)
            {
                return;
            }
            var now = KeysByType();
            var changed = now.Keys.Union(keysUsed.Keys)
                .Where(t => !(now.TryGetValue(t, out var a) & keysUsed.TryGetValue(t, out var b)) || a != b)
                .Select(t => $"{(keysUsed.TryGetValue(t, out var b) ? b : "none")} -> {(now.TryGetValue(t, out var a) ? a : "none")}")
                .ToList();
            if (changed.Count == 0)
            {
                Log.Debug("The weather keys predicted at WeatherRegistry's setup are the ones DawnLib registered.");
                return;
            }
            Log.Warning($"DawnLib registered other weather keys than predicted at WeatherRegistry's setup ({string.Join(", ", changed)}): this lobby's first weather draw used the predicted ones; the weather candidates are written again with DawnLib's.");
            Apply();
        }

        /// <summary>
        /// Host, lever pulled: a moon whose list changed since its weather of the day was drawn may no longer list that
        /// weather; the landing then finds no values for it (RoundManager.SetToCurrentLevelWeather).
        /// </summary>
        public static void WarnIfNotListed(SelectableLevel level)
        {
            var moon = moons?.FirstOrDefault(m => m.Level == level);
            if (moon?.Written == null || level.currentWeather == LevelWeatherType.None || !ReferenceEquals(level.randomWeathers, moon.Written)
                || moon.Written.Any(e => e.weatherType == level.currentWeather))
            {
                return;
            }
            var key = keysUsed != null && keysUsed.TryGetValue((int)level.currentWeather, out var k) ? k : level.currentWeather.ToString();
            Log.Warning($"Weather candidates on {moon.Moon}: today's weather {key} is not one of them (they changed since it was drawn, or another mod set it): the landing finds no values for it in the moon's list.");
        }

        /// <summary>Puts every moon's list back where the mod's is still in place, and forgets the photo.</summary>
        public static void Restore()
        {
            if (moons == null)
            {
                return;
            }
            moons.ForEach(PutBack);
            moons = null;
            keysUsed = null;
            Log.Debug("Weather lists put back.");
        }

        private static void TakeSnapshot()
        {
            moons = StartOfRound.Instance.levels
                .Where(l => l != null)
                .Distinct()
                .Select(l => new MoonList
                {
                    Level = l,
                    Original = l.randomWeathers,
                    Entries = (l.randomWeathers ?? Array.Empty<RandomWeatherWithVariables>())
                        .Where(e => e != null)
                        .Select(e => ((int)e.weatherType, Values(e)))
                        .ToList(),
                })
                .ToList();
        }

        private static void Write(MoonList moon, WeatherListPlan plan)
        {
            if (plan?.Entries == null)
            {
                PutBack(moon);
                Report(moon, plan == null ? null : $"Weather candidates on {moon.Moon}: no listed weather is installed ({string.Join(", ", plan.Skipped)}), the moon keeps its own list.", warning: true);
                return;
            }
            var list = plan.Entries.Select(e => new RandomWeatherWithVariables
            {
                weatherType = (LevelWeatherType)e.Type,
                weatherVariable = e.Values.Variable1,
                weatherVariable2 = e.Values.Variable2,
                weatherVariableColor = new Color(e.Values.Red, e.Values.Green, e.Values.Blue, e.Values.Alpha),
            }).ToArray();
            var inPlace = moon.Level.randomWeathers;
            if (moon.Written != null && ReferenceEquals(inPlace, moon.Written) && list.Select(Signature).SequenceEqual(inPlace.Select(Signature)))
            {
                return;
            }
            if (!ReferenceEquals(inPlace, moon.Written ?? moon.Original))
            {
                Log.Info($"Weather candidates on {moon.Moon}: another mod replaced the moon's weather list since WeatherRegistry's setup; the config's list replaces it.");
            }
            moon.Level.randomWeathers = list;
            moon.Written = list;
            var added = plan.Added.ToDictionary(a => a.Key, ContentKeys.Comparer);
            var weathers = plan.Entries.Where(e => !ContentKeys.Comparer.Equals(e.Key, ContentKeys.ClearWeather)).Select(e =>
                !added.TryGetValue(e.Key, out var a) ? e.Key : $"{e.Key} (added, values {(a.CopiedFrom != null ? "of " + a.CopiedFrom : "of WeatherRegistry")})");
            var skipped = plan.Skipped.Count > 0 ? $" Not installed, skipped: {string.Join(", ", plan.Skipped)}." : "";
            Report(moon, $"Weather candidates on {moon.Moon}: {(plan.Entries.Count == 0 ? "none" : string.Join(", ", weathers))}; clear weather stays possible.{skipped}", plan.Skipped.Count > 0);
        }

        /// <summary>Gives the moon its own list back, unless another mod replaced the mod's since.</summary>
        private static void PutBack(MoonList moon)
        {
            if (moon.Written == null)
            {
                return;
            }
            if (ReferenceEquals(moon.Level.randomWeathers, moon.Written))
            {
                moon.Level.randomWeathers = moon.Original;
            }
            moon.Written = null;
        }

        private static void Report(MoonList moon, string line, bool warning)
        {
            if (line == moon.Report)
            {
                return;
            }
            moon.Report = line;
            if (line == null)
            {
                Log.Info($"Weather candidates on {moon.Moon}: none set, the moon keeps its own list.");
            }
            else if (warning)
            {
                Log.Warning(line);
            }
            else
            {
                Log.Info(line);
            }
        }

        /// <summary>The key of every weather type: clear weather, then the index of each effect in TimeOfDay.effects.</summary>
        private static Dictionary<int, string> KeysByType()
        {
            var keys = new Dictionary<int, string> { [(int)LevelWeatherType.None] = ContentIndex.NoWeather };
            var effects = TimeOfDay.Instance.effects;
            for (var type = 0; type < effects.Length; type++)
            {
                if (effects[type] != null && KeyOf(effects[type]) is string key)
                {
                    keys[type] = key;
                }
            }
            return keys;
        }

        /// <summary>
        /// The effect's DawnLib key. On the first lobby DawnLib registers WeatherRegistry's weathers only after every
        /// Terminal.Start patch, so after WeatherRegistry's setup: their key is predicted the way DawnLib will make it
        /// (WeatherRegistrationHandler.AddWeathersToRegistry: LethalLib, else WeatherRegistry, else unknown_lib), and
        /// checked once DawnLib froze its registry (<see cref="AfterDawnLibWeathersFrozen"/>). DawnLib's first rule, the
        /// vanilla keys, is left out: it registers the vanilla effects in Terminal.Awake, so they are always known here.
        /// </summary>
        private static string KeyOf(WeatherEffect effect)
        {
            var known = ContentIndex.WeatherKey(effect);
            if (known != null || string.IsNullOrEmpty(effect.name))
            {
                return known;
            }
            var space = IsLethalLibWeather(effect.name) ? "lethal_lib" : WeatherRegistryCompat.IsRegistered(effect.name) ? "weather_registry" : "unknown_lib";
            // Through DawnLib's own constructor so that the name is normalized exactly as DawnLib does. It records the key
            // in DawnLib's lookup tables, as DawnLib does a moment later with an equal key (equality is by value).
            return NamespacedKey<DawnWeatherEffectInfo>.From(space, effect.name).ToString();
        }

        /// <summary>DawnLib's LethalLibCompat.TryGetWeatherEffectFromLethalLib, by reflection: LethalLib is not a dependency.</summary>
        private static System.Reflection.FieldInfo lethalLibWeathers;
        private static System.Reflection.FieldInfo lethalLibWeatherName;

        private static bool IsLethalLibWeather(string name)
        {
            if (!Dependencies.IsLoaded(Dependencies.LethalLib))
            {
                return false;
            }
            // Resolved once: TypeByName scans every loaded assembly when the type is not in the calling one.
            lethalLibWeathers ??= AccessTools.Field(AccessTools.TypeByName("LethalLib.Modules.Weathers"), "customWeathers");
            if (!(lethalLibWeathers?.GetValue(null) is IDictionary weathers))
            {
                return false;
            }
            foreach (var weather in weathers.Values)
            {
                if (weather == null)
                {
                    continue;
                }
                lethalLibWeatherName ??= AccessTools.Field(weather.GetType(), "name");
                if (Equals(lethalLibWeatherName?.GetValue(weather), name))
                {
                    return true;
                }
            }
            return false;
        }

        private static WeatherValues Defaults(int type)
        {
            var (variable1, variable2) = WeatherRegistryCompat.DefaultVariables(type);
            return new WeatherValues(variable1, variable2, DefaultColor.r, DefaultColor.g, DefaultColor.b, DefaultColor.a);
        }

        private static WeatherValues Values(RandomWeatherWithVariables entry)
        {
            var color = entry.weatherVariableColor;
            return new WeatherValues(entry.weatherVariable, entry.weatherVariable2, color.r, color.g, color.b, color.a);
        }

        private static (LevelWeatherType, int, int, Color) Signature(RandomWeatherWithVariables entry) =>
            entry == null ? default : (entry.weatherType, entry.weatherVariable, entry.weatherVariable2, entry.weatherVariableColor);
    }
}
