using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class PoolPlannerTests
    {
        private const string Moon = "a:moon";
        private const string Interior = "a:interior";

        private static PoolEntry E(string? enemy, int weight) => new PoolEntry(enemy, weight);

        private static PoolPlan Plan(string members, params PoolEntry[] game) =>
            PoolPlanner.Plan(TestConfigs.Valid(members), Pool.Inside, Moon, Interior, null, game);

        [Fact]
        public void Neutral_config_changes_nothing()
        {
            var plan = PoolPlanner.Plan(SpawnConfig.Neutral, Pool.Inside, Moon, Interior, null, new[] { E("a:x", 5), E(null, 7), E("a:y", 0) });
            Assert.Equal(new[] { 5, 7, 0 }, plan.Weights);
            Assert.Empty(plan.Appended);
        }

        [Fact]
        public void Merge_edits_in_place_and_keeps_the_others()
        {
            var plan = Plan("""
                "enemies": { "a:y": { "inside": { "moons": { "a:moon": 30 } } } }
                """, E("a:x", 5), E("a:y", 10), E(null, 7));
            Assert.Equal(new[] { 5, 30, 7 }, plan.Weights);
            Assert.Empty(plan.Appended);
        }

        [Fact]
        public void Removed_enemies_stay_in_the_list_at_zero()
        {
            var plan = Plan("""
                "enemies": { "a:x": { "inside": { "moons": { "*": 0 } } } }
                """, E("a:x", 5), E("a:y", 10));
            Assert.Equal(new[] { 0, 10 }, plan.Weights);
        }

        [Fact]
        public void Exclusive_keeps_only_cited_enemies()
        {
            var plan = Plan("""
                "moons": { "a:moon": { "pools": { "inside": { "exclusive": true } } } },
                "enemies": { "a:y": { "inside": { "moons": { "a:moon": 30 } } } }
                """, E("a:x", 5), E("a:y", 10), E(null, 7));
            Assert.Equal(new[] { 0, 30, 0 }, plan.Weights);
        }

        [Fact]
        public void Exclusive_applies_only_to_its_moon_and_pool()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:moon": { "pools": { "outside": { "exclusive": true } } } },
                "enemies": { "a:y": { "inside": { "moons": { "a:moon": 30 } } } }
                """);
            var game = new[] { E("a:x", 5) };
            Assert.Equal(new[] { 5 }, PoolPlanner.Plan(config, Pool.Inside, Moon, Interior, null, game).Weights);
            Assert.Equal(new[] { 5 }, PoolPlanner.Plan(config, Pool.Outside, "a:other", null, null, game).Weights);
            Assert.Equal(new[] { 0 }, PoolPlanner.Plan(config, Pool.Outside, Moon, null, null, game).Weights);
        }

        [Fact]
        public void Added_enemies_are_appended_sorted_by_key()
        {
            var plan = Plan("""
                "enemies": {
                  "z:last": { "inside": { "moons": { "*": 1 } } },
                  "a:first": { "inside": { "moons": { "a:moon": 2 } } },
                  "m:zero": { "inside": { "moons": { "a:moon": 0 } } },
                  "m:other_moon": { "inside": { "moons": { "a:other": 4 } } },
                  "m:other_pool": { "outside": { "moons": { "*": 4 } } },
                  "B:middle": { "inside": { "interiors": { "a:interior": "+3" } } }
                }
                """, E("a:x", 5));
            Assert.Equal(new[] { 5 }, plan.Weights);
            Assert.Equal(new[] { "a:first:2", "b:middle:3", "z:last:1" }, plan.Appended.Select(e => e.ToString().ToLowerInvariant()));
        }

        [Fact]
        public void Enemies_already_listed_are_not_appended()
        {
            var plan = Plan("""
                "enemies": { "a:x": { "inside": { "moons": { "*": 9 } } } }
                """, E("A:X", 0));
            Assert.Equal(new[] { 9 }, plan.Weights);
            Assert.Empty(plan.Appended);
        }

        [Fact]
        public void A_listed_twice_enemy_gets_its_decided_weight_once()
        {
            var plan = Plan("""
                "enemies": { "a:x": { "inside": { "moons": { "*": 9 } } } }
                """, E("a:x", 5), E("a:y", 1), E("a:x", 5));
            Assert.Equal(new[] { 9, 1, 0 }, plan.Weights);
        }

        [Fact]
        public void A_modifier_on_a_listed_twice_enemy_applies_to_its_total()
        {
            var plan = Plan("""
                "enemies": { "a:x": { "inside": { "interiors": { "a:interior": "x2" } } } }
                """, E("a:x", 5), E("a:x", 10));
            Assert.Equal(new[] { 30, 0 }, plan.Weights);
        }

        private static int? ForcedEntry(PoolEntry[] game, string forced, float chance) =>
            ForcedEnemyEntry.Index(game.Select(e => e.Enemy == forced).ToList(), chance);

        [Fact]
        public void The_game_reads_the_last_forced_entry_below_1_and_the_first_at_1()
        {
            var holds = new[] { false, true, false, true };
            Assert.Equal(3, ForcedEnemyEntry.Index(holds, 0.3f));
            Assert.Equal(3, ForcedEnemyEntry.Index(holds, 0f));
            Assert.Equal(1, ForcedEnemyEntry.Index(holds, 1f));
            Assert.Null(ForcedEnemyEntry.Index(new[] { false, false }, 0.3f));
        }

        [Fact]
        public void A_listed_twice_forced_enemy_below_1_gets_its_weight_on_its_last_entry()
        {
            var game = new[] { E("a:x", 5), E("a:y", 1), E("a:x", 5) };
            var plan = PoolPlanner.Plan(TestConfigs.Valid("""
                "moons": { "a:moon": { "forced_enemy": { "enemy": "a:x", "chance": 0.3 } } },
                "enemies": { "a:x": { "inside": { "moons": { "*": 9 } } } }
                """), Pool.Inside, Moon, Interior, null, game, forcedEntry: ForcedEntry(game, "a:x", 0.3f));
            Assert.Equal(new[] { 0, 1, 9 }, plan.Weights);
        }

        [Fact]
        public void A_listed_twice_forced_enemy_at_1_gets_its_weight_on_its_first_entry()
        {
            var game = new[] { E("a:x", 5), E("a:y", 1), E("a:x", 5) };
            var plan = PoolPlanner.Plan(TestConfigs.Valid("""
                "moons": { "a:moon": { "forced_enemy": { "enemy": "a:x", "chance": 1 } } },
                "enemies": { "a:x": { "inside": { "moons": { "*": 9 } } } }
                """), Pool.Inside, Moon, Interior, null, game, forcedEntry: ForcedEntry(game, "a:x", 1f));
            Assert.Equal(new[] { 9, 1, 0 }, plan.Weights);
        }

        [Fact]
        public void A_forced_chance_from_a_weather_block_picks_the_entry_too()
        {
            const string Rainy = "a:rainy";
            var config = TestConfigs.Valid("""
                "moons": { "a:moon": {
                  "forced_enemy": { "enemy": "a:x", "chance": 1 },
                  "weathers": { "a:rainy": { "forced_enemy": { "enemy": "a:x", "chance": 0.25 } } }
                } },
                "enemies": { "a:x": { "inside": { "moons": { "*": 9 } } } }
                """);
            var game = new[] { E("a:x", 5), E("a:y", 1), E("a:x", 5) };
            int[] Weights(string? weather)
            {
                var forced = MoonResolver.ForcedEnemy(config, Moon, weather)!;
                var entry = ForcedEntry(game, forced.Enemy!, forced.Chance);
                return PoolPlanner.Plan(config, Pool.Inside, Moon, Interior, weather, game, forcedEntry: entry).Weights.ToArray();
            }
            Assert.Equal(new[] { 0, 1, 9 }, Weights(Rainy));
            Assert.Equal(new[] { 9, 1, 0 }, Weights(null));
        }

        [Fact]
        public void A_forced_enemy_the_config_does_not_weight_keeps_the_game_weights()
        {
            var game = new[] { E("a:x", 5), E("a:x", 3) };
            var plan = PoolPlanner.Plan(TestConfigs.Valid("""
                "enemies": { "a:y": { "inside": { "moons": { "*": 9 } } } }
                """), Pool.Inside, Moon, Interior, null, game, forcedEntry: 1);
            Assert.Equal(new[] { 5, 3 }, plan.Weights);
        }

        [Fact]
        public void An_untouched_listed_twice_enemy_keeps_both_entries()
        {
            var plan = Plan("""
                "enemies": { "a:x": { "inside": { "moons": { "a:other": 9 } } } }
                """, E("a:x", 5), E("a:x", 10));
            Assert.Equal(new[] { 5, 10 }, plan.Weights);
        }
    }
}
