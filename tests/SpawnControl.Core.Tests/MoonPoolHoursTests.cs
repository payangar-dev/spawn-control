using System.IO;
using System.Text.RegularExpressions;

namespace SpawnControl.Core.Tests
{
    /// <summary>
    /// Clock windows set in a moon's pool (and in its weather blocks): parsing, and their place between the enemy's
    /// pool block and the enemy's own hours.
    /// </summary>
    public class MoonPoolHoursTests
    {
        private const string Titan = "a:titan";
        private const string Rend = "a:rend";
        private const string Eclipsed = "a:eclipsed";
        private const string Blizzard = "a:blizzard";
        private const string Clear = "a:none";

        private static int? StartMinute(TimeWindow? window) => window?.Start.MinuteOfDay;

        private static int? StartMinute(SpawnConfig config, string enemy, Pool pool, string moon, string? weather) =>
            StartMinute(EnemyResolver.Hours(config, config.Enemy(enemy), pool, moon, null, weather));

        // Parsing.

        [Fact]
        public void Moon_and_weather_block_pool_hours_are_parsed()
        {
            var moon = TestConfigs.Valid($$"""
                "moons": {
                  "{{Titan}}": {
                    "pools": { "outside": { "hours": ["22:00", "06:00"] }, "inside": { "hours": null } },
                    "weathers": { "{{Eclipsed}}": { "pools": { "outside": { "hours": ["16:00", "08:00"] } } } }
                  }
                }
                """).Moon(Titan)!;

            Assert.Equal(22 * 60, StartMinute(moon.Pool(Pool.Outside)!.Hours!.Window));
            Assert.Equal(6 * 60, moon.Pool(Pool.Outside)!.Hours!.Window!.End.MinuteOfDay);
            Assert.Same(HoursSetting.AnyTime, moon.Pool(Pool.Inside)!.Hours);
            Assert.Equal(16 * 60, StartMinute(moon.Weather(Eclipsed)!.Pool(Pool.Outside)!.Hours!.Window));
            Assert.Null(moon.Pool(Pool.Outside)!.Power);
        }

        [Fact]
        public void A_moon_pool_with_only_hours_raises_no_issue()
        {
            Assert.Empty(TestConfigs.Parse($$"""
                "moons": { "{{Titan}}": { "pools": { "daytime": { "hours": null } } } }
                """).Issues);
        }

        [Theory]
        [InlineData("\"pools\": { \"outside\": { \"overrides\": { \"a:eclipsed\": { \"hours\": null } } } }",
            "moons['a:titan'].pools.outside.overrides",
            "\"weathers\": { \"<weather>\": { \"pools\": { \"outside\": { \"hours\": ... } } } }")]
        [InlineData("\"weathers\": { \"a:eclipsed\": { \"pools\": { \"weeds\": { \"overrides\": {} } } } }",
            "moons['a:titan'].weathers['a:eclipsed'].pools.weeds.overrides",
            "a moon's pool takes no \"overrides\": in a weather block, write \"hours\" in the pool itself")]
        [InlineData("\"pools\": { \"inside\": { \"hours\": [\"18:00\", \"18:00\"] } }",
            "moons['a:titan'].pools.inside.hours",
            "write null to allow any time")]
        [InlineData("\"pools\": { \"inside\": { \"hours\": \"18:00\" } }",
            "moons['a:titan'].pools.inside.hours",
            "[\"HH:MM\", \"HH:MM\"]")]
        public void Reports_one_error_at_its_path(string moonMembers, string path, string message)
        {
            var error = TestConfigs.SingleError($"\"moons\": {{ \"{Titan}\": {{ {moonMembers} }} }}");
            Assert.Equal(path, error.Path);
            Assert.Contains(message, error.Message);
        }

        // The moon's pool chain on its own: the weather block's value, else the moon's.

        [Fact]
        public void The_weather_block_wins_over_the_moon_field_by_field()
        {
            var config = TestConfigs.Valid($$"""
                "moons": {
                  "{{Titan}}": {
                    "pools": { "outside": { "hours": ["22:00", "06:00"] } },
                    "weathers": {
                      "{{Eclipsed}}": { "pools": { "outside": { "hours": ["16:00", "08:00"] } } },
                      "{{Blizzard}}": { "pools": { "outside": { "hours": null } } },
                      "{{Clear}}": { "pools": { "outside": { "power": 5 } } }
                    }
                  }
                }
                """);

            Assert.Equal(16 * 60, StartMinute(MoonResolver.Hours(config, Titan, Eclipsed, Pool.Outside)!.Window));
            Assert.Same(HoursSetting.AnyTime, MoonResolver.Hours(config, Titan, Blizzard, Pool.Outside));
            // A weather block that sets other fields of the pool keeps the moon's hours.
            Assert.Equal(22 * 60, StartMinute(MoonResolver.Hours(config, Titan, Clear, Pool.Outside)!.Window));
            Assert.Equal(22 * 60, StartMinute(MoonResolver.Hours(config, Titan, null, Pool.Outside)!.Window));
            Assert.Null(MoonResolver.Hours(config, Titan, Eclipsed, Pool.Inside));
            Assert.Null(MoonResolver.Hours(config, Rend, Eclipsed, Pool.Outside));
        }

        [Fact]
        public void A_weather_block_window_replaces_a_null_moon_pool()
        {
            var config = TestConfigs.Valid($$"""
                "moons": {
                  "{{Titan}}": {
                    "pools": { "outside": { "hours": null } },
                    "weathers": { "{{Eclipsed}}": { "pools": { "outside": { "hours": ["16:00", "08:00"] } } } }
                  }
                }
                """);
            Assert.Equal(16 * 60, StartMinute(EnemyResolver.Hours(config, null, Pool.Outside, Titan, null, Eclipsed)));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Outside, Titan, null, Clear));
        }

        // Precedence across the three chains.

        /// <summary>Every layer set, each with its own start hour, in the outside pool.</summary>
        private static readonly SpawnConfig AllLayers = TestConfigs.Valid($$"""
            "moons": {
              "{{Titan}}": {
                "pools": { "outside": { "hours": ["15:00", "24:00"] } },
                "weathers": { "{{Eclipsed}}": { "pools": { "outside": { "hours": ["16:00", "24:00"] } } } }
              }
            },
            "enemies": {
              "a:pooled": {
                "hours": ["12:00", "24:00"],
                "outside": {
                  "hours": ["17:00", "24:00"],
                  "overrides": {
                    "{{Eclipsed}}": { "hours": ["18:00", "24:00"] },
                    "{{Titan}}|{{Eclipsed}}": { "hours": ["19:00", "24:00"] }
                  }
                }
              },
              "a:plain": {
                "hours": ["12:00", "24:00"],
                "overrides": {
                  "{{Eclipsed}}": { "hours": ["13:00", "24:00"] },
                  "{{Titan}}|{{Blizzard}}": { "hours": ["14:00", "24:00"] }
                },
                "outside": { "moons": { "{{Titan}}": 10 } }
              }
            }
            """);

        [Fact]
        public void The_enemy_pool_chain_beats_the_moon_pool_chain()
        {
            Assert.Equal(19 * 60, StartMinute(AllLayers, "a:pooled", Pool.Outside, Titan, Eclipsed));
            Assert.Equal(18 * 60, StartMinute(AllLayers, "a:pooled", Pool.Outside, Rend, Eclipsed));
            Assert.Equal(17 * 60, StartMinute(AllLayers, "a:pooled", Pool.Outside, Titan, Blizzard));
            Assert.Equal(17 * 60, StartMinute(AllLayers, "a:pooled", Pool.Outside, Titan, Clear));
        }

        [Fact]
        public void The_moon_pool_chain_beats_the_enemy_chain()
        {
            // Weather block over the enemy's weather override, moon pool over the enemy's moon|weather override and hours.
            Assert.Equal(16 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Titan, Eclipsed));
            Assert.Equal(15 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Titan, Blizzard));
            Assert.Equal(15 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Titan, Clear));
            Assert.Equal(15 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Titan, null));
        }

        [Fact]
        public void Without_pool_windows_the_enemy_chain_applies()
        {
            // The inside pool has no window on Titan, Rend has no moon settings at all.
            Assert.Equal(14 * 60, StartMinute(AllLayers, "a:plain", Pool.Inside, Titan, Blizzard));
            Assert.Equal(13 * 60, StartMinute(AllLayers, "a:plain", Pool.Inside, Titan, Eclipsed));
            Assert.Equal(13 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Rend, Eclipsed));
            Assert.Equal(12 * 60, StartMinute(AllLayers, "a:plain", Pool.Outside, Rend, Clear));
        }

        [Fact]
        public void Without_any_window_the_enemy_spawns_at_any_time()
        {
            Assert.Null(EnemyResolver.Hours(AllLayers, null, Pool.Inside, Titan, null, Eclipsed));
            Assert.Null(EnemyResolver.Hours(AllLayers, null, Pool.Outside, Rend, null, Eclipsed));
        }

        [Fact]
        public void Null_counts_as_a_value_at_every_level()
        {
            var config = TestConfigs.Valid($$"""
                "moons": {
                  "{{Titan}}": {
                    "pools": { "outside": { "hours": ["15:00", "24:00"] }, "inside": { "hours": null } },
                    "weathers": { "{{Eclipsed}}": { "pools": { "outside": { "hours": null } } } }
                  }
                },
                "enemies": {
                  "a:anytime": { "outside": { "hours": null } },
                  "a:override": { "outside": { "overrides": { "{{Titan}}|{{Blizzard}}": { "hours": null } } } },
                  "a:night": {
                    "hours": ["18:00", "24:00"],
                    "overrides": { "{{Titan}}|{{Eclipsed}}": { "hours": ["20:00", "24:00"] } }
                  }
                }
                """);

            // An enemy pool block's null beats the moon's window.
            Assert.Null(EnemyResolver.Hours(config, config.Enemy("a:anytime"), Pool.Outside, Titan, null, Clear));
            Assert.Null(EnemyResolver.Hours(config, config.Enemy("a:override"), Pool.Outside, Titan, null, Blizzard));
            Assert.Equal(15 * 60, StartMinute(config, "a:override", Pool.Outside, Titan, Clear));
            // A weather block's null beats the moon's window and the enemy's own chain.
            Assert.Null(EnemyResolver.Hours(config, config.Enemy("a:night"), Pool.Outside, Titan, null, Eclipsed));
            // A moon pool's null beats the enemy's own chain.
            Assert.Null(EnemyResolver.Hours(config, config.Enemy("a:night"), Pool.Inside, Titan, null, Eclipsed));
            Assert.Null(EnemyResolver.Hours(config, config.Enemy("a:night"), Pool.Inside, Titan, null, Clear));
            // Where no pool says anything, the enemy keeps its hours.
            Assert.Equal(20 * 60, StartMinute(config, "a:night", Pool.Daytime, Titan, Eclipsed));
            Assert.Equal(18 * 60, StartMinute(config, "a:night", Pool.Outside, Rend, Clear));
        }

        // Scope of a moon pool window.

        [Fact]
        public void A_moon_pool_window_applies_to_every_enemy_drawn_from_the_pool()
        {
            var config = TestConfigs.Valid($$"""
                "moons": { "{{Titan}}": { "pools": { "outside": { "hours": ["22:00", "06:00"] } } } },
                "enemies": {
                  "a:weighted": { "outside": { "moons": { "{{Titan}}": 10 } } },
                  "a:day": { "hours": ["06:00", "12:00"], "max_per_day": 2 },
                  "a:own": { "outside": { "hours": ["18:00", "24:00"] } }
                }
                """);

            // An enemy the config does not name, one with weights only, one with hours of its own.
            Assert.Equal(22 * 60, StartMinute(EnemyResolver.Hours(config, null, Pool.Outside, Titan, null, Clear)));
            Assert.Equal(22 * 60, StartMinute(config, "a:weighted", Pool.Outside, Titan, Clear));
            Assert.Equal(22 * 60, StartMinute(config, "a:day", Pool.Outside, Titan, Blizzard));
            // Only the enemy's own pool block wins over it.
            Assert.Equal(18 * 60, StartMinute(config, "a:own", Pool.Outside, Titan, Clear));
        }

        [Fact]
        public void The_titan_example_of_the_reference_opens_the_outside_pool_by_weather()
        {
            var text = File.ReadAllText(Path.Combine(HarnessScenarioTests.RepoRoot(), "docs", "CONFIG.md"));
            var json = Regex.Match(text.Substring(text.IndexOf("## Example: Titan by weather")), "```json\\n(\\{.*?)```", RegexOptions.Singleline).Groups[1].Value;
            var config = ConfigParser.Parse(json).Config!;
            const string titan = "lethal_company:titan";

            foreach (var (weather, start, end) in new[]
            {
                ("lethal_company:none", 22, 6),
                ("weather_registry:snowfall", 20, 6),
                ("weather_registry:blizzard", 18, 7),
                ("lethal_company:eclipsed", 16, 8),
            })
            {
                foreach (var enemy in new[] { "lethal_company:mouthdog", "lethal_company:forestgiant", "lethal_company:masked" })
                {
                    var window = EnemyResolver.Hours(config, config.Enemy(enemy), Pool.Outside, titan, null, weather)!;
                    Assert.Equal((start * 60, end * 60), (window.Start.MinuteOfDay, window.End.MinuteOfDay));
                }
                Assert.Null(EnemyResolver.Hours(config, config.Enemy("lethal_company:mouthdog"), Pool.Inside, titan, null, weather));
                Assert.Null(EnemyResolver.Hours(config, config.Enemy("lethal_company:mouthdog"), Pool.Outside, "lethal_company:rend", null, weather));
            }
            // The snowfall block sets only hours: the moon's budget still applies.
            Assert.Equal(10, MoonResolver.Power(config, titan, "weather_registry:snowfall", Pool.Outside));
        }

        [Fact]
        public void Pools_and_moons_are_independent()
        {
            var config = TestConfigs.Valid($$"""
                "moons": {
                  "{{Titan}}": {
                    "pools": { "outside": { "hours": ["22:00", "06:00"] } },
                    "weathers": { "{{Eclipsed}}": { "pools": { "daytime": { "hours": ["06:00", "10:00"] } } } }
                  },
                  "{{Rend}}": { "pools": { "inside": { "hours": ["12:00", "24:00"] } } }
                }
                """);

            Assert.Equal(22 * 60, StartMinute(EnemyResolver.Hours(config, null, Pool.Outside, Titan, null, Eclipsed)));
            Assert.Equal(6 * 60, StartMinute(EnemyResolver.Hours(config, null, Pool.Daytime, Titan, null, Eclipsed)));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Daytime, Titan, null, Clear));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Inside, Titan, null, Eclipsed));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Weeds, Titan, null, Clear));
            Assert.Equal(12 * 60, StartMinute(EnemyResolver.Hours(config, null, Pool.Inside, Rend, null, Clear)));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Outside, Rend, null, Clear));
            Assert.Null(EnemyResolver.Hours(config, null, Pool.Daytime, Rend, null, Eclipsed));
        }
    }
}
