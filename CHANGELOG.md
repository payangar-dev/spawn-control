# Changelog

## 1.3.0

- Weather candidates per moon: `weather_candidates` lists the weathers a moon can draw, clear weather always included, vanilla or modded, including weathers the moon never had (Dust Clouds, which no vanilla moon uses, is `lethal_company:rolling_ground_fog`). `[]` keeps a moon clear. A weather added to a moon takes its values from the first moon, by key, that has it, else WeatherRegistry's defaults. Set for the whole lobby, from the host's config on every machine.
- WeatherRegistry is now required.
- The discovery file is written in the lobby, by the host only. It used to be written at the first landing of the game on every machine, a stall of several seconds on a large profile.

## 1.2.0

- Enemy settings per interior: an enemy's `overrides` also take `"moon|interior"` and `"moon|interior|weather"` keys, for `power`, `max_per_day` and `hours`. Precedence, field by field: `moon|interior|weather`, `moon|interior`, `moon|weather`, `weather`, then the enemy's own value. The `overrides` of an enemy's pool block (hours only) take the same keys, in the same order. Resolved at landing with the day's interior and weather.

## 1.1.0

First public release. Version 1.0.0 was an internal test build, never published; 1.1.0 differs from it so that a player still on that build is refused by the host.

- One JSON config (`spawn-control.json`) for enemy spawns and interiors on every moon, whatever registered the content. Without it, or with only its header, the game is left untouched.
- Four pools: inside (weights per moon, interior and weather), outside, daytime and weeds (weights per moon and weather, modded weathers included), with `moon|weather` combos in every pool and `moon|interior` and `moon|interior|weather` combos inside.
- Per moon: interior table, power budget of each pool (weeds included), minimum and maximum draws per wave (weeds excepted), maximum spawns per day of each pool (weeds included, each member of a group counts), hours between waves, forced enemy, exclusive pools.
- Per moon and weather: a `weathers` block overrides the moon's wave interval, forced enemy and pool settings, field by field, on the days the moon has that weather. Interiors do not depend on the weather.
- Per enemy: power, daily maximum, clock window, with overrides per weather or per moon and weather, and placement in another pool with StarlancerAIFix.
- Per enemy and pool: a clock window of its own (`hours`, `null` for any time), with overrides per weather or per moon and weather, winning over the enemy's hours. The same enemy can be night-only outside and drawn at any time inside.
- Per moon and pool: a clock window (`hours`, `null` for any time) for every enemy drawn from that pool on that moon, per weather through the moon's `weathers` block. An enemy's own pool window wins over it, and it wins over the enemy's own hours.
- Old Birds and other enemies with a nest in the inside pool, with StarlancerAIFix: dormant nests placed inside at landing from the inside pool's settings, woken by inside spawns only, no flight inside, woken by the apparatus like the outside ones.
- Game lists edited in place, never reordered; every game value restored at the end of the day.
- Discovery file (`spawn-control.discovery.json`) listing the keys and values of everything installed.
- Multiplayer: the host refuses players without the mod or with another version and sends its config to everyone; a player missing one of the config's interiors leaves the lobby with the differences.
