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
        public void Configured_interiors_gather_every_moon_table_without_zero_weights()
        {
            var config = TestConfigs.Valid("""
                "aliases": { "old:bunker": "z:bunker" },
                "moons": {
                  "a:m": { "interiors": { "z:bunker": 30, "a:facility": 100, "m:mansion": 0 } },
                  "a:n": { "interiors": { "A:FACILITY": 5, "old:bunker": 1 } },
                  "a:o": { "wave_interval_hours": 1 }
                }
                """);
            Assert.Equal(new[] { "a:facility", "z:bunker" }, MoonResolver.ConfiguredInteriors(config).OrderBy(k => k));
            Assert.Empty(MoonResolver.ConfiguredInteriors(SpawnConfig.Neutral));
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
            Assert.Null(MoonResolver.ForcedEnemy(config, "a:kept", null));
            Assert.Null(MoonResolver.ForcedEnemy(config, "a:absent", null));
            Assert.Equal("a:nutcracker", MoonResolver.ForcedEnemy(config, "a:changed", null)!.Enemy);
            Assert.Same(ForcedEnemySetting.None, MoonResolver.ForcedEnemy(config, "a:removed", null));
        }

        [Fact]
        public void Per_wave_and_weed_power_are_read_per_moon_and_pool()
        {
            var config = TestConfigs.Valid("""
                "moons": { "a:m": { "pools": { "inside": { "per_wave": [1, 4] }, "weeds": { "power": 7 } } } }
                """);
            Assert.Equal(new PerWave(1, 4), MoonResolver.PerWave(config, "A:M", null, Pool.Inside));
            Assert.Null(MoonResolver.PerWave(config, "a:m", null, Pool.Outside));
            Assert.Null(MoonResolver.PerWave(config, "a:other", null, Pool.Inside));
            Assert.Equal(7, MoonResolver.Power(config, "a:m", null, Pool.Weeds));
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
