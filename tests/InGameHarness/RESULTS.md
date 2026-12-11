# Résultats des tests en jeu (v1)

11 décembre 2026, profil « v81 - immersion » (environ 170 mods, dont DawnLib, LethalLevelLoader, LethalLib, WeatherRegistry, StarlancerAIFix, SpawnCycleFixes, JLL, Contracted), joué par le harnais sans personne au clavier, en hôte seul, sur Experimentation, temps accéléré ×10 (une journée dure environ 1,8 minute).

**Bilan : les trois scénarios passent sur le build final pour tout ce qui relève de SpawnControl.** Deux bugs du mod trouvés en jeu ont été corrigés. Les seuls échecs restants venaient du harnais, qui imputait à SpawnControl ce que Contracted fait lui-même ; la vérification est corrigée, mais sa dernière version n'a pas été rejouée (limite de 6 lancements atteinte).

## Lancements

| # | Scénario | Résultat | Remarque |
|---|---|---|---|
| 1 | a-neutral | aucun | Jeu tué au bout de quelques secondes par un bug du script (détection de blocage sur l'ancien journal). Corrigé. |
| 2 | a-neutral, 1 jour | 12 PASS, 1 FAIL | Échec du harnais : la vérification de fin de journée comparait tout l'état, et Contracted retire le Whistleblower de la liste intérieure en fin de journée. Vérification refaite par objet, sur les seules valeurs changées par SpawnControl. |
| 3 | b-rules, 1 jour | 39 PASS, 0 FAIL | |
| 4 | c-days, 2 jours + 2e lobby | 113 PASS, 1 FAIL | Même cause : le harnais exigeait le Whistleblower dans le 2e lobby. |
| 5 | c-days, build final | 115 PASS, 0 FAIL | Corrections du mod incluses ; relevé vérifié. |
| 6 | a-neutral, 1 jour + 2e lobby, build final | 26 PASS, 1 FAIL | Même cause, cas d'un seul jour dans le 1er lobby. Le harnais compare désormais avec la fin du dernier jour du 1er lobby ; non rejoué. |

Journaux : `runs/*.log` (non versionnés).

## Ce qui est vérifié en jeu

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

## Bugs du mod trouvés et corrigés

1. **Relevé : clé nulle pour chaque météo vanilla** dans la section `weather_registry` de `spawn-control.discovery.json`. L'effet que WeatherRegistry garde pour une météo vanilla n'est pas celui que DawnLib a enregistré. La clé est maintenant lue dans `TimeOfDay.effects`, comme à l'atterrissage (`ContentIndex.WeatherKey(LevelWeatherType)`). Vérifié au lancement 5 : `Rainy` donne `lethal_company:rainy`, etc. L'atterrissage n'était pas touché.
2. **Bush Wolf traité comme un monstre extérieur placé hors de son pool.** Le jeu le marque `isOutsideEnemy` (c'est le compteur de puissance qu'il rembourse), mais il naît de la moisissure. Sans StarlancerAIFix, régler son poids dans `weeds` aurait affiché un avertissement trompeur, et un monstre moddé du même genre n'aurait pas pu être ajouté au pool moisissure. Un monstre `spawnFromWeeds` appartient désormais aussi au pool `weeds` (`PlacementRules.IsHome`), avec des tests unitaires et une phrase dans `docs/CONFIG.md`. Vérifié au lancement 5 : le message a disparu.

## Observé chez les autres mods

- **Contracted** retire son Whistleblower de la liste intérieure de la lune en cours (`RemoveAll`) en fin de journée, ce qui décale les index de la liste pour la suite. Ce n'est pas le fait de SpawnControl, et sa règle « modifier sans réordonner » ne peut rien contre un autre mod qui retire des entrées. Le contrat Blackout Audit était actif au lancement 6.
- Sur l'hôte, les postfix de `FinishGeneratingNewLevelClientRpc` passent deux fois (étapes envoi et exécution du RPC) : la réaffirmation de SpawnControl est idempotente, sans effet.
- Le Whistleblower est apparu une fois dans le deuxième lobby alors qu'il n'était plus dans la liste : apparition propre à Contracted, hors des vagues.

## Ce que ces tests ne couvrent pas

- **Multijoueur : non testable seul.** Rien n'a été vérifié chez un client : réception de la config, empreinte, même intérieur et même ordre des listes, refus d'un joueur sans le mod ou d'une autre version, message affiché, joueur qui rejoint en orbite. Il faut une partie à deux.
- Une seule lune (vanilla), une seule météo moddée, un seul intérieur imposé. Pas de ruée, d'éclipse, d'appareil retiré, de fin de quota, de lune défi, de nid d'Old Birds, de monstre placé hors de son pool.
- Le monstre imposé n'est vérifié que dans son réglage (monstre et chance), pas statistiquement dans les tirages.
- Temps accéléré ×10 : les vagues et les plages horaires suivent l'horloge du jeu, mais les monstres ont peu de temps réel pour agir ; le joueur ne peut pas mourir et reste dans le vaisseau.
- Le budget moisissure n'est vu que dans le décalage du compteur : après le premier Bush Wolf (maximum 1 par jour), les tirages suivants ne trouvent plus rien.

## Profil et machine après les tests

Chaque lancement n'a fait qu'ajouter des fichiers au profil, retirés ensuite par le script (liste dans `runs/paths.txt`) :

- `BepInEx/plugins/payangar-SpawnControl/` (`SpawnControl.dll`, `SpawnControl.Core.dll`) ;
- `BepInEx/plugins/payangar-SpawnControlHarness/` (`SpawnControl.InGameHarness.dll`, `scenario.json`) ;
- `BepInEx/config/payangar.spawncontrol.cfg`, `BepInEx/config/spawn-control.json` (scénarios b et c) ;
- écrits par le mod ou par d'autres mods pour la sauvegarde du harnais, puis retirés : `BepInEx/config/spawn-control.discovery.json`, 10 fichiers `BepInEx/config/Y4NGZAmmoReserve/SpawnControlHarness#*.json` et `Y4NGZEmployeeFile/SpawnControlHarness#*.json` (retirés à la main après le lancement 6 ; le script les retire désormais), et dans `%USERPROFILE%\AppData\LocalLow\ZeekerssRBLX\Lethal Company` `SpawnControlHarness`, `SpawnControlHarness.moddata` et `DawnLib/ContractSpawnControlHarness`.

Le jeu lui-même réécrit à chaque lancement des fichiers existants. Ils ont été remis depuis une copie prise avant le premier lancement : `LogOutput.log`, `BepInEx/cache/*`, tous les fichiers de `BepInEx/config` (contenu changé pour `347956.Genesis.cfg` et `mattymatty.MattyFixes.cfg`, date seulement pour les autres), et dans LocalLow `LCGeneralSaveData(.moddata)`, `LCUltrawide_SaveData`, `Y4NGZUpgrades/progression_save.txt` et `upgrade_levels.txt` (progression globale de Y4NGZUpgrades, modifiée par les parties de test), les fichiers DawnLib et InputUtils. Les dates de `fumiko-CullFactory/version` et `MonkeyInjectionLibrary.Development.cfg`, que ces mods réécrivent à chaque démarrage, ont été remises (même taille, contenu non comparable faute de copie). Le profil est identique à l'état initial (noms, tailles, dates ; empreintes MD5 du dossier config). Seuls `Player.log` et `Player-prev.log` de Unity restent ceux des tests : le journal Unity de la session précédente est perdu. Steam, lancé par les tests, a été refermé.
