# spawn-control

Mod BepInEx pour Lethal Company v81 : une seule config JSON pour le spawn des monstres et le choix des intérieurs, quel que soit le système qui a enregistré le contenu. Mod **générique** : rien de propre à un modpack n'y entre. La config du modpack v81-immersion vit dans le dépôt `lethal` (`modpacks/v81-immersion/spawn-control/`).

## Où sont les choses

- `docs/DESIGN.md` : la spécification, les décisions datées, ce qui a été vérifié en jeu, ce qui reste à vérifier ou à trancher. À lire avant tout changement, à mettre à jour avec lui.
- `docs/CONFIG.md` (anglais) : la référence de la config, livrée dans le paquet. Ses exemples complets sont vérifiés par `DocExampleTests`.
- `README.md` et `CHANGELOG.md` (anglais) : pages du paquet Thunderstore.
- `src/SpawnControl.Core` : tout ce qui ne dépend pas de Unity (config, résolution des poids et des heures, compteurs, nids), couvert par `tests/SpawnControl.Core.Tests`. `src/SpawnControl` : le plugin (patchs Harmony, application en jeu, réseau).
- `tests/InGameHarness` : le harnais de test en jeu, jamais livré. `README.md` dit ce qu'il vérifie, `RESULTS.md` ce que chaque série a donné.
- `.claude/agents/lc-expert.md` : l'agent expert du jeu et de l'écosystème, pour écrire et relire.
- Vérité sur le jeu et les mods : le code décompilé de `../lethal/cache/decompiled/` (jeu vanilla dans `_extra/vanilla/`) et l'index Harmony `../lethal/cache/harmony-index.tsv`, jamais la mémoire.
- Chemins de la machine : `Directory.Build.props.user` (ignoré par git) pointe le build sur le profil `v81 - immersion` pour les références.

## Construire et livrer

- `"C:/Program Files/dotnet/dotnet" build SpawnControl.sln -c Release` produit aussi le paquet dans `artifacts/`. `dotnet test SpawnControl.sln` lance les tests unitaires.
- Version : une seule source, `Directory.Build.props`, reprise par `thunderstore/manifest.json` (vérifié au build) et envoyée à la connexion. L'hôte refuse un joueur d'une autre version : **tout changement de comportement qui part chez des joueurs change la version**, avec son entrée dans `CHANGELOG.md`.
- Rien n'est publié sur Thunderstore. Le dépôt GitHub est privé : les liens du README ne marchent qu'une fois le dépôt public.

## Règles de conception

Le détail et les raisons sont dans `docs/DESIGN.md`. Les règles qui cassent tout si on les oublie :
- Neutre par défaut : sans config, le jeu se comporte exactement comme sans le mod.
- Les listes du jeu se modifient en place, jamais réordonnées : les clients et d'autres mods lisent les monstres par index.
- Tout ce que le mod change est photographié avant, recalculé à chaque atterrissage depuis la photo, restauré en fin de journée.
- L'hôte décide, et ce qui doit être identique chez tous (intérieur, ordre des listes) se calcule de la même façon partout à partir de la config de l'hôte.
- Pas de transpiler sur une méthode qu'un mod installé transpile déjà (SpawnCycleFixes en transpile la plupart). Une dépendance facultative ne se touche que derrière un test de présence.
- Une clé de config nouvelle passe par le parseur, `ConfigChecks`, les tests, `CONFIG.md` et ses exemples.

## Façon de travailler

- Chaque changement : écrire en jouant l'agent `lc-expert`, puis relire avec `code-review high --fix C:/Users/pierr/dev/spawn-control` (toujours passer le chemin : sans lui, la relecture s'est déjà exécutée dans le dossier principal de la session, un autre dépôt), puis une passe `lc-expert`, build et tests, commit sur une branche de travail, PR fusionnée en squash.
- Ne rien modifier dans `../lethal` depuis ce dépôt, sauf l'entrée `HISTORY.md` qu'exige toute action sur un profil (règles de son `CLAUDE.md`).

## Tests en jeu

- Toujours par `tests/InGameHarness/run-guarded.sh` : il copie le profil et LocalLow avant, et les remet à l'identique après, vérification par empreintes comprise. Le jeu doit être fermé.
- Le profil `v81 - immersion` porte une installation réelle de SpawnControl avec la config du modpack : elle doit ressortir intacte. D'autres sessions travaillent sur ce profil : les prévenir avant et après un lancement, et ne jamais toucher `mods.yml`.
- Le côté client (deuxième joueur) ne se teste pas seul : il reste à vérifier dans une vraie partie à deux.
