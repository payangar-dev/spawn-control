using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LethalLevelLoader;
using SpawnControl.Landing;

namespace SpawnControl.Content
{
    /// <summary>
    /// The only class that touches LethalLevelLoader types. Call it only after checking that LethalLevelLoader is
    /// loaded, so its absence never throws a TypeLoadException.
    /// </summary>
    /// <remarks>
    /// LethalLevelLoader replaces the game's interior draw (its transpiler on RoundManager.GenerateNewLevelClientRpc,
    /// which DawnLib leaves in place: DawnLib only removes LethalLevelLoader's GenerateNewFloor transpiler). The host
    /// lists the candidates with DungeonManager.GetValidExtendedDungeonFlows and sends them to every machine. Its
    /// result is set to the config's table, so LethalLevelLoader ships, logs and simulates (terminal "simulate") the
    /// config's interiors. The draw itself follows the config through <see cref="InteriorSelector"/> either way.
    /// </remarks>
    internal static class LethalLevelLoaderCompat
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(DungeonManager), nameof(DungeonManager.GetValidExtendedDungeonFlows)),
                postfix: new HarmonyMethod(typeof(LethalLevelLoaderCompat), nameof(AfterGetValidExtendedDungeonFlows)));
        }

        /// <summary>
        /// A pure function of the host's config, so it is not limited to the host: a client's "simulate" shows the same table.
        /// Only interiors present in RoundManager.dungeonFlowTypes are listed: LethalLevelLoader looks each one up there.
        /// </summary>
        private static void AfterGetValidExtendedDungeonFlows(ExtendedLevel extendedLevel, ref List<ExtendedDungeonFlowWithRarity> __result)
        {
            try
            {
                var roundManager = RoundManager.Instance;
                if (roundManager == null || extendedLevel == null)
                {
                    return;
                }
                var choices = InteriorSelector.Table(roundManager, extendedLevel.SelectableLevel);
                if (choices == null)
                {
                    return;
                }
                var flows = new List<ExtendedDungeonFlowWithRarity>();
                foreach (var choice in choices)
                {
                    var flow = roundManager.dungeonFlowTypes[choice.Id].dungeonFlow;
                    var extended = PatchedContent.ExtendedDungeonFlows.FirstOrDefault(e => e != null && e.DungeonFlow == flow);
                    if (extended != null)
                    {
                        flows.Add(new ExtendedDungeonFlowWithRarity(extended, choice.Weight));
                    }
                }
                if (flows.Count > 0)
                {
                    __result = flows;
                }
            }
            catch (Exception e)
            {
                Log.Error("Listing the config's interiors for LethalLevelLoader failed: " + e);
            }
        }
    }
}
