# Résultats des tests en jeu (v1)

## 12 décembre 2026 : réglages par météo et maximum par jour (commit 7462fc5)

Même profil, auquel une autre session avait ajouté SpawnControl 1.0.0 (a9acea5) pour jouer, avec la config du modpack (21 lunes). Build testé : branche `v1` après 7462fc5, avec les corrections du harnais ci-dessous. 5 lancements.

**Bilan : b-rules, c-days et a-neutral passent sans échec ; aucun bug du mod trouvé en jeu.** Les deux défauts du harnais signalés par la session du modpack sont corrigés. La dérive corrigée est vérifiée en jeu sur Vow avec la config du modpack (lancement 4). La version finale de la vérification « monstres encore listés », écrite après le lancement 4, n'a pas tourné en jeu : son rejeu sur Vow s'est arrêté avant l'atterrissage (lancement 5) ; les lancements 2 à 4 avaient la première correction, plus stricte.

| # | Scénario | Résultat | Remarque |
|---|---|---|---|
| 1 | b-rules, 1 jour | 39 PASS, 0 FAIL | Bloc météo, maximum par jour du pool intérieur, surcharges du Bracken. |
| 2 | c-days, 2 jours + 2e lobby | 116 PASS, 0 FAIL | Vérifications du 2e lobby corrigées. |
| 3 | a-neutral, 1 jour + 2e lobby | 27 PASS, 0 FAIL | Aucune valeur changée, aucun tirage refusé. |
| 4 | r2-vow (scénario du modpack, config du modpack), 1 jour + 2e lobby | 106 PASS, 1 FAIL | Échec du harnais : il exigeait encore deux monstres LethalLib que le jeu a perdus et que la config ne pondère pas. Vérification refaite. |
| 5 | r2-vow, harnais final | 5 PASS, 1 FAIL | Arrêt du harnais : l'intérieur tiré, Drains, a mis plus de 30 s à se générer, délai que le harnais laissait au début de l'atterrissage. Délai porté à 180 s, non rejoué (limite de 5 lancements). |

Journaux : `runs/20261212-*.log` (non versionnés).

### Ce que b-rules vérifie de nouveau

Experimentation, météo moddée Cloudy imposée, config `scenarios/b-rules/spawn-control.json` :

- **bloc météo** `weather_registry:cloudy` : budget extérieur 9 (5 sur la lune), champ par champ : le `per_wave` extérieur [1, 2] de la lune reste en place ; le bloc `lethal_company:eclipsed` ne s'applique pas ;
- **surcharges du Bracken** : puissance 2 (surcharge météo, 5 de base) et maximum 1 (surcharge lune|météo, prioritaire sur la météo seule à 2 et la base à 3), sur son EnemyType une fois atterri, après JLL ;
- **maximum par jour du pool intérieur** (4, venu du bloc météo) : atteint dès la première vague (6/4) ; les 17 tirages intérieurs suivants de la journée ont été refusés, et aucun tirage autorisé n'a trouvé le pool à son maximum. Le dépassement vient du groupe : le deuxième tirage a donné un LightBat, pour lequel SpawnCycleFixes a rempli 5 bouches. Comportement documenté (« le tirage qui atteint le maximum amène tout son groupe »).
- tout ce que b-rules vérifiait déjà (intérieurs, poids, pool exclusif, monstre imposé, plages horaires, minimum et maximum par vague, moisissure, restauration) passe toujours.

Observé : **LightBat fait sortir plusieurs chauves-souris d'une même bouche** (« vent group: 5 spawned together ») : 12 LightBat sont apparus pour les 5 bouches comptées. Le maximum par jour compte une bouche attribuée comme un monstre, comme le jeu compte ses propres maximums : ce qu'un monstre fait apparaître lui-même en sortant n'y entre pas.

### Corrections du harnais

1. **Deuxième lobby.** « Pas de dérive » et « tous les monstres encore listés » comparaient avec les listes du jeu avant SpawnControl. Sur une lune dont LethalLevelLoader gère le contenu (Vow), le jeu perd les monstres LethalLib au deuxième lobby et la config les ajoute en fin de liste : le harnais comptait ces ajouts comme une dérive et les monstres comme absents. Désormais, la dérive admet un seul écart, l'entrée d'un monstre que le jeu ne liste plus dans ce pool (SpawnControl ne retire jamais une entrée du jeu ; un poids ou une valeur mal restaurés restent une dérive). La présence se vérifie après SpawnControl : un monstre que le jeu liste encore doit l'être toujours ; un monstre que le jeu a perdu est signalé, remis ou non selon que la config le pondère (les poids attendus le vérifient). Vu en jeu au lancement 4 : 7 monstres LethalLib perdus par le jeu et remis par la config (Aloe, Black Vulture, LightBat, Locker, Vermin, Leaf Boy, Ogopogo) ; Cabinet (poids 0 dans la config) et Bundy Chainsaw (absent de la config) restent absents, à juste titre : la première correction les exigeait encore (échec du lancement 4), la version finale les signale seulement, puisque le jeu ne les listait plus avant SpawnControl.
2. **Poids d'un monstre listé plusieurs fois** : la somme de ses entrées, comme le jeu la tire ; SpawnControl met le poids sur une seule entrée et 0 sur les autres (`PoolPlanner`) : la première, sauf pour le monstre imposé (voir plus bas). Le harnais exigeait la même valeur sur chaque entrée.

### Profil et machine

`run-scenario.sh` refuse un profil où SpawnControl est déjà installé. Nouveau `run-guarded.sh` (voir README) : jeu fermé vérifié, copie complète du profil (3207 fichiers, 395 dossiers) et de `LocalLow/ZeekerssRBLX/Lethal Company` (78 fichiers, 10 dossiers) avec un manifeste MD5, taille et date (`profile-snapshot.py`), retrait des fichiers SpawnControl du modpack pendant les lancements, puis remise depuis la copie et comparaison. Trois appels (lancements 1, 2 à 4, 5), chacun avec sa copie dans `lethal/cache/snapshot-20261212-harness-<n>/`. Après chaque appel, environ 164 fichiers du profil et 11 de LocalLow remis ou retirés, dont les DLL, le `spawn-control.json` et le `payangar.spawncontrol.cfg` du modpack, `LogOutput.log`, `BepInEx/cache`, les configs réécrites par les mods, `LCGeneralSaveData`, la progression Y4NGZUpgrades et cette fois aussi `Player.log` et `Player-prev.log` ; comparaison finale : 0 différence.

Après le dernier appel, comparaison avec la copie prise avant le lancement 1 : profil 3207 fichiers et 395 dossiers, LocalLow 78 fichiers et 10 dossiers, 0 différence. Les DLL de SpawnControl 1.0.0, le `spawn-control.json` (identique à celui du dossier du modpack) et le `payangar.spawncontrol.cfg` du modpack sont en place, `mods.yml` n'a pas été touché, aucun fichier `SpawnControlHarness` ne reste. Steam tournait déjà avant les tests et n'a pas été arrêté.

### Relevé à la relecture du code, corrigé depuis

Un monstre imposé avec une chance entre 0 et 1 n'était jamais imposé si la liste intérieure contenait deux fois le même objet `EnemyType` pour ce monstre et que la config réglait son poids : sous 1, le jeu applique la chance à la dernière entrée de ce type, et à 1 il prend la première (`RoundManager.AssignRandomEnemyToVent`, Assembly-CSharp décompilé, lignes 70962-70998), alors que SpawnControl mettait le poids sur la première et 0 sur les suivantes. L'avertissement « pas de poids au-dessus de 0 » ne se déclenchait pas.

**Corrigé** (décision : déplacer le poids plutôt que seulement avertir). Le poids réglé par la config va sur l'entrée que le jeu lit pour le monstre imposé du jour : la dernière sous 1, la première à 1. Les autres entrées du même monstre passent à 0, la liste garde son ordre et ses entrées. Le monstre imposé est celui de la config, bloc météo de la lune compris, sinon celui du jeu. L'avertissement vérifie désormais cette entrée-là. Couvert par les tests unitaires (`PoolPlannerTests`) ; pas rejoué en jeu.

## 11 décembre 2026

11 décembre 2026, profil « v81 - immersion » (environ 170 mods, dont DawnLib, LethalLevelLoader, LethalLib, WeatherRegistry, StarlancerAIFix, SpawnCycleFixes, JLL, Contracted), joué par le harnais sans personne au clavier, en hôte seul, sur Experimentation, temps accéléré ×10 (une journée dure environ 1,8 minute).

**Bilan : les trois scénarios passent sur le build final pour tout ce qui relève de SpawnControl.** Deux bugs du mod trouvés en jeu ont été corrigés. Les seuls échecs restants venaient du harnais, qui imputait à SpawnControl ce que Contracted fait lui-même ; la vérification est corrigée, mais sa dernière version n'a pas été rejouée (limite de 6 lancements atteinte).

### Lancements

| # | Scénario | Résultat | Remarque |
|---|---|---|---|
| 1 | a-neutral | aucun | Jeu tué au bout de quelques secondes par un bug du script (détection de blocage sur l'ancien journal). Corrigé. |
| 2 | a-neutral, 1 jour | 12 PASS, 1 FAIL | Échec du harnais : la vérification de fin de journée comparait tout l'état, et Contracted retire le Whistleblower de la liste intérieure en fin de journée. Vérification refaite par objet, sur les seules valeurs changées par SpawnControl. |
| 3 | b-rules, 1 jour | 39 PASS, 0 FAIL | |
| 4 | c-days, 2 jours + 2e lobby | 113 PASS, 1 FAIL | Même cause : le harnais exigeait le Whistleblower dans le 2e lobby. |
| 5 | c-days, build final | 115 PASS, 0 FAIL | Corrections du mod incluses ; relevé vérifié. |
| 6 | a-neutral, 1 jour + 2e lobby, build final | 26 PASS, 1 FAIL | Même cause, cas d'un seul jour dans le 1er lobby. Le harnais compare désormais avec la fin du dernier jour du 1er lobby ; non rejoué. |

Journaux : `runs/*.log` (non versionnés).

### Ce qui est vérifié en jeu

**Sans config (a)**, à chaque atterrissage et à chaque vague : listes (poids et ordre), budgets, intervalle, monstre imposé, puissance et maximum des monstres, table des intérieurs, minimums par vague, tirages, poids pendant les tirages, tout est identique avant et après les patchs de SpawnControl. Aucune valeur changée, aucun tirage refusé, aucune erreur. Vrai aussi dans un deuxième lobby du même processus.

**Avec config (b)**, sur Experimentation, météo moddée Cloudy imposée, moisissure forcée :

- table d'intérieurs de la config (Facility 0, Mansion 100) en place dans `GenerateNewFloor` avec LethalLevelLoader et DawnLib, Mansion générée, table de la lune remise ensuite. LethalLevelLoader reçoit déjà la même table (postfix de `GetValidExtendedDungeonFlows`). Aucun avertissement « poids changé après SpawnControl » : côté hôte, le hook DawnLib ne réécrit rien après notre prefix ;
- poids lune × intérieur : Hoarding Bug 50 × 2 sur Mansion = 100, combo lune|intérieur du Bracken à 33 ;
- règle de météo moddée : Mouthdog 40 + 20 sous `weather_registry:cloudy` = 60 ;
- budgets intérieur 12, extérieur 9, jour 15, du niveau et du jour ; intervalle d'une heure ; pool de jour exclusif ; monstre imposé Hoarding Bug à 0,3 ;
- puissance 2 et maximum 1 du Bracken après le passage de JLL, et au plus un Bracken apparu dans la journée ;
- tirages par vague : maximum jamais dépassé, minimum atteint sauf vague arrêtée par un tirage vide, faute de bouches ou de budget ; champ minimum du jeu relevé le temps de la vague seulement (intérieur, extérieur) ; tirages de jour ajoutés après la vague du jeu ;
- plages horaires : Crawler (12:00-24:00) à 0 aux tirages intérieurs avant midi, jugés à l'heure d'ouverture de la bouche ; Mouthdog (06:00-12:00) à 0 aux vagues extérieures après midi ; poids intacts dans la plage ;
- pool moisissure : Bush Wolf à 55, compteur de puissance décalé de -2 pendant chaque tirage (budget 6 au lieu de 4) ;
- fin de journée : les 16 valeurs changées par SpawnControl reviennent à celles du jeu.

**Plusieurs jours et deuxième lobby (c)**, même config : à chaque atterrissage, SpawnControl change les mêmes 16 valeurs en partant des mêmes valeurs du jeu (pas de dérive, pas de calcul sur sa propre sortie), toutes restaurées chaque soir ; dans le deuxième lobby, les 9 monstres LethalLib encore listés à la fin du premier le sont toujours.

### Bugs du mod trouvés et corrigés

1. **Relevé : clé nulle pour chaque météo vanilla** dans la section `weather_registry` de `spawn-control.discovery.json`. L'effet que WeatherRegistry garde pour une météo vanilla n'est pas celui que DawnLib a enregistré. La clé est maintenant lue dans `TimeOfDay.effects`, comme à l'atterrissage (`ContentIndex.WeatherKey(LevelWeatherType)`). Vérifié au lancement 5 : `Rainy` donne `lethal_company:rainy`, etc. L'atterrissage n'était pas touché.
2. **Bush Wolf traité comme un monstre extérieur placé hors de son pool.** Le jeu le marque `isOutsideEnemy` (c'est le compteur de puissance qu'il rembourse), mais il naît de la moisissure. Sans StarlancerAIFix, régler son poids dans `weeds` aurait affiché un avertissement trompeur, et un monstre moddé du même genre n'aurait pas pu être ajouté au pool moisissure. Un monstre `spawnFromWeeds` appartient désormais aussi au pool `weeds` (`PlacementRules.IsHome`), avec des tests unitaires et une phrase dans `docs/CONFIG.md`. Vérifié au lancement 5 : le message a disparu.

### Observé chez les autres mods

- **Contracted** retire son Whistleblower de la liste intérieure de la lune en cours (`RemoveAll`) en fin de journée, ce qui décale les index de la liste pour la suite. Ce n'est pas le fait de SpawnControl, et sa règle « modifier sans réordonner » ne peut rien contre un autre mod qui retire des entrées. Le contrat Blackout Audit était actif au lancement 6.
- Sur l'hôte, les postfix de `FinishGeneratingNewLevelClientRpc` passent deux fois (étapes envoi et exécution du RPC) : la réaffirmation de SpawnControl est idempotente, sans effet.
- Le Whistleblower est apparu une fois dans le deuxième lobby alors qu'il n'était plus dans la liste : apparition propre à Contracted, hors des vagues.

### Ce que ces tests ne couvrent pas

- **Multijoueur : non testable seul.** Rien n'a été vérifié chez un client : réception de la config, empreinte, même intérieur et même ordre des listes, refus d'un joueur sans le mod ou d'une autre version, message affiché, joueur qui rejoint en orbite. Il faut une partie à deux.
- Une seule lune (vanilla), une seule météo moddée, un seul intérieur imposé. Pas de ruée, d'éclipse, d'appareil retiré, de fin de quota, de lune défi, de nid d'Old Birds, de monstre placé hors de son pool.
- Le monstre imposé n'est vérifié que dans son réglage (monstre et chance), pas statistiquement dans les tirages.
- Temps accéléré ×10 : les vagues et les plages horaires suivent l'horloge du jeu, mais les monstres ont peu de temps réel pour agir ; le joueur ne peut pas mourir et reste dans le vaisseau.
- Le budget moisissure n'est vu que dans le décalage du compteur : après le premier Bush Wolf (maximum 1 par jour), les tirages suivants ne trouvent plus rien.

### Profil et machine après les tests

Chaque lancement n'a fait qu'ajouter des fichiers au profil, retirés ensuite par le script (liste dans `runs/paths.txt`) :

- `BepInEx/plugins/payangar-SpawnControl/` (`SpawnControl.dll`, `SpawnControl.Core.dll`) ;
- `BepInEx/plugins/payangar-SpawnControlHarness/` (`SpawnControl.InGameHarness.dll`, `scenario.json`) ;
- `BepInEx/config/payangar.spawncontrol.cfg`, `BepInEx/config/spawn-control.json` (scénarios b et c) ;
- écrits par le mod ou par d'autres mods pour la sauvegarde du harnais, puis retirés : `BepInEx/config/spawn-control.discovery.json`, 10 fichiers `BepInEx/config/Y4NGZAmmoReserve/SpawnControlHarness#*.json` et `Y4NGZEmployeeFile/SpawnControlHarness#*.json` (retirés à la main après le lancement 6 ; le script les retire désormais), et dans `%USERPROFILE%\AppData\LocalLow\ZeekerssRBLX\Lethal Company` `SpawnControlHarness`, `SpawnControlHarness.moddata` et `DawnLib/ContractSpawnControlHarness`.

Le jeu lui-même réécrit à chaque lancement des fichiers existants. Ils ont été remis depuis une copie prise avant le premier lancement : `LogOutput.log`, `BepInEx/cache/*`, tous les fichiers de `BepInEx/config` (contenu changé pour `347956.Genesis.cfg` et `mattymatty.MattyFixes.cfg`, date seulement pour les autres), et dans LocalLow `LCGeneralSaveData(.moddata)`, `LCUltrawide_SaveData`, `Y4NGZUpgrades/progression_save.txt` et `upgrade_levels.txt` (progression globale de Y4NGZUpgrades, modifiée par les parties de test), les fichiers DawnLib et InputUtils. Les dates de `fumiko-CullFactory/version` et `MonkeyInjectionLibrary.Development.cfg`, que ces mods réécrivent à chaque démarrage, ont été remises (même taille, contenu non comparable faute de copie). Le profil est identique à l'état initial (noms, tailles, dates ; empreintes MD5 du dossier config). Seuls `Player.log` et `Player-prev.log` de Unity restent ceux des tests : le journal Unity de la session précédente est perdu. Steam, lancé par les tests, a été refermé.
