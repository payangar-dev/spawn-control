using System;
using System.Collections.Generic;
using System.Numerics;

namespace SpawnControl.Core.Tests
{
    public class InsideNestTests
    {
        // Four waves (hours 0 to 3) of exactly four draws each: the curve gives 5, minus 1, and no spread around it.
        private static InsideNestDay Day(PerWave? perWave = null, int? maxPerDay = null, float budget = 100f, int vents = 10, int interval = 1, float chance = 5f) => new InsideNestDay
        {
            NumberOfHours = 4,
            IntervalHours = interval,
            LengthOfHours = 100f,
            TotalTime = 400f,
            SpawnChance = _ => chance,
            ProbabilityRange = 0f,
            DaysUntilDeadline = 3,
            PerWave = perWave,
            MaxPerDay = maxPerDay,
            Budget = budget,
            DiversityBudget = 100,
            Vents = vents,
        };

        private static NestPlanEnemy Bird(int maxCount = 10, NestRule nest = NestRule.PerSpawn, int minForNest = 0) =>
            new NestPlanEnemy { Power = 1f, MaxCount = maxCount, Nest = nest, MinForNest = minForNest };

        private static int Nests(InsideNestDay day, NestPlanEnemy enemy, params (NestPlanEnemy enemy, int weight)[] entries)
        {
            var plan = InsideNestPlanner.Plan(day, entries, new Random(7));
            return plan.TryGetValue(enemy, out var nests) ? nests : 0;
        }

        [Fact]
        public void Every_predicted_spawn_of_a_nest_enemy_plans_a_nest_up_to_its_daily_maximum()
        {
            var bird = Bird(maxCount: 3);
            Assert.Equal(3, Nests(Day(), bird, (bird, 10)));
        }

        [Fact]
        public void The_inside_pool_settings_bound_the_nests()
        {
            var bird = Bird();
            Assert.Equal(4, Nests(Day(perWave: new PerWave(0, 1)), bird, (bird, 10)));
            Assert.Equal(2, Nests(Day(maxPerDay: 2), bird, (bird, 10)));
            Assert.Equal(2, Nests(Day(budget: 2.5f), bird, (bird, 10)));
            Assert.Equal(2, Nests(Day(perWave: new PerWave(1, 1), interval: 2), bird, (bird, 10)));
        }

        [Fact]
        public void The_per_wave_minimum_draws_even_when_the_curve_gives_nothing()
        {
            var bird = Bird();
            Assert.Equal(0, Nests(Day(chance: 0f), bird, (bird, 10)));
            Assert.Equal(4, Nests(Day(chance: 0f, perWave: new PerWave(1, 1)), bird, (bird, 10)));
        }

        [Fact]
        public void No_vent_no_weight_or_no_nest_rule_plans_no_nest()
        {
            var bird = Bird();
            Assert.Equal(0, Nests(Day(vents: 0), bird, (bird, 10)));
            Assert.Equal(0, Nests(Day(), bird, (bird, 0)));
            var plain = Bird(nest: NestRule.None);
            Assert.Empty(InsideNestPlanner.Plan(Day(), new[] { (plain, 10) }, new Random(7)));
        }

        [Fact]
        public void A_threshold_enemy_gets_a_single_nest_once_enough_are_predicted()
        {
            var hive = Bird(maxCount: 5, nest: NestRule.Threshold, minForNest: 2);
            Assert.Equal(1, Nests(Day(), hive, (hive, 10)));
            var rare = Bird(maxCount: 1, nest: NestRule.Threshold, minForNest: 2);
            Assert.Equal(0, Nests(Day(), rare, (rare, 10)));
        }

        [Fact]
        public void Draws_of_other_enemies_take_the_budget_and_entries_of_one_enemy_share_its_count()
        {
            var bird = Bird(maxCount: 4);
            var bracken = new NestPlanEnemy { Power = 1f, MaxCount = 100 };
            var plan = InsideNestPlanner.Plan(Day(budget: 6f), new[] { (bird, 10), (bracken, 10), (bird, 10) }, new Random(3));
            var nests = Assert.Single(plan);
            Assert.Same(bird, nests.Key);
            Assert.InRange(nests.Value, 1, 4);
        }

        [Fact]
        public void The_challenge_moon_boost_draws_its_entry_even_at_weight_0()
        {
            var bird = Bird(maxCount: 2);
            var bracken = new NestPlanEnemy { Power = 1f, MaxCount = 100 };
            var day = Day();
            Assert.Equal(0, Nests(day, bird, (bird, 0), (bracken, 10)));
            day.BoostIndex = 0;
            Assert.Equal(2, Nests(day, bird, (bird, 0), (bracken, 10)));
        }

        [Fact]
        public void The_plan_depends_only_on_the_seed()
        {
            var bird = Bird(maxCount: 8);
            var bracken = new NestPlanEnemy { Power = 1f, MaxCount = 100 };
            var entries = new[] { (bird, 10), (bracken, 30) };
            var first = InsideNestPlanner.Plan(Day(budget: 9f), entries, new Random(42));
            var second = InsideNestPlanner.Plan(Day(budget: 9f), entries, new Random(42));
            Assert.Equal(first, second);
        }

        private static NestCandidate Good() => new NestCandidate
        {
            Position = new Vector3(0f, -200f, 0f),
            Inside = true,
            Reachable = true,
            FloorHeights = new[] { -200f, -200.1f, -199.9f, -200f, -200.2f },
            EdgeDistance = 10f,
        };

        private static readonly NestSpotLimits Limits = new NestSpotLimits { Radius = 3f };

        private static string? Reject(NestCandidate candidate, Vector3[]? entrances = null, Vector3[]? doors = null, Vector3[]? vents = null, Vector3[]? nests = null) =>
            NestSpotRules.Rejection(candidate, Limits, entrances ?? Array.Empty<Vector3>(), doors ?? Array.Empty<Vector3>(), vents ?? Array.Empty<Vector3>(), nests ?? Array.Empty<Vector3>());

        [Fact]
        public void A_flat_roomy_reachable_spot_inside_is_accepted()
        {
            Assert.Null(Reject(Good()));
        }

        [Fact]
        public void Spots_outside_unreachable_cramped_or_obstructed_are_refused()
        {
            var outside = Good();
            outside.Inside = false;
            Assert.Equal("outside the building", Reject(outside));
            var unreachable = Good();
            unreachable.Reachable = false;
            Assert.Equal("not reachable from the main entrance", Reject(unreachable));
            var cramped = Good();
            cramped.EdgeDistance = 4f;
            Assert.Equal("too little floor around it", Reject(cramped));
            var obstructed = Good();
            obstructed.Obstructed = true;
            Assert.Equal("the model does not fit", Reject(obstructed));
        }

        [Theory]
        [InlineData(-199.5f)]
        [InlineData(-201f)]
        [InlineData(float.NaN)]
        public void Stairs_ramps_and_ledges_under_the_footprint_are_refused(float corner)
        {
            var stairs = Good();
            stairs.FloorHeights = new[] { -200f, -200f, corner, -200f, -200f };
            Assert.Equal("not on a flat floor", Reject(stairs));
        }

        [Fact]
        public void Spots_near_entrances_doors_vents_or_other_nests_are_refused()
        {
            var spot = Good();
            Assert.Equal("near an entrance", Reject(spot, entrances: new[] { new Vector3(15f, -200f, 0f) }));
            Assert.Null(Reject(spot, entrances: new[] { new Vector3(17f, -200f, 0f) }));
            Assert.Equal("near a door", Reject(spot, doors: new[] { new Vector3(6.9f, -200f, 0f) }));
            Assert.Null(Reject(spot, doors: new[] { new Vector3(7.1f, -200f, 0f) }));
            Assert.Equal("near a vent", Reject(spot, vents: new[] { new Vector3(0f, -197f, 5f) }));
            Assert.Equal("near another nest", Reject(spot, nests: new[] { new Vector3(9.9f, -200f, 0f) }));
            Assert.Null(Reject(spot, nests: new[] { new Vector3(10.1f, -200f, 0f) }));
        }
    }
}
