# spawn-control.json reference

The config file lives in `BepInEx/config/` (its name is set in `payangar.spawncontrol.cfg`). The host's file applies to the whole lobby: the host sends it to every player when they join and each time the lever is pulled, and a player's own file is only used when they host. The host reads the file again when the lever is pulled, so it can be edited between two days.

**Anything you leave out keeps the game's value**, including whatever other mods set. A config with only `schema` and `schema_version` changes nothing.

A config with an error is refused as a whole and the game runs as if the mod had no config; every error and warning is written to the BepInEx log with its location, such as `moons['lethal_company:titan'].pools.inside.per_wave`.

## Keys

Moons, interiors, enemies and weathers are named by their DawnLib key, `namespace:name` (`lethal_company:titan`, `lethal_company:flowerman`, `genericinteriorsbunker:bunkerflow`). The discovery file the mod writes next to the config, `spawn-control.discovery.json`, lists the keys of everything installed with the values the game uses. Clear weather is `lethal_company:none`. Keys ignore case. A key the game cannot find is reported in the log.

## Root

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "mode": "vanilla",
  "aliases": {},
  "moons": {},
  "enemies": {}
}
```

| Key | Required | Value |
|---|---|---|
| `schema` | yes | `"spawn-control"` |
| `schema_version` | yes | `1` |
| `mode` | no | Spawn mode. Only `"vanilla"` exists: an enemy's daily maximum counts every spawn of the day, alive or dead. |
| `aliases` | no | `{ "key used in this file": "key it stands for" }`, for content whose key changed (a mod that switched library or renamed an enemy). Applies to every key in the file. Aliases are not chained. |
| `moons` | no | Settings per moon, see below. |
| `enemies` | no | Settings per enemy, see below. |

Unknown keys are errors, so a typo never goes unnoticed. JSON comments (`//`, `/* */`) are allowed.

## Moons

```json
"moons": {
  "lethal_company:titan": {
    "interiors": { "lethal_company:facility": 100, "genericinteriorsbunker:bunkerflow": 30 },
    "wave_interval_hours": 2,
    "forced_enemy": { "enemy": "lethal_company:nutcracker", "chance": 0.2 },
    "pools": {
      "inside":  { "power": 14, "per_wave": [1, 4] },
      "outside": { "power": 10, "per_wave": [0, 2], "exclusive": true },
      "daytime": { "power": 20, "per_wave": [0, 3] },
      "weeds":   { "power": 4 }
    }
  }
}
```

| Key | Value |
|---|---|
| `interiors` | Interior key to weight (whole number, 0 to 100000). Only the listed interiors can appear on the moon. At least one weight must be above 0. Interiors that are not installed are skipped; if none is installed, the game picks as usual. Every player must have the same listed interiors installed as the host: a player who does not is sent back to the menu with the differences. Not applied on the challenge moon. |
| `wave_interval_hours` | Game hours between two spawn waves, whole number from 1 to 24. |
| `forced_enemy` | The moon's forced enemy (the game's `specialEnemyRarity`). `{ "enemy": key, "chance": 0 to 1 }` sets it, `null` removes it. While the enemy can still be drawn, it gets `chance` of every inside draw in place of its own weight; at 1 it takes every draw and every wave has at least one draw; at 0 it keeps its own weight. The game only applies it to an enemy of the moon's inside pool whose weight is above 0 at that moment: give the enemy an inside weight on the moon if the game does not. |
| `pools` | Settings per pool: `inside`, `outside` (night, outside), `daytime` (day, outside), `weeds` (enemies born from mold patches, outside). |

Each pool accepts:

| Key | Value |
|---|---|
| `power` | Power budget of the pool for the day, whole number from 0 to 10000. For `weeds`, replaces the game's fixed budget of 4. |
| `per_wave` | `[min, max]` spawn draws per wave, each from 0 to 20 (the game's own ceiling). One draw can bring a group for enemies that spawn in groups, including the extra vents SpawnCycleFixes fills for a group: the group counts as one draw. `min` is a number of attempts: free vents, the power budget and eligible enemies still bound it, and a wave still ends at the first draw that finds nothing to spawn. When the game raises its own minimum (eclipse, apparatus pulled, end of quota), the larger of the two applies; `max` still caps the wave. The game has no minimum for `daytime`: the missing draws are made right after its own. The outside `min` also counts when the game places the Old Bird nests at landing (with SpawnCycleFixes on an eclipsed day, the eclipse's minimum is used there instead). Not available for `weeds`. |
| `exclusive` | `true`: only the enemies this file weights on the moon can spawn in the pool; every other enemy of the game's list drops to 0. Default `false`: enemies this file does not mention keep the game's weight. |

## Enemies

```json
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
    "outside": {
      "moons": { "*": 10 },
      "weathers": { "lethal_company:eclipsed": "+30", "lethal_company:rainy": "x0.5" }
    }
  }
}
```

| Key | Value |
|---|---|
| `power` | Power the enemy costs, from 0 to 10000 (decimals allowed). |
| `max_per_day` | How many can spawn in a day, whole number from 0 to 10000. |
| `hours` | `["HH:MM", "HH:MM"]`, 24-hour clock as the game shows it. The enemy is not drawn outside this window. The start is included, the end excluded. The window runs forward on the clock from the start to the end, across midnight when the end comes first, and the day starts at 06:00: `["22:00", "02:00"]` runs across midnight, `["18:00", "06:00"]` runs from 18:00 to the end of the day, `["18:00", "10:00"]` allows 06:00 to 10:00 and 18:00 onward. The window follows mods that change the length or number of hours. Inside enemies are checked at the time their vent opens, outside ones when their wave is drawn. An enemy rush still brings its enemy outside its hours, as it does when its weight is 0. Daytime enemies still leave at the game's time whatever their window. |
| `inside`, `outside`, `daytime`, `weeds` | Weight rules of the enemy in that pool, see below. |

### Weight rules

| Key | Value |
|---|---|
| `moons` | Moon key to weight (whole number, 0 to 100000). `"*"` stands for every moon not listed. |
| `interiors` | Inside pool only. Interior key to modifier. |
| `weathers` | Outside pools only (`outside`, `daytime`, `weeds`). Weather key to modifier. |
| `combos` | `"moon|interior"` (inside pool) or `"moon|weather"` (outside pools) to weight. |

A modifier is a string: `"=n"` sets the weight to n, `"+n"` adds n (n a whole number), `"xn"` multiplies by n (`"x1.5"`, `"x0.5"`) and rounds to the nearest whole number.

The weight of an enemy in a pool, on a moon, with the day's interior or weather:

1. A matching combo wins over everything else.
2. Otherwise the base is the weight for the moon, else for `"*"`, else the weight the game computed (0 in an `exclusive` pool, and 0 for an enemy the game does not list there).
3. The interior or weather modifier, if any, then applies to that base.

The game's own interior bonus (`increasedChanceInterior`) still applies on top when it draws.

A weight above 0 for an enemy the game does not list in that pool adds it to the pool. Placing an enemy in a pool other than its own (an inside enemy outside, for example) requires StarlancerAIFix; without it the enemy is not added to that pool and the log says so. An enemy that spawns from mold (the Bush Wolf in vanilla) belongs to the `weeds` pool as well as its own. Enemies that need a nest (Old Birds) are only added to the `outside` pool. Neither rule touches an enemy the game already lists in the pool.

The game's lists are edited in place and never reordered: a removed enemy stays at weight 0, an added one goes at the end.
