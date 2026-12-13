# Étude : Old Birds à l'intérieur (Titan, Grand Armory)

Étude de faisabilité en lecture seule, 13 décembre 2026. Rien n'a été implémenté ni lancé. Sources : code décompilé de v81 (`C:\Users\pierr\dev\lethal\cache\decompiled\_extra\vanilla\Assembly-CSharp.decompiled.cs`, noté `AC` ci-dessous), mods décompilés du même cache, bundles du profil `v81 - immersion` lus avec UnityPy, journaux du harnais. Ce qui n'a pas été lu est marqué « inférence ».

## Décision et mise en œuvre (13 décembre 2026, après l'étude)

Pierre a tranché autrement que la proposition de la section 5 : **pas de clé dédiée** (`inside_without_nest` abandonnée), et un Old Bird intérieur **se comporte comme dehors**, avec des nids. Implémenté sur la branche `v1`, couvert par les tests unitaires, pas encore joué en jeu. Référence : `docs/DESIGN.md`, section « Old Birds à l'intérieur », et `docs/CONFIG.md`, section « Old Birds inside ».

- **Config** : un monstre à nid se règle dans le pool `inside` comme tout monstre. Le refus de `PlacementRules` ne vaut plus que pour les pools `daytime` et `weeds`. StarlancerAIFix reste exigé (règle du changement de pool, avec un message propre aux monstres à nid).
- **Nids intérieurs** : posés par l'hôte à l'atterrissage, dans un postfix de `PredictAllOutsideEnemies` (il s'exécute aussi quand le prefix de SpawnCycleFixes remplace la prévision). Leur nombre vient des vagues intérieures jouées d'avance avec le pool intérieur de la config ; leur place, d'un tirage sur la graine filtré (navmesh du monstre hors conduits, atteignable, sol plat, place pour le modèle et autour, loin des entrées, portes, passages, bouches et autres nids). La liste complète des nids est renvoyée aux clients.
- **Réveil** : au lieu de vider `nestSpawnPrefab` (section 5), le prefix de `EnemyAI.Start` ne montre au monstre que les nids de son côté du bâtiment. Un Old Bird sorti d'une bouche prend un nid intérieur et s'y téléporte ; un Old Bird sorti dehors ne prend jamais un nid intérieur.
- **Plus de nid libre** : l'hôte écarte le monstre du tirage intérieur (poids à 0 le temps du tirage), plutôt que de le laisser se détruire. Filet : le chemin du jeu sans nid.
- **Vol** : coupé comme proposé (prefix de `RadMechAI.FinishedCurrentSearchRoutine`), pour les Old Birds intérieurs des monstres du jour seulement.
- **Appareil** : non traité par l'étude. `LungProp.DisconnectFromMachinery` fait apparaître un Old Bird par nid de la scène (AC:94386-94393) ; ceux qui dépassent les nids extérieurs sont envoyés sur les nids intérieurs.
- **Liste d'intérieurs** (garde-fou de la section 5) : non retenue. Le contrôle passe par les poids (`combos` lune|intérieur) et par la place : un intérieur sans salle assez grande pour le modèle n'a pas de nid, donc pas d'Old Bird intérieur, et le log le dit.

Corrections après vérification dans le code :

- La RPC client s'appelle `SyncNestSpawnPositionsClientRpc` (AC:70292-70331), appelée par `SyncNestSpawnObjectsOrderServerRpc` (AC:70257) ; il n'y a pas de `SyncNestSpawnObjectsOrderClientRpc`. Le client vide sa liste et la reconstruit dans l'ordre reçu.
- SpawnCycleFixes : son filtre « pas de nid sur la carte » cherche les nids par `FindObjectsByType` (`SpawnCycleFixes.decompiled.cs:619`), donc voit aussi les nids intérieurs. Sans effet avant cette fonctionnalité, il laisse maintenant passer un tirage extérieur d'Old Bird quand seuls des nids intérieurs restent ; l'Old Bird est alors retiré, comme sans SpawnCycleFixes.
- LethalElementsForky (éruption solaire) agit aussi sur les nids d'Old Bird par `FindObjectsByType` et peut en réveiller un intérieur (`voxx.LethalElementsPlugin.decompiled.cs:5054`, `5262-5285`).
- Le reste des constats vérifiés tient : bloc nid de `EnemyAI.Start` (AC:61066-61099), `UseNestSpawnObject` (AC:60995-61011), postfix de StarlancerAIFix après le `return` (`StarlancerAI.decompiled.cs:262-326`), seule entrée en vol à AC:48685.

## Verdict : faisable avec limites

- Le blocage n'est pas l'IA de l'Old Bird, c'est `EnemyAI.Start` : un monstre à nid qui démarre sans nid libre se détruit chez l'hôte et devient invisible et « mort » chez les clients ; s'il reste un nid libre dehors, il **s'y téléporte**. Ce code tourne sur toutes les machines. Il faut un chemin « sans nid » dans `EnemyAI.Start`, sur toutes les machines, que spawn-control peut poser sans réseau supplémentaire (la config est déjà synchronisée).
- Une fois ce verrou levé, `RadMechAI` fonctionne à l'intérieur avec StarlancerAIFix (bascule `isOutside`, nœuds intérieurs, remboursement au pool intérieur). Il n'y a aucune ligne de `RadMechAI` qui lise `isOutside`.
- Les trois variantes TrueBotalion réutilisent `RadMechAI` tel quel (aucun script propre) : ce qui vaut pour l'Old Bird vanilla vaut pour elles.
- Limites qui restent : le corps (environ 9,6 m de haut) traverse visuellement plafonds et encadrements, le vol peut se déclencher sous un grand volume sans plafond proche, la charge et les missiles explosent beaucoup dans des couloirs, l'Old Bird tire sur les monstres intérieurs, et il ne ressort jamais du bâtiment. Le multijoueur côté client ne peut pas être vérifié par le harnais.
- Grand Armory se prête bien au cas : tuiles de 20 × 20 × 80 m sur quatre niveaux, taille multipliée jusqu'à 3 sur Titan, 5 à 7 bouches.

## 1. Pourquoi c'est refusé aujourd'hui, et ce qui se passerait sans le refus

`PlacementRules.RefusalReason` refuse tout monstre `requireNestObjectsToSpawn` hors du pool extérieur (`src/SpawnControl.Core/Resolution/PlacementRules.cs:16-18`). Ce refus protège d'un vrai problème :

- `EnemyAI.Start` (AC:61064-61104) fixe `isOutside = enemyType.isOutsideEnemy` puis, **si le type est extérieur et a un `nestSpawnPrefab`**, cherche dans `RoundManager.enemyNestSpawnObjects` un nid du même type. La décision dépend du type, pas de l'endroit où le monstre apparaît.
- Nid trouvé : `UseNestSpawnObject` (AC:60995-61011) **déplace le monstre sur le nid** (`transform.position = nestSpawnObject.transform.position`) et consomme le nid. Un Old Bird sorti d'une bouche intérieure se retrouverait dehors, et un Old Bird extérieur prévu plus tard n'aurait plus de nid.
- Pas de nid et `requireNestObjectsToSpawn` : `isEnemyDead = true`, puis `Destroy` chez l'hôte, `EnableEnemyMesh(false)` chez un client (AC:61085-61097).
- Les clients ont la même liste de nids, dans le même ordre (`SyncNestSpawnObjectsOrderClientRpc`, AC:70310-70331) : la téléportation ou la mort se produit aussi chez eux.
- StarlancerAIFix ne règle pas ce cas : son postfix de `EnemyAI.Start` (`AudioKnight-StarlancerAIFix/StarlancerAI.decompiled.cs:262-326`) passe après le `return` du vanilla, sur un monstre déjà marqué mort ou déjà téléporté au nid.

Les données des variantes (bundle `tazgmondsoldbirdvarients.lethalbundle`) : `isOutsideEnemy = 1`, `requireNestObjectsToSpawn = 1`, un `nestSpawnPrefab` chacune. Le relevé de la modpack dit la même chose pour les quatre clés (`needs_nest: true`, `lethal-company/modpacks/v81-immersion/spawn-control/spawn-control.discovery.json`).

## 2. RadMechAI à l'intérieur, point par point

| Sujet | Constat | Preuve |
|---|---|---|
| Spawn depuis une bouche | `SpawnEnemyFromVent` instancie le prefab sur `vent.floorNode` (AC:71055-71063). Aucun code propre à l'Old Bird. Seul le bloc nid de `EnemyAI.Start` gêne (section 1). `RadMechAI.Start` se contente d'appeler `base.Start()` (AC:48139-48142). | AC:71055, AC:48139 |
| Spawn à un nœud choisi | Possible avec `SpawnEnemyOnServer` à une position navmesh, mais ce serait un nouveau système de spawn hors des vagues, des budgets et des compteurs (la « population initiale » est hors v1 dans `DESIGN.md`). La bouche réutilise tout ce qui existe. | AC:71065 |
| `isOutside` | Fixé depuis le type (AC:61066), donc `true`. StarlancerAIFix compare le nœud intérieur le plus proche au nœud extérieur le plus proche et appelle `SetEnemyOutside(false)`, qui recharge les nœuds intérieurs (AC:63139-63143), et choisit un `favoriteSpot`. Il range aussi le monstre dans sa liste intérieure pour le remboursement. | StarlancerAI.decompiled.cs:292-305, 322-324, 339-346 |
| `isOutside` dans l'IA | Aucune lecture de `isOutside` dans `RadMechAI` (AC:47850-50128). Recherche, vol, ciblage passent par `allAINodes`, des raycasts et des sphères physiques. | grep sur la plage |
| DawnLib | Son hook de `EnemyAI.Start` qui recale intérieur et extérieur s'efface quand StarlancerAIFix est là. | dawnlib.decompiled.cs:3508-3520 |
| Navmesh et taille | `NavMeshAgent` des quatre prefabs du bundle : `agentTypeID 0` (Humanoid), rayon 1,6, hauteur 2. La navmesh de Grand Armory est cuite pour l'agent 0 (`NavMeshSurface`, `m_AgentTypeID 0`). L'Old Bird marche donc partout où marche un humanoïde. Le rayon de l'agent ne change pas la navmesh : il passe par des portes de 2 m, et son corps traverse visuellement murs et plafonds (l'agent ne heurte pas la géométrie). Inférence pour le prefab vanilla : la copie `RadMechEnemy` du bundle a les mêmes valeurs. | bundle variantes, bundle Grand Armory |
| Zones interdites | `SizeLimit = MediumSpaces` (variantes) retire les zones 5 et 6 du masque (AC:70755-70777). Grand Armory marque 50 volumes `CrawlSpaceModifier` en zone 5 : l'Old Bird ne passe pas par les conduits. | AC:70762, bundle Grand Armory |
| Vol | Le vol ne démarre qu'à la fin d'une recherche, s'il n'y a **aucun collider à moins de 60 m au-dessus** du point situé 9,62 m au-dessus de lui (AC:48680-48687). L'atterrissage exige un nœud sans plafond à moins de 15 m (AC:48394-48409), sinon retour à la marche (AC:48359-48371). En vol, l'Old Bird avance en ligne droite à 12 m/s sans collision (AC:49060) : sous un très grand volume ouvert il traverserait murs et étages. Dans une salle à plafond ordinaire, il ne vole jamais. Grand Armory a des tuiles de 80 m de haut (puits, ascenseur, escaliers hauts) : je ne sais pas si leurs plafonds sont à moins de 70 m du sol, à observer. | AC:48683, AC:48396-48399 |
| Ciblage | Sphère de 60 m devant l'œil, ligne de vue obligatoire (`Linecast` sur `collidersAndRoomMaskAndDefault`), cible toute `IVisibleThreat` sauf un autre Old Bird (AC:49436-49505). À l'intérieur les murs coupent la vue : moins de tirs. StarlancerAIFix ajoute `IVisibleThreat` à Blob, Butler, Centipede, Crawler, Flowerman, HoarderBug, Nutcracker, SandSpider, Stingray : l'Old Bird les prendra pour cibles. | AC:49463, StarlancerAI.decompiled.cs:218, 644-665 |
| Saisie au lance-flammes | Déclenchée à moins de 5,2 m d'un joueur, **sans test de mur** (AC:49364-49371) ; la saisie elle-même vérifie la ligne de vue (AC:49111). Dans une tour à étages, un joueur juste au-dessus peut déclencher la tentative, pas la mise à mort. | AC:49340-49378 |
| Missiles | Explosent au premier mur touché (masque 526592, AC:50177-50201), rayon de mort 1, dégâts 7 (AC:48635-48644). Dans un couloir, l'explosion est près du tireur et du joueur. | AC:50179 |
| Charge | Au-delà de 38 m de vue, l'Old Bird charge (AC:48720-48725) ; à moins de 12 m du joueur local, explosion à ses pieds (AC:49580-49588). Grand Armory a des alignements de tuiles de 20 m qui le permettent. | AC:49565-49590 |
| Portes | Une porte non verrouillée s'ouvre dès qu'un collider tagué `Enemy` avec `EnemyAICollisionDetect` reste dans son déclencheur (AC:23535-23550). Les griffes des variantes en ont un ; NicheTweaks en ajoute un à la racine de tout `RadMechAI` (`mr_hat-NicheTweaks`, l. 4802-4808). Une porte verrouillée découpe la navmesh : l'Old Bird ne passe pas, comme tout monstre. | AC:23537 |
| Sortie par les entrées | Aucun code générique d'`EnemyAI` n'emprunte une `EntranceTeleport` (aucune référence dans AC:60796-63600). SmartEnemyPathfinding ne le fait que pour le Masked (`SmartEnemyPathfinding.decompiled.cs:1244-1437`). L'Old Bird reste dans le bâtiment toute la journée. | grep |
| Variantes | Les GameObjects `Electrobird`, `Yield`, `RadMechEnemy` portent `NavMeshAgent`, `NetworkObject`, **`RadMechAI`**, `BoxCollider`. Scripts du bundle : uniquement Assembly-CSharp vanilla, plus `JLL.DamageTrigger`, `JLL.JLightningRod` et LethalLevelLoader. Aucune IA propre. `canDie = 0` : jamais tués, donc jamais remboursés. | bundle variantes |
| Autres patchs sur l'Old Bird | ButteryFixes : pas de dégâts de piétinement dans le vaisseau, vitesse 0 si tous morts (`ButteryFixes.decompiled.cs:7067-7110`). DawnLib Dusk : remplacement de sons (`dawnlib.dusk.decompiled.cs:9007-9009`). Aucun ne dépend de l'extérieur. | |

## 3. Grand Armory

- Clé confirmée dans le relevé : `magicwesleysmod:grandarmoryflowbackup` (nom `GrandArmoryFlowBackup`). La config de la modpack lui donne déjà 120 sur Titan.
- Taille : `DungeonFlow.Length` fixe à 9 tuiles de chemin principal, plus branches et tuiles ajoutées par DunGenPlus (`AdditionalTileSets`). Les 40 tuiles déclarent des bornes de 20 × 80 × 20 m (centre à 40 m) ; les portes entre tuiles mesurent 20 m de large, avec une hauteur différente par niveau (`Layer1Socket` à `Layer4Socket`) : une tour à quatre niveaux, tuile par tuile.
- Multiplicateur : restriction active à [1 ; 3] (`IsDynamicDungeonSizeRestrictionEnabled = 1`, `DynamicDungeonSizeMinMax = (1, 3)`), appliquée par DawnLib (`dawnlib.decompiled.cs:2408-2414`, `14742-14744`). Titan demande 3,3 (journal `r5-titan-foggy` : « CurrentLevel: Titan DungeonSize Is: 2,2 | Leaving DungeonSize As: 3,3 »), donc 3 pour Grand Armory : environ 27 tuiles de chemin principal (inférence sur l'effet de `LengthMultiplier`).
- Bouches : aucune `EnemyVent` dans le bundle. Les bouches viennent d'un `GlobalProp` (ID 5, `Vent` et `Vent (1)`) qui fait apparaître un `SpawnSyncedObject` nommé `VentEntrance`, remplacé au chargement par le prefab réseau vanilla du même nom (`LethalLevelLoader.decompiled.cs`, `TryRestoreSpawnSyncedObject`). Le flow en demande 5 à 7. Inférence : le prefab vanilla `VentEntrance` porte `EnemyVent`. Un Old Bird occupe une de ces 5 à 7 bouches jusqu'à sa sortie.
- Portes : `DoorLock` sur trois modèles (`NotYellowMineDoor`, `GASteelDoorMapModel`, `ShippingContainerDoor`), une porte de sécurité (`TerminalAccessibleObject`), des murs de fermeture d'entrée (`EntranceCloser`, 65 emplacements).
- Le bundle contient un `EnemyType` « RadMech », mais ce n'est que la référence de l'appareil (`LungProp.radMechEnemyType`), que DawnLib recale sur le type enregistré (`dawnlib.decompiled.cs:15817-15819`). Grand Armory ne fait pas apparaître d'Old Bird lui-même ; ses `EnemySpawner` JLL font sortir des Skinned Crawler.
- Plafonds : non mesurés. Les bornes de tuiles donnent l'enveloppe (80 m), pas la hauteur de chaque salle.

## 4. Ce qui casserait, et les garde-fous

| Risque | Gravité | Garde-fou |
|---|---|---|
| Old Bird détruit chez l'hôte, mort et invisible chez les clients, ou téléporté sur un nid dehors (section 1) | bloquant | Chemin sans nid dans `EnemyAI.Start` sur toutes les machines (section 5). Sans lui, ne pas lever le refus. |
| `isOutside` resté à `true` sans StarlancerAIFix : recherche sur les nœuds extérieurs, inatteignables | important | Exiger StarlancerAIFix pour ce cas (le mod l'exige déjà pour tout changement de pool). |
| Vol sous un grand volume, traversée des murs et des étages | important | Couper le vol à l'intérieur : prefix sur `RadMechAI.FinishedCurrentSearchRoutine` qui renvoie `false` pour un Old Bird intérieur. La méthode de base est vide (AC:62080-62082), le prefix ne retire donc que l'entrée en vol (AC:48683-48686). Aucun autre mod installé ne patche cette méthode (index Harmony, hooks DawnLib lus). |
| Corps qui traverse plafonds et encadrements | mineur, visuel | Aucun en code. Le limiter aux intérieurs à grands volumes (liste d'intérieurs). |
| Explosions de charge et de missiles dans les couloirs | important pour le jeu, pas un bug | Poids faibles, `max_per_day` de 1 ou 2, plage horaire. |
| Tirs sur les monstres intérieurs (liste de StarlancerAIFix) : missiles en série, explosions | mineur à important selon la population | Même chose ; à observer. |
| Bouche dans une zone de conduit (zone 5, interdite à `MediumSpaces`) | à vérifier | LostEnemyFix (réglé `Reasonable`, relocalisation active dans le profil) compte 8 erreurs dans `DoAIInterval`, puis déplace l'agent sur la navmesh autorisée la plus proche dans 50 m, sinon le tue (`LostEnemyFix.decompiled.cs:117-160`). Une fois sur la navmesh, plus d'erreur : pas de boucle. Le dehors est trop loin (environ 200 m) pour être atteint par ce déplacement (inférence sur la profondeur du bâtiment). En vol, l'agent est désactivé et `inSpecialAnimation` court-circuite `DoAIInterval` (AC:61326-61331) : pas d'erreur non plus. |
| Compteur journalier remis à zéro par la première vague extérieure (`firstTimeSpawningOutsideEnemies`), la prévision des nids ayant gonflé `numberSpawned` | mineur | Déjà couvert par le compteur journalier partagé de spawn-control (`SharedDailyCounts`) et par `AppendedType`, qui réutilise l'`EnemyType` de la liste extérieure (`LandingApplier.cs:274-286`). |
| SpawnCycleFixes qui écarte un Old Bird sans nid | aucun | Son filtre « pas de nid sur la carte » n'est posé que sur le tirage extérieur (`SpawnCycleFixes.decompiled.cs:146-151`, `610-634`). |
| Coût | mineur | `OverlapSphereNonAlloc` à chaque intervalle d'IA, comme dehors ; marques d'explosion plafonnées à 64 (AC:48146). Rien de propre à l'intérieur. |
| Son | mineur | Moteur, LRAD, explosions : sources audio normales, `OccludeAudio` présent dans le bundle. À l'écoute en jeu. |

Taille minimale du donjon comme garde-fou : je ne la recommande pas. Aucune mesure statique n'existe (le relevé ne connaît pas la taille générée, qui dépend du multiplicateur de la lune et de la restriction de l'intérieur), et une mesure à l'exécution (nombre de tuiles, de nœuds) serait opaque pour qui écrit la config. La liste d'intérieurs dit la même chose plus clairement.

## 5. Proposition (non retenue, voir « Décision et mise en œuvre »)

### Format de config

Une clé par monstre, qui liste les intérieurs où il peut apparaître sans nid dans le pool intérieur. Les poids restent ceux de `inside`, comme pour tout monstre.

```json
"enemies": {
  "lethal_company:radmech": {
    "inside_without_nest": ["magicwesleysmod:grandarmoryflowbackup"],
    "inside": {
      "combos": { "lethal_company:titan|magicwesleysmod:grandarmoryflowbackup": 6 }
    },
    "max_per_day": 2
  },
  "unknownsmod:radhawk": {
    "inside_without_nest": ["magicwesleysmod:grandarmoryflowbackup"],
    "inside": { "combos": { "lethal_company:titan|magicwesleysmod:grandarmoryflowbackup": 2 } }
  }
}
```

Règles :

- Sans `inside_without_nest`, rien ne change : le refus actuel reste, la config par défaut reste neutre.
- Un poids intérieur > 0 un jour où l'intérieur n'est pas dans la liste est refusé avec le message actuel, plus le nom de la clé à remplir.
- Il faut StarlancerAIFix, comme pour tout changement de pool.
- Une clé de la liste qui n'est pas un intérieur installé est signalée, comme toute clé.

L'autre forme possible est un simple booléen (`"inside_without_nest": true`) qui laisse les poids seuls décider. Plus court, mais une règle `"moons": { "lethal_company:titan": 6 }` ferait alors apparaître l'Old Bird dans tous les intérieurs de Titan, y compris le Mansion. La liste protège de cette erreur pour le même coût de code. À trancher.

### Changements de code

| Où | Quoi |
|---|---|
| `SpawnControl.Core/Config/SpawnConfig.cs`, `ConfigParser.cs`, `ConfigChecks.cs` | `EnemyConfig.InsideWithoutNest` (liste de clés d'intérieurs), lecture, alias, validation, avertissement si la liste est vide ou si le monstre n'a aucun poids intérieur. |
| `SpawnControl.Core/Resolution/PlacementRules.cs` | `RefusalReason` prend en plus « nid facultatif ici » : `needsNest && pool == Inside && nestOptionalHere && crossPoolSupported` est accepté. Tests unitaires dans `LandingRulesTests.cs`. |
| `SpawnControl/Landing/LandingApplier.cs:288-294` | Passe l'intérieur du jour et la config à `Refusal`. Calcule, **sur toutes les machines** (le postfix de `RefreshEnemiesList` y tourne déjà), l'ensemble des `EnemyType` autorisés sans nid aujourd'hui ; le vide en fin de journée. |
| Nouveau `SpawnControl/Patches/NestPatches.cs` | 1) Prefix `EnemyAI.Start`, priorité la plus haute, et finalizer, toutes machines : si le type est dans l'ensemble du jour et que le monstre est à l'intérieur (nœud `insideAINodes` le plus proche plus près que le nœud `outsideAINodes` le plus proche, le test de StarlancerAIFix et de DawnLib), mettre `enemyType.nestSpawnPrefab` à `null` le temps de l'appel, puis le remettre. Le bloc nid entier est sauté (AC:61067), StarlancerAIFix fait ensuite la bascule. L'`EnemyType` est partagé, mais l'appel est synchrone et la valeur est remise dans le finalizer. 2) Prefix `RadMechAI.FinishedCurrentSearchRoutine` qui renvoie `false` pour un Old Bird intérieur (pas de vol). Les deux patchs ne font rien hors de l'ensemble du jour. |
| `docs/CONFIG.md`, `docs/DESIGN.md` | La clé, la dépendance à StarlancerAIFix, les limites (pas de sortie du bâtiment, pas de vol, visuel). |

Pas de transpiler, pas de message réseau nouveau : la config de l'hôte est déjà chez chaque client avant l'atterrissage, et la position du monstre au `Start` est la même partout (elle vient du spawn réseau ; inférence sur Netcode, la même que celle dont dépendent StarlancerAIFix et DawnLib).

### Effort

| Lot | Estimation |
|---|---|
| Modèle de config, parseur, règle de placement, tests unitaires | 0,5 jour |
| Patchs `EnemyAI.Start` et vol, ensemble du jour, logs | 0,5 jour |
| Harnais : vérifications et scénario | 0,5 à 1 jour |
| Parties de test (le bundle Grand Armory met environ 43 s à charger, journal `r5`), corrections | 0,5 jour |
| Docs | 0,25 jour |

Environ 2,5 à 3 jours, plus une partie à deux joueurs pour le côté client, que rien d'autre ne couvre.

## 6. Le harnais peut-il le tester ?

Oui pour l'hôte, sans toucher au pilotage de la partie :

- La lune : `scenario.json` a déjà `"moon": "lethal_company:titan"`.
- L'intérieur : la config du scénario l'impose (`"interiors": { "magicwesleysmod:grandarmoryflowbackup": 100 }` sur Titan), et le harnais vérifie déjà que l'intérieur généré vient de la table (`tests/InGameHarness/README.md`). Grand Armory n'a jamais été généré dans les parties passées (seulement chargé), c'est à faire.
- Garantir un Old Bird intérieur à chaque vague : pool intérieur `exclusive` avec les quatre Old Birds, ou `forced_enemy` sur l'un d'eux avec `chance: 1`.

À ajouter dans `Checks.cs` (postfix de `EnemyAI.Start` après StarlancerAIFix, puis suivi par coroutine) :

- l'Old Bird n'est pas `isEnemyDead` et existe encore 30 s après son `Start` ;
- `isOutside == false`, et sa position reste plus proche des nœuds intérieurs ;
- aucun nid consommé (le nombre de `enemyNestSpawnObjects` ne baisse pas à son `Start`) ;
- jamais dans l'état 2 (vol) ;
- aucune ligne LostEnemyFix ni erreur « Agent not on nav mesh » pour lui ;
- `nestSpawnPrefab` du type remis après le `Start`.

Ce que le harnais ne couvre pas : le client (un seul processus), et l'interaction avec un joueur (il reste dans le vaisseau et ne peut pas mourir), donc ni la saisie, ni la charge, ni les missiles sur un joueur. Une partie à la main, ou un pas du harnais qui téléporte le joueur dans le bâtiment, serait nécessaire pour ça.

## 7. Reste à vérifier

- Les plafonds des grandes tuiles de Grand Armory (puits, ascenseur, escaliers hauts) : le vol est-il possible ? Le patch anti-vol rend la question secondaire.
- La position des 5 à 7 bouches par rapport aux conduits (zone 5).
- Le prefab vanilla de l'Old Bird : mêmes `agentTypeID`, rayon et `SizeLimit` que sa copie du bundle (non lu dans les données du jeu).
- Le prefab vanilla `VentEntrance` porte bien `EnemyVent` (non lu dans les données du jeu).
- Le comportement chez un client : position au `Start`, mesh visible, bascule de StarlancerAIFix.
- NaturalSelection (`fandovec03.NaturalSelection.decompiled.cs:1472` traite l'Old Bird en vol) et FairAI : effet d'un Old Bird intérieur sur leurs règles, non lu.
