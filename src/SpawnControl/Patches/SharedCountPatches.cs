using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Landing;

namespace SpawnControl.Patches
{
    /// <summary>
    /// Host only. Before a pool's first spawn of the day, does the game's own reset of the daily counts
    /// (RoundManager.firstTimeSpawning*) itself, leaving out the enemies counted across pools today, and clears the
    /// flag so the game does not reset them again. Does nothing on days without such enemies.
    /// </summary>
    [HarmonyPatch]
    internal static class SharedCountPatches
    {
        private static readonly AccessTools.FieldRef<RoundManager, bool> FirstInside =
            AccessTools.FieldRefAccess<RoundManager, bool>("firstTimeSpawningEnemies");
        private static readonly AccessTools.FieldRef<RoundManager, bool> FirstOutside =
            AccessTools.FieldRefAccess<RoundManager, bool>("firstTimeSpawningOutsideEnemies");
        private static readonly AccessTools.FieldRef<RoundManager, bool> FirstDaytime =
            AccessTools.FieldRefAccess<RoundManager, bool>("firstTimeSpawningDaytimeEnemies");
        private static readonly AccessTools.FieldRef<RoundManager, bool> FirstWeeds =
            AccessTools.FieldRefAccess<RoundManager, bool>("firstTimeSpawningWeedEnemies");

        [HarmonyPatch(typeof(RoundManager), "AssignRandomEnemyToVent")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void BeforeInsideDraw(RoundManager __instance) =>
            FirstSpawn(__instance, FirstInside, __instance.currentLevel.Enemies);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomOutsideEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void BeforeOutsideDraw(RoundManager __instance) =>
            FirstSpawn(__instance, FirstOutside, __instance.currentLevel.OutsideEnemies);

        [HarmonyPatch(typeof(RoundManager), "SpawnRandomDaytimeEnemy")]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void BeforeDaytimeDraw(RoundManager __instance) =>
            FirstSpawn(__instance, FirstDaytime, __instance.currentLevel.DaytimeEnemies);

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnRandomWeedEnemy))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void BeforeWeedDraw(RoundManager __instance) =>
            FirstSpawn(__instance, FirstWeeds, __instance.WeedEnemies);

        private static void FirstSpawn(RoundManager roundManager, AccessTools.FieldRef<RoundManager, bool> firstTime, List<SpawnableEnemyWithRarity> list)
        {
            if (!LandingApplier.SharedCounts.HasShared || !firstTime(roundManager) || list == null)
            {
                return;
            }
            // DawnLib skips this reset for the enemies it handles (EnemyRegistrationHandler.StopDawnEnemyResetting).
            var poolEnemies = list.Where(e => e?.enemyType != null).Select(e => e.enemyType);
            foreach (var type in LandingApplier.SharedCounts.ToReset(poolEnemies, t => !ContentIndex.IsDawnHandled(t)))
            {
                type.numberSpawned = 0;
                type.hasSpawnedAtLeastOne = false;
            }
            firstTime(roundManager) = false;
        }
    }
}
