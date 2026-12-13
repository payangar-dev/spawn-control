using System.Collections.Generic;
using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class LandingRulesTests
    {
        private const string Moon = "a:moon";

        private static PoolEntry E(string? enemy, int weight) => new PoolEntry(enemy, weight);

        [Theory]
        [InlineData(Pool.Inside, Pool.Inside, false, false, null)]
        [InlineData(Pool.Outside, Pool.Inside, false, true, null)]
        [InlineData(Pool.Outside, Pool.Inside, false, false, "needs StarlancerAIFix")]
        [InlineData(Pool.Daytime, Pool.Outside, false, false, "needs StarlancerAIFix")]
        [InlineData(Pool.Outside, Pool.Outside, true, false, null)]
        [InlineData(Pool.Inside, Pool.Outside, true, true, null)]
        [InlineData(Pool.Inside, Pool.Outside, true, false, "needs a nest, and placing it in another pool needs StarlancerAIFix")]
        [InlineData(Pool.Inside, Pool.Inside, true, false, null)]
        [InlineData(Pool.Outside, Pool.Inside, true, true, null)]
        [InlineData(Pool.Daytime, Pool.Outside, true, true, "nests are only planned for the outside and inside pools")]
        [InlineData(Pool.Weeds, Pool.Outside, true, true, "nests are only planned for the outside and inside pools")]
        public void Placement_rules(Pool pool, Pool home, bool needsNest, bool starlancer, string? reason)
        {
            var result = PlacementRules.RefusalReason(pool, home, needsNest, starlancer);
            AssertReason(reason, result);
        }

        // The vanilla weed enemy (Bush Wolf) is an outside enemy that spawns from mold: at home in both pools.
        [Theory]
        [InlineData(Pool.Weeds, true, null)]
        [InlineData(Pool.Outside, true, null)]
        [InlineData(Pool.Weeds, false, "needs StarlancerAIFix")]
        [InlineData(Pool.Inside, true, "needs StarlancerAIFix")]
        public void An_enemy_spawning_from_mold_belongs_to_the_weeds_pool(Pool pool, bool spawnsFromWeeds, string? reason)
        {
            var result = PlacementRules.RefusalReason(pool, Pool.Outside, needsNest: false, crossPoolSupported: false, spawnsFromWeeds);
            AssertReason(reason, result);
        }

        private static void AssertReason(string? reason, string? result)
        {
            if (reason == null)
            {
                Assert.Null(result);
            }
            else
            {
                Assert.Contains(reason, result);
            }
        }

        [Fact]
        public void Refused_enemies_are_reported_and_not_appended()
        {
            var config = TestConfigs.Valid("""
                "enemies": {
                  "a:bird": { "inside": { "moons": { "*": 10 } } },
                  "a:bracken": { "inside": { "moons": { "*": 20 } } },
                  "a:dog": { "inside": { "moons": { "*": 0 } } }
                }
                """);
            var plan = PoolPlanner.Plan(config, Pool.Inside, Moon, null, null, new[] { E("a:x", 5) },
                key => key == "a:bird" ? "needs a nest" : null);
            Assert.Equal(new[] { E("a:bracken", 20) }, plan.Appended);
            var refused = Assert.Single(plan.Refused);
            Assert.Equal(("a:bird", 10, "needs a nest"), (refused.Enemy, refused.Weight, refused.Reason));
        }

        [Fact]
        public void Entries_the_game_lists_are_never_refused()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "a:bird": { "inside": { "moons": { "*": 10 } } } }
                """);
            var plan = PoolPlanner.Plan(config, Pool.Inside, Moon, null, null, new[] { E("a:bird", 1) }, _ => "refused");
            Assert.Equal(new[] { 10 }, plan.Weights);
            Assert.Empty(plan.Refused);
        }

        [Fact]
        public void Plan_result_is_the_list_in_order_then_the_appended_entries()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "a:x": { "inside": { "moons": { "*": 0 } } }, "a:z": { "inside": { "moons": { "*": 4 } } } }
                """);
            var game = new[] { E("a:x", 5), E(null, 7) };
            var plan = PoolPlanner.Plan(config, Pool.Inside, Moon, null, null, game);
            Assert.Equal(new[] { E("a:x", 0), E(null, 7), E("a:z", 4) }, plan.Result(game));
        }

        [Fact]
        public void Moon_power_and_wave_interval()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:moon": { "wave_interval_hours": 3, "pools": { "outside": { "power": 9 } } } }
                """);
            Assert.Equal(9, MoonResolver.Power(config, "A:MOON", null, Pool.Outside));
            Assert.Null(MoonResolver.Power(config, Moon, null, Pool.Inside));
            Assert.Null(MoonResolver.Power(config, "a:other", null, Pool.Outside));
            Assert.Equal(3, MoonResolver.WaveIntervalHours(config, Moon, null));
            Assert.Null(MoonResolver.WaveIntervalHours(SpawnConfig.Neutral, Moon, null));
        }

        [Fact]
        public void List_diff_reports_weights_and_appended_entries()
        {
            var before = new[] { E("a:x", 5), E(null, 7), E("a:y", 1) };
            var after = new[] { E("a:x", 0), E(null, 7), E("A:Y", 1), E("a:z", 20) };
            Assert.Equal(new[] { "a:x 5 -> 0", "+a:z 20" }, PoolListDiff.Changes(before, after));
            Assert.Empty(PoolListDiff.Changes(before, before));
            Assert.Equal("[a:x 5, ? 7, a:y 1]", PoolListDiff.Describe(before));
        }

        [Fact]
        public void List_diff_flags_moved_and_removed_entries()
        {
            var before = new[] { E("a:x", 5), E("a:y", 1) };
            Assert.Equal(new[] { "entry 0 changed from a:x to a:y", "entry 1 (a:y) removed" },
                PoolListDiff.Changes(before, new[] { E("a:y", 1) }));
            Assert.Equal(new[] { "entry 1 changed from a:y to ?" }, PoolListDiff.Changes(before, new[] { E("a:x", 5), E(null, 1) }));
        }
    }

    public class SharedDailyCountsTests
    {
        private sealed class Enemy
        {
            public Enemy(string name) => Name = name;

            public string Name { get; }

            public override string ToString() => Name;
        }

        private static readonly Enemy A = new Enemy("a"), B = new Enemy("b"), C = new Enemy("c"), Dawn = new Enemy("dawn");

        private static bool ResetByGame(Enemy e) => e != Dawn;

        [Fact]
        public void Without_shared_enemies_every_first_spawn_resets_its_pool_like_the_game()
        {
            var counts = new SharedDailyCounts<Enemy>();
            counts.StartDay(Enumerable.Empty<Enemy>());
            Assert.False(counts.HasShared);
            Assert.Equal(new[] { A, B }, counts.ToReset(new[] { A, B, Dawn, A }, ResetByGame));
            Assert.Equal(new[] { B, C }, counts.ToReset(new[] { B, C }, ResetByGame));
        }

        [Fact]
        public void Shared_enemies_are_reset_once_a_day_at_the_first_spawn_of_any_pool()
        {
            var counts = new SharedDailyCounts<Enemy>();
            counts.StartDay(new[] { A });
            Assert.True(counts.HasShared);
            // Inside spawns first: A is reset with the inside pool, even if A is not in it.
            Assert.Equal(new[] { B, A }, counts.ToReset(new[] { B }, ResetByGame));
            // Outside spawns later: its own enemies are reset, A keeps the count of the day.
            Assert.Equal(new[] { C }, counts.ToReset(new[] { A, C }, ResetByGame));
            counts.StartDay(new[] { A });
            Assert.Equal(new[] { C, A }, counts.ToReset(new[] { A, C }, ResetByGame));
        }

        [Fact]
        public void Clear_drops_the_shared_enemies()
        {
            var counts = new SharedDailyCounts<Enemy>();
            counts.StartDay(new[] { A });
            counts.Clear();
            Assert.False(counts.HasShared);
            Assert.Equal(new[] { A }, counts.ToReset(new[] { A }, ResetByGame));
        }

        [Fact]
        public void Shared_keys_are_enemies_the_config_names_with_weight_in_two_pools()
        {
            var config = TestConfigs.Valid("""
                "enemies": {
                  "a:x": { "power": 2 },
                  "a:y": { "outside": { "moons": { "*": 5 } } },
                  "a:z": { "max_per_day": 1 }
                }
                """);
            var lists = new Dictionary<Pool, IReadOnlyList<PoolEntry>>
            {
                [Pool.Inside] = new[] { new PoolEntry("a:x", 5), new PoolEntry("a:y", 3), new PoolEntry("a:z", 3), new PoolEntry("a:w", 3) },
                [Pool.Outside] = new[] { new PoolEntry("A:X", 1), new PoolEntry("a:y", 5), new PoolEntry("a:z", 0), new PoolEntry("a:w", 3) },
                [Pool.Daytime] = new[] { new PoolEntry(null, 1) },
            };
            Assert.Equal(new[] { "a:x", "a:y" }, SharedDailyCounts<Enemy>.SharedKeys(config, lists).OrderBy(k => k));
            Assert.Empty(SharedDailyCounts<Enemy>.SharedKeys(SpawnConfig.Neutral, lists));
        }
    }
}
