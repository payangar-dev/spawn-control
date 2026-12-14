using System;
using HarmonyLib;
using SpawnControl.Landing;

namespace SpawnControl.Patches
{
    /// <summary>When the config is applied to the game and when the game is put back.</summary>
    [HarmonyPatch]
    internal static class LandingPatches
    {
        /// <summary>
        /// Runs on every machine (RoundManager.FinishGeneratingNewLevelClientRpc), after DawnLib's hook has
        /// recomputed its weights for the day and before the lower-priority postfixes of other mods (Type05
        /// reads the inside list in its own Priority.Last postfix).
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), "RefreshEnemiesList")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        private static void AfterRefreshEnemiesList(RoundManager __instance)
        {
            try
            {
                LandingApplier.Apply(__instance);
            }
            catch (Exception e)
            {
                Log.Error("Applying the config at landing failed, the game is put back to its own values: " + e);
                LandingApplier.Restore();
            }
        }

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.FinishGeneratingNewLevelClientRpc))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterFinishGeneratingNewLevel()
        {
            try
            {
                LandingApplier.Reassert();
            }
            catch (Exception e)
            {
                Log.Error("Checking enemy values after landing failed: " + e);
            }
        }

        /// <summary>
        /// End of the day on every machine, once the moon is unloaded (StartOfRound.EndOfGameClientRpc). EndOfGame is a
        /// coroutine: this postfix runs when it starts, after every prefix, including JLL's restore of its own values.
        /// </summary>
        [HarmonyPatch(typeof(StartOfRound), "EndOfGame")]
        [HarmonyPostfix]
        private static void AfterEndOfGame() => Restore();

        /// <summary>Back to the main menu: leaving the lobby or being disconnected in the middle of a day.</summary>
        [HarmonyPatch(typeof(MenuManager), "Start")]
        [HarmonyPostfix]
        private static void AfterMenuStart() => Restore();

        /// <summary>DawnLib freezes its weather registry in Terminal.Start: the content is usually known from here, in the lobby.</summary>
        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterTerminalStart()
        {
            try
            {
                LandingApplier.Prepare();
            }
            catch (Exception e)
            {
                Log.Error("Preparing the config failed: " + e);
            }
        }

        private static void Restore()
        {
            try
            {
                LandingApplier.Restore();
            }
            catch (Exception e)
            {
                Log.Error("Restoring the game values failed: " + e);
            }
        }
    }
}
