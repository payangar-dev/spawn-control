# spawn-control : conception v1

Mod BepInEx pour Lethal Company v81. Il remplace les règles de spawn des monstres et le choix des intérieurs par une seule config, quel que soit le système qui a enregistré le contenu : vanilla, LethalLevelLoader, LethalLib, DawnLib, ou les configs propres à chaque mod.

État : brouillon du 9 décembre 2026, après le spike (`spike/`). Rien de la v1 n'est écrit.

## Décisions

- La config de l'hôte fait foi. Elle remplace les réglages de spawn des autres systèmes pour tout ce qu'elle couvre.
- Monstres intérieurs : poids par lune × intérieur. Monstres extérieurs et de jour : poids par lune × météo, n'importe quelle météo, moddée ou non.
- Intérieurs : la config dit quels intérieurs apparaissent sur quelles lunes, avec quel poids.
- Le pool d'un monstre (intérieur, extérieur, jour) se décide dans la config, pas d'après le type du monstre. Un monstre qui apparaît à l'intérieur compte dans le budget intérieur, et sa mort rend la puissance à ce budget.
- Rythme : intervalle entre vagues, et **un minimum et un maximum de monstres par vague**, par lune et par pool.
- Plusieurs modes de spawn, interchangeables. La v1 ne livre que le mode **vanilla** : `MaxCount` compte les apparitions de la journée, vivantes ou mortes, et il est remis à zéro à l'atterrissage seulement. Les autres modes (par exemple un maximum de monstres vivants en même temps) viendront après.
- Une liste qui s'épuise est acceptée : si tous les monstres d'un pool ont atteint leur maximum, plus rien n'apparaît, budget plein ou non. C'est la config qui le rend possible ou non. L'éditeur le signalera.
- Durées exprimées en heures de jeu. Le mod lit la durée réelle d'une heure dans le jeu à chaque atterrissage, car des mods peuvent la changer.

## Comment le jeu fait apparaître les monstres (vanilla)

Vérifié dans le code décompilé de v81 et observé pendant le spike.

À l'atterrissage, sur toutes les machines, le jeu choisit l'intérieur parmi `SelectableLevel.dungeonFlowTypes` (tirage pondéré sur la graine de la partie), le génère, puis appelle `RoundManager.RefreshEnemiesList`. Les spawns se font ensuite chez l'hôte seulement, par vagues :

1. Le jeu calcule un nombre N de monstres pour la vague : une valeur tirée autour de la courbe de la lune à cette heure, au moins égale au minimum, au plus égale au nombre de bouches libres.
2. Il fait N tirages pondérés dans la liste du pool. Un monstre est écarté d'un tirage s'il a atteint son `MaxCount` de la journée, si sa puissance dépasse ce qui reste du budget, ou s'il est désactivé.
3. Il s'arrête quand plus aucun monstre n'est éligible.

La mort d'un monstre libère sa puissance, pas sa place dans `MaxCount`.

## Architecture

| Point d'accroche (Harmony) | Rôle | Statut |
|---|---|---|
| Prefix de `RoundManager.GenerateNewFloor`, toutes les machines | Remplacer les intérieurs candidats de la lune | Prouvé par le spike (hôte) |
| Postfix de `RoundManager.RefreshEnemiesList`, priorité haute, toutes les machines | Reconstruire les trois listes, fixer budgets et intervalle, recaler l'index de ruée | Prouvé par le spike (hôte) |
| Prefix et postfix de `PlotOutEnemiesForNextHour` et de `SpawnEnemiesOutside` (et équivalent de jour) | Minimum et maximum par vague | Minimum prouvé ; maximum à construire |
| `EnemyAI.SubtractFromPowerLevel` | Rendre la puissance au budget du pool d'apparition | À construire |

Le mode de spawn est une interface. Le mode vanilla s'appuie sur la boucle du jeu et ne la remplace pas : SpawnCycleFixes, BackToTheVents, Type05, Phenomena et LethalCCTV s'accrochent tous à ses méthodes.

### Découverte

Les registres de DawnLib (`LethalContent.Enemies`, `Dungeons`, `Moons`, `Weathers`) et de WeatherRegistry couvrent le pack. Relevé du spike : 115 des 116 monstres (manque `Rock` de Biodiversity), les 16 intérieurs, 24 lunes, 23 météos. Les clés DawnLib servent d'identifiants dans la config (`lethal_company:flowerman`, `genericinteriorsbunker:bunkerflow`). Au lancement, le mod ajoute à la config ce qui n'y est pas encore, sans toucher au reste.

### Multijoueur

L'hôte envoie sa config aux clients à la connexion. Tous les joueurs doivent avoir le mod. Les listes doivent être identiques, **dans le même ordre**, sur toutes les machines : pour un monstre intérieur, l'hôte n'envoie aux clients que sa position dans la liste (`EnemyVent.SyncVentSpawnTimeClientRpc`).

## Modèle de config (esquisse)

Un fichier JSON, produit par l'éditeur web.

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "mode": "vanilla",
  "moons": {
    "lethal_company:titan": {
      "interiors": { "lethal_company:facility": 100, "genericinteriorsbunker:bunkerflow": 30 },
      "wave_interval_hours": 2,
      "pools": {
        "inside":  { "power": 14, "per_wave": [1, 4] },
        "outside": { "power": 10, "per_wave": [0, 2] },
        "daytime": { "power": 20, "per_wave": [0, 3] }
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
      "outside": {
        "moons": { "*": 10 },
        "weathers": { "eclipsed": "+30", "rainy": "x0.5" }
      }
    }
  }
}
```

Poids d'un monstre dans un pool : poids de la lune (`*` par défaut), puis modificateur d'intérieur ou de météo (`=`, `+`, `x`), et une combinaison lune+intérieur l'emporte sur tout. La vue « par intérieur » de l'éditeur lit la même table que la vue « par lune ». Le pré-réglage initial reproduit l'état du jeu : il se génère depuis la couche `current` de `modpacks/v81-immersion/fauna/dataset.json` et `levers.json`, et depuis `interiors/dataset.json`, dans le dépôt `lethal`. La couche `proposed` (passe de thématisation en relecture) n'est pas l'état du jeu. À terme, cette config pourrait devenir le seul levier de `tools/fauna_apply.py`, à la place d'une trentaine de fichiers de config.

## Interactions connues avec le pack

- **JPOG Genesis** réécrit les monstres extérieurs de Genesis après nous (prefix de `PredictAllOutsideEnemies`). Passer sa config à `OutsideEnemies = Vanilla`, et reproduire exactement la règle validée du pack dans la nôtre : dehors sur Genesis, uniquement T-rex 40 et Raptor 80 ; de jour, Stégosaure 60 et le bétail ; dinosaures absents de toutes les autres lunes (`JPOGGenesis.cfg` du profil, relu le 9 décembre).
- **Biodiversity** change le poids du Coil Crab selon l'orage, au même endroit.
- **Contracted** (Containment Breach, Whistleblower) et **LethalCCTV** tirent des monstres par index dans la liste intérieure en cours de partie : ne jamais reconstruire les listes après l'atterrissage.
- **Type05** place ses corps endormis dans son propre postfix de `RefreshEnemiesList` (priorité la plus basse), donc après nous : absent ou à 0 dans notre liste intérieure, il ne pose aucun corps (observé dans le spike). Sinon, le nombre de corps vient de sa config selon le risque de la lune (2, 3 ou 4), et un corps se réveille quand le tirage d'une vague le choisit.
- **LethalLevelLoader** : `Enable Content Configuration` devient inutile, et le bug du deuxième lobby (monstres LethalLib perdus) disparaît avec.
- **Ruée d'un monstre** (événement rare) : son index se recalcule après reconstruction. Codé dans le spike, pas observé.
- **Éclipse** : impose un minimum de monstres par vague. Notre minimum s'y ajoute (le plus grand des deux).

## Reste à vérifier

- L'ordre des listes chez un client : partie à deux.
- Le maximum par vague : comment l'appliquer sans casser le calcul de puissance.
- Quels mods du pack changent la durée d'une heure ou la vitesse du jour.
- Le choix de l'intérieur chez un client : le spike ne l'a observé que chez l'hôte.

## Hors v1

- Autres modes de spawn, dont un maximum de monstres vivants en même temps.
- Population initiale : N monstres déjà placés dans le niveau à l'atterrissage, hors des bouches, tirés avec les mêmes poids et budgets. En vanilla, seuls la première vague, les nids d'Old Birds et des mécaniques de mods (corps de Type05) existent dès le départ.
- Météo sur les monstres intérieurs, interface en jeu.
