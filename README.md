# SpawnControl

Work in progress, not released yet.

SpawnControl takes over enemy spawning and interior selection in Lethal Company (v81) through a single config, whatever registered the content: vanilla, LethalLevelLoader, LethalLib, DawnLib or a mod's own config.

With its default config the mod changes nothing: the game behaves exactly as without it.

## Requirements

- BepInExPack
- DawnLib
- Optional: WeatherRegistry, LethalLevelLoader, LobbyCompatibility, StarlancerAIFix

Every player needs the mod, at the host's version: the host refuses anyone else with a message explaining why. With LobbyCompatibility installed, the lobby list shows the mismatch before joining. The host's config applies to everyone in the lobby; players never need to copy it.

## Files

- `BepInEx/config/payangar.spawncontrol.cfg`: enable switch, debug logging, name of the JSON config file.
- `BepInEx/config/spawn-control.json`: the spawn and interior config. Without it, nothing changes.
- `BepInEx/config/spawn-control.discovery.json`: written by the mod, lists the installed enemies, interiors, moons and weathers with their keys and the values the game uses. It sets nothing.
