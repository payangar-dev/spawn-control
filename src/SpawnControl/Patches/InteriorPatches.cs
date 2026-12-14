using System;
using HarmonyLib;
using SpawnControl.Landing;

namespace SpawnControl.Patches
{
    /// <summary>The day's interior, drawn on every machine (see <see cref="InteriorSelector"/>).</summary>
    [HarmonyPatch]
    internal static class InteriorPatches
    {
        /// <summary>
        /// First of the prefixes, so a mod that forces an interior for an event of its own still can, from the config's
        /// table: Contracted's contracts (BlackoutDungeonFlowPatch) narrow the level's table to the interiors they accept,
        /// then put back the table they found, which the finalizer then replaces with the level's own.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void BeforeGenerateNewFloor(RoundManager __instance, out InteriorSelector.Swap __state)
        {
            __state = null;
            try
            {
                __state = InteriorSelector.Apply(__instance);
            }
            catch (Exception e)
            {
                Log.Error("Choosing the interior failed, the game's choice is kept: " + e);
            }
        }

        /// <summary>
        /// Last of the finalizers, so that a mod putting back the table it found in its own finalizer (Contracted does
        /// when the generation throws) has done so before the level's own table is restored.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.GenerateNewFloor))]
        [HarmonyFinalizer]
        [HarmonyPriority(Priority.Last)]
        private static void AfterGenerateNewFloor(RoundManager __instance, InteriorSelector.Swap __state)
        {
            if (__state == null)
            {
                return;
            }
            try
            {
                InteriorSelector.Restore(__instance, __state);
            }
            catch (Exception e)
            {
                Log.Error("Putting the level's interior table back failed: " + e);
            }
        }
    }
}
