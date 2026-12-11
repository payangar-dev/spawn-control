using System;
using System.Collections.Generic;
using System.Linq;
using SpawnControl.Content;
using SpawnControl.Core;

namespace SpawnControl.Landing
{
    /// <summary>
    /// Makes the game draw the day's interior from the config's table.
    /// </summary>
    /// <remarks>
    /// Every machine draws the interior itself in RoundManager.GenerateNewFloor, a weighted draw over
    /// currentLevel.dungeonFlowTypes with the seeded LevelRandom. The table is swapped in for that call only, on
    /// every machine, from the host's config and sorted by key, so every machine draws the same interior.
    /// With LethalLevelLoader the host picks the candidates and sends them to every machine, which then call
    /// GenerateNewFloor with them in place (LethalLevelLoaderNetworkManager.SetRandomExtendedDungeonFlowClientRpc);
    /// DawnLib then rewrites the weights of its own interiors in its GenerateNewFloor hook, around the Harmony
    /// patches (DungeonRegistrationHandler.UpdateDungeonWeightOnLevel). Swapping the table in GenerateNewFloor
    /// itself is what makes the draw follow the config whichever of these runs.
    /// </remarks>
    internal static class InteriorSelector
    {
        /// <summary>One interior of the table: its key, its index in RoundManager.dungeonFlowTypes, its weight.</summary>
        internal readonly struct Choice
        {
            public Choice(string key, int id, int weight)
            {
                Key = key;
                Id = id;
                Weight = weight;
            }

            public string Key { get; }

            public int Id { get; }

            public int Weight { get; }
        }

        /// <summary>The level's own table, put back after the draw, and the one the draw used.</summary>
        internal sealed class Swap
        {
            public Swap(string moon, IntWithRarity[] original, IntWithRarity[] applied, IReadOnlyList<Choice> choices)
            {
                Moon = moon;
                Original = original;
                Applied = applied;
                Choices = choices;
            }

            public string Moon { get; }

            public IntWithRarity[] Original { get; }

            public IntWithRarity[] Applied { get; }

            public IReadOnlyList<Choice> Choices { get; }
        }

        /// <summary>
        /// The config's installed interiors for <paramref name="level"/>, sorted by key. Null keeps the game's choice:
        /// no table for the moon, the challenge moon, or no configured interior installed.
        /// </summary>
        public static IReadOnlyList<Choice> Table(RoundManager roundManager, SelectableLevel level)
        {
            if (StartOfRound.Instance != null && StartOfRound.Instance.isChallengeFile)
            {
                return null;
            }
            var moon = ContentIndex.MoonKey(level);
            var table = moon != null ? MoonResolver.Interiors(ConfigStore.Current, moon) : null;
            if (table == null)
            {
                return null;
            }
            var index = ContentIndex.Get();
            if (index == null)
            {
                return null;
            }
            var choices = new List<Choice>();
            foreach (var entry in table)
            {
                var flow = index.InteriorFlow(entry.Key);
                var id = flow == null ? -1 : Array.FindIndex(roundManager.dungeonFlowTypes, t => t != null && t.dungeonFlow == flow);
                if (id >= 0)
                {
                    choices.Add(new Choice(entry.Key, id, entry.Value));
                }
            }
            return choices.Count > 0 ? choices : null;
        }

        /// <summary>Called before GenerateNewFloor on every machine. Returns what to put back afterwards, or null when nothing changed.</summary>
        public static Swap Apply(RoundManager roundManager)
        {
            var level = roundManager.currentLevel;
            var choices = Table(roundManager, level);
            if (choices == null)
            {
                ReportUnusedTable(level);
                return null;
            }
            var original = level.dungeonFlowTypes;
            var applied = choices
                .Select(c => new IntWithRarity(c.Id, c.Weight, original?.FirstOrDefault(d => d != null && d.id == c.Id)?.overrideLevelAmbience))
                .ToArray();
            var moon = ContentIndex.MoonKey(level);
            level.dungeonFlowTypes = applied;
            Log.Info($"Interior on {moon} drawn from: {string.Join(", ", choices.Select(c => $"{c.Key} {c.Weight}"))}.");
            return new Swap(moon, original, applied, choices);
        }

        /// <summary>Called after GenerateNewFloor: puts the level's table back and checks what was drawn.</summary>
        public static void Restore(RoundManager roundManager, Swap swap)
        {
            var level = roundManager.currentLevel;
            if (ReferenceEquals(level.dungeonFlowTypes, swap.Applied))
            {
                level.dungeonFlowTypes = swap.Original;
            }
            for (var i = 0; i < swap.Applied.Length; i++)
            {
                if (swap.Applied[i].rarity != swap.Choices[i].Weight)
                {
                    Log.Warning($"Interior on {swap.Moon}: another mod changed the weight of {swap.Choices[i].Key} to {swap.Applied[i].rarity} after SpawnControl set it.");
                }
            }
            var drawn = ContentIndex.InteriorKey(LandingApplier.CurrentFlow(roundManager));
            if (drawn == null || !swap.Choices.Any(c => ContentKeys.Comparer.Equals(c.Key, drawn)))
            {
                Log.Info($"Interior on {swap.Moon}: {drawn ?? "an interior without DawnLib key"} was generated, which the config does not list there: another mod chose it.");
                return;
            }
            Log.Debug($"Interior on {swap.Moon}: {drawn}.");
        }

        private static void ReportUnusedTable(SelectableLevel level)
        {
            var moon = ContentIndex.MoonKey(level);
            if (moon == null || MoonResolver.Interiors(ConfigStore.Current, moon) == null || (StartOfRound.Instance != null && StartOfRound.Instance.isChallengeFile))
            {
                return;
            }
            Log.Warning(ContentIndex.Get() == null
                ? $"Interior on {moon}: DawnLib's registries are not frozen yet, the game's choice is kept."
                : $"Interior on {moon}: none of the interiors the config lists is installed, the game's choice is kept.");
        }
    }
}
