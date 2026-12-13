using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class ConfigChecksTests
    {
        private static readonly Dictionary<string, Pool> Homes = new Dictionary<string, Pool>(ContentKeys.Comparer)
        {
            ["a:bracken"] = Pool.Inside,
            ["a:dog"] = Pool.Outside,
            ["a:bees"] = Pool.Daytime,
            ["a:mold"] = Pool.Weeds,
        };

        private static Pool? Home(string key) => Homes.TryGetValue(key, out var pool) ? pool : (Pool?)null;

        [Fact]
        public void Flags_enemies_given_a_weight_outside_their_pool()
        {
            var config = TestConfigs.Valid("""
                "enemies": {
                  "a:bracken": { "inside": { "moons": { "*": 5 } }, "outside": { "moons": { "a:titan": 3 } } },
                  "a:dog": { "outside": { "moons": { "*": 5 } }, "daytime": { "weathers": { "a:rainy": "+1" } } },
                  "a:bees": { "inside": { "combos": { "a:titan|a:mansion": 2 } } },
                  "a:mold": { "outside": { "moons": { "*": 0 } } },
                  "a:unknown": { "inside": { "moons": { "*": 5 } } }
                }
                """);
            var placements = ConfigChecks.CrossPoolPlacements(config, Home);
            Assert.Equal(new[]
            {
                "a:bees (daytime enemy) placed in inside",
                "a:bracken (inside enemy) placed in outside",
                "a:dog (outside enemy) placed in daytime",
            }, placements.Select(p => p.ToString()));
        }

        [Fact]
        public void An_enemy_spawning_from_mold_is_at_home_in_the_weeds_pool()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "a:dog": { "weeds": { "moons": { "*": 5 } } } }
                """);
            Assert.Single(ConfigChecks.CrossPoolPlacements(config, Home));
            Assert.Empty(ConfigChecks.CrossPoolPlacements(config, Home, key => key == "a:dog"));
        }

        [Theory]
        [InlineData("\"moons\": { \"*\": 0 }")]
        [InlineData("\"combos\": { \"a:titan|a:rainy\": 0 }")]
        [InlineData("\"weathers\": { \"a:rainy\": \"x2\" }")]
        [InlineData("\"weathers\": { \"a:rainy\": \"=0\" }")]
        [InlineData("\"weathers\": { \"a:rainy\": \"+0\" }")]
        public void Rules_that_only_lower_or_scale_the_game_weight_place_nothing(string members)
        {
            var config = TestConfigs.Valid($$"""
                "enemies": { "a:bracken": { "outside": { {{members}} } } }
                """);
            Assert.Empty(ConfigChecks.CrossPoolPlacements(config, Home));
        }

        [Fact]
        public void Lists_every_content_key_by_kind()
        {
            var config = TestConfigs.Valid("""
                "aliases": { "old:dog": "a:dog" },
                "moons": {
                  "a:titan": { "interiors": { "a:facility": 1 }, "forced_enemy": { "enemy": "a:nutcracker", "chance": 1 } },
                  "a:march": { "forced_enemy": null }
                },
                "enemies": {
                  "a:bracken": { "inside": { "moons": { "*": 1, "a:rend": 2 }, "interiors": { "a:mansion": "=1" }, "combos": { "a:dine|a:mineshaft": 1 } } },
                  "old:dog": { "outside": { "weathers": { "a:rainy": "=1" }, "combos": { "a:vow|a:foggy": 1 } } }
                }
                """);
            var refs = ConfigChecks.References(config);
            Assert.Equal(new[] { "a:bracken", "a:dog", "a:nutcracker" }, refs.Enemies);
            Assert.Equal(new[] { "a:dine", "a:march", "a:rend", "a:titan", "a:vow" }, refs.Moons);
            Assert.Equal(new[] { "a:facility", "a:mansion" }, refs.Interiors);
            Assert.Equal(new[] { "a:foggy", "a:rainy" }, refs.Weathers);
            Assert.Equal(new[] { "a:mineshaft" }, refs.InteriorsOrWeathers);
        }

        [Fact]
        public void Lists_the_keys_of_weather_blocks_overrides_and_weather_combos()
        {
            var config = TestConfigs.Valid("""
                "moons": {
                  "a:titan": { "weathers": { "a:eclipsed": { "forced_enemy": { "enemy": "a:nutcracker", "chance": 1 } } } }
                },
                "enemies": {
                  "a:dog": {
                    "overrides": { "a:stormy": { "power": 1 }, "a:rend|a:foggy": { "hours": ["06:00", "12:00"] } },
                    "inside": { "weathers": { "a:rainy": "x2" }, "combos": { "a:dine|a:mansion|a:flooded": 1 } }
                  }
                }
                """);
            var refs = ConfigChecks.References(config);
            Assert.Equal(new[] { "a:dog", "a:nutcracker" }, refs.Enemies);
            Assert.Equal(new[] { "a:dine", "a:rend", "a:titan" }, refs.Moons);
            Assert.Equal(new[] { "a:mansion" }, refs.Interiors);
            Assert.Equal(new[] { "a:eclipsed", "a:flooded", "a:rainy", "a:stormy" }, refs.Weathers);
            Assert.Equal(new[] { "a:foggy" }, refs.InteriorsOrWeathers);
        }
    }
}
