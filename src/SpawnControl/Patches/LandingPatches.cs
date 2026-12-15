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
        private static void AfterMenuStart()
        {
            Restore();
            RestoreWeatherLists();
        }

        /// <summary>
        /// Every machine, before WeatherRegistry rebuilds every moon's weather list in its Terminal.Start postfix: it keeps a
        /// vanilla weather it finds in a list, so the moons get their own lists back first. Terminal.Start also runs again
        /// within a lobby (LobbyControl's "lobby load").
        /// </summary>
        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void BeforeTerminalStart() => RestoreWeatherLists();

        /// <summary>
        /// DawnLib freezes its weather registry in a MonoMod hook around Terminal.Start, after every Harmony patch of it:
        /// on the first lobby the content is known only once that hook ran (<see cref="AfterDawnLibWeathersFrozen"/>),
        /// on later lobbies it is known from here.
        /// </summary>
        [HarmonyPatch(typeof(Terminal), "Start")]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterTerminalStart() => PrepareInLobby();

        /// <summary>
        /// First lobby of the process, every machine: DawnLib froze its weather registry (LethalContent.Weathers.OnFreeze),
        /// the last of its registries, so the content is known, still in the lobby.
        /// </summary>
        internal static void AfterDawnLibWeathersFrozen()
        {
            try
            {
                WeatherCandidates.AfterDawnLibWeathersFrozen();
            }
            catch (Exception e)
            {
                Log.Error("Checking the weather keys once DawnLib registered them failed: " + e);
            }
            PrepareInLobby();
        }

        // Not named Prepare: Harmony would run a method of that name as the class's HarmonyPrepare callback.
        private static void PrepareInLobby()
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

        private static void RestoreWeatherLists()
        {
            try
            {
                WeatherCandidates.Restore();
            }
            catch (Exception e)
            {
                Log.Error("Putting the moons' weather lists back failed: " + e);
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
