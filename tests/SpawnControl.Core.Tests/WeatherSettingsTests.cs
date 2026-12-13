namespace SpawnControl.Core.Tests
{
    /// <summary>Settings that depend on the day's weather: moon weather blocks, enemy overrides, weather in the inside pool.</summary>
    public class WeatherSettingsTests
    {
        private const string Titan = "a:titan";
        private const string Rend = "a:rend";
        private const string Facility = "a:facility";
        private const string Mansion = "a:mansion";
        private const string Clear = "a:none";
        private const string Eclipsed = "a:eclipsed";
        private const string Blizzard = "a:blizzard";

        private static readonly SpawnConfig Moons = TestConfigs.Valid("""
            "aliases": { "old:eclipsed": "a:eclipsed" },
            "moons": {
              "a:titan": {
                "interiors": { "a:facility": 100 },
                "wave_interval_hours": 2,
                "forced_enemy": { "enemy": "a:nutcracker", "chance": 0.2 },
                "pools": {
                  "inside": { "power": 14, "per_wave": [1, 4], "max_per_day": 6 },
                  "outside": { "power": 10, "max_per_day": 3, "exclusive": true },
                  "weeds": { "max_per_day": 2 }
                },
                "weathers": {
                  "old:eclipsed": {
                    "wave_interval_hours": 1,
                    "forced_enemy": null,
                    "pools": {
                      "inside": { "power": 20 },
                      "outside": { "max_per_day": 8, "exclusive": false },
                      "daytime": { "exclusive": true }
                    }
                  },
                  "a:blizzard": { "forced_enemy": { "enemy": "a:jester", "chance": 1 } }
                }
              }
            }
            """);

        [Fact]
        public void Weather_block_is_parsed_with_aliases()
        {
            var block = Moons.Moon(Titan)!.Weather(Eclipsed)!;
            Assert.Null(block.Interiors);
            Assert.Empty(block.Weathers);
            Assert.Equal(1, block.WaveIntervalHours);
            Assert.Same(ForcedEnemySetting.None, block.ForcedEnemy);
            Assert.Equal(20, block.Pool(Pool.Inside)!.Power);
            Assert.Null(block.Pool(Pool.Inside)!.PerWave);
            Assert.Equal(8, block.Pool(Pool.Outside)!.MaxPerDay);
            Assert.False(block.Pool(Pool.Outside)!.Exclusive);
            Assert.Null(Moons.Moon(Titan)!.Weather("old:eclipsed"));
        }

        [Fact]
        public void Weather_block_wins_field_by_field_over_the_moon()
        {
            Assert.Equal(20, MoonResolver.Power(Moons, Titan, Eclipsed, Pool.Inside));
            Assert.Equal(new PerWave(1, 4), MoonResolver.PerWave(Moons, Titan, Eclipsed, Pool.Inside));
            Assert.Equal(6, MoonResolver.MaxPerDay(Moons, Titan, Eclipsed, Pool.Inside));
            Assert.Equal(10, MoonResolver.Power(Moons, Titan, Eclipsed, Pool.Outside));
            Assert.Equal(8, MoonResolver.MaxPerDay(Moons, Titan, Eclipsed, Pool.Outside));
            Assert.Equal(2, MoonResolver.MaxPerDay(Moons, Titan, Eclipsed, Pool.Weeds));
            Assert.Equal(1, MoonResolver.WaveIntervalHours(Moons, Titan, Eclipsed));
            Assert.Same(ForcedEnemySetting.None, MoonResolver.ForcedEnemy(Moons, Titan, Eclipsed));
            Assert.Equal("a:jester", MoonResolver.ForcedEnemy(Moons, Titan, Blizzard)!.Enemy);
        }

        [Theory]
        [InlineData(Clear)]
        [InlineData(null)]
        public void Without_a_block_for_the_weather_the_moon_values_apply(string? weather)
        {
            Assert.Equal(14, MoonResolver.Power(Moons, Titan, weather, Pool.Inside));
            Assert.Equal(3, MoonResolver.MaxPerDay(Moons, Titan, weather, Pool.Outside));
            Assert.Equal(2, MoonResolver.WaveIntervalHours(Moons, Titan, weather));
            Assert.Equal("a:nutcracker", MoonResolver.ForcedEnemy(Moons, Titan, weather)!.Enemy);
            Assert.True(MoonResolver.Exclusive(Moons, Titan, weather, Pool.Outside));
        }

        [Fact]
        public void Without_any_value_the_game_value_is_kept()
        {
            Assert.Null(MoonResolver.Power(Moons, Titan, Eclipsed, Pool.Daytime));
            Assert.Null(MoonResolver.MaxPerDay(Moons, Titan, Blizzard, Pool.Daytime));
            Assert.Null(MoonResolver.PerWave(Moons, Rend, Eclipsed, Pool.Inside));
            Assert.Null(MoonResolver.ForcedEnemy(Moons, Rend, Eclipsed));
            Assert.False(MoonResolver.Exclusive(Moons, Rend, Eclipsed, Pool.Outside));
        }

        [Fact]
        public void Weather_block_can_turn_exclusive_on_and_off()
        {
            Assert.False(MoonResolver.Exclusive(Moons, Titan, Eclipsed, Pool.Outside));
            Assert.True(MoonResolver.Exclusive(Moons, Titan, Eclipsed, Pool.Daytime));
            Assert.False(MoonResolver.Exclusive(Moons, Titan, Clear, Pool.Daytime));
            Assert.True(MoonResolver.Exclusive(Moons, Titan, Blizzard, Pool.Outside));
        }

        [Fact]
        public void Interiors_do_not_depend_on_the_weather()
        {
            var table = MoonResolver.Interiors(Moons, Titan)!;
            Assert.Equal(Facility, Assert.Single(table).Key);
        }

        [Fact]
        public void Pool_plan_follows_the_weather_block_exclusive()
        {
            var game = new[] { new PoolEntry("a:dog", 5), new PoolEntry("a:giant", 7) };
            Assert.Equal(new[] { 0, 0 }, PoolPlanner.Plan(Moons, Pool.Outside, Titan, null, Clear, game).Weights);
            Assert.Equal(new[] { 5, 7 }, PoolPlanner.Plan(Moons, Pool.Outside, Titan, null, Eclipsed, game).Weights);
        }

        // Enemy overrides.

        private static readonly EnemyConfig Dog = TestConfigs.Valid("""
            "aliases": { "old:titan": "a:titan" },
            "enemies": {
              "a:dog": {
                "power": 2,
                "max_per_day": 3,
                "hours": ["18:00", "24:00"],
                "overrides": {
                  "a:eclipsed": { "max_per_day": 6, "hours": ["06:00", "24:00"] },
                  "old:titan|a:eclipsed": { "max_per_day": 10 },
                  "a:titan|a:blizzard": { "power": 5 }
                }
              }
            }
            """).Enemy("a:dog")!;

        [Fact]
        public void Overrides_are_parsed_with_aliases()
        {
            Assert.Equal(3, Dog.Overrides.Count);
            Assert.Equal(10, Dog.Overrides["a:titan|a:eclipsed"].MaxPerDay);
            Assert.Null(Dog.Overrides["a:titan|a:eclipsed"].Power);
            Assert.Equal(6 * 60, Dog.Overrides[Eclipsed].Hours!.Start.MinuteOfDay);
        }

        [Fact]
        public void Moon_weather_override_wins_over_weather_override_which_wins_over_the_base()
        {
            Assert.Equal(10, EnemyResolver.MaxPerDay(Dog, Titan, null, Eclipsed));
            Assert.Equal(6, EnemyResolver.MaxPerDay(Dog, Rend, null, Eclipsed));
            Assert.Equal(3, EnemyResolver.MaxPerDay(Dog, Titan, null, Blizzard));
            Assert.Equal(3, EnemyResolver.MaxPerDay(Dog, Titan, null, Clear));
        }

        [Fact]
        public void Overrides_apply_field_by_field()
        {
            // titan|eclipsed sets only the maximum: the hours come from the weather override, the power from the base.
            Assert.Equal(6 * 60, EnemyResolver.Hours(Dog, Titan, null, Eclipsed)!.Start.MinuteOfDay);
            Assert.Equal(2f, EnemyResolver.Power(Dog, Titan, null, Eclipsed));
            Assert.Equal(5f, EnemyResolver.Power(Dog, Titan, null, Blizzard));
            Assert.Equal(2f, EnemyResolver.Power(Dog, Rend, null, Blizzard));
            Assert.Equal(18 * 60, EnemyResolver.Hours(Dog, Titan, null, Blizzard)!.Start.MinuteOfDay);
        }

        [Fact]
        public void Unknown_weather_keeps_the_base_values()
        {
            Assert.Equal(3, EnemyResolver.MaxPerDay(Dog, Titan, null, null));
            Assert.Equal(2f, EnemyResolver.Power(Dog, Titan, null, null));
            Assert.Equal(18 * 60, EnemyResolver.Hours(Dog, Titan, null, null)!.Start.MinuteOfDay);
        }

        [Fact]
        public void An_enemy_without_values_keeps_the_game_values()
        {
            var enemy = TestConfigs.Valid("""
                "enemies": { "a:e": { "overrides": { "a:eclipsed": { "power": 1 } } } }
                """).Enemy("a:e")!;
            Assert.Null(EnemyResolver.Power(enemy, Titan, null, Clear));
            Assert.Equal(1f, EnemyResolver.Power(enemy, Titan, null, Eclipsed));
            Assert.Null(EnemyResolver.MaxPerDay(enemy, Titan, null, Eclipsed));
            Assert.Null(EnemyResolver.Hours(enemy, Titan, null, Eclipsed));
        }

        // Weather in the inside pool.

        private static EnemyPoolRule InsideRule(string members) =>
            TestConfigs.Valid($$"""
                "enemies": { "a:e": { "inside": { {{members}} } } }
                """).Enemy("a:e")!.Pool(Pool.Inside)!;

        [Fact]
        public void Interior_then_weather_modifiers_both_apply_to_the_base()
        {
            var rule = InsideRule($"\"moons\": {{ \"*\": 10 }}, \"interiors\": {{ \"{Mansion}\": \"x2\" }}, \"weathers\": {{ \"{Eclipsed}\": \"+5\" }}");
            Assert.Equal(25, WeightResolver.Resolve(rule, Titan, Mansion, Eclipsed, 99, exclusive: false));
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, Mansion, Clear, 99, exclusive: false));
            Assert.Equal(15, WeightResolver.Resolve(rule, Titan, Facility, Eclipsed, 99, exclusive: false));
            Assert.True(WeightResolver.Overrides(rule, Titan, Facility, Eclipsed, exclusive: false));
        }

        [Fact]
        public void A_weather_modifier_alone_overrides_the_game_weight()
        {
            var rule = InsideRule($"\"weathers\": {{ \"{Eclipsed}\": \"x2\" }}");
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, Facility, Eclipsed, 10, exclusive: false));
            Assert.Equal(10, WeightResolver.Resolve(rule, Titan, Facility, Clear, 10, exclusive: false));
            Assert.False(WeightResolver.Overrides(rule, Titan, Facility, Clear, exclusive: false));
        }

        [Fact]
        public void The_most_specific_combo_wins()
        {
            var rule = InsideRule($$"""
                "moons": { "*": 10 },
                "combos": {
                  "{{Titan}}|{{Mansion}}": 1,
                  "{{Titan}}|{{Eclipsed}}": 2,
                  "{{Titan}}|{{Mansion}}|{{Eclipsed}}": 3
                }
                """);
            Assert.Equal(3, WeightResolver.Resolve(rule, Titan, Mansion, Eclipsed, 99, exclusive: false));
            Assert.Equal(2, WeightResolver.Resolve(rule, Titan, Facility, Eclipsed, 99, exclusive: false));
            Assert.Equal(1, WeightResolver.Resolve(rule, Titan, Mansion, Clear, 99, exclusive: false));
            Assert.Equal(10, WeightResolver.Resolve(rule, Titan, Facility, Clear, 99, exclusive: false));
            Assert.Equal(10, WeightResolver.Resolve(rule, Rend, Mansion, Eclipsed, 99, exclusive: false));
            Assert.Equal(2, WeightResolver.Resolve(rule, Titan, null, Eclipsed, 99, exclusive: false));
            Assert.Equal(1, WeightResolver.Resolve(rule, Titan, Mansion, null, 99, exclusive: false));
        }

        [Fact]
        public void A_combo_replaces_both_modifiers()
        {
            var rule = InsideRule($"\"moons\": {{ \"*\": 10 }}, \"interiors\": {{ \"{Mansion}\": \"x2\" }}, \"weathers\": {{ \"{Eclipsed}\": \"+5\" }}, \"combos\": {{ \"{Titan}|{Eclipsed}\": 4 }}");
            Assert.Equal(4, WeightResolver.Resolve(rule, Titan, Mansion, Eclipsed, 99, exclusive: true));
        }

        [Fact]
        public void Outside_pools_ignore_the_interior()
        {
            var config = TestConfigs.Valid($$"""
                "enemies": { "a:dog": { "outside": { "moons": { "*": 10 }, "combos": { "{{Titan}}|{{Blizzard}}": 50 } } } }
                """);
            var game = new[] { new PoolEntry("a:dog", 1) };
            Assert.Equal(new[] { 50 }, PoolPlanner.Plan(config, Pool.Outside, Titan, Mansion, Blizzard, game).Weights);
            Assert.Equal(new[] { 10 }, PoolPlanner.Plan(config, Pool.Outside, Titan, Mansion, Clear, game).Weights);
        }

        [Fact]
        public void Inside_plan_reads_both_interior_and_weather()
        {
            var config = TestConfigs.Valid($$"""
                "enemies": { "a:angler": { "inside": { "combos": { "{{Titan}}|{{Mansion}}|{{Blizzard}}": 30 } } } }
                """);
            var game = new[] { new PoolEntry("a:x", 5) };
            Assert.Equal(new[] { new PoolEntry("a:angler", 30) }, PoolPlanner.Plan(config, Pool.Inside, Titan, Mansion, Blizzard, game).Appended);
            Assert.Empty(PoolPlanner.Plan(config, Pool.Inside, Titan, Facility, Blizzard, game).Appended);
        }

        // Pool spawns per day.

        [Fact]
        public void Pool_day_counter_counts_each_member_of_a_group()
        {
            var counter = new PoolDayCounter(5);
            counter.Record(1);
            Assert.False(counter.IsFull);
            counter.Record(3); // a group of three
            Assert.Equal(4, counter.Count);
            Assert.False(counter.IsFull);
            counter.Record(2); // the last draw's group can go past the maximum
            Assert.Equal(6, counter.Count);
            Assert.True(counter.IsFull);
            Assert.Equal("day 6/5 reached", counter.Summary());
        }

        [Fact]
        public void Pool_day_counter_ignores_draws_that_spawned_nothing()
        {
            var counter = new PoolDayCounter(1);
            counter.Record(0);
            counter.Record(-1);
            Assert.Equal(0, counter.Count);
            Assert.False(counter.IsFull);
            Assert.Equal("day 0/1", counter.Summary());
        }

        [Fact]
        public void Pool_day_counter_without_limit_never_fills()
        {
            var counter = new PoolDayCounter(null);
            counter.Record(1000);
            Assert.False(counter.IsFull);
            Assert.Equal("", counter.Summary());
            Assert.True(new PoolDayCounter(0).IsFull);
        }
    }
}
