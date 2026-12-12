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
