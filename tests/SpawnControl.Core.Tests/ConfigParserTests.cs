using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class ConfigParserTests
    {
        // The example of docs/DESIGN.md, with keys from the DawnLib registry.
        private const string DesignExample = """
            {
              "schema": "spawn-control",
              "schema_version": 1,
              "mode": "vanilla",
              "aliases": { "lethal_lib:locker": "unknown_lib:locker" },
              "moons": {
                "lethal_company:titan": {
                  "interiors": { "lethal_company:facility": 100, "genericinteriorsbunker:bunkerflow": 30 },
                  "wave_interval_hours": 2,
                  "forced_enemy": { "enemy": "lethal_company:nutcracker", "chance": 0.2 },
                  "pools": {
                    "inside":  { "power": 14, "per_wave": [1, 4] },
                    "outside": { "power": 10, "per_wave": [0, 2], "exclusive": true },
                    "daytime": { "power": 20, "per_wave": [0, 3] },
                    "weeds":   { "power": 4 }
                  }
                }
              },
              "enemies": {
                "lethal_company:flowerman": {
                  "power": 3,
                  "max_per_day": 1,
                  "inside": {
                    "moons": { "*": 0, "lethal_company:titan": 20 },
                    "interiors": { "lethal_company:mansion": "x1.5" },
                    "combos": { "lethal_company:titan|lethal_company:mineshaft": 0 }
                  }
                },
                "lethal_company:mouthdog": {
                  "hours": ["18:00", "24:00"],
                  "outside": {
                    "moons": { "*": 10, "lethal_company:titan": 5 },
                    "weathers": { "lethal_company:eclipsed": "+30", "lethal_company:rainy": "x0.5" }
                  }
                }
              }
            }
            """;

        [Fact]
        public void Parses_the_design_example()
        {
            var result = ConfigParser.Parse(DesignExample);
            Assert.Empty(result.Issues);
            var config = result.Config!;

            Assert.Equal("vanilla", config.Mode);
            Assert.Equal("unknown_lib:locker", config.Aliases["lethal_lib:locker"]);

            var titan = config.Moon("lethal_company:titan")!;
            Assert.Equal(100, titan.Interiors!["lethal_company:facility"]);
            Assert.Equal(30, titan.Interiors["genericinteriorsbunker:bunkerflow"]);
            Assert.Equal(2, titan.WaveIntervalHours);
            Assert.Equal("lethal_company:nutcracker", titan.ForcedEnemy!.Enemy);
            Assert.Equal(0.2f, titan.ForcedEnemy.Chance);
            Assert.Equal(14, titan.Pool(Pool.Inside)!.Power);
            Assert.Equal(new PerWave(1, 4), titan.Pool(Pool.Inside)!.PerWave);
            Assert.Null(titan.Pool(Pool.Inside)!.Exclusive);
            Assert.True(titan.Pool(Pool.Outside)!.Exclusive);
            Assert.Equal(new PerWave(0, 3), titan.Pool(Pool.Daytime)!.PerWave);
            Assert.Equal(4, titan.Pool(Pool.Weeds)!.Power);
            Assert.Null(titan.Pool(Pool.Weeds)!.PerWave);

            var bracken = config.Enemy("lethal_company:flowerman")!;
            Assert.Equal(3f, bracken.Power);
            Assert.Equal(1, bracken.MaxPerDay);
            Assert.Null(bracken.Hours);
            var inside = bracken.Pool(Pool.Inside)!;
            Assert.Equal(0, inside.Moons["*"]);
            Assert.Equal(20, inside.Moons["lethal_company:titan"]);
            Assert.Equal(new WeightModifier(ModifierOperation.Multiply, 1.5m), inside.InteriorModifiers["lethal_company:mansion"]);
            Assert.Equal(0, inside.Combos["lethal_company:titan|lethal_company:mineshaft"]);
            Assert.Null(bracken.Pool(Pool.Outside));

            var dog = config.Enemy("lethal_company:mouthdog")!;
            Assert.Equal(18 * 60, dog.Hours!.Start.MinuteOfDay);
            Assert.Equal(24 * 60, dog.Hours.End.MinuteOfDay);
            Assert.Equal(new WeightModifier(ModifierOperation.Add, 30m), dog.Pool(Pool.Outside)!.WeatherModifiers["lethal_company:eclipsed"]);
        }

        [Fact]
        public void A_minimal_config_is_neutral()
        {
            var config = TestConfigs.Valid("");
            Assert.Equal("vanilla", config.Mode);
            Assert.Empty(config.Aliases);
            Assert.Empty(config.Moons);
            Assert.Empty(config.Enemies);
        }

        [Fact]
        public void Absent_settings_stay_null_rather_than_zero()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:moon": { "pools": { "inside": {} } } },
                "enemies": { "a:enemy": {} }
                """);
            var moon = config.Moon("a:moon")!;
            Assert.Null(moon.Interiors);
            Assert.Null(moon.WaveIntervalHours);
            Assert.Null(moon.ForcedEnemy);
            Assert.Null(moon.Pool(Pool.Inside)!.Power);
            Assert.Null(moon.Pool(Pool.Inside)!.PerWave);
            Assert.Null(moon.Pool(Pool.Inside)!.Exclusive);
            Assert.Null(moon.Pool(Pool.Outside));

            var enemy = config.Enemy("a:enemy")!;
            Assert.Null(enemy.Power);
            Assert.Null(enemy.MaxPerDay);
            Assert.Null(enemy.Hours);
            Assert.Empty(enemy.Pools);
        }

        [Fact]
        public void Forced_enemy_null_removes_it()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:moon": { "forced_enemy": null } }
                """);
            Assert.Same(ForcedEnemySetting.None, config.Moon("a:moon")!.ForcedEnemy);
            Assert.Null(ForcedEnemySetting.None.Enemy);
        }

        [Fact]
        public void Aliases_apply_to_every_key()
        {
            var config = TestConfigs.Valid("""
                "aliases": { "old:moon": "new:moon", "old:enemy": "new:enemy", "old:interior": "new:interior", "old:weather": "new:weather" },
                "moons": {
                  "old:moon": {
                    "interiors": { "old:interior": 5 },
                    "forced_enemy": { "enemy": "old:enemy", "chance": 1 }
                  }
                },
                "enemies": {
                  "old:enemy": {
                    "inside": { "moons": { "old:moon": 3 }, "interiors": { "old:interior": "=4" }, "combos": { "old:moon|old:interior": 7 } },
                    "outside": { "weathers": { "old:weather": "+1" }, "combos": { "old:moon|old:weather": 2 } }
                  }
                }
                """);
            var moon = config.Moon("new:moon")!;
            Assert.Equal(5, moon.Interiors!["new:interior"]);
            Assert.Equal("new:enemy", moon.ForcedEnemy!.Enemy);
            Assert.Equal(1f, moon.ForcedEnemy.Chance);
            var enemy = config.Enemy("new:enemy")!;
            Assert.Equal(3, enemy.Pool(Pool.Inside)!.Moons["new:moon"]);
            Assert.True(enemy.Pool(Pool.Inside)!.InteriorModifiers.ContainsKey("new:interior"));
            Assert.Equal(7, enemy.Pool(Pool.Inside)!.Combos["new:moon|new:interior"]);
            Assert.True(enemy.Pool(Pool.Outside)!.WeatherModifiers.ContainsKey("new:weather"));
            Assert.Equal(2, enemy.Pool(Pool.Outside)!.Combos["new:moon|new:weather"]);
            Assert.Null(config.Moon("old:moon"));
        }

        [Fact]
        public void Keys_ignore_case()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "Lethal_Company:Flowerman": { "inside": { "moons": { "LETHAL_COMPANY:TITAN": 1 } } } }
                """);
            Assert.Equal(1, config.Enemy("lethal_company:flowerman")!.Pool(Pool.Inside)!.Moons["lethal_company:titan"]);
        }

        [Fact]
        public void Aliases_are_one_hop()
        {
            var result = TestConfigs.Parse("""
                "aliases": { "a:x": "a:y", "a:y": "a:z" },
                "enemies": { "a:x": { "power": 1 } }
                """);
            Assert.False(result.HasErrors);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("aliases['a:x']", warning.Path);
            Assert.NotNull(result.Config!.Enemy("a:y"));
            Assert.Null(result.Config.Enemy("a:z"));
        }

        [Fact]
        public void Comments_are_allowed()
        {
            var result = ConfigParser.Parse("""
                // spawn-control config
                { "schema": "spawn-control", /* v1 */ "schema_version": 1 }
                // end
                """);
            Assert.Empty(result.Issues);
        }

        [Fact]
        public void Decimal_power_and_chance_are_kept()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:m": { "forced_enemy": { "enemy": "a:e", "chance": 0.35 } } },
                "enemies": { "a:e": { "power": 0.5 } }
                """);
            Assert.Equal(0.35f, config.Moon("a:m")!.ForcedEnemy!.Chance);
            Assert.Equal(0.5f, config.Enemy("a:e")!.Power);
        }

        [Fact]
        public void Every_error_is_reported_not_just_the_first()
        {
            var result = TestConfigs.Parse("""
                "moons": { "a:m": { "wave_interval_hours": 0, "pools": { "inside": { "per_wave": [3, 1] } } } },
                "enemies": { "a:e": { "max_per_day": -1, "typo": 1 } }
                """);
            Assert.Null(result.Config);
            Assert.Equal(4, result.Issues.Count(i => i.Severity == IssueSeverity.Error));
        }
    }
}
