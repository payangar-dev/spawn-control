# SpawnControl

One config for enemy spawns, interiors and weathers on every moon of Lethal Company v81, whatever registered the content: vanilla, LethalLevelLoader, LethalLib, DawnLib, WeatherRegistry or a mod's own config.

**With its default config the mod changes nothing.** Anything the config leaves out keeps the value the game and your other mods computed, so you only write what you want to change. The mod ships no preset.

## What you can set

Enemies spawn from four pools:

| Pool | Where | Weights depend on |
|---|---|---|
| `inside` | vents inside the interior | moon, interior and weather |
| `outside` | outside, at night | moon and weather (any weather, modded or not) |
| `daytime` | outside, during the day | moon and weather |
| `weeds` | outside, from mold patches (Bush Wolf in vanilla) | moon and weather |

Per moon:

- which interiors can appear, and their weights;
- which weathers it can draw (`weather_candidates`), clear weather always included: Dust Clouds, which no vanilla moon uses, or rain on a moon that never gets it, for example;
- the power budget of each pool (for `weeds`, replaces the game's fixed budget of 4);
- the minimum and maximum spawn draws per wave, per pool (not for `weeds`);
- the maximum spawns per day, per pool (`weeds` included), each member of a group counting;
- the time between two waves, in game hours;
- the moon's forced enemy (the game's `specialEnemyRarity`), changed or removed;
- `exclusive` pools, where only the enemies the config names can spawn;
- the hours of the clock each pool opens at, for every enemy drawn from it (an outside pool open at night only, for example);
- all of the above except interiors and weathers again for a given weather (`weathers`), so Titan can run another budget, rhythm or exclusive pool during an eclipse. The weather is the one decided before landing, the same for every player.

Per enemy:

- its weight in each pool, per moon, adjusted per interior (inside) and per weather (`"=n"`, `"+n"`, `"x1.5"`), with `moon|weather` combos, and inside `moon|interior` and `moon|interior|weather` combos, that win over everything;
- its power cost and its maximum spawns per day, overridable per weather, or per moon and interior, weather or both (`overrides`, hours included);
- the hours of the clock it can spawn at (`["18:00", "24:00"]` for a night-only enemy), for all its pools or per pool (night-only outside, any time inside), overridable per weather, or per moon and interior, weather or both; the window follows mods that change the length of hours;
- a pool other than its own (an inside enemy outside, for example), with StarlancerAIFix installed. Old Birds and other enemies with a nest can go inside this way: the host places their dormant nests inside at landing, as the game does outside, and an inside spawn wakes at one of them.

Lists are edited in place and never reordered: a removed enemy stays at weight 0 and an added one goes at the end, which keeps vent sounds right on clients and protects mods that pick enemies by index (Contracted, LethalCCTV, Phenomena). The game's own rules keep working on top: enemy rush, indoor fog, the interior bonus (`increasedChanceInterior`), diversity power, eclipse, apparatus and end-of-quota minimums, groups, Old Bird nests.

## Files

All in `BepInEx/config/`:

- `payangar.spawncontrol.cfg`: enable switch, debug logging, name of the JSON config file. LethalConfig lists it.
- `spawn-control.json`: the spawn and interior config. Without it, nothing changes. Not created by the mod: write it yourself.
- `spawn-control.discovery.json`: written by the mod each time the game is launched, once the first lobby you host has loaded. It lists the keys of every installed enemy, interior, moon and weather, with the values the game uses (DawnLib weights are evaluated for each moon, interior and weather). It sets nothing: read it to know what to write in the config.

A minimal config:

```json
{
  "schema": "spawn-control",
  "schema_version": 1,
  "moons": {
    "lethal_company:titan": {
      "interiors": { "lethal_company:facility": 100, "lethal_company:mansion": 30 },
      "pools": { "inside": { "power": 14, "per_wave": [1, 4] } }
    }
  },
  "enemies": {
    "lethal_company:flowerman": {
      "max_per_day": 1,
      "inside": { "moons": { "*": 0, "lethal_company:titan": 20 } }
    },
    "lethal_company:mouthdog": {
      "hours": ["18:00", "24:00"],
      "outside": { "weathers": { "lethal_company:eclipsed": "+30" } }
    }
  }
}
```

The full reference of `spawn-control.json` is in `CONFIG.md`, shipped in the mod's folder and on [GitHub](https://github.com/payangar-dev/spawn-control/blob/main/docs/CONFIG.md). Content is named by its DawnLib key (`namespace:name`); clear weather is `lethal_company:none`. A config with an error is refused as a whole, and every error is written to the BepInEx log with its location. The host reads the file again each time the lever is pulled, so it can be edited between two days.

## Multiplayer

**Every player needs the mod, at the host's version.** The host refuses anyone else, and the joining player's menu shows why.

The host's config applies to the whole lobby: the host sends it when a player joins and each time the lever is pulled. Players never need to copy it, and a player's own file is only used when they host. Every player must have the same interiors installed as the host among those the config lists; a player who does not is sent back to the menu with the differences, rather than generating another building.

## Dependencies

- **BepInExPack**, **DawnLib** and **WeatherRegistry** (required). DawnLib's registries give every installed enemy, interior, moon and weather its key. WeatherRegistry draws the weathers among each moon's candidates.
- **StarlancerAIFix** (optional): needed to place an enemy in a pool other than its own, Old Birds inside included. It fixes the AI of an enemy out of its element and refunds its power to the pool it spawned in. Without it, such a placement is skipped and the log says so; an enemy the game already lists in a pool is not affected.
- **LethalLevelLoader** (optional): when installed, it receives the config's interior table, so its logs and its terminal `simulate` command show the interiors the config allows. The interior is drawn from the config with or without it.

## Compatibility

- **JLL** (used by many modded moons), **JKConfig**, Locker, Biodiversity and other mods write enemy power and maximums from their own configs. SpawnControl writes its values after theirs at landing, and logs any value another mod changes later in the day.
- **BarberFixes** rewrites the Barber's maximum before every wave: set the Barber's maximum in its config, not in SpawnControl's.
- **SpawnCycleFixes** changes when waves happen and adds an early wave of the outside pools, so a "wave" is not quite the same with or without it. Its extra vents for a group count as one draw. On an eclipsed day, its own minimum is used to predict Old Bird nests. Its outside check for Old Birds without a nest also sees the inside nests, so once the outside nests are used up, an outside Old Bird can still be drawn and is then removed, as without SpawnCycleFixes.
- **JPOG Genesis**: with `OutsideEnemies = Dinosaurs` (or `Both`), Genesis rewrites its outside and daytime lists after SpawnControl. Set it to `Vanilla` for the config to apply to Genesis's outside pools.
- **LethalLevelLoader**: its `Enable Content Configuration` is not needed for a moon the config covers.
- **Type05** places its sleeping bodies from the inside list: when the moon's inside pool gives it weight 0 (an `exclusive` pool that does not name it, for example), none are placed.
- **Contracted**, **LethalCCTV**, **Phenomena**: protected by the in-place list editing. Contracted itself removes its Whistleblower from the inside list at the end of the day, which SpawnControl cannot prevent.
- The challenge moon is never touched.

## Known limitations

- One spawn mode, `vanilla`: an enemy's daily maximum counts every spawn of the day, alive or dead. A cap on enemies alive at once is planned for a later version.
- The minimum per wave is a number of attempts: free vents, the power budget and eligible enemies still bound it, and a wave ends at the first draw that finds nothing to spawn. When every enemy of a pool has reached its maximum, nothing more spawns there.
- An enemy rush still brings its enemy outside its hours, as it does when its weight is 0. Old Bird nests are predicted at landing without the hour windows and the per-wave maximum, so more nests can be placed than waves will wake.
- Daytime enemies still leave at the game's time, whatever their window.
- Interiors do not depend on the weather.
- Weather candidates hold for the whole lobby and only decide which weathers WeatherRegistry draws among; its own weights decide how often. A weather added to a moon takes its values (fog, flood height, eclipse minimum) from another moon that has it, or WeatherRegistry's defaults.
- A pool's maximum per day refuses the draws after it is reached, so the last draw can bring a whole group past it. Old Bird nests are predicted without it.
- A weather that changes during the day changes nothing that day: everything follows the weather at landing.
- Wave intervals are whole game hours.
- Content that DawnLib does not register cannot be named in the config; the discovery file lists such enemies under `unresolved_enemies`.
- Joining during a day (LateCompany) is not covered.
- Old Birds inside: they never fly and never leave the building; the model can show through low ceilings; a small interior may have no spot large enough for a nest, and then none spawns inside (the log says so). The inside nests are predicted without deaths, the forced enemy or the hour windows, so some may never wake.
