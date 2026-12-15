using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core.Tests
{
    /// <summary>A moon's "weather_candidates": parsing, checks, and the weather lists they make.</summary>
    public class WeatherCandidatesTests
    {
        private const string Clear = ContentKeys.ClearWeather;
        private const string Dust = "lethal_company:rolling_ground_fog";
        private const string Rainy = "lethal_company:rainy";
        private const string Stormy = "lethal_company:stormy";
        private const string Eclipsed = "lethal_company:eclipsed";
        private const string Heatwave = "weather_registry:heatwave";

        private static readonly WeatherValues Black = new WeatherValues(0, 0, 0f, 0f, 0f, 1f);

        private static readonly Dictionary<string, InstalledWeather> Installed = new[]
        {
            new InstalledWeather(Dust, 0, Black),
            new InstalledWeather(Rainy, 1, Black),
            new InstalledWeather(Stormy, 2, Black),
            new InstalledWeather(Eclipsed, 5, Black),
            new InstalledWeather(Heatwave, 18, new WeatherValues(7, 8, 0f, 0f, 0f, 1f)),
        }.ToDictionary(w => w.Key, ContentKeys.Comparer);

        private static WeatherEntry Entry(string key, int v1, int v2 = 0) =>
            new WeatherEntry(key, key == Clear ? -1 : Installed[key].Type, new WeatherValues(v1, v2, 0f, 0f, 0f, 1f));

        private static MoonWeathers Moon(string? key, params WeatherEntry[] entries) => new MoonWeathers(key, key ?? "Nameless", entries);

        private static SpawnConfig Config(string candidates) => TestConfigs.Valid($$"""
            "aliases": { "old:rain": "lethal_company:rainy" },
            "moons": { "a:offense": { "weather_candidates": {{candidates}} } }
            """);

        private static string Describe(IEnumerable<WeatherEntry>? entries) =>
            entries == null ? "game list" : string.Join(", ", entries.Select(e => $"{e.Key} {e.Values}"));

        // Parsing and checks.

        [Fact]
        public void Candidates_are_parsed_through_the_aliases()
        {
            Assert.Equal(new[] { Rainy, Dust }, Config($"[\"old:rain\", \"{Dust}\"]").Moon("a:offense")!.WeatherCandidates);
        }

        [Fact]
        public void A_moon_without_the_key_keeps_the_game_list_and_an_empty_list_is_kept()
        {
            Assert.Null(TestConfigs.Valid("\"moons\": { \"a:offense\": {} }").Moon("a:offense")!.WeatherCandidates);
            Assert.Empty(Config("[]").Moon("a:offense")!.WeatherCandidates!);
        }

        [Fact]
        public void Listing_clear_weather_is_a_warning_and_is_left_out()
        {
            var result = TestConfigs.Parse($$"""
                "moons": { "a:offense": { "weather_candidates": ["{{Clear}}", "{{Rainy}}"] } }
                """);
            Assert.Equal(new[] { Rainy }, result.Config!.Moon("a:offense")!.WeatherCandidates);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("moons['a:offense'].weather_candidates[0]", warning.Path);
            Assert.Contains("always possible", warning.Message);
        }

        [Theory]
        [InlineData("\"moons\": { \"a:m\": { \"weather_candidates\": {} } }", "moons['a:m'].weather_candidates", "must be an array")]
        [InlineData("\"moons\": { \"a:m\": { \"weather_candidates\": [3] } }", "moons['a:m'].weather_candidates[0]", "expected a weather key")]
        [InlineData("\"moons\": { \"a:m\": { \"weather_candidates\": [\"\"] } }", "moons['a:m'].weather_candidates[0]", "expected a weather key")]
        [InlineData("\"moons\": { \"a:m\": { \"weather_candidates\": [\"*\"] } }", "moons['a:m'].weather_candidates[0]", "expected a weather key")]
        [InlineData("\"moons\": { \"a:m\": { \"weather_candidates\": [\"a:m|a:w\"] } }", "moons['a:m'].weather_candidates[0]", "expected a weather key")]
        [InlineData("\"aliases\": { \"old:w\": \"a:w\" }, \"moons\": { \"a:m\": { \"weather_candidates\": [\"a:w\", \"OLD:W\"] } }", "moons['a:m'].weather_candidates[1]", "listed twice")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"weather_candidates\": [] } } } }", "moons['a:m'].weathers['a:w'].weather_candidates", "do not depend on the weather")]
        public void Reports_one_error_at_its_path(string members, string path, string message)
        {
            var error = TestConfigs.SingleError(members);
            Assert.Equal(path, error.Path);
            Assert.Contains(message, error.Message);
        }

        [Fact]
        public void Candidates_are_weather_references()
        {
            var refs = ConfigChecks.References(Config($"[\"old:rain\", \"{Heatwave}\"]"));
            Assert.Equal(new[] { Rainy, Heatwave }, refs.Weathers);
        }

        // Weather lists.

        [Fact]
        public void Without_the_key_every_moon_keeps_the_game_list()
        {
            var moons = new[] { Moon("a:offense", Entry(Rainy, 1)), Moon("a:vow", Entry(Stormy, 2)) };
            Assert.Empty(WeatherListPlanner.Plan(TestConfigs.Valid("\"moons\": { \"a:offense\": { \"wave_interval_hours\": 2 } }"), moons, Installed));
            Assert.Empty(WeatherListPlanner.Plan(Config($"[\"{Dust}\"]"), new[] { Moon(null, Entry(Rainy, 1)) }, Installed));
        }

        [Fact]
        public void Keeps_the_listed_weathers_of_the_moon_with_their_own_values_order_and_clear_entries()
        {
            var moons = new[]
            {
                Moon("a:offense", Entry(Stormy, 20), Entry(Clear, 0), Entry(Eclipsed, 50), Entry(Rainy, 10)),
                Moon("a:vow", Entry(Rainy, 99), Entry(Eclipsed, 98)),
            };
            var plan = WeatherListPlanner.Plan(Config($"[\"{Rainy}\", \"{Stormy}\"]"), moons, Installed)[0];
            Assert.Equal($"{Stormy} 20/0, {Clear} 0/0, {Rainy} 10/0", Describe(plan.Entries));
            Assert.Empty(plan.Added);
            Assert.Empty(plan.Skipped);
        }

        [Fact]
        public void An_empty_list_leaves_clear_weather_only()
        {
            var moons = new[] { Moon("a:offense", Entry(Rainy, 1), Entry(Clear, 0)), Moon("a:vow", Entry(Stormy, 2)) };
            Assert.Equal($"{Clear} 0/0", Describe(WeatherListPlanner.Plan(Config("[]"), moons, Installed)[0].Entries));
            Assert.Empty(WeatherListPlanner.Plan(Config("[]"), new[] { Moon("a:offense", Entry(Rainy, 1)) }, Installed)[0].Entries!);
        }

        [Fact]
        public void A_key_not_installed_is_skipped_and_the_others_apply()
        {
            var plan = WeatherListPlanner.Plan(Config($"[\"a:missing\", \"{Rainy}\"]"), new[] { Moon("a:offense", Entry(Rainy, 1), Entry(Stormy, 2)) }, Installed)[0];
            Assert.Equal($"{Rainy} 1/0", Describe(plan.Entries));
            Assert.Equal(new[] { "a:missing" }, plan.Skipped);
        }

        [Fact]
        public void When_no_listed_weather_is_installed_the_game_list_stays()
        {
            var plan = WeatherListPlanner.Plan(Config("[\"a:missing\", \"a:gone\"]"), new[] { Moon("a:offense", Entry(Rainy, 1)) }, Installed)[0];
            Assert.Null(plan.Entries);
            Assert.Equal(new[] { "a:missing", "a:gone" }, plan.Skipped);
        }

        [Fact]
        public void An_added_weather_takes_the_values_of_the_first_moon_by_key_that_lists_it()
        {
            var moons = new[]
            {
                Moon("a:offense", Entry(Rainy, 1)),
                Moon("b:zeta", Entry(Eclipsed, 30, 31)),
                Moon(null, Entry(Eclipsed, 40)),
                Moon("a:vow", Entry(Stormy, 2), Entry(Eclipsed, 20, 21), Entry(Eclipsed, 22)),
            };
            var plan = WeatherListPlanner.Plan(Config($"[\"{Eclipsed}\", \"{Rainy}\"]"), moons, Installed)[0];
            Assert.Equal($"{Rainy} 1/0, {Eclipsed} 20/21", Describe(plan.Entries));
            Assert.Equal(5, plan.Entries![1].Type);
            Assert.Equal("a:vow", Assert.Single(plan.Added).CopiedFrom);
        }

        [Fact]
        public void A_moon_without_a_key_lends_its_values_only_when_no_keyed_moon_lists_the_weather()
        {
            var moons = new[] { Moon("a:offense"), Moon(null, Entry(Eclipsed, 40)) };
            var plan = WeatherListPlanner.Plan(Config($"[\"{Eclipsed}\"]"), moons, Installed)[0];
            Assert.Equal($"{Eclipsed} 40/0", Describe(plan.Entries));
            Assert.Equal("Nameless", plan.Added[0].CopiedFrom);
        }

        [Fact]
        public void An_added_weather_no_moon_lists_takes_its_defaults()
        {
            var plan = WeatherListPlanner.Plan(Config($"[\"{Heatwave}\", \"{Dust}\"]"), new[] { Moon("a:offense", Entry(Rainy, 1)), Moon("a:vow", Entry(Stormy, 2)) }, Installed)[0];
            Assert.Equal($"{Dust} 0/0, {Heatwave} 7/8", Describe(plan.Entries));
            Assert.All(plan.Added, a => Assert.Null(a.CopiedFrom));
        }

        [Fact]
        public void Added_weathers_come_after_the_kept_ones_by_key_and_never_twice()
        {
            var moons = new[] { Moon("a:offense", Entry(Stormy, 2), Entry(Stormy, 3)), Moon("a:vow", Entry(Rainy, 9)) };
            var plan = WeatherListPlanner.Plan(new[] { Rainy, Heatwave, Stormy, Dust, Rainy }, 0, moons, Installed);
            // Ordinal key order: lethal_company:rainy, lethal_company:rolling_ground_fog, weather_registry:heatwave.
            Assert.Equal($"{Stormy} 2/0, {Stormy} 3/0, {Rainy} 9/0, {Dust} 0/0, {Heatwave} 7/8", Describe(plan.Entries));
            Assert.Equal(new[] { Rainy, Dust, Heatwave }, plan.Added.Select(a => a.Key));
        }

        [Fact]
        public void The_result_does_not_depend_on_the_order_of_the_moons()
        {
            var offense = Moon("a:offense", Entry(Rainy, 1));
            var others = new[] { Moon("c:moon", Entry(Eclipsed, 3)), Moon("a:vow", Entry(Eclipsed, 1)), Moon("b:moon", Entry(Eclipsed, 2)) };
            var config = Config($"[\"{Eclipsed}\"]");
            var first = WeatherListPlanner.Plan(config, others.Prepend(offense).ToList(), Installed)[0];
            var second = WeatherListPlanner.Plan(config, others.Reverse().Append(offense).ToList(), Installed)[3];
            Assert.Equal(Describe(first.Entries), Describe(second.Entries));
            Assert.Equal($"{Eclipsed} 1/0", Describe(first.Entries));
        }

        [Fact]
        public void Recomputing_from_the_lobby_lists_keeps_the_moon_values_a_previous_config_had_removed()
        {
            var lobby = new[] { Moon("a:offense", Entry(Rainy, 1), Entry(Stormy, 2)), Moon("a:vow", Entry(Stormy, 50)) };
            var rainOnly = WeatherListPlanner.Plan(Config($"[\"{Rainy}\"]"), lobby, Installed)[0];
            var both = Config($"[\"{Rainy}\", \"{Stormy}\"]");

            var fromLobby = WeatherListPlanner.Plan(both, lobby, Installed)[0];
            var fromOutput = WeatherListPlanner.Plan(both, new[] { Moon("a:offense", rainOnly.Entries!.ToArray()), lobby[1] }, Installed)[0];

            Assert.Equal($"{Rainy} 1/0, {Stormy} 2/0", Describe(fromLobby.Entries));
            Assert.Empty(fromLobby.Added);
            // What building on the mod's own output would give: Offense's storm values lost to Vow's.
            Assert.Equal($"{Rainy} 1/0, {Stormy} 50/0", Describe(fromOutput.Entries));
        }

        [Fact]
        public void Clear_weather_in_the_candidates_counts_as_not_listed()
        {
            var moons = new[] { Moon("a:offense", Entry(Rainy, 1), Entry(Clear, 0)) };
            Assert.Equal($"{Clear} 0/0", Describe(WeatherListPlanner.Plan(new[] { Clear }, 0, moons, Installed).Entries));
        }
    }
}
