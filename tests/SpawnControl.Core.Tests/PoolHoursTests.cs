using System.Linq;

namespace SpawnControl.Core.Tests
{
    /// <summary>Clock windows set in an enemy's pool block: parsing, precedence over the enemy's own hours, one window per pool.</summary>
    public class PoolHoursTests
    {
        private const string Titan = "a:titan";
        private const string Rend = "a:rend";
        private const string Eclipsed = "a:eclipsed";
        private const string Blizzard = "a:blizzard";
        private const string Clear = "a:none";

        private static int? StartMinute(TimeWindow? window) => window?.Start.MinuteOfDay;

        private static EnemyConfig Enemy(string members) =>
            TestConfigs.Valid($$"""
                "enemies": { "a:e": { {{members}} } }
                """).Enemy("a:e")!;

        // Parsing.

        [Fact]
        public void Pool_hours_and_overrides_are_parsed_with_aliases()
        {
            var rule = TestConfigs.Valid("""
                "aliases": { "old:titan": "a:titan", "old:eclipsed": "a:eclipsed" },
                "enemies": {
                  "a:e": {
                    "outside": {
                      "hours": ["22:00", "06:00"],
                      "overrides": {
                        "old:eclipsed": { "hours": ["16:00", "08:00"] },
                        "old:titan|a:blizzard": { "hours": null }
                      }
                    }
                  }
                }
                """).Enemy("a:e")!.Pool(Pool.Outside)!;

            Assert.Equal(22 * 60, StartMinute(rule.Hours!.Window));
            Assert.Equal(6 * 60, rule.Hours.Window!.End.MinuteOfDay);
            Assert.Equal(16 * 60, StartMinute(rule.HoursOverrides[Eclipsed].Window));
            Assert.Same(HoursSetting.AnyTime, rule.HoursOverrides["a:titan|a:blizzard"]);
            Assert.Empty(rule.Moons);
        }

        [Fact]
        public void Null_pool_hours_means_any_time()
        {
            var rule = Enemy("\"outside\": { \"hours\": null }").Pool(Pool.Outside)!;
            Assert.Same(HoursSetting.AnyTime, rule.Hours);
            Assert.Null(rule.Hours!.Window);
        }

        [Fact]
        public void A_pool_block_with_only_hours_is_not_empty()
        {
            Assert.Empty(TestConfigs.Parse("\"enemies\": { \"a:e\": { \"outside\": { \"hours\": null } } }").Issues);
            Assert.Empty(TestConfigs.Parse("\"enemies\": { \"a:e\": { \"outside\": { \"overrides\": { \"a:w\": { \"hours\": [\"18:00\", \"24:00\"] } } } } }").Issues);
        }

        [Fact]
        public void Warns_about_a_pool_override_that_sets_nothing()
        {
            var result = TestConfigs.Parse("\"enemies\": { \"a:e\": { \"outside\": { \"moons\": { \"*\": 1 }, \"overrides\": { \"a:w\": {} } } } }");
            Assert.NotNull(result.Config);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("enemies['a:e'].outside.overrides['a:w']", warning.Path);
            Assert.Empty(result.Config!.Enemy("a:e")!.Pool(Pool.Outside)!.HoursOverrides);
        }

        [Theory]
        [InlineData("\"inside\": { \"overrides\": { \"a:w\": { \"power\": 1 } } }", "enemies['a:e'].inside.overrides['a:w'].power", "\"power\" is not allowed here: an override of a pool only takes \"hours\"")]
        [InlineData("\"weeds\": { \"overrides\": { \"a:w\": { \"max_per_day\": 1 } } }", "enemies['a:e'].weeds.overrides['a:w'].max_per_day", "power and max_per_day go in the enemy's own \"overrides\"")]
        [InlineData("\"outside\": { \"overrides\": { \"a:w\": { \"moons\": {} } } }", "enemies['a:e'].outside.overrides['a:w'].moons", "only takes \"hours\"")]
        [InlineData("\"outside\": { \"overrides\": [] }", "enemies['a:e'].outside.overrides", "must be an object")]
        [InlineData("\"outside\": { \"overrides\": { \"a:w\": null } }", "enemies['a:e'].outside.overrides['a:w']", "must be an object with \"hours\"")]
        [InlineData("\"outside\": { \"overrides\": { \"a:m|a:i|a:w\": { \"hours\": null } } }", "enemies['a:e'].outside.overrides['a:m|a:i|a:w']", "\"weather\" or \"moon|weather\"")]
        [InlineData("\"outside\": { \"overrides\": { \"*\": { \"hours\": null } } }", "enemies['a:e'].outside.overrides['*']", "without \"*\"")]
        [InlineData("\"outside\": { \"overrides\": { \"a:w\": { \"hours\": null }, \"A:W\": { \"hours\": null } } }", "enemies['a:e'].outside.overrides['A:W']", "another override")]
        [InlineData("\"outside\": { \"overrides\": { \"a:w\": {}, \"A:W\": { \"hours\": null } } }", "enemies['a:e'].outside.overrides['A:W']", "another override")]
        [InlineData("\"overrides\": { \"a:w\": { \"hours\": [\"18:00\", \"18:00\"] } }", "enemies['a:e'].overrides['a:w'].hours", "keep the enemy's own")]
        [InlineData("\"outside\": { \"hours\": [\"18:00\", \"18:00\"] }","enemies['a:e'].outside.hours", "write null to allow any time")]
        [InlineData("\"outside\": { \"hours\": \"18:00\" }", "enemies['a:e'].outside.hours", "[\"HH:MM\", \"HH:MM\"]")]
        [InlineData("\"daytime\": { \"overrides\": { \"a:w\": { \"hours\": [\"6:00\", \"12:00\"] } } }", "enemies['a:e'].daytime.overrides['a:w'].hours[0]", "clock time")]
        [InlineData("\"hours\": null", "enemies['a:e'].hours", "[\"HH:MM\", \"HH:MM\"]")]
        [InlineData("\"overrides\": { \"a:w\": { \"hours\": null } }", "enemies['a:e'].overrides['a:w'].hours", "[\"HH:MM\", \"HH:MM\"]")]
        public void Reports_one_error_at_its_path(string enemyMembers, string path, string message)
        {
            var error = TestConfigs.SingleError($"\"enemies\": {{ \"a:e\": {{ {enemyMembers} }} }}");
            Assert.Equal(path, error.Path);
            Assert.Contains(message, error.Message);
        }

        // Precedence: the pool's chain, then the enemy's.

        /// <summary>Every layer set, each with its own start hour.</summary>
        private static readonly EnemyConfig AllLayers = Enemy($$"""
            "hours": ["12:00", "24:00"],
            "overrides": {
              "{{Eclipsed}}": { "hours": ["13:00", "24:00"] },
              "{{Titan}}|{{Eclipsed}}": { "hours": ["14:00", "24:00"] }
            },
            "outside": {
              "hours": ["15:00", "24:00"],
              "overrides": {
                "{{Eclipsed}}": { "hours": ["16:00", "24:00"] },
                "{{Titan}}|{{Eclipsed}}": { "hours": ["17:00", "24:00"] }
              }
            }
            """);

        [Fact]
        public void Pool_moon_weather_wins_then_pool_weather_then_pool_hours()
        {
            Assert.Equal(17 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Outside, Titan, Eclipsed)));
            Assert.Equal(16 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Outside, Rend, Eclipsed)));
            Assert.Equal(15 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Outside, Titan, Blizzard)));
            Assert.Equal(15 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Outside, Titan, null)));
        }

        [Fact]
        public void Without_pool_hours_the_enemy_chain_applies()
        {
            // The inside pool has no rule at all: the enemy's moon|weather, then weather, then base hours.
            Assert.Equal(14 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Inside, Titan, Eclipsed)));
            Assert.Equal(13 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Inside, Rend, Eclipsed)));
            Assert.Equal(12 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Inside, Titan, Clear)));
            Assert.Equal(12 * 60, StartMinute(EnemyResolver.Hours(AllLayers, Pool.Inside, Titan, null)));
        }

        [Fact]
        public void A_pool_weather_override_beats_the_enemy_moon_weather_override()
        {
            var enemy = Enemy($$"""
                "overrides": { "{{Titan}}|{{Eclipsed}}": { "hours": ["14:00", "24:00"] } },
                "outside": { "overrides": { "{{Eclipsed}}": { "hours": ["16:00", "24:00"] } } }
                """);
            Assert.Equal(16 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Eclipsed)));
            // Another weather: the pool says nothing, the enemy has no window on it.
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Blizzard));
        }

        [Fact]
        public void Pool_hours_beat_the_enemy_overrides()
        {
            var enemy = Enemy($$"""
                "overrides": { "{{Titan}}|{{Eclipsed}}": { "hours": ["14:00", "24:00"] } },
                "outside": { "hours": ["15:00", "24:00"] }
                """);
            Assert.Equal(15 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Eclipsed)));
        }

        [Fact]
        public void Null_pool_hours_beat_the_enemy_hours()
        {
            var enemy = Enemy($$"""
                "hours": ["12:00", "24:00"],
                "overrides": { "{{Eclipsed}}": { "hours": ["13:00", "24:00"] } },
                "outside": { "hours": null }
                """);
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Eclipsed));
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Outside, Titan, null));
        }

        [Fact]
        public void A_null_pool_override_beats_the_pool_hours_and_a_window_override_beats_a_null_pool()
        {
            var enemy = Enemy($$"""
                "hours": ["12:00", "24:00"],
                "outside": {
                  "hours": ["15:00", "24:00"],
                  "overrides": { "{{Titan}}|{{Eclipsed}}": { "hours": null } }
                },
                "inside": {
                  "hours": null,
                  "overrides": { "{{Eclipsed}}": { "hours": ["16:00", "24:00"] } }
                }
                """);
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Eclipsed));
            Assert.Equal(15 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Outside, Rend, Eclipsed)));
            Assert.Equal(16 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Inside, Titan, Eclipsed)));
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Inside, Titan, Clear));
        }

        [Fact]
        public void An_unknown_weather_skips_the_pool_overrides()
        {
            var enemy = Enemy($$"""
                "outside": { "overrides": { "{{Eclipsed}}": { "hours": ["16:00", "24:00"] } } }
                """);
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Outside, Titan, null));
        }

        // One window per pool.

        [Fact]
        public void The_same_enemy_has_its_own_window_in_each_pool()
        {
            // The Titan example of docs/CONFIG.md: night-only dogs outside, weather-dependent, any time inside.
            var dog = Enemy($$"""
                "inside": { "moons": { "{{Titan}}": 10 } },
                "outside": {
                  "moons": { "{{Titan}}": 10 },
                  "hours": ["22:00", "06:00"],
                  "overrides": {
                    "{{Blizzard}}": { "hours": ["18:00", "07:00"] },
                    "{{Eclipsed}}": { "hours": ["16:00", "08:00"] }
                  }
                }
                """);
            Assert.Equal(22 * 60, StartMinute(EnemyResolver.Hours(dog, Pool.Outside, Titan, Clear)));
            Assert.Equal(18 * 60, StartMinute(EnemyResolver.Hours(dog, Pool.Outside, Titan, Blizzard)));
            Assert.Equal(16 * 60, StartMinute(EnemyResolver.Hours(dog, Pool.Outside, Titan, Eclipsed)));
            foreach (var weather in new[] { Clear, Blizzard, Eclipsed })
            {
                Assert.Null(EnemyResolver.Hours(dog, Pool.Inside, Titan, weather));
            }
        }

        [Fact]
        public void Enemy_hours_still_apply_to_the_pools_that_set_none()
        {
            var enemy = Enemy("""
                "hours": ["18:00", "24:00"],
                "outside": { "hours": ["22:00", "06:00"] },
                "daytime": { "hours": null }
                """);
            Assert.Equal(22 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Outside, Titan, Clear)));
            Assert.Null(EnemyResolver.Hours(enemy, Pool.Daytime, Titan, Clear));
            Assert.Equal(18 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Inside, Titan, Clear)));
            Assert.Equal(18 * 60, StartMinute(EnemyResolver.Hours(enemy, Pool.Weeds, Titan, Clear)));
        }

        // Hours alone weigh nothing.

        [Fact]
        public void A_rule_with_only_hours_keeps_the_game_weight_and_adds_nobody()
        {
            var config = TestConfigs.Valid("""
                "enemies": {
                  "a:dog": { "outside": { "hours": ["22:00", "06:00"] } },
                  "a:bracken": { "outside": { "hours": null } }
                }
                """);
            var plan = PoolPlanner.Plan(config, Pool.Outside, Titan, null, Clear, new[] { new PoolEntry("a:dog", 7) });
            Assert.Equal(new[] { 7 }, plan.Weights);
            Assert.Empty(plan.Appended);
            Assert.Empty(ConfigChecks.CrossPoolPlacements(config, _ => Pool.Inside));
            // Nest enemies get inside nests only from an inside rule that sets weights (LandingApplier.StartInsideNests).
            Assert.False(config.Enemy("a:dog")!.Pool(Pool.Outside)!.SetsWeights);
            Assert.True(Enemy("\"outside\": { \"moons\": { \"*\": 0 }, \"hours\": null }").Pool(Pool.Outside)!.SetsWeights);
        }

        [Fact]
        public void Pool_override_keys_are_listed_for_the_unknown_key_report()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "a:dog": { "outside": { "overrides": { "a:stormy": { "hours": null }, "a:rend|a:foggy": { "hours": null } } } } }
                """);
            var refs = ConfigChecks.References(config);
            Assert.Equal(new[] { "a:rend" }, refs.Moons);
            Assert.Equal(new[] { "a:foggy", "a:stormy" }, refs.Weathers.ToArray());
        }
    }
}
