# Harnais de test en jeu

Plugin BepInEx de test, jamais livré (le paquet Thunderstore ne prend que les sorties de `src/SpawnControl`). Installé à côté de SpawnControl dans un profil, il joue un scénario sans personne au clavier, journalise chaque vérification en `[HARNESS] PASS ...` ou `[HARNESS] FAIL ...`, puis quitte le jeu.

## Ce qu'il fait

1. Attend le menu principal, héberge une partie privée sur la sauvegarde dédiée `SpawnControlHarness` (jamais `LCSaveFile1/2/3` : seul `GameNetworkManager.currentSaveFileName` change, le numéro de sauvegarde choisi reste celui du joueur), refuse toute connexion entrante.
2. Pour chaque journée : route vers la lune du scénario, impose la météo (WeatherRegistry) et la moisissure si le scénario le demande, tire le levier, accélère le temps (`TimeOfDay.globalTimeSpeedMultiplier`), laisse le vaisseau repartir à la fin de la journée (ou tire le levier après `day_timeout_minutes`). Le joueur ne peut pas mourir (`StartOfRound.allowLocalPlayerDeath`).
3. Si `second_lobby_days` > 0 : retour au menu, deuxième lobby sur la même sauvegarde, dans le même processus.
4. Quitte le jeu (`Application.Quit`).

Les vérifications encadrent chaque patch de SpawnControl par un patch juste avant (`HarmonyBefore`) et un juste après (`HarmonyAfter`) : la différence entre les deux est le seul fait de SpawnControl.

| Vérification | Où |
|---|---|
| Sans config : listes, budgets, intervalle, monstre imposé, valeurs des monstres, table des intérieurs, minimums, tirages refusés, poids pendant les vagues inchangés | `RefreshEnemiesList`, `GenerateNewFloor`, méthodes de vague et de tirage |
| Table des intérieurs de la config (triée par clé, poids 0 exclus), intérieur généré dedans, table de la lune remise | `GenerateNewFloor` |
| Budgets, intervalle, poids attendus, pools exclusifs, monstre imposé | après le postfix de `RefreshEnemiesList` |
| Puissance et maximum des monstres | après `FinishGeneratingNewLevelClientRpc` (après JLL et la réaffirmation de SpawnControl) |
| Tirages par vague (max strict ; min sauf vague arrêtée par un tirage vide, plus de bouches ou budget atteint), champ minimum relevé | méthodes de vague |
| Plages horaires : poids à 0 hors plage pendant le tirage, inchangé dans la plage | tirage intérieur (heure d'ouverture de la bouche), vagues du dehors |
| Budget moisissure : décalage de `currentWeedEnemyPower` de 4 - budget pendant le tirage | `SpawnRandomWeedEnemy` |
| Maximum de monstres dans la journée | `EnemyAI.Start` |
| Maximum par jour d'un pool : aucun tirage autorisé une fois le pool à son maximum, compté en individus (bouches occupées à l'intérieur, `SpawnedEnemies` dehors) | méthodes de tirage |
| Fin de journée : tout ce que SpawnControl a changé revient à la valeur du jeu | postfix de `EndOfGame` |
| Pas de dérive : les valeurs du jeu à chaque atterrissage sont celles du premier ; second lobby : tous les monstres du premier lobby (LethalLib compris) sont encore listés | atterrissages suivants |
| Aucune erreur ni exception de SpawnControl | journal BepInEx |

Le multijoueur (client) n'est pas couvert : un seul processus, un seul joueur.

## Lancer un scénario

```sh
tests/InGameHarness/run-scenario.sh tests/InGameHarness/scenarios/b-rules ["nom du profil"]
```

Le script compile le mod et le harnais, vérifie que le jeu est fermé, **ajoute seulement** des fichiers au profil (dossiers `payangar-SpawnControl` et `payangar-SpawnControlHarness`, `payangar.spawncontrol.cfg` avec les logs détaillés, `spawn-control.json` du scénario) et refuse de tourner si l'un existe déjà. Il lance le jeu par Steam avec Doorstop pointé sur le profil, tue le jeu si le journal n'avance plus pendant 10 minutes, copie le journal dans `runs/`, puis retire tout ce qu'il a ajouté, ainsi que le relevé écrit par le mod et les fichiers de la sauvegarde `SpawnControlHarness`. Chaque chemin ajouté ou retiré est noté dans `runs/paths.txt`.

Un scénario est un dossier : `scenario.json` (voir `Scenario.cs`) et, s'il y a lieu, la config `spawn-control.json` à tester. Les clés attendues dépendent des mods du profil : le relevé `spawn-control.discovery.json` les liste.
