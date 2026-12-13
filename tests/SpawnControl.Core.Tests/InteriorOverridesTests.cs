namespace SpawnControl.Core.Tests
{
    /// <summary>Overrides keyed by the day's interior: "moon|interior" and "moon|interior|weather", in an enemy and in its pool blocks.</summary>
    public class InteriorOverridesTests
    {
        private const string Titan = "a:titan";
        private const string Rend = "a:rend";
        private const string Substation = "a:substation";
        private const string Facility = "a:facility";
        private const string Eclipsed = "a:eclipsed";
        private const string Clear = "a:none";

        private static int? StartHour(TimeWindow? window) => window?.Start.MinuteOfDay / 60;

        // Parsing.

        [Fact]
        public void Interior_keys_are_parsed_with_aliases()
        {
            var enemy = TestConfigs.Valid("""
                "aliases": { "old:titan": "a:titan", "old:substation": "a:substation" },
                "enemies": {
                  "a:e": {
                    "overrides": {
                      "old:titan|old:substation": { "max_per_day": 2 },
                      "old:titan|old:substation|a:eclipsed": { "power": 3 }
                    },
                    "inside": {
                      "overrides": {
                        "old:titan|old:substation": { "hours": null },
                        "a:titan|a:substation|a:eclipsed": { "hours": ["18:00", "24:00"] }
                      }
                    }
                  }
                }
                """).Enemy("a:e")!;

            Assert.Equal(2, enemy.Overrides["a:titan|a:substation"].MaxPerDay);
            Assert.Equal(3f, enemy.Overrides["a:titan|a:substation|a:eclipsed"].Power);
            var rule = enemy.Pool(Pool.Inside)!;
            Assert.Same(HoursSetting.AnyTime, rule.HoursOverrides["a:titan|a:substation"]);
            Assert.Equal(18, StartHour(rule.HoursOverrides["a:titan|a:substation|a:eclipsed"].Window));
        }

        [Fact]
        public void Pool_overrides_take_interior_keys_in_every_pool()
        {
            Assert.Empty(TestConfigs.Parse("""
                "enemies": { "a:e": { "outside": { "overrides": { "a:titan|a:substation": { "hours": null } } } } }
                """).Issues);
        }

        [Fact]
        public void Reports_the_keys_of_interior_overrides_by_kind()
        {
            var refs = ConfigChecks.References(TestConfigs.Valid("""
                "enemies": {
                  "a:e": {
                    "overrides": { "a:unknown_moon|a:substation": { "power": 1 }, "a:titan|a:facility|a:eclipsed": { "power": 2 } },
                    "outside": { "overrides": { "a:rend|a:mansion|a:rainy": { "hours": null } } }
                  }
                }
                """));
            Assert.Equal(new[] { "a:rend", "a:titan", "a:unknown_moon" }, refs.Moons);
            Assert.Equal(new[] { "a:facility", "a:mansion" }, refs.Interiors);
            Assert.Equal(new[] { "a:eclipsed", "a:rainy" }, refs.Weathers);
            // A two-part key may name an interior or a weather: it is unknown only when it is neither.
            Assert.Equal(new[] { "a:substation" }, refs.InteriorsOrWeathers);
        }

        // Precedence of an enemy's overrides, field by field.

        /// <summary>An enemy with the field set at every layer, layer n holding the value n (5 the most specific).</summary>
        private static EnemyConfig AllLayers(string field) => TestConfigs.Valid($$"""
            "enemies": {
              "a:e": {
                "{{field}}": {{Value(field, 1)}},
                "overrides": {
                  "{{Eclipsed}}": { "{{field}}": {{Value(field, 2)}} },
                  "{{Titan}}|{{Eclipsed}}": { "{{field}}": {{Value(field, 3)}} },
                  "{{Titan}}|{{Substation}}": { "{{field}}": {{Value(field, 4)}} },
                  "{{Titan}}|{{Substation}}|{{Eclipsed}}": { "{{field}}": {{Value(field, 5)}} }
                }
              }
            }
            """).Enemy("a:e")!;

        private static string Value(string field, int n) => field == "hours" ? $"[\"{10 + n}:00\", \"24:00\"]" : n.ToString();

        private static int? Resolve(string field, EnemyConfig enemy, string moon, string? interior, string? weather) => field switch
        {
            "power" => (int?)EnemyResolver.Power(enemy, moon, interior, weather),
            "max_per_day" => EnemyResolver.MaxPerDay(enemy, moon, interior, weather),
            _ => StartHour(EnemyResolver.Hours(enemy, moon, interior, weather)) - 10,
        };

        [Theory]
        [InlineData("power")]
        [InlineData("max_per_day")]
        [InlineData("hours")]
        public void Moon_interior_weather_then_moon_interior_then_moon_weather_then_weather_then_base(string field)
        {
            var enemy = AllLayers(field);
            Assert.Equal(5, Resolve(field, enemy, Titan, Substation, Eclipsed));
            Assert.Equal(4, Resolve(field, enemy, Titan, Substation, Clear));
            Assert.Equal(4, Resolve(field, enemy, Titan, Substation, null));
            Assert.Equal(3, Resolve(field, enemy, Titan, Facility, Eclipsed));
            Assert.Equal(3, Resolve(field, enemy, Titan, null, Eclipsed));
            Assert.Equal(2, Resolve(field, enemy, Rend, Substation, Eclipsed));
            Assert.Equal(1, Resolve(field, enemy, Titan, Facility, Clear));
            Assert.Equal(1, Resolve(field, enemy, Rend, Substation, Clear));
        }

        [Fact]
        public void Each_field_falls_through_to_the_next_layer_that_sets_it()
        {
            var enemy = TestConfigs.Valid($$"""
                "enemies": {
                  "a:e": {
                    "power": 1,
                    "max_per_day": 1,
                    "overrides": {
                      "{{Titan}}|{{Eclipsed}}": { "power": 3, "max_per_day": 3 },
                      "{{Titan}}|{{Substation}}|{{Eclipsed}}": { "power": 5 }
                    }
                  }
                }
                """).Enemy("a:e")!;
            Assert.Equal(5f, EnemyResolver.Power(enemy, Titan, Substation, Eclipsed));
            Assert.Equal(3, EnemyResolver.MaxPerDay(enemy, Titan, Substation, Eclipsed));
            Assert.Null(EnemyResolver.Hours(enemy, Titan, Substation, Eclipsed));
        }

        [Fact]
        public void Aloe_twice_in_two_interiors_of_experimentation_thumpers_up_to_two_in_substation()
        {
            const string experimentation = "lethal_company:experimentation";
            const string expanded = "magicwesleysmod:expandedfacility";
            const string substation = "genericinteriorsdrandss:substationflow";
            var config = TestConfigs.Valid("""
                "enemies": {
                  "lethallib:aloe": {
                    "max_per_day": 1,
                    "overrides": {
                      "lethal_company:experimentation|magicwesleysmod:expandedfacility": { "max_per_day": 2 },
                      "lethal_company:experimentation|genericinteriorsdrandss:substationflow": { "max_per_day": 2 }
                    }
                  },
                  "lethal_company:crawler": {
                    "overrides": {
                      "lethal_company:experimentation|genericinteriorsdrandss:substationflow": { "max_per_day": 2 }
                    }
                  }
                }
                """);
            var aloe = config.Enemy("lethallib:aloe")!;
            Assert.Equal(2, EnemyResolver.MaxPerDay(aloe, experimentation, expanded, Clear));
            Assert.Equal(2, EnemyResolver.MaxPerDay(aloe, experimentation, substation, Eclipsed));
            Assert.Equal(1, EnemyResolver.MaxPerDay(aloe, experimentation, "lethal_company:facility", Clear));
            Assert.Equal(1, EnemyResolver.MaxPerDay(aloe, "lethal_company:titan", expanded, Clear));
            Assert.Equal(1, EnemyResolver.MaxPerDay(aloe, experimentation, null, Clear));

            var thumper = config.Enemy("lethal_company:crawler")!;
            Assert.Equal(2, EnemyResolver.MaxPerDay(thumper, experimentation, substation, Clear));
            Assert.Null(EnemyResolver.MaxPerDay(thumper, experimentation, expanded, Clear));
            Assert.Null(EnemyResolver.MaxPerDay(thumper, "lethal_company:titan", substation, Clear));
        }

        // Hours of a pool block.

        /// <summary>The enemy's chain and its inside block's chain, every layer with its own start hour.</summary>
        private static readonly SpawnConfig PoolLayers = TestConfigs.Valid($$"""
            "moons": { "{{Titan}}": { "pools": { "inside": { "hours": ["06:00", "24:00"] } } } },
            "enemies": {
              "a:e": {
                "hours": ["07:00", "24:00"],
                "overrides": { "{{Titan}}|{{Substation}}": { "hours": ["08:00", "24:00"] } },
                "inside": {
                  "hours": ["11:00", "24:00"],
                  "overrides": {
                    "{{Eclipsed}}": { "hours": ["12:00", "24:00"] },
                    "{{Titan}}|{{Eclipsed}}": { "hours": ["13:00", "24:00"] },
                    "{{Titan}}|{{Substation}}": { "hours": ["14:00", "24:00"] },
                    "{{Titan}}|{{Substation}}|{{Eclipsed}}": { "hours": ["15:00", "24:00"] }
                  }
                },
                "outside": {
                  "overrides": { "{{Titan}}|{{Facility}}": { "hours": null } }
                }
              }
            }
            """);

        private static int? PoolHour(Pool pool, string moon, string? interior, string? weather) =>
            StartHour(EnemyResolver.Hours(PoolLayers, PoolLayers.Enemy("a:e"), pool, moon, interior, weather));

        [Fact]
        public void Pool_block_interior_keys_follow_the_same_order_inside_the_pool_chain()
        {
            Assert.Equal(15, PoolHour(Pool.Inside, Titan, Substation, Eclipsed));
            Assert.Equal(14, PoolHour(Pool.Inside, Titan, Substation, Clear));
            Assert.Equal(13, PoolHour(Pool.Inside, Titan, Facility, Eclipsed));
            Assert.Equal(12, PoolHour(Pool.Inside, Rend, Substation, Eclipsed));
            Assert.Equal(11, PoolHour(Pool.Inside, Titan, Facility, Clear));
        }

        [Fact]
        public void A_pool_block_interior_key_beats_the_moon_pool_and_an_enemy_interior_key_does_not()
        {
            // Outside on Titan in the facility: the pool block's null wins over the enemy's own hours.
            Assert.Null(PoolHour(Pool.Outside, Titan, Facility, Clear));
            // Outside on Titan in the substation: the pool block says nothing, the enemy's moon|interior applies.
            Assert.Equal(8, PoolHour(Pool.Outside, Titan, Substation, Clear));
            // Daytime pool on Titan, no block: the enemy's chain, moon|interior first.
            Assert.Equal(8, PoolHour(Pool.Daytime, Titan, Substation, Clear));
            Assert.Equal(7, PoolHour(Pool.Daytime, Titan, Facility, Clear));
        }

        [Fact]
        public void The_moon_pool_still_beats_the_enemy_interior_key()
        {
            var config = TestConfigs.Valid($$"""
                "moons": { "{{Titan}}": { "pools": { "inside": { "hours": ["06:00", "24:00"] } } } },
                "enemies": { "a:e": { "overrides": { "{{Titan}}|{{Substation}}": { "hours": ["08:00", "24:00"] } } } }
                """);
            Assert.Equal(6, StartHour(EnemyResolver.Hours(config, config.Enemy("a:e"), Pool.Inside, Titan, Substation, Clear)));
            Assert.Equal(8, StartHour(EnemyResolver.Hours(config, config.Enemy("a:e"), Pool.Outside, Titan, Substation, Clear)));
        }
    }
}
