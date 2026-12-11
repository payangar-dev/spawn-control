# SpawnControl

Work in progress, not released yet.

SpawnControl takes over enemy spawning and interior selection in Lethal Company (v81) through a single config, whatever registered the content: vanilla, LethalLevelLoader, LethalLib, DawnLib or a mod's own config.

With its default config the mod changes nothing: the game behaves exactly as without it.

## Requirements

- BepInExPack
- DawnLib
- Optional: WeatherRegistry, LethalLevelLoader, LobbyCompatibility, StarlancerAIFix

Every player needs the mod. The host's config applies to everyone in the lobby.

## Files

- `BepInEx/config/payangar.spawncontrol.cfg`: enable switch, debug logging, name of the JSON config file.
- `BepInEx/config/spawn-control.json`: the spawn and interior config.
