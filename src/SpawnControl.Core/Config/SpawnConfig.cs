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

    public sealed class MoonConfig
    {
        /// <summary>Interior key to weight. Null keeps the game's interiors; otherwise only the listed ones can appear.</summary>
        public IReadOnlyDictionary<string, int>? Interiors { get; internal set; }

        /// <summary>Whole game hours between two spawn waves. Null keeps the game's interval.</summary>
        public int? WaveIntervalHours { get; internal set; }

        /// <summary>The moon's forced enemy (the game's specialEnemyRarity). Null keeps the game's.</summary>
        public ForcedEnemySetting? ForcedEnemy { get; internal set; }

        /// <summary>Per-pool settings; a pool absent here keeps the game's settings.</summary>
        public IReadOnlyDictionary<Pool, PoolSettings> Pools { get; internal set; } = new Dictionary<Pool, PoolSettings>();

        public PoolSettings? Pool(Pool pool) => Pools.TryGetValue(pool, out var settings) ? settings : null;
    }

    /// <summary>Settings of one pool on one moon.</summary>
    public sealed class PoolSettings
    {
        /// <summary>Power budget of the pool for the day. Null keeps the game's.</summary>
        public int? Power { get; internal set; }

        /// <summary>Minimum and maximum spawn draws per wave. Null keeps the game's behavior.</summary>
        public PerWave? PerWave { get; internal set; }

        /// <summary>When true, only the enemies the config gives a weight on this moon can spawn in this pool.</summary>
        public bool Exclusive { get; internal set; }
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
    }

    /// <summary>Weight rules of one enemy in one pool. See <see cref="WeightResolver"/> for the precedence.</summary>
    public sealed class EnemyPoolRule
    {
        /// <summary>Moon key (or <see cref="ContentKeys.AnyMoon"/>) to base weight.</summary>
        public IReadOnlyDictionary<string, int> Moons { get; internal set; } = new Dictionary<string, int>(ContentKeys.Comparer);

        /// <summary>Interior key (inside pool) or weather key (outside pools) to modifier.</summary>
        public IReadOnlyDictionary<string, WeightModifier> Modifiers { get; internal set; } = new Dictionary<string, WeightModifier>(ContentKeys.Comparer);

        /// <summary><see cref="ContentKeys.Combo"/> key to weight; wins over everything else.</summary>
        public IReadOnlyDictionary<string, int> Combos { get; internal set; } = new Dictionary<string, int>(ContentKeys.Comparer);
    }
}
