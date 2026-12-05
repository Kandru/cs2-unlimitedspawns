# CounterstrikeSharp - Unlimited Spawns

[![Discord Support](https://img.shields.io/discord/289448144335536138?label=Discord%20Support&color=darkgreen)](https://discord.gg/NtHCk5PWEt)
[![GitHub release](https://img.shields.io/github/release/Kandru/cs2-unlimitedspawns?include_prereleases=&sort=semver&color=blue)](https://github.com/Kandru/cs2-unlimitedspawns/releases/)
[![License](https://img.shields.io/badge/License-GPLv3-blue)](#license)
[![issues - cs2-unlimitedspawns](https://img.shields.io/github/issues/Kandru/cs2-unlimitedspawns?color=darkgreen)](https://github.com/Kandru/cs2-unlimitedspawns/issues)
[![](https://www.paypalobjects.com/en_US/i/btn/btn_donateCC_LG.gif)](https://www.paypal.com/donate/?hosted_button_id=C2AVYKGVP9TRG)

> [!TIP]
> Please consider a [donation](https://www.paypal.com/donate/?hosted_button_id=C2AVYKGVP9TRG) when you're using this plugin - it took a long time to build and improve - it only costs you a few dollars and would help me very much!

Extra spawn points in Counter-Strike 2. Maps only come with a few places to spawn and this makes it impossible to play with more players then the mapper originally thought of. This plugin adds more spawn points for both teams and automatically disables collision to avoid getting stuck in one another until they moved away from each other. Players are marked with a team-only glow by default while collision is disabled so they can see who is still overlapping; optional tint and fade modes are also available. Spawn counts and team size limits are configurable per team, so a separate Max Team Players Override plugin is no longer needed. This plug-in also works with the new Rush game mode where the spawn points do change for each round inside the map.

## Installation

1. Install [Metamod:Source](https://www.metamodsource.net/downloads.php?branch=dev).
2. Install [CounterStrikeSharp](https://docs.cssharp.dev/).
3. Download the latest release from the [GitHub releases page](https://github.com/Kandru/cs2-unlimitedspawns/releases/) and copy the `UnlimitedSpawns` folder into `/game/csgo/addons/counterstrikesharp/plugins/`.
4. If CounterStrikeSharp does not already provide `CBaseEntity_CollisionRulesChanged`, copy `gamedata/unlimitedspawns.json` into `/game/csgo/addons/counterstrikesharp/gamedata/`.
5. Restart the server. Config is created at `addons/counterstrikesharp/configs/plugins/UnlimitedSpawns/UnlimitedSpawns.json`.

To run teams larger than the map was built for, configure the per-team spawn limits below. The plugin also raises the game-rule team size limits when `override_max_team_players` is enabled, so no separate [Max Team Players Override](https://github.com/Kandru/cs2-max-team-players-override) plugin is required.

## Build

```bash
make debug      # dockerized dotnet build
make release    # dockerized dotnet publish
```

Uses `mcr.microsoft.com/dotnet/sdk:10.0` — no project Dockerfile.

## Config

`addons/counterstrikesharp/configs/plugins/UnlimitedSpawns/UnlimitedSpawns.json` (generated on first run). Disable the plugin in CounterStrikeSharp if you do not want Unlimited Spawns at all.

| Key | Default | Meaning |
| --- | --- | --- |
| `separation_distance` | `150` | Horizontal distance (in ingame units) a player must keep from every other living player before collision is turned back on |
| `separation_height` | `72` | Maximum vertical distance (in ingame units) for two players to count as overlapping. Players further apart vertically, such as on different floors, do not keep collision disabled |
| `player_ghost_mode` | `"glow"` | How ghosts are marked: `"glow"` adds a team-only glow, `"color"` tints the player in team color, `"invisible"` fades using `player_visibility` |
| `player_color_tint` | `80` | Team-color tint strength (`0`–`100`) in color mode. `0` leaves players untinted |
| `terrorist_ghost_color` | `"#F0A848"` | Terrorist color for color and glow modes (`#RRGGBB` or `RRGGBB`) |
| `counter_terrorist_ghost_color` | `"#4A6F9B"` | Counter-terrorist color for color and glow modes (`#RRGGBB` or `RRGGBB`) |
| `player_visibility` | `70` | Player visibility percentage (`0`–`100`) in invisible mode. `100` disables the fade |
| `terrorist_max_spawns` | `-1` | Maximum terrorist spawn points. `-1` uses half of `MaxPlayers`, rounded up |
| `counter_terrorist_max_spawns` | `-1` | Maximum counter-terrorist spawn points. `-1` uses half of `MaxPlayers`, rounded up |
| `override_max_team_players` | `true` | Also apply the resolved spawn limits to the game-rule team size limits |
| `debug` | `false` | Write detailed diagnostic messages for spawn filling, team limits, and collision handling to the server log |

When collision is restored, UnlimitedSpawns only undoes its own tint, fade, glow, and render mode if the current values still match what it applied. Render changes made by other plugins are left untouched.

### Logging

Normal `info` logging always reports whether spawn filling worked:

- which map is being processed
- the resolved T and CT spawn targets and why each target was chosen (`terrorist_max_spawns` / `counter_terrorist_max_spawns` or half of `MaxPlayers`)
- how many custom spawns were added and the resulting per-team totals
- whether the map already provided enough spawns
- a warning when a target could not be reached, including the reason

Set `debug` to `true` for detailed diagnostics about every internal step, including spawn fill attempts, individual custom spawn creation, quota enable/disable changes, parent spawn syncing, ghost tracking, collision restoration, and glow creation.

### Ghost visuals

`player_ghost_mode` controls how players are marked while collision is disabled:

- `"glow"` (default): adds a team-colored glow that is only visible to the player's own team. The model itself is not tinted or faded. Glow colors use the same team color settings as color mode.
- `"color"`: blends the configured team color into the player model using `player_color_tint` percent. The default colors are the CS2 team colors — counter-terrorists `#4A6F9B`, terrorists `#F0A848`. At the default 80% tint, players get a strong blue or orange tint while staying fully opaque.
- `"invisible"`: fades the player using `player_visibility` percent. `100` disables the fade.

Color values accept `#RRGGBB` or `RRGGBB`. Invalid or unreadable values are replaced with the defaults, and the normalized config is written back to disk on load. `player_visibility` only applies in `"invisible"` mode, and `player_color_tint` only applies in `"color"` mode.

### Spawn and team limits

`terrorist_max_spawns` and `counter_terrorist_max_spawns` accept:

- `-1` (default): use half of `Server.MaxPlayers`, rounded up. For example, an 11-slot server gives both teams a limit of 6.
- `0`: add no custom spawn points for that team. If the override is enabled, the game-rule team limit is also `0`.
- A positive number: use that exact limit.

Map spawn points are never removed. If a configured limit is lower than the number of spawn points the map already provides, the map spawns are left untouched and only custom spawns are skipped for that team.

When `override_max_team_players` is `true` (the default), the resolved limits are applied to `cs_gamerules` at every round start:

- Terrorists: `NumSpawnableTerrorist` and `MaxNumTerrorists`
- Counter-Terrorists: `NumSpawnableCT` and `MaxNumCTs`

Set `override_max_team_players` to `false` to leave the game-rule team sizes alone while still using the two spawn limits for custom spawn creation. Disabling the override stops future writes but does not restore values that were already applied; restoring the previous game-rule values is left to the game or other plugins.

## Credits

- [CS2-InfiniteSpawns](https://github.com/Kitof/CS2-InfiniteSpawns) by [Kitof](https://github.com/Kitof) — original infinite-spawn / no-block approach
- [CS2-FullTeamLimit](https://github.com/ShookEagle/CS2-FullTeamFix) by [ShookEagle](https://github.com/ShookEagle)
- [NoBlock](https://github.com/justinnobledev/cs2-spawntools) / [ManifestManah](https://github.com/ManifestManah) — collision-group approach for shared spawns
- [Max Team Players Override](https://github.com/Kandru/cs2-max-team-players-override) by [Kandru](https://github.com/Kandru) — team size limit logic now built into this plugin

## License

Released under [GPLv3](/LICENSE) by [@Kandru](https://github.com/Kandru).

## Authors

- [@derkalle4](https://www.github.com/derkalle4)
