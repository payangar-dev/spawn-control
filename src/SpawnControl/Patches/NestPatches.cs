using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SpawnControl.Content;
using SpawnControl.Spawning;
using UnityEngine;

namespace SpawnControl.Patches
{
    /// <summary>
    /// Inside nests of the nest enemies (Old Birds) the config places in the inside pool: placed at landing, woken by an
    /// inside spawn, never by an outside one, and no flight inside. Every hook does nothing on days without such an
    /// enemy (see <see cref="InsideNests"/>).
    /// </summary>
    [HarmonyPatch]
    internal static class NestPatches
    {
        /// <summary>The nest list as it was before the current EnemyAI.Start, and the part of it shown to that call.</summary>
        private static (List<EnemyAINestSpawnObject> all, List<EnemyAINestSpawnObject> shown, List<EnemyAINestSpawnObject> visible, bool inside)? view;

        /// <summary>
        /// Host, at landing. A postfix runs whether the game's prediction ran or SpawnCycleFixes' prefix replaced it
        /// (returning false), so the inside nests follow the outside ones either way.
        /// </summary>
        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.PredictAllOutsideEnemies))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void AfterOutsidePrediction(RoundManager __instance)
        {
            try
            {
                InsideNests.Place(__instance);
            }
            catch (Exception e)
            {
                Log.Error("Placing the inside nests failed: " + e);
            }
        }

        /// <summary>
        /// Every machine. The game makes an enemy with a nest take the first nest of its type in the list, wherever it
        /// is (EnemyAI.Start). For the call, the list only shows that enemy the nests on its side of the building: an
        /// inside spawn takes an inside nest, an outside one an outside nest, and without one it does what the game
        /// does without a nest. First, so that every other patch of Start sees the same list as the game's code.
        /// </summary>
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        private static void BeforeEnemyStart(EnemyAI __instance)
        {
            view = null;
            var type = __instance.enemyType;
            var roundManager = RoundManager.Instance;
            if (!InsideNests.Handles(type) || roundManager == null)
            {
                return;
            }
            InsideNests.MarkStarted(__instance);
            try
            {
                var inside = InsideNests.IsInside(__instance.transform.position);
                var all = roundManager.enemyNestSpawnObjects;
                var shown = all.Where(n => n == null || n.enemyType != type || InsideNests.IsInside(n) == inside).ToList();
                var visible = new List<EnemyAINestSpawnObject>(shown);
                view = (all, shown, visible, inside);
                roundManager.enemyNestSpawnObjects = visible;
            }
            catch (Exception e)
            {
                view = null;
                Log.Error("Choosing the nests an enemy can use failed, the game's list is left as is: " + e);
            }
        }

        /// <summary>
        /// Puts the whole list back, without the nests the call used or dropped. First of the postfixes, so that the
        /// others see the whole list (StarlancerAIFix's, which turns an inside Old Bird's AI to the inside, runs after).
        /// </summary>
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.First)]
        private static void AfterEnemyStart(EnemyAI __instance) => RestoreNests(__instance);

        /// <summary>The same when Start or a postfix threw (EnemyAI.Start catches its own exceptions).</summary>
        [HarmonyPatch(typeof(EnemyAI), nameof(EnemyAI.Start))]
        [HarmonyFinalizer]
        private static void FinallyEnemyStart(EnemyAI __instance) => RestoreNests(__instance);

        private static void RestoreNests(EnemyAI enemy)
        {
            if (view == null)
            {
                return;
            }
            var (all, shown, visible, inside) = view.Value;
            view = null;
            var roundManager = RoundManager.Instance;
            if (roundManager != null && ReferenceEquals(roundManager.enemyNestSpawnObjects, visible))
            {
                roundManager.enemyNestSpawnObjects = all;
            }
            var used = shown.Where(n => !visible.Contains(n)).ToList();
            all.RemoveAll(n => used.Contains(n));
            if (roundManager == null || !roundManager.IsServer || !inside)
            {
                return;
            }
            var type = enemy.enemyType;
            var key = ContentIndex.Get()?.EnemyKey(type) ?? type.enemyName;
            if (used.Any(n => n != null && n.enemyType == type))
            {
                Log.Info($"{key} spawned inside and wakes at an inside nest ({all.Count(n => n != null && n.enemyType == type && InsideNests.IsInside(n))} left).");
            }
            else if (type.requireNestObjectsToSpawn)
            {
                Log.Warning($"{key} spawned inside with no inside nest left: it is removed, as the game removes an Old Bird without a nest.");
            }
        }

        /// <summary>
        /// Host. The Old Bird takes off at the end of a search when nothing is within 60 m above it, then flies
        /// straight through walls and floors (RadMechAI.FinishedCurrentSearchRoutine, its only way into flight). An
        /// inside one keeps walking. The base method is empty, so skipping it only removes the take-off.
        /// </summary>
        [HarmonyPatch(typeof(RadMechAI), nameof(RadMechAI.FinishedCurrentSearchRoutine))]
        [HarmonyPrefix]
        private static bool BeforeRadMechSearchFinished(RadMechAI __instance)
        {
            if (!__instance.IsServer || __instance.isOutside || !InsideNests.Handles(__instance.enemyType))
            {
                return true;
            }
            Log.Debug($"{__instance.gameObject.name} finished a search inside: it stays on the ground.");
            return false;
        }

        // Host. Pulling the apparatus spawns one Old Bird per nest in the scene, at the first outside AI node (LungProp
        // DisconnectFromMachinery); the spawns beyond the outside nests are sent to the inside ones.

        [HarmonyPatch(typeof(LungProp), "DisconnectFromMachinery", MethodType.Enumerator)]
        [HarmonyPrefix]
        private static void BeforeApparatusStep() => InsideNests.BeginApparatusWake();

        [HarmonyPatch(typeof(LungProp), "DisconnectFromMachinery", MethodType.Enumerator)]
        [HarmonyFinalizer]
        private static void AfterApparatusStep() => InsideNests.EndApparatusWake();

        [HarmonyPatch(typeof(RoundManager), nameof(RoundManager.SpawnEnemyGameObject))]
        [HarmonyPrefix]
        private static void BeforeSpawnEnemyGameObject(RoundManager __instance, ref Vector3 spawnPosition, EnemyType enemyType)
        {
            if (!InsideNests.Any || enemyType == null || !__instance.IsServer)
            {
                return;
            }
            try
            {
                InsideNests.RedirectApparatusSpawn(__instance, enemyType, ref spawnPosition);
            }
            catch (Exception e)
            {
                Log.Error("Sending an apparatus Old Bird to an inside nest failed: " + e);
            }
        }
    }
}
