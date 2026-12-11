using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class MoonResolverTests
    {
        [Fact]
        public void No_interior_table_keeps_the_game_interiors()
        {
            var config = TestConfigs.Valid("\"moons\": { \"a:m\": { \"wave_interval_hours\": 1 } }");
            Assert.Null(MoonResolver.Interiors(config, "a:m"));
            Assert.Null(MoonResolver.Interiors(config, "a:unknown"));
        }

        [Fact]
        public void Interior_table_is_sorted_and_drops_zero_weights()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:m": { "interiors": { "z:bunker": 30, "a:facility": 100, "m:mansion": 0 } } }
                """);
            var table = MoonResolver.Interiors(config, "A:M")!;
            Assert.Equal(new[] { "a:facility", "z:bunker" }, table.Select(i => i.Key));
            Assert.Equal(new[] { 100, 30 }, table.Select(i => i.Value));
        }

        [Fact]
        public void Forced_enemy_is_kept_changed_or_removed()
        {
            var config = TestConfigs.Valid("""
                "moons": {
                  "a:kept": {},
                  "a:changed": { "forced_enemy": { "enemy": "a:nutcracker", "chance": 0.2 } },
                  "a:removed": { "forced_enemy": null }
                }
                """);
            Assert.Null(MoonResolver.ForcedEnemy(config, "a:kept"));
            Assert.Null(MoonResolver.ForcedEnemy(config, "a:absent"));
            Assert.Equal("a:nutcracker", MoonResolver.ForcedEnemy(config, "a:changed")!.Enemy);
            Assert.Same(ForcedEnemySetting.None, MoonResolver.ForcedEnemy(config, "a:removed"));
        }

        [Fact]
        public void Aliases_resolve_one_hop()
        {
            var aliases = new System.Collections.Generic.Dictionary<string, string>(ContentKeys.Comparer) { ["a:old"] = "a:new" };
            Assert.Equal("a:new", Aliases.Resolve(aliases, "A:OLD"));
            Assert.Equal("a:other", Aliases.Resolve(aliases, "a:other"));
        }
    }
}
