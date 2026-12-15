# spawn-control : conception v1

Mod BepInEx pour Lethal Company v81. Il remplace les règles de spawn des monstres, le choix des intérieurs et les météos possibles de chaque lune par une seule config, quel que soit le système qui a enregistré le contenu : vanilla, LethalLevelLoader, LethalLib, DawnLib, ou les configs propres à chaque mod.

État au 11 décembre 2026 : **v1 implémentée** (branche `v1`), conforme à cette conception, couverte par les tests unitaires de `SpawnControl.Core` et par un harnais qui joue des parties sans personne au clavier, en hôte seul (`tests/InGameHarness/`, résultats dans `RESULTS.md`). Le paquet Thunderstore se construit en Release dans `artifacts/` ; rien n'est publié. Le multijoueur n'a pas été observé chez un client (voir « Reste à vérifier »). Ajout du 12 décembre 2026 : réglages selon la météo du jour et maximum par jour des pools, couverts par les tests unitaires et vérifiés en jeu par le scénario `b-rules` (bloc météo d'une météo moddée, surcharges d'un monstre, maximum par jour du pool intérieur). Ajout du 13 décembre 2026 : Old Birds à l'intérieur, couverts par les tests unitaires et vérifiés en jeu chez l'hôte par le scénario `d-oldbirds-inside` (nid intérieur posé, Old Bird réveillé dessus, resté à l'intérieur et au sol ; sur Grand Armory, la place manque souvent pour le nid). Ajout du 13 décembre 2026 : plages horaires par pool, d'un monstre puis d'une lune, couvertes par les tests unitaires ; le scénario `b-rules` contient une plage dans le pool d'un monstre, pas encore rejouée en jeu. Ajout du 13 décembre 2026 : réglages d'un monstre par intérieur (version 1.2.0), couverts par les tests unitaires seulement. Ajout du 15 décembre 2026 (version 1.3.0) : météos candidates par lune, WeatherRegistry devenu obligatoire, relevé écrit dans le lobby par l'hôte seul ; couverts par les tests unitaires et vérifiés en jeu chez l'hôte par le scénario `e-weather-candidates` (Dust Clouds ajoutée à Offense, tirée au deuxième lobby).

## Décisions

- **Par défaut, le mod ne change rien.** Installé avec sa config par défaut, le jeu se comporte exactement comme sans lui : une valeur absente de la config garde ce que le jeu et les autres mods ont calculé. Le mod ne livre aucun réglage propre à un modpack ; chaque modpack ou joueur écrit les siens.
- La config de l'hôte fait foi. Tous les joueurs ont le mod et la même config ; le mod le vérifie à la connexion.
- Quatre pools : intérieur, extérieur, jour, et moisissure (monstres nés des plaques de spores, dehors ; en vanilla, une liste globale et un budget fixe de 4, que le mod rend réglables par lune). Monstres intérieurs : poids par lune × intérieur × météo. Monstres des trois pools du dehors : poids par lune × météo, n'importe quelle météo, moddée ou non.
- Heures d'apparition : chaque monstre peut avoir une plage horaire, en heure de l'horloge du jeu (`"18:00"`), hors de laquelle il n'est pas tiré : monstres de nuit seulement, de jour seulement, etc. La conversion en temps du jeu se fait à l'exécution, ce qui suit les mods qui changent la durée des heures. La config par défaut reprend l'heure de départ vanilla des monstres de jour.
- **Plages horaires par pool** (décision du 13 décembre 2026) : le bloc d'un monstre dans un pool (intérieur, extérieur, jour, moisissure) accepte sa propre plage (`hours`) et des surcharges (`overrides`, mêmes clés que celles du monstre, voir « Réglages d'un monstre par intérieur ») qui ne prennent que `hours`. Dans un pool, `"hours": null` veut dire « toute la journée », même si le monstre a sa propre plage. Ordre : d'abord la chaîne du pool (surcharges de la plus précise à la moins précise, puis plage du pool, null comptant comme une valeur), et seulement si le pool ne dit rien, celle du monstre (surcharges dans le même ordre, puis plage du monstre) ; sinon aucune plage. Toute valeur du pool l'emporte sur toute valeur du monstre. Un même monstre peut ainsi sortir la nuit seulement dehors et à toute heure par les bouches. La plage se résout à l'atterrissage avec l'intérieur et la météo de ce moment et se juge pour le pool du tirage. Une plage seule ne donne aucun poids et ne place le monstre dans aucun pool.
- **Plages horaires des pools d'une lune** (décision du 13 décembre 2026, en plus de la précédente) : le pool d'une lune accepte `hours` (une plage, ou `null` pour toute la journée), qui vaut pour tout monstre tiré de ce pool sur cette lune, y compris ceux que la config ne cite pas. Selon la météo, elle passe par le bloc `weathers` de la lune et se résout champ par champ comme les autres réglages du pool (bloc météo, sinon lune). Le pool d'une lune refuse `overrides`, avec un message qui renvoie au bloc `weathers` : une seule façon d'écrire un réglage par météo sur une lune. Ordre pour un monstre tiré du pool P sur la lune M avec la météo d'atterrissage W : chaîne du pool du monstre (surcharges, de la plus précise à la moins précise, puis plage du pool), puis chaîne du pool de la lune (`weathers[W].pools.P.hours`, puis `pools.P.hours` de M), puis chaîne du monstre (surcharges dans le même ordre, puis plage du monstre), sinon aucune plage ; `null` compte comme une valeur à chaque niveau. Le réglage d'un monstre dans un pool l'emporte ainsi sur la règle de la lune, qui l'emporte sur l'habitude générale du monstre : une lune peut n'ouvrir son pool extérieur que la nuit, plus tôt par mauvais temps, sans répéter la plage sur chaque monstre.
- Monstre imposé par une lune (`specialEnemyRarity` : un monstre qui sort avec un pourcentage fixe à chaque vague, par-dessus les poids) : réglé par la config, qui peut le changer ou le supprimer. La config par défaut le reprend tel que le jeu le définit, donc rien ne change tant qu'on n'y touche pas.
- Budget de diversité (v80 : coût payé à la première apparition d'une espèce dans la journée, budget par lune) : gardé tel quel, il fait partie du mode vanilla. Un autre mode pourra le revoir.
- Intérieurs : la config dit quels intérieurs apparaissent sur quelles lunes, avec quel poids.
- Un monstre peut être placé dans un autre pool que le sien (intérieur, extérieur, jour), et il compte alors dans le budget du pool où il apparaît. Cela demande **StarlancerAIFix**, dépendance facultative : il corrige l'IA d'un monstre sorti de son milieu et rend la puissance au budget de l'endroit où il est apparu. Le mod ne refait pas ce travail. Sans StarlancerAIFix, un monstre que la config place hors de son pool n'y est pas ajouté, et le log le dit ; un monstre que le jeu liste déjà dans ce pool n'est pas touché. Le mod gère lui-même ce qui reste : un compteur journalier par monstre qui ne se remet pas à zéro quand un deuxième pool commence à spawner, et le refus des monstres à nid (Old Birds) dans les pools jour et moisissure, qui n'ont pas de nids. Un monstre qui naît de la moisissure (`spawnFromWeeds`, le Bush Wolf en vanilla, que le jeu marque pourtant `isOutsideEnemy`) appartient aussi au pool moisissure : l'y placer ne demande pas StarlancerAIFix.
- **Old Birds à l'intérieur** (décision du 13 décembre 2026) : un monstre à nid (Old Bird, et les variantes de TrueBotalion, qui réutilisent `RadMechAI`) se règle dans le pool intérieur comme n'importe quel monstre, sans clé dédiée : poids par lune, modificateurs d'intérieur et de météo, combos, maximum par jour, plages horaires, surcharges. Un poids intérieur au-dessus de 0 le fait sortir des bouches, sinon rien ne change. Il se comporte comme dehors : nids endormis posés à l'atterrissage d'après le pool intérieur, réveil d'un monstre sorti d'une bouche sur un nid intérieur, jamais sur un nid extérieur, et pas de vol à l'intérieur. StarlancerAIFix est exigé (règle du changement de pool). Détail dans « Old Birds à l'intérieur » ci-dessous.
- Rythme : intervalle entre vagues (en heures de jeu entières), minimum et maximum de monstres par vague, par lune et par pool, et maximum de monstres par jour d'un pool (`max_per_day`), compté en individus : chaque membre d'un groupe compte.
- **Réglages selon la météo du jour.** Une lune peut avoir un bloc par météo (`weathers`) qui remplace ses propres réglages champ par champ : intervalle, monstre imposé, et chaque champ de chaque pool (puissance, par vague, par jour, exclusif). Valeur lune|météo, sinon valeur de la lune, sinon valeur du jeu. Un monstre peut avoir des surcharges (`overrides`) par météo ou par lune|météo pour sa puissance, son maximum par jour et sa plage horaire, dans cet ordre de priorité : lune|météo, météo, valeurs de base du monstre (complété par intérieur, voir la décision suivante). La météo est fixée en orbite avant le levier et identique sur toutes les machines (vanilla : `StartOfRound.SetPlanetsWeather`, tirée de la graine ; WeatherRegistry : `WeatherSync`, des NetworkVariable, WeatherRegistry.decompiled.cs:1461-1556) : tout se résout à l'atterrissage avec la météo de ce moment, et un changement de météo en cours de journée ne rejoue rien : si un mod rappelle `RefreshEnemiesList` en cours de journée, la config est réappliquée avec la météo de l'atterrissage.
- **Réglages d'un monstre par intérieur** (décision du 13 décembre 2026) : les surcharges d'un monstre acceptent, en plus de `météo` et `lune|météo`, les clés `lune|intérieur` et `lune|intérieur|météo`, pour ses trois champs (puissance, maximum par jour, plage horaire). Cas d'origine : sur Experimentation, l'Aloe peut sortir deux fois par jour dans Expanded Facility et dans Substation, une fois ailleurs, et les Thumpers jusqu'à 2 dans Substation. Ordre, champ par champ, du plus précis au moins précis : lune|intérieur|météo, lune|intérieur, lune|météo, météo, valeur de base du monstre. L'intérieur passe donc avant la météo, à l'inverse des combos de poids (lune|intérieur|météo, lune|météo, lune|intérieur) ; cet ordre a été validé tel quel. Une clé à deux parties `lune|x` est cherchée comme intérieur et comme météo, comme les combos du pool intérieur (les clés des deux ne se recouvrent pas) ; le signalement des clés inconnues accepte l'un ou l'autre. Par cohérence, les surcharges du bloc d'un monstre dans un pool (plage seulement) prennent les mêmes clés, dans le même ordre, à l'intérieur de la chaîne du pool, dans tous les pools ; la plage du pool d'une lune ne change pas (bloc météo de la lune, puis lune). Tout se résout à l'atterrissage, dans le postfix de `RefreshEnemiesList`, avec l'intérieur généré ce jour-là et la météo de l'atterrissage. L'intérieur y est connu sur toutes les machines : `FinishGeneratingNewLevelClientRpc`, qui appelle `RefreshEnemiesList`, n'est envoyé qu'une fois le bâtiment généré chez tous les joueurs (AC:69586-69601). Puissance et maximum restent écrits sur `EnemyType` sur toutes les machines, et rien ne les lit avant : la prévision des nids extérieurs (`PredictAllOutsideEnemies`, AC:70053, ou le prefix de SpawnCycleFixes qui la remplace) et celle des nids intérieurs (son postfix) suivent `RefreshEnemiesList` (AC:70050), les vagues viennent plus tard. Un intérieur sans clé DawnLib laisse de côté les clés d'intérieur.
- **Les intérieurs ne dépendent pas de la météo** (décision du 12 décembre 2026) : la table des intérieurs reste par lune, et un bloc météo qui contient `interiors` est refusé avec un message qui le dit.
- **Météos candidates par lune** (décision du 15 décembre 2026) : la clé `weather_candidates` d'une lune remplace les météos qu'elle peut tirer. Seules les météos listées peuvent sortir, plus le temps clair, que WeatherRegistry ajoute toujours au tirage (`GetPlanetPossibleWeathers`, WR:4160-4172) ; `[]` laisse le temps clair seul ; sans la clé, rien ne change. Une clé non installée est ignorée et signalée (log, `ConfigChecks`) ; si aucune n'est installée, la liste du jeu reste. Refusée dans un bloc météo, comme `interiors`. Le temps clair listé n'a aucun effet (avertissement). Cas d'origine : Dust Clouds, météo vanilla qu'aucune lune n'utilise, sur Offense, et la pluie sur Vow. Détail dans « Météos candidates » ci-dessous.
- **WeatherRegistry obligatoire** (décision du 15 décembre 2026) : c'est lui qui tire les météos, avec ses poids, depuis les listes qu'il reconstruit à chaque lobby ; le mod écrit les siennes par-dessus. Plus de branche « WeatherRegistry présent ? ».
- **Météos candidates changées entre deux jours** (décision du 15 décembre 2026) : la config relue au levier réécrit les listes aussitôt, donc avant l'atterrissage du jour, dont la météo a été tirée avec les anciennes. Si elle n'est plus candidate, l'atterrissage ne trouve pas ses valeurs (inondation, brouillard, minimum de l'éclipse à 0), de la même façon sur toutes les machines ; l'hôte le signale dans le log. Écarté : n'appliquer la nouvelle liste qu'à la fin de la journée, qui demanderait au client de distinguer la config reçue en rejoignant de celle reçue au levier, pour un cas qui suppose de changer la config en pleine partie.
- **Relevé écrit dans le lobby, chez l'hôte seul** (décision du 15 décembre 2026, après mesure en jeu) : au premier lobby, DawnLib gèle son registre des météos dans un hook MonoMod de `Terminal.Start`, après orig, donc après tous les postfix Harmony (dawnlib:11221-11229) ; le postfix du mod qui préparait la config et écrivait le relevé trouvait les registres incomplets, et le relevé partait au premier atterrissage, dans le postfix de `RefreshEnemiesList` : 14,6 s d'arrêt du jeu sur chaque machine, dont 14,5 s pour le relevé. La préparation tourne maintenant aussi au gel du registre des météos (`LethalContent.Weathers.OnFreeze`, premier lobby), le postfix de `Terminal.Start` restant pour les lobbys suivants ; elle ne fait chaque chose qu'une fois. Le relevé n'est écrit que chez l'hôte, jamais à l'atterrissage.
- Plusieurs modes de spawn, interchangeables. La v1 ne livre que le mode **vanilla** : `MaxCount` compte les apparitions de la journée, vivantes ou mortes. Les autres modes viendront après.
- La lune défi hebdomadaire (classement entre joueurs) n'est pas touchée.
- Une liste qui s'épuise est acceptée : si tous les monstres d'un pool ont atteint leur maximum, plus rien n'apparaît.

## Comment le jeu fait apparaître les monstres (vanilla)

Vérifié dans le code décompilé de v81 et observé pendant le spike.

À l'atterrissage, sur toutes les machines, le jeu choisit l'intérieur parmi `SelectableLevel.dungeonFlowTypes` (tirage pondéré sur la graine de la partie), le génère, puis appelle `RoundManager.RefreshEnemiesList`. Cette méthode fixe aussi les budgets du jour, et tire la ruée d'un monstre et le brouillard intérieur. Les spawns se font ensuite chez l'hôte seulement, par vagues :

1. Le jeu calcule un nombre N de monstres pour la vague, tiré autour de la courbe de la lune à cette heure, au moins égal au minimum, puis borné par le nombre de bouches libres.
2. Il fait N tirages pondérés dans la liste du pool. Un monstre est écarté s'il a atteint son `MaxCount` de la journée, si sa puissance dépasse le budget restant, si son coût de diversité dépasse le budget de diversité, ou s'il est désactivé. Le budget se vérifie d'abord avec un compteur que les morts ne font jamais baisser ; le compteur remboursé ne sert que quand plus rien ne passe.
3. Il s'arrête au premier tirage sans candidat.

Un tirage peut faire sortir plusieurs monstres (`spawnInGroupsOf`). Les Old Birds n'apparaissent que là où un nid a été prévu à l'atterrissage.

## Architecture

### État d'origine et restauration

Les listes des lunes, leurs budgets, l'intervalle entre vagues et la puissance ou le maximum des monstres vivent dans des objets du jeu partagés pendant toute la session : le jeu ne les remet jamais à leur état d'origine. Le mod photographie une fois l'état d'origine de tout ce qu'il touche, après le gel des registres de DawnLib et avant sa première application. À chaque atterrissage, il recalcule depuis cette photo, les poids dynamiques du jour et la config. Il restaure tout à la fin de la journée, comme JLL le fait pour ses propres réglages par lune.

### Points d'accroche (Harmony)

| Où | Quand, où | Rôle |
|---|---|---|
| `DungeonManager.GetValidExtendedDungeonFlows` (LethalLevelLoader) | postfix, patché à la main si LethalLevelLoader est là | Intérieurs : LethalLevelLoader envoie, journalise et simule (commande `simulate`) la table de la config |
| `RoundManager.GenerateNewFloor` | prefix priorité la plus haute et finalizer, toutes les machines | Intérieurs : la table de la config remplace celle de la lune le temps du tirage, quel que soit le chemin (voir « Choix de l'intérieur ») |
| `RoundManager.RefreshEnemiesList` | postfix priorité haute, toutes les machines | Listes, budgets, intervalle, `PowerLevel` et `MaxCount` ; préserve la ruée |
| `AssignRandomEnemyToVent`, `SpawnRandomOutsideEnemy`, `SpawnRandomDaytimeEnemy`, `SpawnRandomWeedEnemy` | prefix priorité maximale et postfix priorité minimale, hôte | Maximum par vague (pas pour la moisissure) et maximum par jour du pool : un compteur par vague et un par jour, le prefix renvoie `false` une fois l'un des deux atteint, ce qui termine proprement la boucle vanilla |
| `PlotOutEnemiesForNextHour`, `SpawnEnemiesOutside`, `SpawnDaytimeEnemiesOutside` | prefix et finalizer (postfix pour le jour), hôte | Minimum par vague, réappliqué à chaque vague (le jour n'a pas de minimum en vanilla : tirages ajoutés en postfix) |
| `PredictAllOutsideEnemies` | prefix priorité maximale et finalizer, hôte | Minimum extérieur pris en compte pour prévoir les nids d'Old Birds, avant le prefix de SpawnCycleFixes qui remplace la prévision (il impose ensuite le minimum de l'éclipse, par-dessus le nôtre, un jour d'éclipse) |
| `GameNetworkManager.SetConnectionDataBeforeConnecting` | postfix, client | Version du mod ajoutée à la demande de connexion |
| `GameNetworkManager.ConnectionApproval` | postfix, hôte | Refus d'un joueur sans le mod ou avec une autre version |
| `StartOfRound.StartGame` | prefix, hôte | Levier tiré : relecture de la config, listes de météos réécrites, envoi à tous les clients, avant tout message de l'atterrissage |
| `SpawnRandomWeedEnemy` | prefix et finalizer, hôte | Pool moisissure : budget de la lune à la place du 4 codé en dur dans cette méthode. Pas de transpiler (SpawnCycleFixes et ButteryFixes transpilent `SpawnWeedEnemies`, DawnLib pose un hook IL sur `SpawnRandomWeedEnemy`) : le compteur `currentWeedEnemyPower` est décalé de 4 - budget le temps de l'appel. La liste de la lune remplace `RoundManager.WeedEnemies` à l'atterrissage, comme les autres pools |
| `SpawnEnemiesOutside`, `SpawnDaytimeEnemiesOutside`, `SpawnWeedEnemies` ; `AssignRandomEnemyToVent` | prefix et finalizer, hôte | Plages horaires : poids mis à 0 hors plage le temps de la vague, sans changer l'ordre des listes, avec la plage du monstre dans le pool de la vague (y compris celle du pool de la lune, pour tous les monstres de la liste). À l'intérieur, chaque tirage est jugé à l'heure d'ouverture de sa bouche ; un monstre à nid sans nid intérieur libre est mis à 0 de la même façon |
| `PredictAllOutsideEnemies` | postfix priorité minimale, hôte | Old Birds à l'intérieur : nids intérieurs posés après les nids extérieurs, que la prévision vienne du jeu ou du prefix de SpawnCycleFixes (un postfix s'exécute même quand un prefix renvoie `false`), puis liste complète des nids envoyée aux clients |
| `EnemyAI.Start` | prefix priorité maximale, postfix priorité maximale et finalizer, toutes les machines | Old Birds à l'intérieur : le temps de l'appel, la liste des nids ne montre au monstre que les nids de son côté du bâtiment ; le postfix remet la liste entière avant les autres postfix (StarlancerAIFix) |
| `RadMechAI.FinishedCurrentSearchRoutine` | prefix renvoyant `false`, hôte | Pas de vol pour un Old Bird intérieur des monstres à nid du jour. La méthode de base est vide : seul le décollage est retiré |
| `LungProp.DisconnectFromMachinery` (énumérateur) ; `SpawnEnemyGameObject` | prefix et finalizer ; prefix, hôte | Appareil retiré : les Old Birds en trop par rapport aux nids extérieurs apparaissent sur les nids intérieurs |
| `EventManager.SetupFinished` (WeatherRegistry, événement) | toutes les machines | Météos candidates : photo des listes que WeatherRegistry vient de reconstruire, puis listes de la config, avant son tirage |
| `Terminal.Start` | prefix priorité maximale, toutes les machines | Météos candidates : listes d'origine remises avant que WeatherRegistry les reconstruise |
| `Terminal.Start` ; `LethalContent.Weathers.OnFreeze` (DawnLib, événement) | postfix priorité minimale ; premier lobby, toutes les machines | Préparation dans le lobby : config chargée et vérifiée, relevé écrit chez l'hôte ; au gel, clés de météo prédites comparées à celles de DawnLib |
| `MenuManager.Start` | postfix, toutes les machines | Retour au menu : tout est remis, listes de météos comprises |

Le minimum est un nombre de tentatives : il reste borné par les bouches libres et par les candidats éligibles. L'éditeur l'affiche ainsi.

Le maximum par jour d'un pool compte des individus, pas des tirages. Le compteur prend la différence, entre notre prefix et notre postfix d'un tirage, du nombre de bouches occupées plus `RoundManager.SpawnedEnemies` (intérieur : le tirage attribue son monstre à une bouche, et le postfix de SpawnCycleFixes, qui passe avant le nôtre, en remplit d'autres pour un groupe ; un postfix qui libère la bouche et fait apparaître le monstre aussitôt, comme celui des criquets de Phenomena, le fait passer de l'un à l'autre sans le perdre) ou de `RoundManager.SpawnedEnemies` seul (dehors : chaque membre du groupe y est ajouté, RoundManager `SpawnRandomOutsideEnemy`, `SpawnRandomDaytimeEnemy`, `SpawnRandomWeedEnemy`). À l'intérieur, un monstre compte donc dès qu'il a sa bouche, comme le jeu compte `numberSpawned`. Le refus se fait avant le tirage, sans connaître le monstre tiré : le dernier tirage accepté peut amener un groupe entier et dépasser le maximum. Le compteur repart de zéro à chaque atterrissage, pas quand un mod rappelle `RefreshEnemiesList` en cours de journée (même graine et même lune) ; la prévision des nids ne le connaît pas.

Une vague d'un pool est un appel de sa méthode de vague ; un tirage est un appel de sa méthode de tirage, et un groupe (`spawnInGroupsOf`, ou les bouches supplémentaires que SpawnCycleFixes remplit pour un groupe) compte pour un tirage. Le minimum relève le champ du jeu (`minEnemiesToSpawn`, `minOutsideEnemiesToSpawn`) le temps de l'appel seulement, pour que les règles du jeu qui le lisent ou l'écrivent entre deux vagues (éclipse, appareil, fin de quota) voient toujours sa propre valeur. Une ligne Info résume chaque vague ; le détail est derrière les logs détaillés.

Une plage horaire ne fait pas exception à la ruée : le monstre d'une ruée sort hors de sa plage comme il sort avec un poids à 0. La prévision des nids ne tient pas compte des plages horaires ni du maximum par vague (elle se fait en un seul appel à l'atterrissage) : elle peut prévoir plus de nids que de vagues n'en réveilleront.

### Old Birds à l'intérieur

Établi dans le code décompilé ; pose des nids et réveil observés en jeu chez l'hôte (`tests/InGameHarness/RESULTS.md`, 13 décembre). `AC` : `Assembly-CSharp.decompiled.cs` de v81.

- **Ce qui l'empêchait.** `EnemyAI.Start` (AC:61066-61099, toutes les machines) traite les nids pour tout monstre `isOutsideEnemy` qui a un `nestSpawnPrefab` : il prend le premier nid de son type dans `RoundManager.enemyNestSpawnObjects`, où qu'il soit, s'y téléporte et le consomme (`UseNestSpawnObject`, AC:60995-61011) ; sans nid et avec `requireNestObjectsToSpawn`, il est détruit chez l'hôte et caché chez les clients. Un Old Bird sorti d'une bouche partait donc dehors, ou disparaissait.
- **Monstres concernés.** Ceux que la config pondère dans le pool intérieur (règle intérieure et poids du jour au-dessus de 0), marqués extérieurs avec un prefab de nid, StarlancerAIFix présent. Chaque machine calcule le même ensemble à l'atterrissage. Sans StarlancerAIFix, rien ne change et le log le dit.
- **Nombre de nids.** À l'atterrissage, chez l'hôte, comme `PredictAllOutsideEnemies` (AC:70066-70203) pour le dehors : les vagues intérieures du jour sont jouées d'avance une fois, sur la graine, avec le pool intérieur tel que la config le fait (poids, budget, `per_wave`, intervalle, `max_per_day`, courbes de la lune et des monstres, bonus d'intérieur, ruée, monstre favorisé des lunes défi) et les règles de tirage de `PlotOutEnemiesForNextHour` et `AssignRandomEnemyToVent` (AC:70812-71040). Chaque apparition prévue d'un monstre à nid pose un nid (un seul pour un monstre à seuil, `useMinEnemyThresholdForNest`). Non joués : morts et remboursements, monstre imposé, plages horaires, minimum de fin de quota, horaires de SpawnCycleFixes. Code sans Unity : `InsideNestPlanner`, testé.
- **Placement.** Le prefab de nid du monstre (`nestSpawnPrefab`, comme `SpawnNestObjectForOutsideEnemy`, AC:70205-70254), à une position tirée près d'un nœud intérieur, sur la navmesh du type d'agent du monstre, zones 5 et 6 (conduits) exclues. Gardée si : à l'intérieur, atteignable depuis l'entrée principale, sol plat sous l'empreinte (pas d'escalier ni de rampe), assez de sol autour, boîte du modèle libre de géométrie (taille lue sur les maillages que le prefab affiche, à l'échelle de sa racine, que le jeu garde au spawn : un volume sans matériau, comme la sphère de 12 m d'un paratonnerre JLL sur certains nids moddés, ne compte pas), loin des entrées (16 m, comme les points de refus du dehors), des portes, des passages entre tuiles, des bouches et des autres nids. Les règles sont dans `NestSpotRules` (sans Unity, testées). L'idée vient des corps endormis de Type-05 (Y4NGZCore, `InteriorPlacementService` : empreinte, dégagement, passages), en bien plus simple. Le résultat ne dépend que de la graine et de l'intérieur généré. Le log donne le nombre posé par monstre et les raisons de refus quand il en manque.
- **Synchronisation.** Les nids sont des NetworkObject. L'hôte renvoie ensuite la liste complète, nids extérieurs d'abord, par `SyncNestSpawnObjectsOrderServerRpc` ; chaque client remplace la sienne (`SyncNestSpawnPositionsClientRpc`, AC:70292-70331). Même ordre partout.
- **Réveil.** Prefix de `EnemyAI.Start` sur toutes les machines : la liste ne montre au monstre que les nids de son côté (nœud intérieur le plus proche plus près que le nœud extérieur le plus proche, le test de StarlancerAIFix, appliqué au monstre et aux nids). Un monstre sorti d'une bouche prend le premier nid intérieur, un monstre sorti dehors le premier nid extérieur. La liste, les positions et l'ordre des `Start` sont les mêmes partout, donc le résultat aussi. Le postfix remet la liste entière sans les nids consommés ; StarlancerAIFix bascule ensuite l'IA à l'intérieur.
- **Plus de nid libre.** L'hôte met à 0, le temps d'un tirage intérieur, un monstre à nid dont tous les nids intérieurs sont promis (bouches en attente et monstres pas encore démarrés comptés) : le tirage va à un autre monstre, rien ne diverge chez les clients. Filet : un monstre qui démarre quand même à l'intérieur sans nid (ruée, autre mod) suit le chemin du jeu sans nid, sur toutes les machines.
- **Vol.** `RadMechAI.FinishedCurrentSearchRoutine` est la seule entrée en vol (AC:48680-48687) ; le prefix la saute chez l'hôte pour un Old Bird intérieur des monstres du jour. Le reste de l'IA ne lit pas `isOutside`.
- **Appareil.** `LungProp.DisconnectFromMachinery` fait apparaître un Old Bird par nid de la scène, tous au premier nœud extérieur (AC:94386-94393). Les apparitions au-delà des nids extérieurs sont envoyées sur les nids intérieurs, qui se réveillent donc aussi. Seul l'Old Bird vanilla est concerné, comme dehors.

### Météos candidates

Établi dans le code décompilé (WeatherRegistry 0.8.8, DawnLib 0.9.27). `WR` : `WeatherRegistry.decompiled.cs`.

- **Où et quand.** À chaque `Terminal.Start`, sur chaque machine, le postfix de WeatherRegistry (priorité 800) reconstruit la liste `SelectableLevel.randomWeathers` de chaque lune avec de nouveaux objets, déclenche `EventManager.SetupFinished`, puis tire les météos chez l'hôte (sans graine, envoyées aux clients par des NetworkVariable) ou applique celles reçues chez un client (WR:3990-3993). Le mod photographie toutes les listes à `SetupFinished` (tableau et valeurs, couleur comprise) et écrit aussitôt celles de la config : un nouveau tableau dans le champ, de nouvelles entrées. WeatherRegistry tire le lendemain dans `EndOfGame`, depuis ces listes.
- **Recalcul.** Toujours depuis la photo et la config, jamais depuis la sortie du mod : à la photo, chez l'hôte au levier après relecture de la config, chez un client à chaque réception de la config de l'hôte (neutre tant qu'il ne l'a pas). Un recalcul qui ne change rien ne touche à rien. Le temps clair est la seule météo toujours gardée, ce qui suit la règle de WeatherRegistry.
- **Clients.** Seul l'hôte tire. Un client lit la liste à l'atterrissage pour les valeurs de la météo (`RoundManager.SetToCurrentLevelWeather`, AC:69977-70017, dans `FinishGeneratingLevel`, avant `RefreshEnemiesList`) : il écrit les mêmes listes depuis la config de l'hôte. La config envoyée au levier arrive avant les messages de l'atterrissage (voir « Multijoueur »).
- **Valeurs d'une météo ajoutée** (déduites, sans config) : celles de la première lune, par clé DawnLib en ordre ordinal (les lunes sans clé ensuite, par nom), qui a cette météo dans sa liste photographiée ; sinon les valeurs par défaut que WeatherRegistry donne à une météo qu'il injecte (`ImprovedWeatherEffect.DefaultVariable1/2`, 0 pour une météo vanilla, WR:4069-4075). Les entrées gardées gardent les leurs. Ordre : entrées gardées à leur place, ajoutées en fin, triées par clé. Jamais de doublon : KenjiLib fait un `ToDictionary` sur la liste (KenjiLib.decompiled.cs:2237). Les valeurs d'une inondation sont des hauteurs d'eau propres au terrain : empruntées à une autre lune, elles peuvent ne pas lui convenir.
- **Remise en place**, seulement si le champ porte encore le tableau du mod : au menu, et dans un prefix de `Terminal.Start`, avant la reconstruction par WeatherRegistry, qui garde une météo vanilla trouvée dans une liste (« Weather is already there », WR:4054-4057) et n'en remet pas une retirée (WR:4026-4029). LobbyControl (`lobby load`) rappelle `Terminal.Start` en pleine partie. Jamais à la fin d'une journée.
- **Clés à la photo.** Au premier lobby, DawnLib connaît les météos vanilla (enregistrées dans `Terminal.Awake`) mais pas encore celles de WeatherRegistry : il les enregistre dans son hook de `Terminal.Start`, après tous les postfix Harmony. Leur clé est calculée comme DawnLib la fera (dawnlib:11231-11270 : LethalLib, sinon WeatherRegistry, sinon `unknown_lib`, avec le constructeur de `NamespacedKey` de DawnLib pour la normalisation ; il ne fait qu'enregistrer la clé dans des tables indexées par valeur, ce que DawnLib fait un instant après avec une clé égale). Au gel du registre, les clés sont comparées à celles de DawnLib : si l'une diffère, avertissement et listes réécrites. Aux lobbys suivants, tout est connu.
- **Lune défi** : fichier défi, listes du jeu.
- **Config changée entre deux jours** : elle vaut pour les météos tirées à la fin de la journée du levier qui l'a relue. La météo du jour, déjà tirée, peut ne plus être dans la nouvelle liste : l'atterrissage ne trouve alors pas ses valeurs, et l'hôte le signale au levier (voir « À trancher »).

### Listes : modifier sans réordonner

Le mod garde chaque entrée existante à sa place et ne change que son poids. Un monstre ajouté va en fin de liste ; un monstre retiré passe à 0 sans quitter la liste. Les index des entrées d'origine restent ainsi identiques chez tous les joueurs, ce qui protège le son des bouches chez les clients et les mods qui tirent par index (Contracted, LethalCCTV, Phenomena). L'index de la ruée se recale par type de monstre.

Par pool et par lune, la config est fusionnée par défaut : les monstres qu'elle ne cite pas gardent le poids calculé par le jeu. Une option `exclusive` ne garde que les monstres cités.

### Identifiants

Les monstres se résolvent par leurs objets (`enemyPrefab` → `EnemyAI.enemyType`), jamais par le nom affiché : certains existent en double (Butler Bees, RadMech, Cadaver Bloom). La config les désigne par leur clé DawnLib (`lethal_company:flowerman`, `genericinteriorsbunker:bunkerflow`). Ces clés peuvent changer si un mod change de bibliothèque ou renomme un monstre : la config accepte des alias, et chaque clé non résolue est signalée dans le log, jamais ignorée en silence.

### Découverte

Les registres de DawnLib (`LethalContent.Enemies`, `Dungeons`, `Moons`, `Weathers`) et de WeatherRegistry couvrent le contenu installé. Sur le profil de test du spike (environ 160 mods) : 115 des 116 monstres (manque `Rock` de Biodiversity), 16 intérieurs, 24 lunes, 23 météos.

Le mod écrit à côté de la config un relevé de ce qu'il a trouvé, pour savoir quoi régler. Ce relevé ne règle rien. Il est écrit une fois par lancement du jeu, chez l'hôte seul, dans le premier lobby qu'il ouvre, dès que les registres de DawnLib sont gelés : son écriture prend plusieurs secondes sur un gros profil. Les poids DawnLib dépendent de la lune, de l'intérieur, de la météo et du prix de la route : le relevé évalue leur fonction de poids sur chaque combinaison, plutôt que de recopier ce qu'un seul atterrissage a donné.

### Choix de l'intérieur

Établi dans le code décompilé (LethalLevelLoader 1.7.13, DawnLib 0.9.27), pas encore observé chez un client.

- **Vanilla** : `GenerateNewLevelClientRpc` appelle `GenerateNewFloor` sur chaque machine, qui tire dans `currentLevel.dungeonFlowTypes` avec `LevelRandom` (graine de la partie).
- **LethalLevelLoader seul** : son transpiler sur `GenerateNewLevelClientRpc` remplace cet appel. L'hôte liste les candidats (`GetValidExtendedDungeonFlows`) et les envoie à toutes les machines, qui posent cette liste dans `dungeonFlowTypes`, appellent `GenerateNewFloor`, puis remettent la liste de la lune (`SetRandomExtendedDungeonFlowClientRpc`).
- **LethalLevelLoader et DawnLib** : même chemin. DawnLib ne retire que le transpiler de LethalLevelLoader sur `GenerateNewFloor` (taille du donjon), pas celui sur `GenerateNewLevelClientRpc`. Mais son hook sur `GenerateNewFloor` (`UpdateDungeonWeightOnLevel`) réécrit sur chaque machine le poids de ses propres intérieurs dans la liste reçue : le postfix de `GetValidExtendedDungeonFlows` seul ne suffit pas.

Le mod remplace donc la table dans `GenerateNewFloor` lui-même, sur chaque machine, dans tous les cas : la config est la même partout (celle de l'hôte), la table est triée par clé, et le tirage garde la graine du jeu. Le hook de DawnLib (MonoMod) s'exécute autour des patchs Harmony, donc avant notre prefix : déduit de MonoMod et cohérent avec le spike, où l'intérieur imposé dans ce prefix a bien été généré avec LethalLevelLoader et DawnLib. Le prefix passe en premier, pour qu'un mod qui impose un intérieur lors d'un événement le fasse à partir de notre table : les contrats de Contracted (Blackout Audit, Shadow Raid) réduisent la table de la lune aux intérieurs qu'ils acceptent, et reprennent leur propre liste si aucun ne convient. Le finalizer remet la table de la lune et signale dans le log un poids changé après nous ou un intérieur généré hors de la table. Le postfix de `GetValidExtendedDungeonFlows` reste utile pour que LethalLevelLoader envoie, journalise et simule la même table. La lune défi n'est pas touchée.

### Multijoueur

- **Ce qui doit être identique** : l'intérieur (sinon chaque joueur génère un bâtiment différent), l'ordre de la liste intérieure, et les listes de météos des lunes, dont chaque machine lit les valeurs de la météo à l'atterrissage. Tout le reste (vagues, budgets, minimum et maximum par vague et par jour) ne tourne que chez l'hôte. La liste intérieure dépend maintenant aussi de la météo (modificateurs, combos, pool exclusif d'un bloc météo) : chaque machine la recalcule avec la météo de l'atterrissage, la même partout puisqu'elle est fixée et synchronisée en orbite. Les valeurs des monstres (puissance, maximum) qui dépendent de la météo ou de l'intérieur sont écrites sur toutes les machines comme avant, mais seul l'hôte s'en sert.
- **Présence et version** : le client ajoute la version du mod à sa demande de connexion (`spawncontrol:1.0.0`, comme MoreCompany y ajoute `maxslots`), et l'hôte refuse un joueur sans le mod ou avec une autre version, avec un message qui s'affiche dans le menu du joueur.
- **Config** : un client n'applique que la config de l'hôte, jamais son propre fichier ; tant qu'il ne l'a pas reçue, il applique une config neutre (cas d'un hôte sans le mod). L'hôte envoie sa config (texte JSON brut), sa version, une empreinte SHA-256 et la liste des intérieurs de la config qu'il a installés quand un client a fini de rejoindre (y compris en orbite avec LobbyControl), puis à chaque levier tiré, après avoir relu son fichier. Le fichier n'est relu qu'à ce moment (et à l'ouverture du lobby), jamais pendant l'atterrissage.
- **Pourquoi aucune attente avant d'atterrir** : Netcode garde une seule file ordonnée de messages sortants par client, quel que soit le mode de livraison, et les deux transports du jeu font passer tout message fiable par un seul canal ordonné (Steam : `SendType.Reliable` ; LAN : le pipeline fiable séquencé). La config envoyée au levier arrive donc chez le client avant les messages de l'atterrissage, dont `GenerateNewLevelClientRpc`.
- **Empreinte** : elle vérifie que la copie reçue est intacte et permet de comparer les logs (l'hôte et chaque client écrivent la même). Un client qui reçoit une autre version ou une copie illisible quitte la partie avec la raison à l'écran, au lieu de générer un autre intérieur.
- **Intérieurs installés** : chaque machine tire parmi les intérieurs de la config qu'elle a installés. Un client qui n'a pas exactement les mêmes que l'hôte quitte la partie avec la liste des différences, au lieu de générer un autre bâtiment. Avec LethalLevelLoader seul, un client privé d'un intérieur échouait déjà au chargement ; un client qui en avait un de plus ne se serait pas vu, puisque le mod remplace la liste reçue par sa propre table.
- **Transport** : un message réseau nommé de Netcode (`CustomMessagingManager`, livraison fragmentée), dans un seul sens, de l'hôte vers les clients. CSync ne convient pas : une valeur y est limitée à 512 octets.
- **Remboursement de puissance** : `SubtractFromPowerLevel` tourne sur toutes les machines. Toute logique du mod qui s'y accroche ne s'exécute que chez l'hôte.
- **Nids intérieurs** : posés par l'hôte, envoyés avec la liste complète des nids dans l'ordre ; chaque machine reconnaît un nid intérieur à sa position. Les machines doivent avoir le même StarlancerAIFix que l'hôte, comme pour tout changement de pool.

### Fichiers

- `payangar.spawncontrol.cfg` (le fichier BepInEx du plugin, nommé d'après son GUID, que LethalConfig liste de lui-même) : activé, logs détaillés, nom du fichier de config.
- `spawn-control.json` : la config, écrite à la main en v1 (référence : `docs/CONFIG.md`, livrée dans le paquet), plus tard par l'éditeur web. Chez l'hôte, relue à chaque levier tiré si elle a changé.
- `spawn-control.discovery.json` : le relevé.

## Modèle de config (esquisse)

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "mode": "vanilla",
  "aliases": { "lethal_lib:locker": "unknown_lib:locker" },
  "moons": {
    "lethal_company:titan": {
      "interiors": { "lethal_company:facility": 100, "genericinteriorsbunker:bunkerflow": 30 },
      "wave_interval_hours": 2,
      "forced_enemy": { "enemy": "lethal_company:nutcracker", "chance": 0.2 },
      "pools": {
        "inside":  { "power": 14, "per_wave": [1, 4], "max_per_day": 10 },
        "outside": { "power": 10, "per_wave": [0, 2], "exclusive": true },
        "daytime": { "power": 20, "per_wave": [0, 3] },
        "weeds":   { "power": 4 }
      },
      "weathers": {
        "lethal_company:eclipsed": { "pools": { "outside": { "power": 20, "max_per_day": 12 } } }
      }
    }
  },
  "enemies": {
    "lethal_company:flowerman": {
      "power": 3,
      "max_per_day": 1,
      "inside": {
        "moons": { "*": 0, "lethal_company:titan": 20 },
        "interiors": { "lethal_company:mansion": "x1.5" },
        "combos": { "lethal_company:titan|lethal_company:mineshaft": 0 }
      }
    },
    "lethal_company:mouthdog": {
      "hours": ["18:00", "24:00"],
      "overrides": { "lethal_company:titan|lethal_company:eclipsed": { "max_per_day": 8 } },
      "outside": {
        "moons": { "*": 10 },
        "weathers": { "eclipsed": "+30", "rainy": "x0.5" },
        "hours": ["22:00", "06:00"],
        "overrides": { "lethal_company:eclipsed": { "hours": ["16:00", "08:00"] } }
      }
    }
  }
}
```

Poids d'un monstre dans un pool : poids de la lune (`*` par défaut), puis modificateur d'intérieur (pool intérieur seulement), puis modificateur de météo (`=`, `+`, `x`), les deux s'appliquant quand les deux correspondent ; une combinaison l'emporte sur tout, la plus précise d'abord : lune|intérieur|météo, puis lune|météo, puis lune|intérieur (les deux dernières n'existent qu'au pool intérieur, qui accepte aussi lune|météo ; les pools du dehors n'acceptent que lune|météo). Une clé à deux parties du pool intérieur est cherchée comme intérieur et comme météo : les clés des deux ne se recouvrent pas. Le bonus d'intérieur propre au jeu (`increasedChanceInterior`, ×1,5 ou +50) s'applique en plus au moment du tirage. La vue « par intérieur » de l'éditeur lit la même table que la vue « par lune ». L'éditeur refuse une lune dont tous les intérieurs sont à 0 : le jeu tirerait alors au hasard.

## Interactions connues avec d'autres mods et mécaniques

- **Ruée d'un monstre** : le jeu relève le budget intérieur dans `RefreshEnemiesList` (20 ou 30). Le mod le préserve au lieu de l'écraser. La lune défi, qui a ses propres ajustements, n'est pas touchée.
- **StarlancerAIFix** : désactive le remboursement vanilla (`removedPowerLevel`) et rembourse selon l'endroit d'apparition. Le mod s'appuie dessus et n'ajoute pas son propre remboursement, pour ne jamais rembourser deux fois.
- **SpawnCycleFixes** : réécrit les heures de spawn, ajoute une vague à l'ouverture, fait sortir des groupes par des bouches supplémentaires, remplace la prévision des nids, et compare les compteurs de puissance autour de `SubtractFromPowerLevel`. D'où le maximum appliqué au moment du spawn et le minimum extérieur appliqué avant la prévision des nids. Le sens d'« une vague » diffère avec ou sans lui.
- **DawnLib** : recalcule les poids de ses monstres à chaque `RefreshEnemiesList` (avant notre postfix) et pendant une ruée désactive ceux dont son poids vaut 0. Ses monstres échappent à la remise à zéro du compteur journalier.
- **JLL** (dépendance de nombreuses lunes moddées) : impose puissance et maximum par lune à la génération, puis restaure. **BarberFixes** réécrit le maximum du Barber avant chaque vague (prefix de `AdvanceHourAndSpawnNewBatchOfEnemies`). **JKConfig**, Locker, Biodiversity et d'autres écrivent `PowerLevel` et `MaxCount` depuis leurs configs. Le mod réécrit ses valeurs après le passage des autres mods à l'atterrissage (postfix de `FinishGeneratingNewLevelClientRpc`, vérifié en jeu après JLL), puis, chez l'hôte, signale une fois par jour dans le log une valeur qu'un autre mod a changée depuis, sans la réécrire.
- **Type05** place ses corps endormis dans son propre postfix de `RefreshEnemiesList` (priorité la plus basse), donc après nous : absent ou à 0 dans notre liste intérieure, il n'en pose aucun (observé dans le spike). Sinon, leur nombre vient de sa config selon le risque de la lune.
- **SpawnCycleFixes**, Old Birds : son filtre « plus de nid sur la carte » du tirage extérieur (`FindObjectsByType<EnemyAINestSpawnObject>`) voit aussi les nids intérieurs. Une fois les nids extérieurs épuisés, un Old Bird peut encore être tiré dehors, puis il est retiré, comme sans SpawnCycleFixes.
- **LethalElementsForky** : son éruption solaire peut réveiller un nid intérieur sur place ; il ajoute alors la puissance au compteur extérieur (son propre code).
- **JLL**, `EnemySpawner` avec `spawnNests` : il ne pose un nid extérieur manquant que si la liste ne contient aucun nid du type (`JLL.decompiled.cs:2502-2509`, `2528-2539`), nids intérieurs compris. Un jour où le même Old Bird est réglé à l'intérieur, l'Old Bird qu'un tel spawner fait apparaître dehors peut rester sans nid extérieur et être retiré, comme le jeu retire un Old Bird sans nid.
- **Contracted**, **LethalCCTV**, **Phenomena** : tirent par index dans la liste intérieure en cours de partie ; la règle « modifier sans réordonner » les protège.
- **JPOG Genesis**, réglé sur `OutsideEnemies = Dinosaurs`, réécrit l'extérieur et le jour de Genesis après nous (prefix de `PredictAllOutsideEnemies`, chez l'hôte) ; réglé sur `Both`, il y ajoute ses dinosaures avec ses propres poids. Pour que notre config s'applique seule sur Genesis, il faut `OutsideEnemies = Vanilla`.
- **Biodiversity** change le poids du Coil Crab selon l'orage, au même endroit que Genesis.
- **LethalLevelLoader** : `Enable Content Configuration` devient inutile pour une lune couverte par notre config, et son bug du deuxième lobby aussi. Son score de difficulté des lunes lit les listes et budgets : il reflétera nos réglages.
- **Éclipse**, appareil retiré, fin de quota : le jeu impose ses propres minimums par vague. Le mod garde le plus grand des deux, réappliqué à chaque vague.
- Les hooks MonoMod (DawnLib) n'apparaissent pas dans les index Harmony : le mod journalise l'ordre réellement observé au lieu de s'en remettre aux priorités.

## Vérifié en jeu

Détail dans `tests/InGameHarness/RESULTS.md` (profil d'environ 170 mods, hôte seul, Experimentation, temps accéléré).

- Neutralité : sans config, listes, budgets, intervalle, monstre imposé, valeurs des monstres, table des intérieurs, minimums et tirages sont identiques avec et sans les patchs, sur plusieurs jours et dans un deuxième lobby.
- Choix de l'intérieur côté hôte avec LethalLevelLoader et DawnLib : la table de la config est en place dans `GenerateNewFloor`, l'intérieur généré en vient, la table de la lune est remise ensuite, et le hook DawnLib ne réécrit aucun poids après notre prefix (aucun avertissement du finalizer).
- Poids lune × intérieur, combos, règle sur une météo moddée (WeatherRegistry), budgets, intervalle, pool exclusif, réglage du monstre imposé, puissance et maximum après JLL, minimum et maximum par vague, plages horaires, budget moisissure.
- Restauration de tout ce que le mod change à la fin de chaque journée, sans dérive d'un jour à l'autre.
- Météos candidates, chez l'hôte (15 décembre 2026, `e-weather-candidates`) : liste d'Offense écrite après la reconstruction de WeatherRegistry, Dust Clouds ajoutée et tirée, aucune météo hors candidates, listes remises au menu et avant la reconstruction du deuxième lobby ; relevé écrit dans le lobby, premier atterrissage sans arrêt (0,05 s au lieu de 14,6 s).
- Lunes qui définissent un monstre imposé, sur ce profil (relevé) : seule Adamance (Cadaver Growths, chance 1).
- Constats du 15 décembre 2026, chez l'hôte, à l'origine des météos candidates et de la correction du relevé : WeatherRegistry garde une météo vanilla ajoutée à une lune (Dust Clouds est restée sur Offense au deuxième lobby) ; au premier lobby, DawnLib enregistre les météos de WeatherRegistry après tous les postfix Harmony de `Terminal.Start` ; le premier atterrissage de la partie arrêtait le jeu 14,6 s, dont 14,5 s pour le relevé.

## Reste à vérifier

Rien de ce qui suit n'a pu être vérifié par les tests en jeu, qui tournent en hôte seul dans un seul processus.

- Multijoueur, chez un client : réception de la config et empreinte identique, même intérieur et même ordre des listes, avec LethalLevelLoader et DawnLib, puis sans LethalLevelLoader. Le chemin est établi dans le code, pas observé.
- L'ordre entre le hook DawnLib de `GenerateNewFloor` et notre prefix chez un client (le finalizer le signale s'il est inversé).
- Le refus d'un joueur sans le mod ou d'une autre version, le message affiché dans son menu, et le départ d'un client dont les intérieurs diffèrent.
- Un joueur qui rejoint en orbite (LobbyControl) : il reçoit la config à la connexion et au levier. LateCompany (rejoindre pendant une journée) n'est pas couvert.
- Quels mods changent la durée d'une heure ou la vitesse du jour.
- Situations non rencontrées dans les parties de test : ruée, éclipse, appareil retiré, fin de quota, lune défi, nids d'Old Birds, monstre placé hors de son pool (StarlancerAIFix), lunes moddées, plus d'un intérieur ou d'une météo moddée. Elles sont couvertes par la lecture du code et les tests unitaires seulement.
- Le monstre imposé n'est vérifié que dans son réglage, pas statistiquement dans les tirages ; le budget moisissure seulement dans le décalage du compteur.
- Le signalement d'une valeur changée par un autre mod en cours de journée (BarberFixes), ajouté après les parties de test.
- Old Birds à l'intérieur : vu chez l'hôte sur Titan et Grand Armory (scénario `d-oldbirds-inside`) : au plus un nid intérieur posé par atterrissage sur 4 ou 5 prévus, et aucun sur une des trois graines, faute de place pour un modèle de 6 m de long et de 9 à 14 m de haut ; quand un nid est posé, un Old Bird réveillé dessus, resté vivant, à l'intérieur et au sol. Pas vu : le blocage du décollage (aucune recherche terminée à l'intérieur en temps accéléré), un nid extérieur présent en même temps (Titan n'en a prévu aucun), la position et le réveil chez un client, l'appareil retiré avec des nids intérieurs, le rendu du modèle face aux plafonds.
- Plages horaires par pool : couvertes par les tests unitaires seulement ; le scénario `b-rules` règle la plage des chiens dans leur pool extérieur, par-dessus une plage du monstre, mais n'a pas été rejoué depuis. Aucun scénario ne règle encore la plage du pool d'une lune.
- Réglages d'un monstre par intérieur : couverts par les tests unitaires seulement ; aucun scénario en jeu ne règle encore une surcharge par intérieur.
- Météos candidates : vérifiées en jeu chez l'hôte seulement (scénario `e-weather-candidates`, 15 décembre 2026, voir `RESULTS.md`). Le côté client (listes écrites depuis la config de l'hôte, mêmes valeurs à l'atterrissage) reste à voir dans une vraie partie à deux.
- Relevé écrit dans le lobby : il arrête le jeu de l'hôte environ 14,5 s au premier lobby de la partie. Un joueur qui rejoint pendant ces secondes pourrait dépasser un délai de connexion : non vérifié, à observer dans une partie à deux.
- Réglages selon la météo et maximum par jour : vérifiés en jeu sur une seule météo moddée et pour le seul pool intérieur ; les modificateurs et combos de météo du pool intérieur ne sont couverts que par les tests unitaires. Le maximum par jour compte les bouches remplies pour un groupe (observé : 5 bouches pour un LightBat), pas les monstres qu'un monstre fait apparaître lui-même en sortant (12 LightBat sont sortis de ces 5 bouches).

## À trancher

- Ordre de priorité entre intérieur et météo : les surcharges d'un monstre (`overrides`) placent `lune|intérieur` avant `lune|météo`, comme demandé le 13 décembre ; les combos de poids font l'inverse (`lune|intérieur|météo` > `lune|météo` > `lune|intérieur`, validé le 12). Garder la différence, ou aligner les deux, et sur quel ordre : question posée à Pierre, sans réponse au 14 décembre.

## Hors v1

- Éditeur web de la config : en v1, elle s'écrit à la main, avec le relevé et `docs/CONFIG.md`.
- Autres modes de spawn, dont un maximum de monstres vivants en même temps.
- Population initiale : N monstres déjà placés dans le niveau à l'atterrissage, hors des bouches, tirés avec les mêmes poids et budgets.
- Interface en jeu, intervalle fractionnaire entre vagues.
- Intérieurs selon la météo : écartés par décision (voir « Décisions »).
