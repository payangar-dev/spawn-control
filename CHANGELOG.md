# Changelog

## 1.0.0

Initial release.

- One JSON config (`spawn-control.json`) for enemy spawns and interiors on every moon, whatever registered the content. Without it, or with only its header, the game is left untouched.
- Four pools: inside (weights per moon and interior), outside, daytime and weeds (weights per moon and weather, modded weathers included), with `moon|interior` and `moon|weather` combos.
- Per moon: interior table, power budget of each pool (weeds included), minimum and maximum draws per wave (weeds excepted), hours between waves, forced enemy, exclusive pools.
- Per enemy: power, daily maximum, clock window, and placement in another pool with StarlancerAIFix.
- Game lists edited in place, never reordered; every game value restored at the end of the day.
- Discovery file (`spawn-control.discovery.json`) listing the keys and values of everything installed.
- Multiplayer: the host refuses players without the mod or with another version and sends its config to everyone; a player missing one of the config's interiors leaves the lobby with the differences. LobbyCompatibility support.
