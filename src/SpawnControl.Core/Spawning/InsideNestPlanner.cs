using System;
using System.Collections.Generic;

namespace SpawnControl.Core
{
    /// <summary>How an enemy of the inside list gets its nests, read from its EnemyType.</summary>
    public enum NestRule
    {
        /// <summary>No nest: spawn-control places none for it.</summary>
        None,
        /// <summary>One nest per predicted spawn (useMinEnemyThresholdForNest false, the Old Birds).</summary>
        PerSpawn,
        /// <summary>A single nest once enough of it are predicted (useMinEnemyThresholdForNest, minEnemiesToSpawnNest).</summary>
        Threshold,
    }

    /// <summary>An EnemyType of the inside list, as the inside draw reads it. One per EnemyType object: the game counts per object.</summary>
    public sealed class NestPlanEnemy
    {
        public float Power { get; set; }

        /// <summary>EnemyType.MaxCount.</summary>
        public int MaxCount { get; set; }

        public int Diversity { get; set; }

        public bool SpawningDisabled { get; set; }

        /// <summary>EnemyType.probabilityCurve, evaluated at the normalized time of the day.</summary>
        public Func<float, float> ProbabilityCurve { get; set; } = _ => 1f;

        /// <summary>EnemyType.numberSpawnedFalloff when useNumberSpawnedFalloff is set, else null.</summary>
        public Func<float, float>? NumberFalloff { get; set; }

        /// <summary>Whether the day's interior is the enemy's increasedChanceInterior.</summary>
        public bool InteriorBonus { get; set; }

        public NestRule Nest { get; set; }

        /// <summary>EnemyType.minEnemiesToSpawnNest, read for <see cref="NestRule.Threshold"/>.</summary>
        public int MinForNest { get; set; }
    }

    /// <summary>The day's inside pool and clock, as the inside waves read them.</summary>
    public sealed class InsideNestDay
    {
        /// <summary>TimeOfDay.numberOfHours.</summary>
        public int NumberOfHours { get; set; }

        /// <summary>RoundManager.hourTimeBetweenEnemySpawnBatches (the config's wave_interval_hours when set).</summary>
        public int IntervalHours { get; set; } = 1;

        public float LengthOfHours { get; set; }

        public float TotalTime { get; set; }

        /// <summary>SelectableLevel.enemySpawnChanceThroughoutDay, at the normalized time of the day.</summary>
        public Func<float, float> SpawnChance { get; set; } = _ => 0f;

        /// <summary>SelectableLevel.spawnProbabilityRange.</summary>
        public float ProbabilityRange { get; set; }

        public int DaysUntilDeadline { get; set; }

        public bool Challenge { get; set; }

        /// <summary>RoundManager.minEnemiesToSpawn at landing (the eclipse sets it).</summary>
        public int GameMinimum { get; set; }

        /// <summary>The inside pool's per_wave, or null.</summary>
        public PerWave? PerWave { get; set; }

        /// <summary>The inside pool's max_per_day, or null.</summary>
        public int? MaxPerDay { get; set; }

        /// <summary>RoundManager.currentMaxInsidePower.</summary>
        public float Budget { get; set; }

        /// <summary>RoundManager.currentMaxInsideDiversityLevel.</summary>
        public int DiversityBudget { get; set; }

        /// <summary>Vents of the interior: a wave draws at most one enemy per vent.</summary>
        public int Vents { get; set; }

        /// <summary>Index of the rushed entry in the list, or -1.</summary>
        public int RushIndex { get; set; } = -1;

        /// <summary>RoundManager.increasedInsideEnemySpawnRateIndex (challenge moons): the entry drawn at 100, or -1.</summary>
        public int BoostIndex { get; set; } = -1;
    }

    /// <summary>
    /// How many nests each nest enemy of the inside pool gets, decided at landing the way the game decides the outside
    /// nests (RoundManager.PredictAllOutsideEnemies): the day's inside waves are played ahead once, without deaths,
    /// and every predicted spawn of a nest enemy plans its nest.
    /// </summary>
    /// <remarks>
    /// The waves and draws follow RoundManager.PlotOutEnemiesForNextHour and AssignRandomEnemyToVent: draws per wave
    /// from the moon's curve, the deadline and the minimum, at most one per vent, enemy rush and challenge-moon boost, eligibility by power,
    /// diversity, daily maximum and spawningDisabled, weights by the entry's weight, the enemy's time curve, its
    /// falloff and its interior bonus. spawn-control's per_wave and max_per_day of the inside pool apply. Not played:
    /// deaths and their refunds, the forced enemy, the clock windows, the end-of-quota minimum, SpawnCycleFixes'
    /// wave times. Like the game's own prediction, it can plan more nests than the day will wake.
    /// </remarks>
    public static class InsideNestPlanner
    {
        /// <param name="entries">The inside list in order: each entry's enemy and weight. Entries of the same enemy share its counts.</param>
        /// <returns>Nests per enemy with a nest rule; enemies without nests are absent.</returns>
        public static IReadOnlyDictionary<NestPlanEnemy, int> Plan(InsideNestDay day, IReadOnlyList<(NestPlanEnemy enemy, int weight)> entries, Random random)
        {
            var nests = new Dictionary<NestPlanEnemy, int>();
            var spawned = new Dictionary<NestPlanEnemy, int>();
            foreach (var (enemy, _) in entries)
            {
                spawned[enemy] = 0;
            }
            if (day.Vents <= 0 || day.TotalTime <= 0f || day.IntervalHours <= 0)
            {
                return nests;
            }
            var power = 0f;
            var diversity = 0;
            var total = 0;
            var probabilities = new int[entries.Count];
            for (var hour = 0; hour < day.NumberOfHours; hour += day.IntervalHours)
            {
                if (power >= day.Budget)
                {
                    break;
                }
                var time = day.LengthOfHours * hour / day.TotalTime;
                var draws = DrawsThisWave(day, time, random);
                for (var draw = 0; draw < draws; draw++)
                {
                    if (day.MaxPerDay is int max && total >= max)
                    {
                        return nests;
                    }
                    var sum = 0;
                    for (var i = 0; i < entries.Count; i++)
                    {
                        var (enemy, weight) = entries[i];
                        probabilities[i] = CannotSpawn(enemy, spawned[enemy], power, diversity, day) ? 0 : Probability(enemy, weight, spawned[enemy], i, time, day);
                        sum += probabilities[i];
                    }
                    if (sum <= 0)
                    {
                        break;
                    }
                    var picked = entries[WeightedIndex(probabilities, sum, random)].enemy;
                    if (spawned[picked] == 0)
                    {
                        diversity += picked.Diversity;
                    }
                    power += picked.Power;
                    spawned[picked]++;
                    total++;
                    PlanNest(picked, spawned[picked], nests);
                }
            }
            return nests;
        }

        /// <summary>RoundManager.PlotOutEnemiesForNextHour: the number of draws of a wave, with the config's per_wave.</summary>
        private static int DrawsThisWave(InsideNestDay day, float time, Random random)
        {
            var chance = day.SpawnChance(time) - 1f + (day.Challenge ? 1f : 0f);
            var low = chance + Math.Abs(day.DaysUntilDeadline - 3) / 1.6f - day.ProbabilityRange;
            var high = chance + day.ProbabilityRange;
            var minimum = day.PerWave is PerWave limits ? Math.Max(day.GameMinimum, limits.Min) : day.GameMinimum;
            var value = low + (high - low) * (float)random.NextDouble();
            var draws = (int)Math.Round(Math.Min(Math.Max(value, minimum), 20f), MidpointRounding.ToEven);
            if (day.RushIndex >= 0)
            {
                draws += 2;
            }
            draws = Math.Min(Math.Max(draws, 0), day.Vents);
            return day.PerWave is PerWave perWave ? Math.Min(draws, perWave.Max) : draws;
        }

        /// <summary>RoundManager.InsideEnemyCannotBeSpawned, with a single power counter: no deaths are played.</summary>
        private static bool CannotSpawn(NestPlanEnemy enemy, int spawned, float power, int diversity, InsideNestDay day) =>
            (spawned == 0 && enemy.Diversity > day.DiversityBudget - diversity)
            || enemy.SpawningDisabled
            || enemy.Power > day.Budget - power
            || spawned >= enemy.MaxCount;

        /// <summary>The weight RoundManager.AssignRandomEnemyToVent gives the entry.</summary>
        private static int Probability(NestPlanEnemy enemy, int weight, int spawned, int index, float time, InsideNestDay day)
        {
            int probability;
            if (day.RushIndex == index || day.BoostIndex == index)
            {
                probability = 100;
            }
            else if (enemy.NumberFalloff != null)
            {
                probability = (int)(weight * (enemy.ProbabilityCurve(time) * enemy.NumberFalloff(Math.Min(Math.Max(spawned / 10f, 0f), 1f))));
            }
            else
            {
                probability = (int)(weight * enemy.ProbabilityCurve(time));
            }
            if (enemy.InteriorBonus)
            {
                probability = (int)Math.Min(probability * 1.5f, probability + 50);
            }
            if (day.RushIndex >= 0 && day.RushIndex != index)
            {
                probability = (int)Math.Round(probability * 0.075f, MidpointRounding.ToEven);
            }
            return Math.Max(probability, 0);
        }

        /// <summary>RoundManager.PredictAllOutsideEnemies' nest decision after a predicted spawn.</summary>
        private static void PlanNest(NestPlanEnemy enemy, int spawned, Dictionary<NestPlanEnemy, int> nests)
        {
            nests.TryGetValue(enemy, out var count);
            if (enemy.Nest == NestRule.PerSpawn || (enemy.Nest == NestRule.Threshold && count < 1 && spawned >= enemy.MinForNest))
            {
                nests[enemy] = count + 1;
            }
        }

        private static int WeightedIndex(int[] probabilities, int sum, Random random)
        {
            var roll = random.Next(sum);
            for (var i = 0; i < probabilities.Length; i++)
            {
                roll -= probabilities[i];
                if (roll < 0)
                {
                    return i;
                }
            }
            return probabilities.Length - 1;
        }
    }
}
