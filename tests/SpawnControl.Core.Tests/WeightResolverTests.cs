namespace SpawnControl.Core.Tests
{
    public class WeightResolverTests
    {
        private const string Titan = "lethal_company:titan";
        private const string Mansion = "lethal_company:mansion";
        private const string Mineshaft = "lethal_company:mineshaft";

        private static EnemyPoolRule Rule(string members) =>
            TestConfigs.Valid($$"""
                "enemies": { "a:e": { "inside": { {{members}} } } }
                """).Enemy("a:e")!.Pool(Pool.Inside)!;

        [Fact]
        public void No_rule_keeps_the_game_weight()
        {
            Assert.Equal(42, WeightResolver.Resolve(null, Titan, Mansion, null, 42, exclusive: false));
            Assert.False(WeightResolver.Overrides(null, Titan, Mansion, null, exclusive: false));
        }

        [Fact]
        public void No_rule_in_an_exclusive_pool_is_zero()
        {
            Assert.Equal(0, WeightResolver.Resolve(null, Titan, Mansion, null, 42, exclusive: true));
            Assert.True(WeightResolver.Overrides(null, Titan, Mansion, null, exclusive: true));
        }

        [Fact]
        public void Moon_weight_replaces_the_game_weight()
        {
            var rule = Rule($"\"moons\": {{ \"{Titan}\": 20 }}");
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, Mansion, null, 42, exclusive: false));
        }

        [Fact]
        public void Moon_weight_wins_over_any_moon()
        {
            var rule = Rule($"\"moons\": {{ \"*\": 0, \"{Titan}\": 20 }}");
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, Mansion, null, 42, exclusive: false));
            Assert.Equal(0, WeightResolver.Resolve(rule, "a:other", Mansion, null, 42, exclusive: false));
        }

        [Fact]
        public void Without_a_moon_entry_the_game_weight_is_the_base()
        {
            var rule = Rule($"\"interiors\": {{ \"{Mansion}\": \"x1.5\" }}");
            Assert.Equal(15, WeightResolver.Resolve(rule, Titan, Mansion, null, 10, exclusive: false));
            Assert.Equal(10, WeightResolver.Resolve(rule, Titan, Mineshaft, null, 10, exclusive: false));
            Assert.False(WeightResolver.Overrides(rule, Titan, Mineshaft, null, exclusive: false));
            Assert.True(WeightResolver.Overrides(rule, Titan, Mansion, null, exclusive: false));
        }

        [Fact]
        public void Without_a_moon_entry_an_exclusive_pool_starts_from_zero()
        {
            var rule = Rule($"\"interiors\": {{ \"{Mansion}\": \"+5\", \"{Mineshaft}\": \"x3\" }}");
            Assert.Equal(5, WeightResolver.Resolve(rule, Titan, Mansion, null, 10, exclusive: true));
            Assert.Equal(0, WeightResolver.Resolve(rule, Titan, Mineshaft, null, 10, exclusive: true));
        }

        [Theory]
        [InlineData("=7", 7)]
        [InlineData("+7", 27)]
        [InlineData("x0.5", 10)]
        public void Context_modifier_applies_to_the_moon_weight(string modifier, int expected)
        {
            var rule = Rule($"\"moons\": {{ \"*\": 20 }}, \"interiors\": {{ \"{Mansion}\": \"{modifier}\" }}");
            Assert.Equal(expected, WeightResolver.Resolve(rule, Titan, Mansion, null, 99, exclusive: false));
        }

        [Fact]
        public void Combo_wins_over_everything()
        {
            var rule = Rule($"\"moons\": {{ \"{Titan}\": 20 }}, \"interiors\": {{ \"{Mineshaft}\": \"+50\" }}, \"combos\": {{ \"{Titan}|{Mineshaft}\": 0 }}");
            Assert.Equal(0, WeightResolver.Resolve(rule, Titan, Mineshaft, null, 99, exclusive: false));
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, Mansion, null, 99, exclusive: false));
            Assert.Equal(149, WeightResolver.Resolve(rule, "a:other", Mineshaft, null, 99, exclusive: false));
        }

        [Fact]
        public void Combo_wins_in_an_exclusive_pool_too()
        {
            var rule = Rule($"\"combos\": {{ \"{Titan}|{Mineshaft}\": 12 }}");
            Assert.Equal(12, WeightResolver.Resolve(rule, Titan, Mineshaft, null, 99, exclusive: true));
            Assert.Equal(0, WeightResolver.Resolve(rule, Titan, Mansion, null, 99, exclusive: true));
        }

        [Fact]
        public void Unknown_context_skips_modifiers_and_combos()
        {
            var rule = Rule($"\"moons\": {{ \"*\": 20 }}, \"interiors\": {{ \"{Mansion}\": \"=1\" }}, \"combos\": {{ \"{Titan}|{Mansion}\": 2 }}");
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan, null, null, 99, exclusive: false));
        }

        [Fact]
        public void Lookups_ignore_case()
        {
            var rule = Rule($"\"moons\": {{ \"{Titan}\": 20 }}, \"combos\": {{ \"{Titan}|{Mansion}\": 3 }}");
            Assert.Equal(20, WeightResolver.Resolve(rule, Titan.ToUpperInvariant(), null, null, 99, exclusive: false));
            Assert.Equal(3, WeightResolver.Resolve(rule, Titan.ToUpperInvariant(), Mansion.ToUpperInvariant(), null, 99, exclusive: false));
        }

        [Fact]
        public void Weather_rules_work_the_same_for_outside_pools()
        {
            var config = TestConfigs.Valid("""
                "enemies": { "a:dog": { "outside": {
                  "moons": { "*": 10 },
                  "weathers": { "a:eclipsed": "+30", "a:rainy": "x0.5" },
                  "combos": { "a:titan|a:rainy": 1 }
                } } }
                """);
            var rule = config.Enemy("a:dog")!.Pool(Pool.Outside);
            Assert.Equal(40, WeightResolver.Resolve(rule, "a:march", null, "a:eclipsed", 0, exclusive: false));
            Assert.Equal(5, WeightResolver.Resolve(rule, "a:march", null, "a:rainy", 0, exclusive: false));
            Assert.Equal(1, WeightResolver.Resolve(rule, "a:titan", null, "a:rainy", 0, exclusive: false));
            Assert.Equal(10, WeightResolver.Resolve(rule, "a:titan", null, "a:none", 0, exclusive: false));
        }
    }
}
