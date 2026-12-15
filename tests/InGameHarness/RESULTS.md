# Résultats des tests en jeu (v1)

## 15 décembre 2026 : météos candidates et relevé dans le lobby (version 1.3.0)

Profil `v81 - immersion`, hôte seul, par `run-guarded.sh` : `e-weather-candidates` (2 jours sur Offense, puis 1 jour dans un deuxième lobby) et `a-neutral`. Config du scénario : Offense avec `lethal_company:rolling_ground_fog` (Dust Clouds), `lethal_company:eclipsed` et `weather_registry:heatwave`.

### Ce que montrent les vérifications

- `e-weather-candidates` : 46 PASS, 0 FAIL. `a-neutral` : 30 PASS, 0 FAIL. Aucun avertissement ni erreur de SpawnControl.
- Liste d'Offense écrite à chaque lobby après la reconstruction de WeatherRegistry : entrées gardées avec leurs valeurs, Dust Clouds ajoutée avec les valeurs par défaut de WeatherRegistry (0/0, aucune lune ne l'a), aucune entrée en double, listes des autres lunes intactes.
- Tirage de WeatherRegistry pour Offense : temps clair 25,6 %, Eclipsed 25,6 %, Dust Clouds 25,6 %, Heatwave 23,1 %, rien d'autre. Les 7 météos tirées ou vues à l'atterrissage sur Offense sont toutes candidates ou claires, dont **Dust Clouds au premier jour du deuxième lobby**.
- Listes remises au menu, et aucune liste du mod en place quand WeatherRegistry reconstruit au deuxième lobby : il les reconstruit comme au premier, sans Dust Clouds.
- Relevé écrit dans le premier lobby, avant tout atterrissage. Hook d'atterrissage de SpawnControl : 0,05 s au premier atterrissage (14,6 s avant la correction, spike du même jour), 0,00 s ensuite.

### Spike du même jour (sonde jetable, non commitée)

Au moment de `SetupFinished`, au premier lobby, DawnLib connaît les météos vanilla mais pas celles de WeatherRegistry (6 entrées dans son registre, 22 au lobby suivant). Il les enregistre 0,1 s plus tard, après tous les postfix Harmony de `Terminal.Start`. WeatherRegistry garde Dust Clouds ajoutée à Offense quand il reconstruit les listes au deuxième lobby. Le premier atterrissage arrêtait le jeu 14,6 s dans `RefreshEnemiesList`, dont 14,5 s pour le relevé.

### Ce que ces tests ne couvrent pas

- Le côté client : listes écrites depuis la config de l'hôte, mêmes valeurs à l'atterrissage, et un joueur qui rejoint pendant l'écriture du relevé au premier lobby.
- Les deux corrections de relecture faites après ce lancement (nom de la méthode de préparation, recherche LethalLib mise en cache) ne changent pas le comportement observé.

### Profil et machine

Profil et LocalLow identiques à la copie prise avant les lancements (0 différence, tailles, dates et MD5).

## 13 décembre 2026 : Old Birds à l'intérieur (commit aa317c2)

Même profil, avec SpawnControl 1.0.0 (a9acea5) installé pour jouer et Reiko88-Lazarus ajouté le matin même. Scénario `d-oldbirds-inside` : Titan, Grand Armory imposé (`magicwesleysmod:grandarmoryflowbackup`), budget intérieur 30, 2 à 4 tirages par vague, Old Bird vanilla et les trois variantes de TrueBotalion (Lightning Vulture, Radhawk, Yield Bird) à 300 dans le pool intérieur. 4 lancements.

**Bilan : quand un nid intérieur est posé, l'Old Bird s'y réveille et reste à l'intérieur, au sol ; mais Grand Armory n'offre presque aucune place au nid.** Aux lancements 1 et 2, un nid a été posé sur les 4 ou 5 prévus, et un Old Bird sorti d'une bouche s'y est réveillé, puis est resté vivant, à l'intérieur et au sol jusqu'au départ du vaisseau. Au lancement 4, sur le build final, aucun des 5 nids prévus n'a trouvé de place : les deux vérifications « au moins un nid » et « au moins un réveil à l'intérieur » échouent, le reste passe. `c-days` ne régresse pas. Deux bugs du mod dans la mesure du modèle du nid et un défaut du harnais ont été trouvés et corrigés.

| # | Build | Scénario | Résultat | Remarque |
|---|---|---|---|---|
| 1 | aa317c2 | d-oldbirds-inside | 27 PASS, 80 FAIL | Les 80 échecs viennent du harnais (voir plus bas). Côté mod : 1 nid posé sur 4 prévus (Radhawk), Radhawk réveillé dessus à 09:36. Lightning Vulture et Yield Bird : aucun nid, modèle mesuré à 12,3 × 12,3 m. |
| 2 | mesure corrigée | d-oldbirds-inside | 31 PASS, 0 FAIL | 1 nid posé sur 5 prévus (Lightning Vulture), Lightning Vulture réveillé dessus à 15:22. |
| 3 | mesure corrigée | c-days, 2 jours + 2e lobby | 116 PASS, 0 FAIL | Aucune régression. |
| 4 | final (relecture) | d-oldbirds-inside | 27 PASS, 2 FAIL | 0 nid posé sur 5 prévus (Old Bird 2, Lightning Vulture 1, Yield Bird 2), donc aucun Old Bird à l'intérieur. Un Yield Bird sorti dehors à 19:00 n'a pas touché aux nids intérieurs. |

Le build final ajoute au lancement 2 les corrections de la relecture du code : le rayon autour du nid compte le décalage entre le centre du modèle et son point de pose, et la mesure ignore l'échelle d'un éventuel parent du prefab (sans effet ici, ces prefabs n'en ont pas). Le rayon ne joue que dans deux des refus, « trop peu de sol autour » et « près d'une porte », peu nombreux au lancement 4 (4 à 9 et 0 à 1 par monstre). Le 0 vient donc surtout du plan tiré ce jour-là. C'est une inférence : rien ne permet de rejouer la même graine.

Journaux : `runs/20261213-*.log` (non versionnés).

### Ce que montrent les vérifications

- **Nids posés à l'atterrissage** : tous sur la navmesh intérieure, à l'intérieur, et seulement pour les monstres du scénario. Lancement 1 : Radhawk en (108,4 ; -219,6 ; 155,5). Lancement 2 : Lightning Vulture en (207,1 ; -219,6 ; 20,8). Lancement 4 : aucun. Sur 60 essais par nid, les refus sont surtout « sol pas plat » (20 à 39), « pas atteignable depuis l'entrée principale » (9 à 34) et « pas de navmesh pour le monstre » (6 à 22). Le modèle mesure 5,7 à 6,5 m de long et 9 à 14 m de haut.
- **Réveil** (lancements 1 et 2) : le monstre à nid sorti d'une bouche prend le nid intérieur. Il est téléporté à la position exacte du nid (`destroying nest object` dans le log du jeu). Après son `Start`, il est vivant, `isOutside` est à faux et il est plus près d'un nœud intérieur que d'un nœud extérieur. À chaque vague suivante, il est toujours vivant, à l'intérieur et hors de l'état de vol (7 vagues au lancement 1, 4 au lancement 2).
- **Pas de vol** : aucun passage à l'état de vol vu. Aucune recherche ne s'est terminée à l'intérieur pendant la journée (temps ×10, environ 1,9 minute réelle), donc le prefix qui retire le décollage n'a pas été atteint. L'absence de vol est observée ; le blocage lui-même ne l'est pas.
- **Nids extérieurs** : Titan n'en a prévu aucun ces trois jours (0 avant et 0 après la pose des nids intérieurs). « Aucun nid extérieur pris » passe, mais le tri par côté n'a jamais eu de nid extérieur à écarter.
- **Plus de nid libre** : une fois chaque nid intérieur promis, l'hôte met le monstre à 0 le temps du tirage. C'est vu à chaque ouverture de bouche (21 fois par monstre sans nid aux lancements 2 et 4), et aucun monstre à nid n'a été retiré faute de nid.
- Poids 300 des quatre monstres ajoutés en fin de liste intérieure, budget 30, minimum et maximum par vague, valeurs remises en fin de journée, aucune erreur de SpawnControl.

### À décider

Sur Grand Armory, la pose réussit au mieux pour un nid sur quatre ou cinq, et parfois pour aucun. Les monstres sans nid ne sortent alors jamais à l'intérieur, et la config ne le montre que dans le log. Trois pistes : accepter (c'est documenté, « un petit intérieur peut n'avoir aucune place ») ; assouplir les règles qui refusent le plus (tolérance de sol plat, accessibilité depuis l'entrée principale) ; ou ajouter au scénario un intérieur plus vaste pour séparer ce qui vient de l'intérieur de ce qui vient des règles.

### Bugs du mod trouvés et corrigés

La taille du modèle du nid, qui décide de la place qu'il lui faut, était mal mesurée (`InsideNests.NestModel.MeshBounds`) :

1. **Maillages invisibles comptés.** Toute `MeshFilter` du prefab comptait, même sans rendu. Les nids de Lightning Vulture et de Yield Bird portent un paratonnerre JLL (`JLightningRod`), une sphère déclencheur d'environ 12 m de diamètre dont le `MeshRenderer` est actif mais sans matériau, donc invisible. Elle portait l'empreinte à 12,3 × 12,3 m, et aucun de ces deux nids ne trouvait de place (lancement 1). Lu dans le bundle `tazgmondsoldbirdvarients.lethalbundle`. Désormais, seuls comptent les renderers actifs, avec au moins un matériau, sur un objet actif.
2. **Échelle de la racine oubliée.** La boîte était calculée dans l'espace local de la racine du prefab, donc sans son échelle, alors que `Object.Instantiate` la garde. Les nids d'Old Bird (vanilla et variantes) ont une racine à l'échelle 1,39 : le modèle réel est 1,39 fois plus grand que la mesure. Radhawk mesurait 4,7 × 2,8 m et 7,2 m de haut au lancement 1, et mesure 6,5 × 3,9 m et 10 m avec la correction. La boîte est maintenant mesurée dans le repère d'un nid posé à l'origine, avec l'échelle de la racine.

Ce code dépend de Unity : pas de test unitaire possible. Vérifié au lancement 2 : Lightning Vulture mesuré 6,5 × 3,9 m, un nid posé, réveil à l'intérieur.

### Correction du harnais

La vérification des poids à l'ouverture d'une bouche n'admettait qu'un seul écart : un monstre mis à 0 hors de sa plage horaire. Or le mod met aussi à 0, le temps du tirage, un monstre à nid dont tous les nids intérieurs sont promis : ce sont les 80 échecs du lancement 1. Le harnais calcule maintenant lui-même les nids intérieurs libres (nids intérieurs du type, moins les bouches qui en attendent un, moins les monstres sortis qui n'ont pas encore pris leur nid). Il attend 0 quand il n'en reste aucun, et le poids inchangé sinon.

### Profil et machine

Trois appels de `run-guarded.sh` : lancement 1, lancements 2 et 3, lancement 4. Chacun a eu sa copie dans `lethal/cache/snapshot-20261213-harness-<n>/` (profil : 3215 fichiers et 397 dossiers ; LocalLow : 78 fichiers et 10 dossiers). Après chaque appel, 165 fichiers du profil et 11 de LocalLow ont été remis ou retirés, et la comparaison avec la copie de l'appel a donné 0 différence. Avant de prendre la troisième copie, la comparaison avec la copie d'avant le lancement 1 avait elle aussi donné 0 différence. En place : SpawnControl 1.0.0 (a9acea5) avec son `spawn-control.json` (identique à celui du dossier du modpack) et son `payangar.spawncontrol.cfg`, Reiko88-Lazarus, et `me.biodiversity.rock.cfg` dans sa version de 10:23 (`Titan:0`, MD5 `7b854824d08dec441eb1d3e9855b04b3`). Aucun fichier `SpawnControlHarness` ne reste, `mods.yml` n'a pas été touché, et les trois copies ont été supprimées. Steam tournait déjà et n'a pas été arrêté.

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
