# BATTLETECH Archipelago

A mod that connects [BATTLETECH](https://store.steampowered.com/app/637090/BATTLETECH/) (2018) to
[Archipelago](https://archipelago.gg), a multiworld randomizer. Campaign missions, flashpoints, 'Mechs, pilots, equipment
and Argo upgrades become items that are shuffled between you and the other players.

It is an unofficial fan project and is not affiliated with Harebrained Schemes, Paradox Interactive or Archipelago.

## What you need

* BATTLETECH 1.9.1 for PC, with the Flashpoint, Urban Warfare and Heavy Metal expansions
* [ModTek](https://github.com/BattletechModders/ModTek/releases) 4.5.2 or later
* The [Archipelago launcher](https://github.com/ArchipelagoMW/Archipelago/releases)
* This mod, and `battletech.apworld` from the
  [BATTLETECH world](https://github.com/intelartificial/BattleTechApWorld/tree/main/worlds/battletech)

The [setup guide](https://github.com/intelartificial/BattleTechApWorld/blob/main/worlds/battletech/docs/setup_en.md)
explains how to install everything and start a game. The
[game page](https://github.com/intelartificial/BattleTechApWorld/blob/main/worlds/battletech/docs/en_BATTLETECH.md)
explains what is randomized.

## What the mod changes

Archipelago is played in a new career. Careers that are not linked to Archipelago play as usual, but while the mod is on:

* The story campaign cannot be started or continued.
* Ironman mode and random starting 'Mechs cannot be chosen for new careers.

To get these back, set `Enabled` to `false` in the mod's `mod.json`.

## Settings

In `mod.json`, in the mod's folder:

| Setting | Default | Meaning |
|---|---|---|
| `PanelKey` | `F2` | Opens and closes the Archipelago window, as a [Unity key name](https://docs.unity3d.com/ScriptReference/KeyCode.html). |
| `ClientPort` | `38295` | The port of the BATTLETECH Client on this computer. The client needs the same one, with `--mod-port`. |

## For developers

| Folder | Content |
|---|---|
| `BattleTechArchipelago/Core` | The Archipelago logic. It knows nothing about the game, so it can be tested without it. |
| `BattleTechArchipelago/Game` | Everything that touches the game, mostly Harmony patches. |
| `BattleTechArchipelago.Tests` | Tests of `Core`. |
| `ApWorld` | The script that turns `data` into the `game_data.json` of the BATTLETECH world. |
| `data` | Lists of the game's missions, flashpoints, equipment, 'Mechs, pilots and Argo upgrades. |
| `docs` | The [protocol](docs/protocol.md) between the mod and the client. |

You need the .NET SDK 10 and the game with ModTek.

1. Set `BattleTechGameDir` in `Directory.Build.props` to your game folder.
2. Create the folder `Mods\BattleTechArchipelago` in the game folder. Every build then copies the mod into it, so close
   the game first.
3. Run `dotnet build BattleTechArchipelago -c Release`.
4. Run the tests with `dotnet test BattleTechArchipelago.Tests`.

After changing the files in `data`, run `python ApWorld/build_apworld_data.py`. It expects the `BattleTechApWorld`
repository next to this one, and keeps all existing IDs.

[CONTEXT.md](CONTEXT.md) explains the design, all decisions and how to add features, items or locations. Never add decompiled
game code to this repository.

## AI disclosure

This mod was made with the help of generative AI (Claude, by Anthropic). The AI wrote the code, tests and documentation,
based on the maintainer's design, game data and decisions. The maintainer tested the mod in the game and code reviewed every line written by the AI.

## License

The mod is available under the [MIT license](LICENSE). This does not cover BATTLETECH itself: its names, texts and data
belong to their owners.
