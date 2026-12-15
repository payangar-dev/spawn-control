using System;
using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core
{
    /// <summary>The values of a moon's weather entry (the game's RandomWeatherWithVariables), its type aside.</summary>
    public readonly struct WeatherValues : IEquatable<WeatherValues>
    {
        public WeatherValues(int variable1, int variable2, float red, float green, float blue, float alpha)
        {
            Variable1 = variable1;
            Variable2 = variable2;
            Red = red;
            Green = green;
            Blue = blue;
            Alpha = alpha;
        }

        public int Variable1 { get; }

        public int Variable2 { get; }

        // weatherVariableColor; black means "the game's default color" (RoundManager.SetToCurrentLevelWeather).
        public float Red { get; }

        public float Green { get; }

        public float Blue { get; }

        public float Alpha { get; }

        public bool Equals(WeatherValues other) =>
            Variable1 == other.Variable1 && Variable2 == other.Variable2
            && Red.Equals(other.Red) && Green.Equals(other.Green) && Blue.Equals(other.Blue) && Alpha.Equals(other.Alpha);

        public override bool Equals(object? obj) => obj is WeatherValues other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Variable1, Variable2, Red, Green, Blue, Alpha);

        public override string ToString() => $"{Variable1}/{Variable2}";
    }

    /// <summary>One entry of a moon's weather list.</summary>
    public readonly struct WeatherEntry
    {
        public WeatherEntry(string? key, int type, WeatherValues values)
        {
            Key = key;
            Type = type;
            Values = values;
        }

        /// <summary>The weather's key, <see cref="ContentKeys.ClearWeather"/> for clear weather; null when no installed weather has the type.</summary>
        public string? Key { get; }

        /// <summary>The game's weather type (LevelWeatherType, extended by WeatherRegistry).</summary>
        public int Type { get; }

        public WeatherValues Values { get; }
    }

    /// <summary>A moon's weather list as the game set it up for the lobby, before the config.</summary>
    public sealed class MoonWeathers
    {
        public MoonWeathers(string? moon, string name, IReadOnlyList<WeatherEntry> entries)
        {
            Moon = moon;
            Name = name;
            Entries = entries;
        }

        /// <summary>DawnLib key of the moon, or null when it has none (the config cannot name it).</summary>
        public string? Moon { get; }

        /// <summary>The level's asset name: orders the moons without a key.</summary>
        public string Name { get; }

        public IReadOnlyList<WeatherEntry> Entries { get; }
    }

    /// <summary>A weather installed in this lobby.</summary>
    public sealed class InstalledWeather
    {
        public InstalledWeather(string key, int type, WeatherValues defaults)
        {
            Key = key;
            Type = type;
            Defaults = defaults;
        }

        public string Key { get; }

        public int Type { get; }

        /// <summary>The values a moon gets for this weather when no moon lists it: the ones WeatherRegistry injects modded weathers with.</summary>
        public WeatherValues Defaults { get; }
    }

    /// <summary>A weather the config adds to a moon's list, and where its values come from.</summary>
    public sealed class AddedWeather
    {
        public AddedWeather(string key, string? copiedFrom)
        {
            Key = key;
            CopiedFrom = copiedFrom;
        }

        public string Key { get; }

        /// <summary>The moon (key, else level name) whose entry the values are copied from; null: the weather's defaults.</summary>
        public string? CopiedFrom { get; }
    }

    /// <summary>A moon's weather list as the config makes it.</summary>
    public sealed class WeatherListPlan
    {
        public WeatherListPlan(IReadOnlyList<WeatherEntry>? entries, IReadOnlyList<string> skipped, IReadOnlyList<AddedWeather> added)
        {
            Entries = entries;
            Skipped = skipped;
            Added = added;
        }

        /// <summary>The moon's new list, in order; null when the game's list stays (none of the listed weathers is installed).</summary>
        public IReadOnlyList<WeatherEntry>? Entries { get; }

        /// <summary>Listed keys no installed weather has, in the config's order.</summary>
        public IReadOnlyList<string> Skipped { get; }

        public IReadOnlyList<AddedWeather> Added { get; }
    }

    /// <summary>
    /// The weather lists the config's "weather_candidates" make, computed from the lists the game set up for the lobby
    /// (never from the mod's own output) so that a recompute with another config starts over. Every machine gets the
    /// same result from the same config and lists.
    /// </summary>
    public static class WeatherListPlanner
    {
        /// <summary>The plan of every moon whose config has weather_candidates, by index in <paramref name="moons"/>. Other moons keep the game's list.</summary>
        public static IReadOnlyDictionary<int, WeatherListPlan> Plan(SpawnConfig config, IReadOnlyList<MoonWeathers> moons,
            IReadOnlyDictionary<string, InstalledWeather> installed)
        {
            var plans = new Dictionary<int, WeatherListPlan>();
            for (var i = 0; i < moons.Count; i++)
            {
                var candidates = moons[i].Moon is string moon ? config.Moon(moon)?.WeatherCandidates : null;
                if (candidates != null)
                {
                    plans[i] = Plan(candidates, i, moons, installed);
                }
            }
            return plans;
        }

        /// <summary>
        /// The list of moon <paramref name="moonIndex"/> for <paramref name="candidates"/>. Clear weather entries stay. A
        /// listed weather the moon already has keeps its entries, values and place; one it lacks is appended, by key, with
        /// the values of the first moon that lists it (moons ordered by key, those without a key last by name), else the
        /// weather's defaults. A weather appears once at most beyond the moon's own entries.
        /// </summary>
        public static WeatherListPlan Plan(IReadOnlyList<string> candidates, int moonIndex, IReadOnlyList<MoonWeathers> moons,
            IReadOnlyDictionary<string, InstalledWeather> installed)
        {
            var listed = candidates.Where(k => !IsClear(k)).Distinct(ContentKeys.Comparer).ToList();
            var skipped = listed.Where(k => !installed.ContainsKey(k)).ToList();
            var wanted = listed.Where(installed.ContainsKey).Select(k => installed[k]).ToList();
            if (listed.Count > 0 && wanted.Count == 0)
            {
                return new WeatherListPlan(null, skipped, Array.Empty<AddedWeather>());
            }

            var wantedKeys = new HashSet<string>(wanted.Select(w => w.Key), ContentKeys.Comparer);
            var entries = moons[moonIndex].Entries.Where(e => e.Key != null && (IsClear(e.Key) || wantedKeys.Contains(e.Key))).ToList();
            var present = new HashSet<string>(entries.Select(e => e.Key!), ContentKeys.Comparer);
            var sources = moons.OrderBy(m => m.Moon == null).ThenBy(m => m.Moon ?? m.Name, StringComparer.Ordinal).ToList();
            var added = new List<AddedWeather>();
            foreach (var weather in wanted.Where(w => !present.Contains(w.Key)).OrderBy(w => w.Key, StringComparer.Ordinal))
            {
                var source = sources.FirstOrDefault(m => m.Entries.Any(e => ContentKeys.Comparer.Equals(e.Key, weather.Key)));
                var values = source == null ? weather.Defaults : source.Entries.First(e => ContentKeys.Comparer.Equals(e.Key, weather.Key)).Values;
                entries.Add(new WeatherEntry(weather.Key, weather.Type, values));
                added.Add(new AddedWeather(weather.Key, source == null ? null : source.Moon ?? source.Name));
            }
            return new WeatherListPlan(entries, skipped, added);
        }

        private static bool IsClear(string key) => ContentKeys.Comparer.Equals(key, ContentKeys.ClearWeather);
    }
}
