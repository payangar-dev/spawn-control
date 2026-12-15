using System.Collections.Generic;

namespace SpawnControl.Core
{
    // The parsed config. Every setting the JSON leaves out is null (or absent from its dictionary),
    // which means "keep what the game and the other mods computed". Content keys are already
    // resolved through the aliases and compared with ContentKeys.Comparer.

    public sealed class SpawnConfig
    {
        public const string Schema = "spawn-control";
        public const int SchemaVersion = 1;

        /// <summary>A config that changes nothing.</summary>
        public static SpawnConfig Neutral => new SpawnConfig();

        /// <summary>Name of the spawn mode (see <see cref="SpawnModes"/>).</summary>
        public string Mode { get; internal set; } = VanillaSpawnMode.ModeName;

        /// <summary>Config key to the key it stands for, as written in "aliases".</summary>
        public IReadOnlyDictionary<string, string> Aliases { get; internal set; } = new Dictionary<string, string>(ContentKeys.Comparer);

        public IReadOnlyDictionary<string, MoonConfig> Moons { get; internal set; } = new Dictionary<string, MoonConfig>(ContentKeys.Comparer);

        public IReadOnlyDictionary<string, EnemyConfig> Enemies { get; internal set; } = new Dictionary<string, EnemyConfig>(ContentKeys.Comparer);

        public MoonConfig? Moon(string moon) => Moons.TryGetValue(moon, out var config) ? config : null;

        public EnemyConfig? Enemy(string enemy) => Enemies.TryGetValue(enemy, out var config) ? config : null;
    }

    /// <summary>
    /// Settings of a moon, or of a moon on one weather (an entry of <see cref="Weathers"/>). A weather block overrides
    /// its moon field by field; see <see cref="MoonResolver"/>.
    /// </summary>
    public sealed class MoonConfig
    {
        /// <summary>Interior key to weight. Null keeps the game's interiors; otherwise only the listed ones can appear. Always null in a weather block.</summary>
        public IReadOnlyDictionary<string, int>? Interiors { get; internal set; }

        /// <summary>
        /// Weather keys the moon can draw, besides clear weather, which stays possible (and is never listed here). Null
        /// keeps the game's list; empty: clear weather only. Always null in a weather block. See <see cref="WeatherListPlanner"/>.
        /// </summary>
        public IReadOnlyList<string>? WeatherCandidates { get; internal set; }

        /// <summary>Whole game hours between two spawn waves. Null keeps the game's interval.</summary>
        public int? WaveIntervalHours { get; internal set; }

        /// <summary>The moon's forced enemy (the game's specialEnemyRarity). Null keeps the game's.</summary>
        public ForcedEnemySetting? ForcedEnemy { get; internal set; }

        /// <summary>Per-pool settings; a pool absent here keeps the game's settings.</summary>
        public IReadOnlyDictionary<Pool, PoolSettings> Pools { get; internal set; } = new Dictionary<Pool, PoolSettings>();

        public PoolSettings? Pool(Pool pool) => Pools.TryGetValue(pool, out var settings) ? settings : null;

        /// <summary>Weather key to the settings that apply on that weather. Always empty in a weather block.</summary>
        public IReadOnlyDictionary<string, MoonConfig> Weathers { get; internal set; } = new Dictionary<string, MoonConfig>(ContentKeys.Comparer);

        public MoonConfig? Weather(string weather) => Weathers.TryGetValue(weather, out var config) ? config : null;
    }

    /// <summary>Settings of one pool on one moon.</summary>
    public sealed class PoolSettings
    {
        /// <summary>Power budget of the pool for the day. Null keeps the game's.</summary>
        public int? Power { get; internal set; }

        /// <summary>Minimum and maximum spawn draws per wave. Null keeps the game's behavior.</summary>
        public PerWave? PerWave { get; internal set; }

        /// <summary>
        /// Spawns of the pool in the day, counted in individuals (each member of a group counts). Null: no limit.
        /// </summary>
        public int? MaxPerDay { get; internal set; }

        /// <summary>When true, only the enemies the config gives a weight on this moon can spawn in this pool. Null keeps false, or the moon's value in a weather block.</summary>
        public bool? Exclusive { get; internal set; }

        /// <summary>
        /// Clock window of every enemy drawn from this pool on the moon. Null: not set here (the moon's value in a
        /// weather block, else no pool window). See <see cref="EnemyResolver.Hours(SpawnConfig, EnemyConfig?, Pool, string, string?, string?)"/>.
        /// </summary>
        public HoursSetting? Hours { get; internal set; }
    }

    public readonly struct PerWave
    {
        public PerWave(int min, int max)
        {
            Min = min;
            Max = max;
        }

        public int Min { get; }

        public int Max { get; }

        public override string ToString() => $"[{Min}, {Max}]";
    }

    public sealed class ForcedEnemySetting
    {
        /// <summary>The setting written as null in the config: the moon has no forced enemy.</summary>
        public static readonly ForcedEnemySetting None = new ForcedEnemySetting(null, 0f);

        public ForcedEnemySetting(string? enemy, float chance)
        {
            Enemy = enemy;
            Chance = chance;
        }

        /// <summary>Enemy key, or null when the config removes the moon's forced enemy.</summary>
        public string? Enemy { get; }

        /// <summary>
        /// Share of each inside draw the enemy gets in place of its own weight, from 0 to 1 (1: every draw, and at
        /// least one draw per wave). The game applies it only while the enemy has an inside weight above 0
        /// (RoundManager.AssignRandomEnemyToVent); at 0 the enemy keeps its own weight.
        /// </summary>
        public float Chance { get; }
    }

    public sealed class EnemyConfig
    {
        /// <summary>Power the enemy costs. Null keeps the game's.</summary>
        public float? Power { get; internal set; }

        /// <summary>How many of this enemy can spawn in a day. Null keeps the game's.</summary>
        public int? MaxPerDay { get; internal set; }

        /// <summary>Clock window outside of which the enemy is not drawn. Null: any time.</summary>
        public TimeWindow? Hours { get; internal set; }

        /// <summary>Weight rules per pool; a pool absent here keeps the game's weight.</summary>
        public IReadOnlyDictionary<Pool, EnemyPoolRule> Pools { get; internal set; } = new Dictionary<Pool, EnemyPoolRule>();

        public EnemyPoolRule? Pool(Pool pool) => Pools.TryGetValue(pool, out var rule) ? rule : null;

        /// <summary>
        /// "weather", "moon|weather", "moon|interior" or "moon|interior|weather" key (see <see cref="ContentKeys.Combo(string, string)"/>)
        /// to values that replace the base ones, field by field. See <see cref="EnemyResolver"/>.
        /// </summary>
        public IReadOnlyDictionary<string, EnemyOverride> Overrides { get; internal set; } = new Dictionary<string, EnemyOverride>(ContentKeys.Comparer);
    }

    /// <summary>Values of an enemy for one weather, or one moon on one interior, weather or both. Null keeps the less specific value.</summary>
    public sealed class EnemyOverride
    {
        public float? Power { get; internal set; }

        public int? MaxPerDay { get; internal set; }

        public TimeWindow? Hours { get; internal set; }
    }

    /// <summary>Weight rules of one enemy in one pool. See <see cref="WeightResolver"/> for the precedence.</summary>
    public sealed class EnemyPoolRule
    {
        /// <summary>Moon key (or <see cref="ContentKeys.AnyMoon"/>) to base weight.</summary>
        public IReadOnlyDictionary<string, int> Moons { get; internal set; } = new Dictionary<string, int>(ContentKeys.Comparer);

        /// <summary>Interior key to modifier (inside pool only).</summary>
        public IReadOnlyDictionary<string, WeightModifier> InteriorModifiers { get; internal set; } = new Dictionary<string, WeightModifier>(ContentKeys.Comparer);

        /// <summary>Weather key to modifier.</summary>
        public IReadOnlyDictionary<string, WeightModifier> WeatherModifiers { get; internal set; } = new Dictionary<string, WeightModifier>(ContentKeys.Comparer);

        /// <summary>
        /// Combo key to weight; wins over everything else. "moon|weather" in every pool; in the inside pool also
        /// "moon|interior" and "moon|interior|weather".
        /// </summary>
        public IReadOnlyDictionary<string, int> Combos { get; internal set; } = new Dictionary<string, int>(ContentKeys.Comparer);

        /// <summary>Whether the rule has any weight rule; a rule with only hours changes no weight.</summary>
        public bool SetsWeights => Moons.Count > 0 || InteriorModifiers.Count > 0 || WeatherModifiers.Count > 0 || Combos.Count > 0;

        /// <summary>Clock window of the enemy in this pool. Null: the pool sets none, the enemy's own hours apply.</summary>
        public HoursSetting? Hours { get; internal set; }

        /// <summary>
        /// "weather", "moon|weather", "moon|interior" or "moon|interior|weather" key to the clock window of the enemy in
        /// this pool on that day. See
        /// <see cref="EnemyResolver.Hours(SpawnConfig, EnemyConfig?, Pool, string, string?, string?)"/>.
        /// </summary>
        public IReadOnlyDictionary<string, HoursSetting> HoursOverrides { get; internal set; } = new Dictionary<string, HoursSetting>(ContentKeys.Comparer);
    }

    /// <summary>"hours" as written in a pool block (an enemy's or a moon's): a clock window, or null for none (any time).</summary>
    public sealed class HoursSetting
    {
        /// <summary>The setting written as null: no window, even when the enemy has hours of its own.</summary>
        public static readonly HoursSetting AnyTime = new HoursSetting(null);

        public HoursSetting(TimeWindow? window)
        {
            Window = window;
        }

        /// <summary>The window, or null when the enemy may be drawn at any time.</summary>
        public TimeWindow? Window { get; }
    }
}
