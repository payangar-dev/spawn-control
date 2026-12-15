using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SpawnControl.Core
{
    public sealed class ConfigParseResult
    {
        internal ConfigParseResult(SpawnConfig? config, IReadOnlyList<ConfigIssue> issues)
        {
            Config = config;
            Issues = issues;
        }

        /// <summary>The parsed config, or null when it has errors: a config with errors is refused as a whole.</summary>
        public SpawnConfig? Config { get; }

        public IReadOnlyList<ConfigIssue> Issues { get; }

        public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);
    }

    /// <summary>Reads and validates the JSON config (schema "spawn-control", schema_version 1). See docs/CONFIG.md.</summary>
    public static class ConfigParser
    {
        public const int MaxPerWave = 20;
        public const int MaxWaveIntervalHours = 24;
        public const int MaxPower = 10_000;
        public const int MaxPerDay = 10_000;

        /// <summary>Key shapes of an enemy's "overrides" and of a pool block's "overrides", for the messages.</summary>
        private const string OverrideKeyShapes = "\"weather\", \"moon|weather\", \"moon|interior\" or \"moon|interior|weather\"";

        public static ConfigParseResult Parse(string json)
        {
            var parser = new Parser();
            var config = parser.Run(json);
            return new ConfigParseResult(parser.HasErrors ? null : config, parser.Issues);
        }

        private sealed class Parser
        {
            private readonly List<ConfigIssue> issues = new List<ConfigIssue>();
            private Dictionary<string, string> aliases = new Dictionary<string, string>(ContentKeys.Comparer);

            public IReadOnlyList<ConfigIssue> Issues => issues;

            public bool HasErrors => issues.Any(i => i.Severity == IssueSeverity.Error);

            public SpawnConfig? Run(string json)
            {
                var root = Load(json);
                if (root == null)
                {
                    return null;
                }
                if (!(root is JObject obj))
                {
                    Error(root, "the config must be a JSON object.");
                    return null;
                }
                if (!CheckSchema(obj))
                {
                    return null;
                }

                var config = new SpawnConfig();
                // Aliases first: every other key goes through them.
                if (obj.TryGetValue("aliases", out var aliasToken))
                {
                    aliases = ReadAliases(aliasToken);
                    config.Aliases = aliases;
                }
                foreach (var property in obj.Properties())
                {
                    switch (property.Name)
                    {
                        case "schema":
                        case "schema_version":
                        case "aliases":
                            break;
                        case "mode":
                            config.Mode = ReadMode(property.Value) ?? config.Mode;
                            break;
                        case "moons":
                            config.Moons = ReadKeyedObject(property.Value, "moon", o => ReadMoon(o, weatherBlock: false));
                            break;
                        case "enemies":
                            config.Enemies = ReadKeyedObject(property.Value, "enemy", ReadEnemy);
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                if (!HasErrors)
                {
                    WarnAboutEmptyExclusivePools(config, obj);
                }
                return config;
            }

            private JToken? Load(string json)
            {
                try
                {
                    using var reader = new JsonTextReader(new StringReader(json))
                    {
                        DateParseHandling = DateParseHandling.None,
                        FloatParseHandling = FloatParseHandling.Decimal,
                    };
                    var root = JToken.ReadFrom(reader, new JsonLoadSettings
                    {
                        DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error,
                        CommentHandling = CommentHandling.Ignore,
                    });
                    while (reader.Read())
                    {
                        if (reader.TokenType != JsonToken.Comment)
                        {
                            issues.Add(new ConfigIssue(IssueSeverity.Error, "", $"unexpected content after the config object, line {reader.LineNumber}."));
                            return null;
                        }
                    }
                    return root;
                }
                catch (JsonException e)
                {
                    issues.Add(new ConfigIssue(IssueSeverity.Error, "", "invalid JSON: " + e.Message));
                    return null;
                }
            }

            private bool CheckSchema(JObject root)
            {
                var schema = root["schema"];
                if (schema == null || schema.Type != JTokenType.String || (string?)schema != SpawnConfig.Schema)
                {
                    Error(schema ?? root, $"\"schema\" must be \"{SpawnConfig.Schema}\": this file is not a spawn-control config.");
                    return false;
                }
                var version = root["schema_version"];
                // Pattern match rather than a (long) cast: an integer beyond Int64 is a BigInteger and the cast throws.
                if (!(version is JValue { Value: long number } && number == SpawnConfig.SchemaVersion))
                {
                    Error(version ?? root, $"\"schema_version\" must be {SpawnConfig.SchemaVersion}, the only version this mod reads.");
                    return false;
                }
                return true;
            }

            private string? ReadMode(JToken token)
            {
                var name = token.Type == JTokenType.String ? (string?)token : null;
                if (name == null || SpawnModes.Find(name) == null)
                {
                    Error(token, $"unknown mode, expected one of: {string.Join(", ", SpawnModes.Names.Select(n => "\"" + n + "\""))}.");
                    return null;
                }
                return name;
            }

            private Dictionary<string, string> ReadAliases(JToken token)
            {
                var result = new Dictionary<string, string>(ContentKeys.Comparer);
                if (!(token is JObject obj))
                {
                    Error(token, "\"aliases\" must be an object of key to key.");
                    return result;
                }
                foreach (var property in obj.Properties())
                {
                    if (!CheckKey(property, allowAnyMoon: false))
                    {
                        continue;
                    }
                    var target = TrimmedString(property.Value);
                    if (string.IsNullOrEmpty(target))
                    {
                        Error(property.Value, "an alias must point to a non-empty key.");
                        continue;
                    }
                    if (target == ContentKeys.AnyMoon || target!.IndexOf(ContentKeys.ComboSeparator) >= 0)
                    {
                        Error(property.Value, "an alias must point to a content key, without \"*\" or \"|\".");
                        continue;
                    }
                    if (result.ContainsKey(property.Name))
                    {
                        Error(property.Value, $"\"{property.Name}\" is already an alias (keys ignore case).");
                        continue;
                    }
                    if (ContentKeys.Comparer.Equals(property.Name, target))
                    {
                        Warning(property.Value, "the alias points to itself and has no effect.");
                    }
                    result[property.Name] = target!;
                }
                foreach (var property in obj.Properties())
                {
                    if (result.TryGetValue(property.Name, out var target) && !ContentKeys.Comparer.Equals(property.Name, target) && result.ContainsKey(target))
                    {
                        Warning(property.Value, $"\"{target}\" is itself an alias; aliases are not chained, \"{property.Name}\" stands for \"{target}\".");
                    }
                }
                return result;
            }

            /// <param name="weatherBlock">Whether this is an entry of a moon's "weathers": the same keys, minus interiors and weathers.</param>
            private MoonConfig ReadMoon(JObject obj, bool weatherBlock)
            {
                var moon = new MoonConfig();
                foreach (var property in obj.Properties())
                {
                    var value = property.Value;
                    switch (property.Name)
                    {
                        case "interiors" when weatherBlock:
                            Error(value, "interiors do not depend on the weather: set \"interiors\" on the moon itself.");
                            break;
                        case "interiors":
                            moon.Interiors = ReadInteriorTable(value);
                            break;
                        case "weather_candidates" when weatherBlock:
                            Error(value, "weather candidates do not depend on the weather: set \"weather_candidates\" on the moon itself.");
                            break;
                        case "weather_candidates":
                            moon.WeatherCandidates = ReadWeatherCandidates(value);
                            break;
                        case "weathers" when weatherBlock:
                            Error(value, "weather blocks do not nest: a weather block only takes wave_interval_hours, forced_enemy and pools.");
                            break;
                        case "weathers":
                            moon.Weathers = ReadKeyedObject(value, "weather", o => ReadMoon(o, weatherBlock: true));
                            break;
                        case "wave_interval_hours":
                            moon.WaveIntervalHours = ReadInt(value, 1, MaxWaveIntervalHours, "a whole number of game hours");
                            break;
                        case "forced_enemy":
                            moon.ForcedEnemy = ReadForcedEnemy(value);
                            break;
                        case "pools":
                            moon.Pools = ReadPools(value, (pool, poolObj) => ReadPoolSettings(pool, poolObj, weatherBlock));
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                return moon;
            }

            private IReadOnlyDictionary<string, int>? ReadInteriorTable(JToken token)
            {
                var table = ReadKeyedValues(token, "interior", allowAnyMoon: false, v => ReadInt(v, 0, WeightModifier.MaxWeight, "a whole-number weight"));
                // Only judged when every entry was read, so a bad entry is not reported twice.
                if (table != null && table.Count == ((JObject)token).Count && table.Values.All(w => w == 0))
                {
                    Error(token, "at least one interior needs a weight above 0, otherwise the game picks any interior at random.");
                }
                return table;
            }

            /// <summary>"weather_candidates": weather keys through the aliases, clear weather left out (it always stays possible).</summary>
            private IReadOnlyList<string>? ReadWeatherCandidates(JToken token)
            {
                if (!(token is JArray array))
                {
                    Error(token, "\"weather_candidates\" must be an array of weather keys, [] for clear weather only.");
                    return null;
                }
                var result = new List<string>();
                foreach (var item in array)
                {
                    var key = TrimmedString(item);
                    if (string.IsNullOrEmpty(key) || key == ContentKeys.AnyMoon || key!.IndexOf(ContentKeys.ComboSeparator) >= 0)
                    {
                        Error(item, "expected a weather key, without \"*\" or \"|\".");
                        continue;
                    }
                    key = Aliases.Resolve(aliases, key);
                    if (ContentKeys.Comparer.Equals(key, ContentKeys.ClearWeather))
                    {
                        Warning(item, "clear weather is always possible: listing it changes nothing.");
                        continue;
                    }
                    if (result.Contains(key, ContentKeys.Comparer))
                    {
                        Error(item, $"\"{key}\" is listed twice (keys ignore case and go through aliases).");
                        continue;
                    }
                    result.Add(key);
                }
                return result;
            }

            private ForcedEnemySetting? ReadForcedEnemy(JToken token)
            {
                if (token.Type == JTokenType.Null)
                {
                    return ForcedEnemySetting.None;
                }
                if (!(token is JObject obj))
                {
                    Error(token, "\"forced_enemy\" must be null (no forced enemy) or an object with \"enemy\" and \"chance\".");
                    return null;
                }
                string? enemy = null;
                decimal? chance = null;
                foreach (var property in obj.Properties())
                {
                    switch (property.Name)
                    {
                        case "enemy":
                            var key = TrimmedString(property.Value);
                            if (string.IsNullOrEmpty(key) || key == ContentKeys.AnyMoon || key!.IndexOf(ContentKeys.ComboSeparator) >= 0)
                            {
                                Error(property.Value, "\"enemy\" must be an enemy key.");
                            }
                            else
                            {
                                enemy = Aliases.Resolve(aliases, key!);
                            }
                            break;
                        case "chance":
                            chance = ReadNumber(property.Value, 0m, 1m, "a number from 0 to 1");
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                if (obj["enemy"] == null)
                {
                    Error(obj, "\"enemy\" is required.");
                }
                if (obj["chance"] == null)
                {
                    Error(obj, "\"chance\" is required.");
                }
                return enemy != null && chance != null ? new ForcedEnemySetting(enemy, (float)chance.Value) : null;
            }

            /// <param name="weatherBlock">Whether the pool is in a moon's weather block, for the message on "overrides".</param>
            private PoolSettings ReadPoolSettings(Pool pool, JObject obj, bool weatherBlock)
            {
                var settings = new PoolSettings();
                foreach (var property in obj.Properties())
                {
                    var value = property.Value;
                    switch (property.Name)
                    {
                        case "power":
                            settings.Power = ReadInt(value, 0, MaxPower, "a whole-number power budget");
                            break;
                        case "per_wave" when pool == Pool.Weeds:
                            Error(value, "\"per_wave\" is not supported for the weeds pool.");
                            break;
                        case "per_wave":
                            settings.PerWave = ReadPerWave(value);
                            break;
                        case "max_per_day":
                            settings.MaxPerDay = ReadInt(value, 0, MaxPerDay, "a whole number of spawns");
                            break;
                        case "exclusive":
                            if (value.Type == JTokenType.Boolean)
                            {
                                settings.Exclusive = (bool)value;
                            }
                            else
                            {
                                Error(value, "\"exclusive\" must be true or false.");
                            }
                            break;
                        case "hours":
                            settings.Hours = ReadPoolHours(value);
                            break;
                        case "overrides" when weatherBlock:
                            Error(value, "a moon's pool takes no \"overrides\": in a weather block, write \"hours\" in the pool itself, it already applies to this weather only.");
                            break;
                        case "overrides":
                            Error(value, $"a moon's pool takes no \"overrides\": set the hours of one weather in the moon's \"weathers\" block, as \"weathers\": {{ \"<weather>\": {{ \"pools\": {{ \"{pool.JsonName()}\": {{ \"hours\": ... }} }} }} }}.");
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                return settings;
            }

            private PerWave? ReadPerWave(JToken token)
            {
                if (!(token is JArray array) || array.Count != 2)
                {
                    Error(token, "\"per_wave\" must be [min, max].");
                    return null;
                }
                var min = ReadInt(array[0], 0, MaxPerWave, $"a whole number from 0 to {MaxPerWave}");
                var max = ReadInt(array[1], 0, MaxPerWave, $"a whole number from 0 to {MaxPerWave}");
                if (min == null || max == null)
                {
                    return null;
                }
                if (min > max)
                {
                    Error(token, $"min ({min}) is above max ({max}).");
                    return null;
                }
                return new PerWave(min.Value, max.Value);
            }

            private EnemyConfig ReadEnemy(JObject obj)
            {
                var enemy = new EnemyConfig();
                var pools = new Dictionary<Pool, EnemyPoolRule>();
                foreach (var property in obj.Properties())
                {
                    var value = property.Value;
                    if (Core.Pools.TryParse(property.Name, out var pool))
                    {
                        if (value is JObject ruleObj)
                        {
                            pools[pool] = ReadEnemyPoolRule(pool, ruleObj);
                        }
                        else
                        {
                            Error(value, $"\"{property.Name}\" must be an object.");
                        }
                        continue;
                    }
                    switch (property.Name)
                    {
                        case "power":
                            enemy.Power = (float?)ReadNumber(value, 0m, MaxPower, $"a number from 0 to {MaxPower}");
                            break;
                        case "max_per_day":
                            enemy.MaxPerDay = ReadInt(value, 0, MaxPerDay, "a whole number");
                            break;
                        case "hours":
                            enemy.Hours = ReadHours(value);
                            break;
                        case "overrides":
                            enemy.Overrides = ReadOverrides(value);
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                enemy.Pools = pools;
                return enemy;
            }

            /// <summary>
            /// Reads an enemy's "overrides": "weather", "moon|weather", "moon|interior" or "moon|interior|weather" keys to
            /// power, max_per_day and hours. A two-part key is looked up as an interior and as a weather, as in combos.
            /// </summary>
            private IReadOnlyDictionary<string, EnemyOverride> ReadOverrides(JToken token)
            {
                var result = new Dictionary<string, EnemyOverride>(ContentKeys.Comparer);
                if (!(token is JObject obj))
                {
                    Error(token, $"\"overrides\" must be an object of {OverrideKeyShapes} key to values.");
                    return result;
                }
                foreach (var property in obj.Properties())
                {
                    var key = ReadComboKey(property, 1, 3, OverrideKeyShapes);
                    if (key == null)
                    {
                        continue;
                    }
                    if (!(property.Value is JObject valueObj))
                    {
                        Error(property.Value, "an override must be an object with power, max_per_day or hours.");
                        continue;
                    }
                    var values = new EnemyOverride();
                    foreach (var field in valueObj.Properties())
                    {
                        switch (field.Name)
                        {
                            case "power":
                                values.Power = (float?)ReadNumber(field.Value, 0m, MaxPower, $"a number from 0 to {MaxPower}");
                                break;
                            case "max_per_day":
                                values.MaxPerDay = ReadInt(field.Value, 0, MaxPerDay, "a whole number");
                                break;
                            case "hours":
                                values.Hours = ReadHours(field.Value, "leave \"hours\" out of this override to keep the enemy's own, or write \"hours\": null in a pool block to allow any time there");
                                break;
                            default:
                                UnknownKey(field);
                                break;
                        }
                    }
                    if (valueObj.Count == 0)
                    {
                        Warning(valueObj, "this override sets nothing and has no effect.");
                    }
                    if (!result.ContainsKey(key))
                    {
                        result[key] = values;
                    }
                    else
                    {
                        Error(property.Value, $"another override already stands for \"{key}\" (keys ignore case and go through aliases).");
                    }
                }
                return result;
            }

            /// <summary>"hours" of an enemy's pool block or pool override, or of a moon's pool: a window, or null for any time.</summary>
            private HoursSetting? ReadPoolHours(JToken token)
            {
                if (token.Type == JTokenType.Null)
                {
                    return HoursSetting.AnyTime;
                }
                var window = ReadHours(token, "write null to allow any time in this pool");
                return window != null ? new HoursSetting(window) : null;
            }

            /// <summary>Reads the "overrides" of an enemy's pool block: the keys of an enemy's "overrides" to hours only.</summary>
            private IReadOnlyDictionary<string, HoursSetting> ReadPoolOverrides(JToken token)
            {
                var result = new Dictionary<string, HoursSetting>(ContentKeys.Comparer);
                // Keys seen so far, stored or not: a duplicate of an empty or invalid override is still a duplicate.
                var seen = new HashSet<string>(ContentKeys.Comparer);
                if (!(token is JObject obj))
                {
                    Error(token, $"\"overrides\" must be an object of {OverrideKeyShapes} key to {{ \"hours\": ... }}.");
                    return result;
                }
                foreach (var property in obj.Properties())
                {
                    var key = ReadComboKey(property, 1, 3, OverrideKeyShapes);
                    if (key == null)
                    {
                        continue;
                    }
                    if (!(property.Value is JObject valueObj))
                    {
                        Error(property.Value, "an override of a pool must be an object with \"hours\".");
                        continue;
                    }
                    HoursSetting? hours = null;
                    foreach (var field in valueObj.Properties())
                    {
                        if (field.Name == "hours")
                        {
                            hours = ReadPoolHours(field.Value);
                        }
                        else
                        {
                            Error(field.Value, $"\"{field.Name}\" is not allowed here: an override of a pool only takes \"hours\"; power and max_per_day go in the enemy's own \"overrides\".");
                        }
                    }
                    if (valueObj.Count == 0)
                    {
                        Warning(valueObj, "this override sets nothing and has no effect.");
                    }
                    if (!seen.Add(key))
                    {
                        Error(property.Value, $"another override already stands for \"{key}\" (keys ignore case and go through aliases).");
                    }
                    else if (hours != null)
                    {
                        result[key] = hours;
                    }
                }
                return result;
            }

            /// <param name="anyTimeHint">How to allow any time where this "hours" stands, for the error on an empty window.</param>
            private TimeWindow? ReadHours(JToken token, string anyTimeHint = "leave \"hours\" out to allow any time")
            {
                if (!(token is JArray array) || array.Count != 2)
                {
                    Error(token, "\"hours\" must be [\"HH:MM\", \"HH:MM\"].");
                    return null;
                }
                var start = ReadClock(array[0]);
                var end = ReadClock(array[1]);
                if (start == null || end == null)
                {
                    return null;
                }
                if (start.Value.MinuteOfDay % ClockTime.MinutesPerDay == end.Value.MinuteOfDay % ClockTime.MinutesPerDay)
                {
                    Error(token, $"the window starts and ends at the same time; {anyTimeHint}.");
                    return null;
                }
                return new TimeWindow(start.Value, end.Value);
            }

            private ClockTime? ReadClock(JToken token)
            {
                var time = token.Type == JTokenType.String ? ClockTime.Parse((string?)token) : null;
                if (time == null)
                {
                    Error(token, "expected a clock time \"HH:MM\" from \"00:00\" to \"24:00\".");
                }
                return time;
            }

            private EnemyPoolRule ReadEnemyPoolRule(Pool pool, JObject obj)
            {
                var rule = new EnemyPoolRule();
                foreach (var property in obj.Properties())
                {
                    var value = property.Value;
                    switch (property.Name)
                    {
                        case "moons":
                            rule.Moons = ReadKeyedValues(value, "moon", allowAnyMoon: true, v => ReadInt(v, 0, WeightModifier.MaxWeight, "a whole-number weight"))
                                ?? rule.Moons;
                            break;
                        case "interiors" when !pool.UsesInteriorContext():
                            Error(value, $"the {pool.JsonName()} pool is modified by \"weathers\", not by interior.");
                            break;
                        case "interiors":
                            rule.InteriorModifiers = ReadKeyedValues(value, "interior", allowAnyMoon: false, ReadModifier) ?? rule.InteriorModifiers;
                            break;
                        case "weathers":
                            rule.WeatherModifiers = ReadKeyedValues(value, "weather", allowAnyMoon: false, ReadModifier) ?? rule.WeatherModifiers;
                            break;
                        case "combos":
                            rule.Combos = ReadCombos(pool, value) ?? rule.Combos;
                            break;
                        case "hours":
                            rule.Hours = ReadPoolHours(value);
                            break;
                        case "overrides":
                            rule.HoursOverrides = ReadPoolOverrides(value);
                            break;
                        default:
                            UnknownKey(property);
                            break;
                    }
                }
                if (!rule.SetsWeights && obj["hours"] == null && rule.HoursOverrides.Count == 0)
                {
                    Warning(obj, "this rule sets nothing and has no effect.");
                }
                return rule;
            }

            private WeightModifier? ReadModifier(JToken token)
            {
                var modifier = token.Type == JTokenType.String ? WeightModifier.Parse((string?)token) : null;
                if (modifier == null)
                {
                    Error(token, $"expected a modifier \"=n\", \"+n\" (n a whole number) or \"xn\" (n a decimal number such as x1.5), n up to {WeightModifier.MaxWeight}.");
                }
                return modifier;
            }

            /// <summary>
            /// Combo keys: "moon|weather" in every pool; in the inside pool also "moon|interior" and
            /// "moon|interior|weather". A two-part key of the inside pool is looked up as both (keys of an interior and
            /// of a weather never collide).
            /// </summary>
            private IReadOnlyDictionary<string, int>? ReadCombos(Pool pool, JToken token)
            {
                if (!(token is JObject obj))
                {
                    Error(token, "\"combos\" must be an object.");
                    return null;
                }
                var result = new Dictionary<string, int>(ContentKeys.Comparer);
                foreach (var property in obj.Properties())
                {
                    var key = pool.UsesInteriorContext()
                        ? ReadComboKey(property, 2, 3, "\"moon|interior\", \"moon|weather\" or \"moon|interior|weather\"")
                        : ReadComboKey(property, 2, 2, "\"moon|weather\"");
                    if (key == null)
                    {
                        continue;
                    }
                    var weight = ReadInt(property.Value, 0, WeightModifier.MaxWeight, "a whole-number weight");
                    if (weight == null)
                    {
                        continue;
                    }
                    if (!result.ContainsKey(key))
                    {
                        result[key] = weight.Value;
                    }
                    else
                    {
                        Error(property.Value, $"another combo already stands for \"{key}\" (keys ignore case and go through aliases).");
                    }
                }
                return result;
            }

            /// <summary>
            /// A key of <paramref name="minParts"/> to <paramref name="maxParts"/> content keys joined by "|", each through
            /// the aliases. Null (and an error) when it has another shape, an empty or padded part, or "*".
            /// </summary>
            private string? ReadComboKey(JProperty property, int minParts, int maxParts, string expected)
            {
                var parts = property.Name.Split(ContentKeys.ComboSeparator);
                if (parts.Length < minParts || parts.Length > maxParts || parts.Any(p => p.Trim().Length == 0 || p.Trim() != p || p == ContentKeys.AnyMoon))
                {
                    Error(property.Value, $"the key must be {expected}, keys without \"*\".");
                    return null;
                }
                return string.Join(ContentKeys.ComboSeparator.ToString(), parts.Select(p => Aliases.Resolve(aliases, p)));
            }

            private IReadOnlyDictionary<Pool, T> ReadPools<T>(JToken token, Func<Pool, JObject, T> read)
            {
                var result = new Dictionary<Pool, T>();
                if (!(token is JObject obj))
                {
                    Error(token, "\"pools\" must be an object.");
                    return result;
                }
                foreach (var property in obj.Properties())
                {
                    if (!Core.Pools.TryParse(property.Name, out var pool))
                    {
                        Error(property.Value, $"unknown pool \"{property.Name}\", expected inside, outside, daytime or weeds.");
                    }
                    else if (property.Value is JObject poolObj)
                    {
                        result[pool] = read(pool, poolObj);
                    }
                    else
                    {
                        Error(property.Value, $"\"{property.Name}\" must be an object.");
                    }
                }
                return result;
            }

            /// <summary>Reads an object keyed by content keys (moons, enemies) whose values are objects.</summary>
            private IReadOnlyDictionary<string, T> ReadKeyedObject<T>(JToken token, string what, Func<JObject, T> read)
            {
                var result = new Dictionary<string, T>(ContentKeys.Comparer);
                if (!(token is JObject obj))
                {
                    Error(token, $"expected an object of {what} key to settings.");
                    return result;
                }
                foreach (var property in obj.Properties())
                {
                    if (!CheckKey(property, allowAnyMoon: false))
                    {
                        continue;
                    }
                    if (!(property.Value is JObject valueObj))
                    {
                        Error(property.Value, $"the settings of a {what} must be an object.");
                        continue;
                    }
                    var value = read(valueObj);
                    AddKeyed(result, property, value);
                }
                return result;
            }

            /// <summary>Reads an object keyed by content keys whose values are scalars. Null when the token is not an object.</summary>
            private IReadOnlyDictionary<string, T>? ReadKeyedValues<T>(JToken token, string what, bool allowAnyMoon, Func<JToken, T?> read)
                where T : struct
            {
                if (!(token is JObject obj))
                {
                    Error(token, $"expected an object of {what} key to value.");
                    return null;
                }
                var result = new Dictionary<string, T>(ContentKeys.Comparer);
                foreach (var property in obj.Properties())
                {
                    if (!CheckKey(property, allowAnyMoon))
                    {
                        continue;
                    }
                    var value = read(property.Value);
                    if (value != null)
                    {
                        AddKeyed(result, property, value.Value);
                    }
                }
                return result;
            }

            private void AddKeyed<T>(Dictionary<string, T> result, JProperty property, T value)
            {
                var key = property.Name == ContentKeys.AnyMoon ? property.Name : Aliases.Resolve(aliases, property.Name);
                if (result.ContainsKey(key))
                {
                    Error(property.Value, $"another key already stands for \"{key}\" (keys ignore case and go through aliases).");
                    return;
                }
                result[key] = value;
            }

            private bool CheckKey(JProperty property, bool allowAnyMoon)
            {
                var name = property.Name;
                if (name.Trim().Length == 0 || name.Trim() != name)
                {
                    Error(property.Value, $"\"{name}\" is not a valid key: empty or surrounded by spaces.");
                    return false;
                }
                if (name == ContentKeys.AnyMoon && !allowAnyMoon)
                {
                    Error(property.Value, "\"*\" is only allowed in an enemy's \"moons\".");
                    return false;
                }
                if (name.IndexOf(ContentKeys.ComboSeparator) >= 0)
                {
                    Error(property.Value, $"\"{name}\": \"|\" is only allowed in \"combos\" and \"overrides\" keys.");
                    return false;
                }
                return true;
            }

            private int? ReadInt(JToken token, int min, int max, string expected)
            {
                if (token.Type == JTokenType.Integer && token is JValue { Value: long value } && value >= min && value <= max)
                {
                    return (int)value;
                }
                Error(token, $"expected {expected} from {min} to {max}.");
                return null;
            }

            private decimal? ReadNumber(JToken token, decimal min, decimal max, string expected)
            {
                if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                {
                    try
                    {
                        var value = token.Value<decimal>();
                        if (value >= min && value <= max)
                        {
                            return value;
                        }
                    }
                    catch (Exception e) when (e is OverflowException || e is InvalidCastException)
                    {
                        // Reported below like any other out-of-range value.
                    }
                }
                Error(token, $"expected {expected}.");
                return null;
            }

            /// <summary>An exclusive pool that no enemy can fill on its moon spawns nothing all day.</summary>
            private void WarnAboutEmptyExclusivePools(SpawnConfig config, JObject root)
            {
                foreach (var moon in config.Moons)
                {
                    var moonToken = Keyed(root["moons"], moon.Key);
                    WarnAboutEmptyExclusivePools(config, moon.Key, null, moon.Value, moonToken ?? root);
                    foreach (var weather in moon.Value.Weathers)
                    {
                        WarnAboutEmptyExclusivePools(config, moon.Key, weather.Key, weather.Value, Keyed(moonToken?["weathers"], weather.Key) ?? moonToken ?? root);
                    }
                }
            }

            /// <param name="weather">The weather of a weather block, or null for the moon's own settings.</param>
            private void WarnAboutEmptyExclusivePools(SpawnConfig config, string moon, string? weather, MoonConfig settings, JToken token)
            {
                foreach (var pool in settings.Pools.Where(p => p.Value.Exclusive == true))
                {
                    if (!config.Enemies.Values.Any(e => CanFill(e.Pool(pool.Key), pool.Key, moon, weather)))
                    {
                        Warning(token.SelectToken("pools." + pool.Key.JsonName()) ?? token, "exclusive pool with no enemy weighted above 0 on this moon: nothing will spawn in it.");
                    }
                }
            }

            /// <summary>The value of the property of <paramref name="parent"/> whose key stands for <paramref name="key"/>.</summary>
            private JToken? Keyed(JToken? parent, string key) =>
                (parent as JObject)?.Properties().FirstOrDefault(p => ContentKeys.Comparer.Equals(Aliases.Resolve(aliases, p.Name), key))?.Value;

            /// <param name="weather">A weather block's weather: only the combos and weather modifiers that can match it count. Null: any.</param>
            private static bool CanFill(EnemyPoolRule? rule, Pool pool, string moon, string? weather)
            {
                if (rule == null)
                {
                    return false;
                }
                return (rule.Moons.TryGetValue(moon, out var w) && w > 0)
                    || (!rule.Moons.ContainsKey(moon) && rule.Moons.TryGetValue(ContentKeys.AnyMoon, out w) && w > 0)
                    || rule.Combos.Any(c => c.Value > 0 && ComboCanMatch(c.Key, pool, moon, weather))
                    || rule.InteriorModifiers.Values
                        .Concat(rule.WeatherModifiers.Where(m => weather == null || ContentKeys.Comparer.Equals(m.Key, weather)).Select(m => m.Value))
                        .Any(m => m.Operation != ModifierOperation.Multiply && m.Value > 0);
            }

            /// <summary>Whether a combo of the moon can match on <paramref name="weather"/>; a two-part inside key may be an interior.</summary>
            private static bool ComboCanMatch(string key, Pool pool, string moon, string? weather)
            {
                var parts = key.Split(ContentKeys.ComboSeparator);
                if (!ContentKeys.Comparer.Equals(parts[0], moon))
                {
                    return false;
                }
                if (weather == null || (parts.Length == 2 && pool.UsesInteriorContext()))
                {
                    return true;
                }
                return ContentKeys.Comparer.Equals(parts[parts.Length - 1], weather);
            }

            private static string? TrimmedString(JToken token) => token.Type == JTokenType.String ? token.Value<string>()?.Trim() : null;

            private void UnknownKey(JProperty property) => Error(property.Value, $"unknown key \"{property.Name}\".");

            private void Error(JToken token, string message) => issues.Add(new ConfigIssue(IssueSeverity.Error, PathOf(token), message));

            private void Warning(JToken token, string message) => issues.Add(new ConfigIssue(IssueSeverity.Warning, PathOf(token), message));

            /// <summary>
            /// JSON path of a token, quoting every key that is not a plain identifier (JToken.Path leaves
            /// "moons.lethal_company:titan" unquoted).
            /// </summary>
            private static string PathOf(JToken token)
            {
                var parts = new List<string>();
                for (var current = token; current.Parent is JContainer parent; current = parent)
                {
                    switch (parent)
                    {
                        case JProperty property:
                            parts.Add(IsIdentifier(property.Name) ? "." + property.Name : "['" + property.Name.Replace("'", "\\'") + "']");
                            break;
                        case JArray array:
                            parts.Add("[" + array.IndexOf(current) + "]");
                            break;
                    }
                }
                parts.Reverse();
                return string.Concat(parts).TrimStart('.');
            }

            private static bool IsIdentifier(string name) =>
                name.Length > 0 && !char.IsDigit(name[0]) && name.All(c => c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'));
        }
    }
}
