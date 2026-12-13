using System.Linq;

namespace SpawnControl.Core.Tests
{
    public class ConfigValidationTests
    {
        [Theory]
        // Root
        [InlineData("\"mode\": \"chaos\"", "mode", "unknown mode")]
        [InlineData("\"mode\": 1", "mode", "unknown mode")]
        [InlineData("\"typo\": 1", "typo", "unknown key \"typo\"")]
        [InlineData("\"moons\": []", "moons", "expected an object")]
        [InlineData("\"enemies\": { \"a:e\": 3 }", "enemies['a:e']", "must be an object")]
        // Keys
        [InlineData("\"enemies\": { \"\": {} }", "enemies['']", "not a valid key")]
        [InlineData("\"enemies\": { \" a:e\": {} }", "enemies[' a:e']", "not a valid key")]
        [InlineData("\"enemies\": { \"*\": {} }", "enemies['*']", "only allowed in an enemy's \"moons\"")]
        [InlineData("\"moons\": { \"*\": {} }", "moons['*']", "only allowed in an enemy's \"moons\"")]
        [InlineData("\"moons\": { \"a|b\": {} }", "moons['a|b']", "only allowed in \"combos\"")]
        [InlineData("\"enemies\": { \"a:e\": {}, \"A:E\": {} }", "enemies['A:E']", "another key already stands for")]
        [InlineData("\"aliases\": { \"a:old\": \"a:e\" }, \"enemies\": { \"a:e\": {}, \"a:old\": {} }", "enemies['a:old']", "another key already stands for \"a:e\"")]
        // Aliases
        [InlineData("\"aliases\": []", "aliases", "must be an object")]
        [InlineData("\"aliases\": { \"a:x\": \"\" }", "aliases['a:x']", "non-empty key")]
        [InlineData("\"aliases\": { \"a:x\": 3 }", "aliases['a:x']", "non-empty key")]
        [InlineData("\"aliases\": { \"a:x\": \"a:y\", \"A:X\": \"a:z\" }", "aliases['A:X']", "already an alias")]
        [InlineData("\"aliases\": { \"a:x\": \"*\" }", "aliases['a:x']", "without \"*\" or \"|\"")]
        [InlineData("\"aliases\": { \"a:x\": \"a:m|a:i\" }", "aliases['a:x']", "without \"*\" or \"|\"")]
        // Moons
        [InlineData("\"moons\": { \"a:m\": { \"typo\": 1 } }", "moons['a:m'].typo", "unknown key")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": { \"a:i\": 0, \"a:j\": 0 } } }", "moons['a:m'].interiors", "at least one interior")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": {} } }", "moons['a:m'].interiors", "at least one interior")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": { \"a:i\": -1 } } }", "moons['a:m'].interiors['a:i']", "from 0 to 100000")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": { \"a:i\": 1.5 } } }", "moons['a:m'].interiors['a:i']", "whole-number weight")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": { \"a:i\": \"10\" } } }", "moons['a:m'].interiors['a:i']", "whole-number weight")]
        [InlineData("\"moons\": { \"a:m\": { \"interiors\": { \"*\": 10 } } }", "moons['a:m'].interiors['*']", "only allowed in an enemy's")]
        [InlineData("\"moons\": { \"a:m\": { \"wave_interval_hours\": 0 } }", "moons['a:m'].wave_interval_hours", "from 1 to 24")]
        [InlineData("\"moons\": { \"a:m\": { \"wave_interval_hours\": 1.5 } }", "moons['a:m'].wave_interval_hours", "whole number of game hours")]
        [InlineData("\"moons\": { \"a:m\": { \"wave_interval_hours\": 99999999999 } }", "moons['a:m'].wave_interval_hours", "from 1 to 24")]
        [InlineData("\"moons\": { \"a:m\": { \"wave_interval_hours\": 999999999999999999999999 } }", "moons['a:m'].wave_interval_hours", "from 1 to 24")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": 3 } }", "moons['a:m'].forced_enemy", "must be null")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"chance\": 0.5 } } }", "moons['a:m'].forced_enemy", "\"enemy\" is required")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"enemy\": \"a:e\" } } }", "moons['a:m'].forced_enemy", "\"chance\" is required")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"enemy\": \"a:e\", \"chance\": 1.2 } } }", "moons['a:m'].forced_enemy.chance", "from 0 to 1")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"enemy\": \"\", \"chance\": 1 } } }", "moons['a:m'].forced_enemy.enemy", "enemy key")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"enemy\": \"a:e|a:f\", \"chance\": 1 } } }", "moons['a:m'].forced_enemy.enemy", "enemy key")]
        [InlineData("\"moons\": { \"a:m\": { \"forced_enemy\": { \"enemy\": \"a:e\", \"chance\": 1, \"x\": 1 } } }", "moons['a:m'].forced_enemy.x", "unknown key")]
        // Moon pools
        [InlineData("\"moons\": { \"a:m\": { \"pools\": [] } }", "moons['a:m'].pools", "must be an object")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"indoor\": {} } } }", "moons['a:m'].pools.indoor", "unknown pool")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": 3 } } }", "moons['a:m'].pools.inside", "must be an object")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"power\": -1 } } } }", "moons['a:m'].pools.inside.power", "power budget")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"per_wave\": [3, 1] } } } }", "moons['a:m'].pools.inside.per_wave", "min (3) is above max (1)")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"per_wave\": [1] } } } }", "moons['a:m'].pools.inside.per_wave", "[min, max]")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"per_wave\": 2 } } } }", "moons['a:m'].pools.inside.per_wave", "[min, max]")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"outside\": { \"per_wave\": [-1, 2] } } } }", "moons['a:m'].pools.outside.per_wave[0]", "from 0 to 20")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"daytime\": { \"per_wave\": [0, 21] } } } }", "moons['a:m'].pools.daytime.per_wave[1]", "from 0 to 20")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"weeds\": { \"per_wave\": [0, 1] } } } }", "moons['a:m'].pools.weeds.per_wave", "not supported for the weeds pool")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"exclusive\": \"yes\" } } } }", "moons['a:m'].pools.inside.exclusive", "true or false")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"min\": 1 } } } }", "moons['a:m'].pools.inside.min", "unknown key")]
        // Enemies
        [InlineData("\"enemies\": { \"a:e\": { \"power\": -0.5 } }", "enemies['a:e'].power", "from 0 to 10000")]
        [InlineData("\"enemies\": { \"a:e\": { \"power\": \"3\" } }", "enemies['a:e'].power", "from 0 to 10000")]
        [InlineData("\"enemies\": { \"a:e\": { \"max_per_day\": 1.5 } }", "enemies['a:e'].max_per_day", "whole number")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": \"18:00\" } }", "enemies['a:e'].hours", "[\\\"HH:MM\\\", \\\"HH:MM\\\"]")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": [\"18:00\"] } }", "enemies['a:e'].hours", "HH:MM")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": [\"18:00\", \"25:00\"] } }", "enemies['a:e'].hours[1]", "clock time")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": [\"6:00\", \"12:00\"] } }", "enemies['a:e'].hours[0]", "clock time")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": [\"18:00\", \"18:00\"] } }", "enemies['a:e'].hours", "same time")]
        [InlineData("\"enemies\": { \"a:e\": { \"hours\": [\"00:00\", \"24:00\"] } }", "enemies['a:e'].hours", "same time")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": 3 } }", "enemies['a:e'].inside", "must be an object")]
        [InlineData("\"enemies\": { \"a:e\": { \"pools\": {} } }", "enemies['a:e'].pools", "unknown key")]
        // Enemy pool rules
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"moons\": { \"a:m\": -1 } } } }", "enemies['a:e'].inside.moons['a:m']", "whole-number weight")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"moons\": { \"a:m\": 100001 } } } }", "enemies['a:e'].inside.moons['a:m']", "from 0 to 100000")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"moons\": [] } } }", "enemies['a:e'].inside.moons", "expected an object")]
        [InlineData("\"enemies\": { \"a:e\": { \"outside\": { \"interiors\": { \"a:i\": \"=1\" } } } }", "enemies['a:e'].outside.interiors", "modified by \"weathers\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"interiors\": { \"a:i\": 5 } } } }", "enemies['a:e'].inside.interiors['a:i']", "expected a modifier")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"interiors\": { \"a:i\": \"*2\" } } } }", "enemies['a:e'].inside.interiors['a:i']", "expected a modifier")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"interiors\": { \"*\": \"=1\" } } } }", "enemies['a:e'].inside.interiors['*']", "only allowed in an enemy's")]
        [InlineData("\"enemies\": { \"a:e\": { \"daytime\": { \"weathers\": { \"a:w\": \"-5\" } } } }", "enemies['a:e'].daytime.weathers['a:w']", "expected a modifier")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a:m\": 1 } } } }", "enemies['a:e'].inside.combos['a:m']", "\"moon|interior\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"outside\": { \"combos\": { \"a:m|\": 1 } } } }", "enemies['a:e'].outside.combos['a:m|']", "\"moon|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"*|a:i\": 1 } } } }", "enemies['a:e'].inside.combos['*|a:i']", "without \"*\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a|b|c|d\": 1 } } } }", "enemies['a:e'].inside.combos['a|b|c|d']", "\"moon|interior|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"outside\": { \"combos\": { \"a:m|a:i|a:w\": 1 } } } }", "enemies['a:e'].outside.combos['a:m|a:i|a:w']", "\"moon|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a:m|*|a:w\": 1 } } } }", "enemies['a:e'].inside.combos['a:m|*|a:w']", "without \"*\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a:m|a:i|a:w\": 1, \"A:M|A:I|A:W\": 2 } } } }", "enemies['a:e'].inside.combos['A:M|A:I|A:W']", "another combo")]
        // Moon weather blocks
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": [] } }", "moons['a:m'].weathers", "expected an object")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": 3 } } }", "moons['a:m'].weathers['a:w']", "must be an object")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"*\": {} } } }", "moons['a:m'].weathers['*']", "only allowed in an enemy's")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"interiors\": { \"a:i\": 1 } } } } }", "moons['a:m'].weathers['a:w'].interiors", "interiors do not depend on the weather")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"weathers\": {} } } } }", "moons['a:m'].weathers['a:w'].weathers", "do not nest")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"typo\": 1 } } } }", "moons['a:m'].weathers['a:w'].typo", "unknown key")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"pools\": { \"inside\": { \"power\": -1 } } } } } }", "moons['a:m'].weathers['a:w'].pools.inside.power", "power budget")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"pools\": { \"weeds\": { \"per_wave\": [0, 1] } } } } } }", "moons['a:m'].weathers['a:w'].pools.weeds.per_wave", "not supported for the weeds pool")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": {}, \"A:W\": {} } } }", "moons['a:m'].weathers['A:W']", "another key already stands for")]
        // Pool max per day
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"inside\": { \"max_per_day\": -1 } } } }", "moons['a:m'].pools.inside.max_per_day", "from 0 to 10000")]
        [InlineData("\"moons\": { \"a:m\": { \"pools\": { \"weeds\": { \"max_per_day\": 1.5 } } } }", "moons['a:m'].pools.weeds.max_per_day", "whole number of spawns")]
        [InlineData("\"moons\": { \"a:m\": { \"weathers\": { \"a:w\": { \"pools\": { \"outside\": { \"max_per_day\": \"3\" } } } } } }", "moons['a:m'].weathers['a:w'].pools.outside.max_per_day", "whole number of spawns")]
        // Enemy overrides
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": [] } }", "enemies['a:e'].overrides", "must be an object")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": 3 } } }", "enemies['a:e'].overrides['a:w']", "must be an object")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"*\": { \"power\": 1 } } } }", "enemies['a:e'].overrides['*']", "\"moon|interior\" or \"moon|interior|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:m|a:i|a:w|a:x\": { \"power\": 1 } } } }", "enemies['a:e'].overrides['a:m|a:i|a:w|a:x']", "\"moon|interior\" or \"moon|interior|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:m|\": { \"power\": 1 } } } }", "enemies['a:e'].overrides['a:m|']", "\"moon|interior\" or \"moon|interior|weather\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:m|a:i|a:w\": { \"power\": 1 }, \"A:M|A:I|A:W\": { \"power\": 2 } } } }", "enemies['a:e'].overrides['A:M|A:I|A:W']", "another override")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"*|a:w\": { \"power\": 1 } } } }", "enemies['a:e'].overrides['*|a:w']", "without \"*\"")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": { \"inside\": {} } } } }", "enemies['a:e'].overrides['a:w'].inside", "unknown key")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": { \"power\": -1 } } } }", "enemies['a:e'].overrides['a:w'].power", "from 0 to 10000")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": { \"max_per_day\": 1.5 } } } }", "enemies['a:e'].overrides['a:w'].max_per_day", "whole number")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": { \"hours\": [\"18:00\", \"18:00\"] } } } }", "enemies['a:e'].overrides['a:w'].hours", "same time")]
        [InlineData("\"enemies\": { \"a:e\": { \"overrides\": { \"a:m|a:w\": { \"power\": 1 }, \"A:M|A:W\": { \"power\": 2 } } } }", "enemies['a:e'].overrides['A:M|A:W']", "another override")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a:m|a:i\": 1, \"A:M|A:I\": 2 } } } }", "enemies['a:e'].inside.combos['A:M|A:I']", "another combo")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"combos\": { \"a:m|a:i\": -2 } } } }", "enemies['a:e'].inside.combos['a:m|a:i']", "whole-number weight")]
        [InlineData("\"enemies\": { \"a:e\": { \"inside\": { \"exclusive\": true } } }", "enemies['a:e'].inside.exclusive", "unknown key")]
        public void Reports_one_error_at_its_path(string members, string path, string message)
        {
            var error = TestConfigs.SingleError(members);
            Assert.Equal(path, error.Path);
            Assert.Contains(message.Replace("\\\"", "\""), error.Message);
        }

        [Theory]
        [InlineData("not json")]
        [InlineData("")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": 1 } {}")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": 1, \"schema\": \"spawn-control\" }")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": 1, ")]
        public void Rejects_unreadable_json(string json)
        {
            var result = ConfigParser.Parse(json);
            Assert.Null(result.Config);
            Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Error, result.Issues[0].Severity);
        }

        [Theory]
        [InlineData("[]", "", "must be a JSON object")]
        [InlineData("{}", "", "\"schema\" must be \"spawn-control\"")]
        [InlineData("{ \"schema\": \"other\", \"schema_version\": 1 }", "schema", "not a spawn-control config")]
        [InlineData("{ \"schema\": \"spawn-control\" }", "", "\"schema_version\" must be 1")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": 2 }", "schema_version", "\"schema_version\" must be 1")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": \"1\" }", "schema_version", "\"schema_version\" must be 1")]
        [InlineData("{ \"schema\": \"spawn-control\", \"schema_version\": 999999999999999999999999 }", "schema_version", "\"schema_version\" must be 1")]
        public void Rejects_other_schemas_without_reading_further(string json, string path, string message)
        {
            var result = ConfigParser.Parse(json);
            Assert.Null(result.Config);
            var error = Assert.Single(result.Issues);
            Assert.Equal(path, error.Path);
            Assert.Contains(message, error.Message);
        }

        [Fact]
        public void Warns_about_a_rule_that_sets_nothing()
        {
            var result = TestConfigs.Parse("\"enemies\": { \"a:e\": { \"inside\": {} } }");
            Assert.NotNull(result.Config);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("enemies['a:e'].inside", warning.Path);
        }

        [Fact]
        public void Warns_about_a_self_alias()
        {
            var result = TestConfigs.Parse("\"aliases\": { \"a:x\": \"A:X\" }");
            Assert.NotNull(result.Config);
            Assert.Equal(IssueSeverity.Warning, Assert.Single(result.Issues).Severity);
        }

        [Fact]
        public void Warns_about_an_exclusive_pool_nobody_can_fill()
        {
            var result = TestConfigs.Parse("""
                "moons": {
                  "a:m": { "pools": { "outside": { "exclusive": true }, "inside": { "exclusive": true } } }
                },
                "enemies": {
                  "a:e": { "inside": { "moons": { "a:m": 5 } }, "outside": { "moons": { "*": 5, "a:m": 0 } } },
                  "a:f": { "outside": { "weathers": { "a:w": "x2" } } }
                }
                """);
            Assert.NotNull(result.Config);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("moons['a:m'].pools.outside", warning.Path);
            Assert.Contains("nothing will spawn", warning.Message);
        }

        [Theory]
        [InlineData("\"moons\": { \"*\": 5 }")]
        [InlineData("\"moons\": { \"a:other\": 5, \"*\": 5 }")]
        [InlineData("\"combos\": { \"a:m|a:i\": 5 }")]
        [InlineData("\"interiors\": { \"a:i\": \"=5\" }")]
        [InlineData("\"interiors\": { \"a:i\": \"+5\" }")]
        public void An_exclusive_pool_that_some_enemy_can_fill_is_not_flagged(string rule)
        {
            var result = TestConfigs.Parse($$"""
                "moons": { "a:m": { "pools": { "inside": { "exclusive": true } } } },
                "enemies": { "a:e": { "inside": { {{rule}} } } }
                """);
            Assert.Empty(result.Issues);
        }

        [Fact]
        public void Warns_about_a_weather_block_exclusive_pool_filled_only_on_other_weathers()
        {
            var result = TestConfigs.Parse("""
                "moons": {
                  "a:m": { "weathers": { "a:w": { "pools": { "outside": { "exclusive": true } } } } }
                },
                "enemies": {
                  "a:e": { "outside": { "combos": { "a:m|a:other": 5 }, "weathers": { "a:other": "=5" } } }
                }
                """);
            var warning = Assert.Single(result.Issues);
            Assert.Equal("moons['a:m'].weathers['a:w'].pools.outside", warning.Path);
            Assert.Contains("nothing will spawn", warning.Message);
        }

        [Theory]
        [InlineData("\"combos\": { \"a:m|a:w\": 5 }")]
        [InlineData("\"weathers\": { \"a:w\": \"+5\" }")]
        public void A_weather_block_exclusive_pool_filled_on_its_weather_is_not_flagged(string rule)
        {
            var result = TestConfigs.Parse($$"""
                "moons": { "a:m": { "weathers": { "a:w": { "pools": { "outside": { "exclusive": true } } } } } },
                "enemies": { "a:e": { "outside": { {{rule}} } } }
                """);
            Assert.Empty(result.Issues);
        }

        [Fact]
        public void Warns_about_an_override_that_sets_nothing()
        {
            var result = TestConfigs.Parse("\"enemies\": { \"a:e\": { \"overrides\": { \"a:w\": {} } } }");
            Assert.NotNull(result.Config);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("enemies['a:e'].overrides['a:w']", warning.Path);
        }

        [Fact]
        public void Warns_about_an_exclusive_weather_pool_nobody_can_fill()
        {
            var result = TestConfigs.Parse("""
                "moons": { "a:m": { "weathers": { "a:w": { "pools": { "outside": { "exclusive": true } } } } } },
                "enemies": { "a:e": { "inside": { "moons": { "a:m": 5 } } } }
                """);
            Assert.NotNull(result.Config);
            var warning = Assert.Single(result.Issues);
            Assert.Equal(IssueSeverity.Warning, warning.Severity);
            Assert.Equal("moons['a:m'].weathers['a:w'].pools.outside", warning.Path);
        }

        [Fact]
        public void Errors_suppress_the_config_but_keep_warnings()
        {
            var result = TestConfigs.Parse("""
                "enemies": { "a:e": { "inside": {} }, "a:f": { "power": -1 } }
                """);
            Assert.Null(result.Config);
            Assert.True(result.HasErrors);
            Assert.Contains(result.Issues, i => i.Severity == IssueSeverity.Warning);
        }

        [Fact]
        public void Issue_text_names_severity_and_path()
        {
            Assert.Equal("error at a.b: bad.", new ConfigIssue(IssueSeverity.Error, "a.b", "bad.").ToString());
            Assert.Equal("warning: odd.", new ConfigIssue(IssueSeverity.Warning, "", "odd.").ToString());
        }
    }
}
