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
      "weeds":   { "power": 4, "max_per_day": 2 }
    },
    "weathers": {
      "lethal_company:eclipsed": {
        "wave_interval_hours": 1,
        "pools": { "outside": { "power": 20, "max_per_day": 12 } }
      }
    }
  }
}
```

| Key | Value |
|---|---|
| `interiors` | Interior key to weight (whole number, 0 to 100000). Only the listed interiors can appear on the moon. At least one weight must be above 0. Interiors that are not installed are skipped; if none is installed, the game picks as usual. Every player must have the same listed interiors installed as the host: a player who does not is sent back to the menu with the differences. Not applied on the challenge moon. |
| `weather_candidates` | Weather keys the moon can draw, besides clear weather. See [Weather candidates](#weather-candidates). |
| `wave_interval_hours` | Game hours between two spawn waves, whole number from 1 to 24. |
| `forced_enemy` | The moon's forced enemy (the game's `specialEnemyRarity`). `{ "enemy": key, "chance": 0 to 1 }` sets it, `null` removes it. While the enemy can still be drawn, it gets `chance` of every inside draw in place of its own weight; at 1 it takes every draw and every wave has at least one draw; at 0 it keeps its own weight. The game only applies it to an enemy of the moon's inside pool whose weight is above 0 at that moment: give the enemy an inside weight on the moon if the game does not. |
| `pools` | Settings per pool: `inside`, `outside` (night, outside), `daytime` (day, outside), `weeds` (enemies born from mold patches, outside). |
| `weathers` | Weather key to settings that apply on that weather only, see [Settings by weather](#settings-by-weather). |

Each pool accepts:

| Key | Value |
|---|---|
| `power` | Power budget of the pool for the day, whole number from 0 to 10000. For `weeds`, replaces the game's fixed budget of 4. |
| `per_wave` | `[min, max]` spawn draws per wave, each from 0 to 20 (the game's own ceiling). One draw can bring a group for enemies that spawn in groups, including the extra vents SpawnCycleFixes fills for a group: the group counts as one draw. `min` is a number of attempts: free vents, the power budget and eligible enemies still bound it, and a wave still ends at the first draw that finds nothing to spawn. When the game raises its own minimum (eclipse, apparatus pulled, end of quota), the larger of the two applies; `max` still caps the wave. The game has no minimum for `daytime`: the missing draws are made right after its own. The outside `min` also counts when the game places the Old Bird nests at landing (with SpawnCycleFixes on an eclipsed day, the eclipse's minimum is used there instead), and the inside `min` and `max` when the mod places the inside nests (see [Old Birds inside](#old-birds-inside)). Not available for `weeds`. |
| `max_per_day` | Spawns of the pool in the day, whole number from 0 to 10000, counted in enemies: each member of a group counts. Once the pool reaches it, its draws are refused until the end of the day; the draw that reaches it can still bring its whole group and go past it. Inside, an enemy counts when the game gives it a vent, as the game counts its own daily maximums, so a vent still closed at the end of the day counts too, and enemies an enemy spawns by itself (a swarm leaving one vent) do not count. Available for every pool, `weeds` included. The count starts again at each landing. The Old Bird nests the game places outside at landing do not take it into account; the inside nests do. |
| `exclusive` | `true`: only the enemies this file weights on the moon can spawn in the pool; every other enemy of the game's list drops to 0. Default `false`: enemies this file does not mention keep the game's weight. |
| `hours` | Clock window of every enemy drawn from the pool on the moon, with the same values as an enemy's `hours`, or `null` for any time. It wins over the enemies' own hours; an enemy's block for the pool wins over it. For one weather, set it in the moon's `weathers` block: a moon's pool takes no `overrides`. See [Hours per pool](#hours-per-pool). |

### Settings by weather

```json
"weathers": {
  "lethal_company:eclipsed": {
    "wave_interval_hours": 1,
    "forced_enemy": null,
    "pools": {
      "outside": { "power": 20, "max_per_day": 12, "exclusive": false }
    }
  }
}
```

A moon's `weathers` maps a weather key to settings for the days the moon has that weather. A weather block takes `wave_interval_hours`, `forced_enemy` and `pools`, with the same values as on the moon. Each value replaces the moon's own, field by field: the weather block's value, else the moon's, else the game's. A block that only sets `pools.outside.power` keeps the moon's `per_wave`, `max_per_day` and `exclusive` for that pool and everything else. To undo a moon setting on a weather, write it in the block: `"forced_enemy": null` removes the forced enemy, `"exclusive": false` opens the pool, `"hours": null` lets the pool's enemies spawn at any time.

`interiors` and `weather_candidates` are refused in a weather block: neither depends on the weather.

The weather is the day's weather, decided in orbit before the lever is pulled and the same for every player. Everything is applied at landing with it; a weather that changes during the day changes nothing that day.

### Weather candidates

```json
"lethal_company:offense": {
  "weather_candidates": ["lethal_company:rolling_ground_fog", "lethal_company:eclipsed", "weather_registry:heatwave"]
}
```

`weather_candidates` replaces the weathers the moon can draw: only the listed ones can come up, plus clear weather, which WeatherRegistry always keeps possible. `[]` leaves clear weather only. Without the key, the moon keeps its own weathers. WeatherRegistry still draws with its own weights: the list only decides which weathers take part. Clear weather (`lethal_company:none`) need not be listed. Dust Clouds, a vanilla weather no vanilla moon uses, is `lethal_company:rolling_ground_fog`.

Each weather comes with values the game reads at landing: how far one sees in the fog, the flood's water height, the eclipse's minimum spawns per wave. A listed weather the moon already has keeps its own. A weather the moon does not have takes those of the first moon that has it, moons sorted by key, else WeatherRegistry's defaults for it (0 for a vanilla weather no moon has, such as Dust Clouds). Flood heights borrowed from another moon may not suit the terrain.

A key that is not installed is skipped and reported in the log; if none of the listed weathers is installed, the moon keeps its own weathers. Each moon's list is set when the lobby opens, before WeatherRegistry draws the weathers, and holds for the whole lobby; the host's config applies to every player. A list edited between two days is read when the lever is pulled and applies from the weathers drawn at the end of that day. If the edit removes the weather a moon already has that day, landing there finds no values for it: the log warns when the lever is pulled. Not applied on the challenge file.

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
| `hours` | `["HH:MM", "HH:MM"]`, 24-hour clock as the game shows it. The enemy is not drawn outside this window. The start is included, the end excluded. The window runs forward on the clock from the start to the end, across midnight when the end comes first, and the day starts at 06:00: `["22:00", "02:00"]` runs across midnight, `["18:00", "06:00"]` runs from 18:00 to the end of the day, `["18:00", "10:00"]` allows 06:00 to 10:00 and 18:00 onward. The window follows mods that change the length or number of hours. Inside enemies are checked at the time their vent opens, outside ones when their wave is drawn. An enemy rush still brings its enemy outside its hours, as it does when its weight is 0. Daytime enemies still leave at the game's time whatever their window. The enemy's block for a pool, or the moon's pool, can set another window, see [Hours per pool](#hours-per-pool). |
| `inside`, `outside`, `daytime`, `weeds` | Weight rules and hours of the enemy in that pool, see below. |
| `overrides` | `power`, `max_per_day` and `hours` for one weather, or for one moon on one interior, one weather or both, see below. |

### Overrides by weather and interior

```json
"lethal_company:mouthdog": {
  "max_per_day": 2,
  "hours": ["18:00", "24:00"],
  "overrides": {
    "lethal_company:eclipsed": { "max_per_day": 6, "hours": ["06:00", "24:00"] },
    "lethal_company:titan|lethal_company:eclipsed": { "max_per_day": 10 }
  }
}
```

An override takes `power`, `max_per_day` and `hours`, with the same values as on the enemy. Its key says on which days it applies:

| Key | Applies |
|---|---|
| `"weather"` | on that weather, on every moon |
| `"moon\|weather"` | on that moon with that weather |
| `"moon\|interior"` | on that moon when the day's interior is that one, whatever the weather |
| `"moon\|interior\|weather"` | on that moon with that interior and that weather |

Each value is resolved on its own, from the most specific key to the least: the `"moon|interior|weather"` override, else `"moon|interior"`, else `"moon|weather"`, else `"weather"`, else the enemy's own value, else the game's. An interior key wins over a weather key, unlike weight combos, where `"moon|weather"` wins over `"moon|interior"`. A two-part key names an interior or a weather: the mod looks it up as both, as for combos (their keys never collide), and reports it in the log only when it names neither.

In the example, on Titan during an eclipse the dog's maximum is 10 and its hours come from the eclipse override; on another eclipsed moon its maximum is 6; on any other day it is 2. An override can replace the hours but not remove them; a pool block, the enemy's or the moon's, can (see [Hours per pool](#hours-per-pool)).

Like the rest of the config, overrides follow the interior and the weather at landing. The interior is the one generated that day, the same for every player. An enemy's power and maximum hold wherever it spawns that day, in every pool. [Example: Experimentation by interior](#example-experimentation-by-interior) shows interior keys at work.

### Weight rules

| Key | Value |
|---|---|
| `moons` | Moon key to weight (whole number, 0 to 100000). `"*"` stands for every moon not listed. |
| `interiors` | Inside pool only. Interior key to modifier. |
| `weathers` | Every pool. Weather key to modifier. |
| `combos` | Combo key to weight. Every pool takes `"moon|weather"`; the inside pool also takes `"moon|interior"` and `"moon|interior|weather"`. |
| `hours` | The enemy's clock window in this pool, or `null` for any time. See [Hours per pool](#hours-per-pool). |
| `overrides` | The keys of an enemy's `overrides` (see [Overrides by weather and interior](#overrides-by-weather-and-interior)) to `{ "hours": ... }`. Only `hours` is allowed here. See [Hours per pool](#hours-per-pool). |

A modifier is a string: `"=n"` sets the weight to n, `"+n"` adds n (n a whole number), `"xn"` multiplies by n (`"x1.5"`, `"x0.5"`) and rounds to the nearest whole number.

The weight of an enemy in a pool, on a moon, with the day's interior and weather:

1. A matching combo wins over everything else. When several match, the most specific wins: `"moon|interior|weather"`, then `"moon|weather"`, then `"moon|interior"`.
2. Otherwise the base is the weight for the moon, else for `"*"`, else the weight the game computed (0 in an `exclusive` pool, and 0 for an enemy the game does not list there).
3. The interior modifier (inside pool), then the weather modifier, apply to that base; both apply when both match. `"x2"` on the interior and `"+5"` on the weather turn a base of 10 into 25.

The game's own interior bonus (`increasedChanceInterior`) still applies on top when it draws.

A weight above 0 for an enemy the game does not list in that pool adds it to the pool. Placing an enemy in a pool other than its own (an inside enemy outside, for example) requires StarlancerAIFix; without it the enemy is not added to that pool and the log says so. An enemy that spawns from mold (the Bush Wolf in vanilla) belongs to the `weeds` pool as well as its own. Enemies that need a nest (Old Birds) can be added to the `outside` and `inside` pools, not to `daytime` or `weeds`, which have no nests. Neither rule touches an enemy the game already lists in the pool.

The game's lists are edited in place and never reordered: a removed enemy stays at weight 0, an added one goes at the end.

### Hours per pool

```json
"lethal_company:mouthdog": {
  "hours": ["18:00", "24:00"],
  "outside": {
    "hours": ["22:00", "06:00"],
    "overrides": {
      "lethal_company:eclipsed": { "hours": ["16:00", "08:00"] },
      "lethal_company:titan|lethal_company:eclipsed": { "hours": null }
    }
  },
  "inside": { "hours": null }
}
```

An enemy's pool block takes `hours`, with the same values as the enemy's, and `overrides` with the keys of the enemy's own (a weather, or a moon on an interior, a weather or both), which take `hours` only (`power` and `max_per_day` stay in the enemy's own `overrides`). A moon's pool takes `hours` too (see [Moons](#moons)), for every enemy drawn from that pool on that moon, the ones this file does not mention included; for one weather, it goes in the pool of the moon's weather block, resolved like the pool's other settings. In a pool block, `"hours": null` means any time, even when the enemy has hours of its own. Setting only hours in a pool block changes no weight and adds the enemy to no pool.

The window of an enemy drawn from a pool on a moon is the first value found in this order, `null` included:

| Step | Where | Looked up in order |
|---|---|---|
| 1 | The enemy's block for the pool | its `"moon\|interior\|weather"`, `"moon\|interior"`, `"moon\|weather"` and `"weather"` overrides, then its `hours` |
| 2 | The moon's pool | `hours` in the pool of the moon's block for the day's weather, then `hours` in the moon's pool |
| 3 | The enemy | its `"moon\|interior\|weather"`, `"moon\|interior"`, `"moon\|weather"` and `"weather"` overrides, then its `hours` |
| 4 | Nothing found | any time |

A value found at one step wins over every later step, so a `null` ends the search with "any time". In the example, the dogs outside spawn from 22:00 on most days, from 16:00 (and before 08:00) on an eclipsed day, at any time on Titan during an eclipse; inside they spawn at any time; in the other pools they keep the enemy's 18:00 to 24:00, unless the moon's pool sets a window. Like the rest of the config, this follows the interior and the weather at landing, and the window is checked for the pool of the draw: when its vent opens for the inside pool, when the wave is drawn for the pools outside.

### Old Birds inside

An enemy with a nest (the Old Bird, and modded ones built on it such as TrueBotalion's variants) is set in the `inside` pool like any other enemy: moon weights, interior and weather modifiers, combos, `max_per_day`, `hours`, `overrides`. With an inside weight above 0 it can spawn from the vents; without one, nothing changes. It needs StarlancerAIFix, which runs its AI on the inside nodes; without it the enemy is not added to the inside pool and the log says so.

It behaves inside as it does outside:

- **Nests at landing.** The host places dormant nests inside, as the game places the outside ones: the day's inside waves are played ahead once with the inside pool as the config makes it (weights, `power`, `per_wave`, `wave_interval_hours`, `max_per_day`, the moon's curves), and every predicted spawn of the enemy gets a nest. Each nest stands on the inside floor the enemy can walk, reachable from the main entrance, flat (not on stairs or a ramp), with room for the model and around it, away from entrances, doors, doorways, vents and the other nests, never in vent ducts. Placement depends only on the map seed and the interior. The log gives the number placed for each enemy, and why when some found no spot (a small interior may have none: the model is as large as outside).
- **Waking.** An enemy drawn by an inside wave wakes at an inside nest, which it consumes; one spawned outside only ever uses outside nests. Once every inside nest of an enemy is promised, its inside draws go to other enemies. Pulling the apparatus wakes the dormant vanilla Old Birds inside too.
- **No flight inside.** An Old Bird inside keeps walking: its flight goes straight through walls and floors.

What still differs from outside: the model is large and can show through low ceilings and door frames; an Old Bird inside never leaves the building; its charge and missiles explode in corridors and it fires at the inside enemies StarlancerAIFix makes visible to it. The inside prediction does not play deaths, the forced enemy, clock windows or SpawnCycleFixes' wave times: like the game's own prediction, it can place nests no wave wakes. An enemy rush on a nest enemy (or a challenge moon's favored enemy) still draws it once its nests are gone, as it draws an enemy at weight 0, and that enemy is then removed as the game removes an Old Bird without a nest.

```json
"enemies": {
  "lethal_company:radmech": {
    "max_per_day": 2,
    "inside": { "combos": { "lethal_company:titan|magicwesleysmod:grandarmoryflowbackup": 20 } }
  }
}
```

## Example: Titan by weather

Titan with a fixed outside pool that only opens at night, earlier when the weather turns: few dogs on a normal night, the Angler on half the pool's weight in a blizzard, more dogs and Masked outside during an eclipse. Inside, the dogs can spawn at any time.

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "moons": {
    "lethal_company:titan": {
      "pools": {
        "outside": { "power": 10, "per_wave": [0, 2], "exclusive": true, "hours": ["22:00", "06:00"] }
      },
      "weathers": {
        "weather_registry:snowfall": {
          "pools": { "outside": { "hours": ["20:00", "06:00"] } }
        },
        "weather_registry:blizzard": {
          "pools": { "outside": { "hours": ["18:00", "07:00"] } }
        },
        "lethal_company:eclipsed": {
          "pools": { "outside": { "power": 20, "per_wave": [1, 3], "max_per_day": 12, "hours": ["16:00", "08:00"] } }
        }
      }
    }
  },
  "enemies": {
    "lethal_company:forestgiant": { "outside": { "moons": { "lethal_company:titan": 30 } } },
    "lethal_company:earth_leviathan": { "outside": { "moons": { "lethal_company:titan": 10 } } },
    "lethal_company:mouthdog": {
      "inside": { "moons": { "lethal_company:titan": 5 } },
      "outside": {
        "moons": { "lethal_company:titan": 10 },
        "combos": { "lethal_company:titan|lethal_company:eclipsed": 40 }
      },
      "overrides": {
        "lethal_company:titan|lethal_company:eclipsed": { "max_per_day": 8 }
      }
    },
    "beacon_angler:beacon_angler": {
      "outside": { "combos": { "lethal_company:titan|weather_registry:blizzard": 50 } }
    },
    "lethal_company:masked": {
      "outside": { "combos": { "lethal_company:titan|lethal_company:eclipsed": 20 } }
    }
  }
}
```

- The outside pool is `exclusive`: only the giant, the leviathan, the dogs, the Angler and the Masked can spawn there, and only with the weights above.
- On a normal night the dogs weigh 10 against 40 for the giant and the leviathan.
- In a blizzard the combo gives the Angler 50, as much as the three others together: half the pool's weight (the game's time curves still apply when it draws). On any other weather the Angler has no weight on Titan.
- During an eclipse the combos give the dogs 40 and add the Masked; the weather block raises the outside budget and the draws per wave, and caps the pool at 12 enemies for the day; the override lets 8 dogs spawn that day.
- The hours are set on Titan's outside pool, so they apply to every enemy drawn outside on Titan, and only on Titan. On a normal night the pool opens at 22:00 and runs to the end of the day; in a snowfall at 20:00, in a blizzard at 18:00, during an eclipse at 16:00. Each weather block only sets the pool's `hours` (and, for the eclipse, its other fields), so the budget and draws of the moon still apply on snowfall and blizzard days. Since the day starts at 06:00, an end after 06:00 also opens the early morning on purpose: 06:00 to 07:00 in a blizzard, 06:00 to 08:00 during an eclipse.
- The dogs also spawn inside on Titan, at any time: Titan's inside pool sets no hours, and neither does the dog. An enemy that needs its own window outside writes it in its `outside` block, which wins over the moon's pool (see [Hours per pool](#hours-per-pool)).
- The Masked is an inside enemy, the dog an outside one: placing them in the other pool needs StarlancerAIFix. The Angler, the snowfall and the blizzard come from mods (`beacon_angler`, WeatherRegistry); the discovery file lists the keys installed in your profile.

## Example: Experimentation by interior

On Experimentation, the Aloe can come twice a day in Expanded Facility and in Substation, once in any other interior; Thumpers are capped at 2 a day in Substation and keep the game's maximum elsewhere.

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "enemies": {
    "lethallib:aloe": {
      "max_per_day": 1,
      "overrides": {
        "lethal_company:experimentation|magicwesleysmod:expandedfacility": { "max_per_day": 2 },
        "lethal_company:experimentation|genericinteriorsdrandss:substationflow": { "max_per_day": 2 }
      }
    },
    "lethal_company:crawler": {
      "overrides": {
        "lethal_company:experimentation|genericinteriorsdrandss:substationflow": { "max_per_day": 2 }
      }
    }
  }
}
```

- The Aloe's `max_per_day` of 1 applies on every moon and in every interior the overrides do not name, on Experimentation and elsewhere.
- No weather is named, so the overrides hold whatever the weather. An override such as `"lethal_company:experimentation|genericinteriorsdrandss:substationflow|lethal_company:eclipsed"` would win over them on an eclipsed day.
- The example only sets maximums: the Aloe still needs an inside weight on Experimentation to spawn there (the game's or one set in `inside.moons`), and the two interiors must be able to appear on the moon (its `interiors` table). Expanded Facility and Substation come from mods; the Thumper is `lethal_company:crawler`. The discovery file lists the keys installed in your profile.

## Example: weather candidates

Offense draws among Dust Clouds, an eclipse and a heatwave, or clear weather; Experimentation is always clear.

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "moons": {
    "lethal_company:offense": {
      "weather_candidates": ["lethal_company:rolling_ground_fog", "lethal_company:eclipsed", "weather_registry:heatwave"]
    },
    "lethal_company:experimentation": {
      "weather_candidates": []
    }
  }
}
```

- Every other weather of Offense is out of its draw, and the three listed ones are in, whether Offense had them or not. WeatherRegistry's weights decide how often each comes up.
- No vanilla moon has Dust Clouds: Offense gets it with WeatherRegistry's values for it. A listed weather Offense lacks but other moons have (the eclipse, if so) comes with the values of the first of them by key.
- `[]` leaves Experimentation clear weather only, every day.
- The heatwave comes from a WeatherRegistry weather mod (`weather_registry`); the discovery file lists the weather keys installed in your profile.
