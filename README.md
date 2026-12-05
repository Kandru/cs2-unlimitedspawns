# CounterstrikeSharp - Unlimited Spawns

[![Discord Support](https://img.shields.io/discord/289448144335536138?label=Discord%20Support&color=darkgreen)](https://discord.gg/NtHCk5PWEt)
[![GitHub release](https://img.shields.io/github/release/Kandru/cs2-unlimitedspawns?include_prereleases=&sort=semver&color=blue)](https://github.com/Kandru/cs2-unlimitedspawns/releases/)
[![License](https://img.shields.io/badge/License-GPLv3-blue)](#license)
[![issues - cs2-unlimitedspawns](https://img.shields.io/github/issues/Kandru/cs2-unlimitedspawns?color=darkgreen)](https://github.com/Kandru/cs2-unlimitedspawns/issues)
[![](https://www.paypalobjects.com/en_US/i/btn/btn_donateCC_LG.gif)](https://www.paypal.com/donate/?hosted_button_id=C2AVYKGVP9TRG)

> [!TIP]
> Please consider a [donation](https://www.paypal.com/donate/?hosted_button_id=C2AVYKGVP9TRG) when you're using this plugin - it took a long time to build and improve - it only costs you a few dollars and would help me very much!

This plugin adds extra spawn points and raises the max players per team. Most maps only have 5 spawn points per team, and Competitive mode caps teams at 5 players by default; this fixes both. Players also can't block each other when they spawn, and you can pick from several visual indicators that show when blocking is still off. Only works for team-based game modes. Deathmatch is not supported.

## Installation

1. Install [Metamod:Source](https://www.metamodsource.net/downloads.php?branch=dev).
2. Install [CounterStrikeSharp](https://docs.cssharp.dev/).
3. Download the latest release from the [GitHub releases page](https://github.com/Kandru/cs2-unlimitedspawns/releases/) and copy the `UnlimitedSpawns` folder into `/game/csgo/addons/counterstrikesharp/plugins/`.
4. Start the server. The plugin automatically installs its gamedata entries into `addons/counterstrikesharp/gamedata/` on load, with one file per key (for example `CBaseEntity_CollisionRulesChanged.json`). If a newer installed entry exists, it is kept instead of being overwritten. When gamedata was installed or updated, the plugin stops the server once so CounterStrikeSharp loads the new gamedata on the next start. Config is created at `addons/counterstrikesharp/configs/plugins/UnlimitedSpawns/UnlimitedSpawns.json`.

To run teams larger than the map was built for, configure the per-team spawn limits below. The plugin also raises the game-rule team size limits when `override_max_team_players` is enabled, so no separate [Max Team Players Override](https://github.com/Kandru/cs2-max-team-players-override) plugin is required.

## Build

```bash
make debug      # dockerized dotnet build
make release    # dockerized dotnet publish
```

Uses `mcr.microsoft.com/dotnet/sdk:10.0` — no project Dockerfile.

## Config

The config file is created on first run at `addons/counterstrikesharp/configs/plugins/UnlimitedSpawns/UnlimitedSpawns.json`. Disable the plugin in CounterStrikeSharp if you do not want Unlimited Spawns at all.

All options with their defaults:

```json
{
  "separation_distance": 150,
  "separation_height": 72,
  "player_ghost_mode": "glow",
  "player_color_tint": 80,
  "terrorist_ghost_color": "#F0A848",
  "counter_terrorist_ghost_color": "#4A6F9B",
  "player_visibility": 70,
  "terrorist_max_spawns": -1,
  "counter_terrorist_max_spawns": -1,
  "override_max_team_players": true,
  "debug": false
}
```

| Option | Default | Values | Description |
| --- | --- | --- | --- |
| `separation_distance` | `150` | Number `>= 1` | How far (in game units) a player must move away from others horizontally before collision turns back on |
| `separation_height` | `72` | Number `>= 1` | How far apart (in game units) players can be vertically and still count as overlapping; different floors are ignored |
| `player_ghost_mode` | `"glow"` | `"glow"`, `"color"`, `"invisible"` | How players look while collision is off: team-only glow, team-color tint, or fade. Unknown values use `"glow"` |
| `player_color_tint` | `80` | `0`–`100` | Tint strength for `"color"` mode. `0` leaves players untinted |
| `terrorist_ghost_color` | `"#F0A848"` | `#RRGGBB` or `RRGGBB` | Terrorist color for `"color"` and `"glow"` modes. Invalid values use the default |
| `counter_terrorist_ghost_color` | `"#4A6F9B"` | `#RRGGBB` or `RRGGBB` | Counter-terrorist color for `"color"` and `"glow"` modes. Invalid values use the default |
| `player_visibility` | `70` | `0`–`100` | Visibility for `"invisible"` mode. `100` keeps players fully visible |
| `terrorist_max_spawns` | `-1` | Any integer | Terrorist spawn target. `-1` or lower uses half of `MaxPlayers` (rounded up); `0` adds no custom spawns; a positive number uses that exact target. Map spawns are never removed |
| `counter_terrorist_max_spawns` | `-1` | Any integer | Counter-terrorist spawn target. Same values as `terrorist_max_spawns` |
| `override_max_team_players` | `true` | `true`, `false` | Also use the spawn targets as the game-rule team size limits (T and CT max players) |
| `debug` | `false` | `true`, `false` | Write detailed diagnostic messages to the server log |

Numbers outside the allowed range are clamped, invalid modes or colors fall back to their defaults, and corrected values are saved back to the file on load. The generated file also contains a `Version` key managed by CounterStrikeSharp; leave it unchanged.

## Credits

- [CS2-InfiniteSpawns](https://github.com/Kitof/CS2-InfiniteSpawns) by [Kitof](https://github.com/Kitof) — original infinite-spawn / no-block approach
- [CS2-FullTeamLimit](https://github.com/ShookEagle/CS2-FullTeamFix) by [ShookEagle](https://github.com/ShookEagle)
- [NoBlock](https://github.com/justinnobledev/cs2-spawntools) / [ManifestManah](https://github.com/ManifestManah) — collision-group approach for shared spawns
- [Max Team Players Override](https://github.com/Kandru/cs2-max-team-players-override) by [Kandru](https://github.com/Kandru) — team size limit logic now built into this plugin

## License

Released under [GPLv3](/LICENSE) by [@Kandru](https://github.com/Kandru).

## Authors

- [@derkalle4](https://www.github.com/derkalle4)
