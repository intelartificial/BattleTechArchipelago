# Project context

Read this before changing the project. It is meant for people and for AI assistants: to start a new discussion, give the
assistant this file and the one of the ApWorld (`worlds/battletech/CONTEXT.md` in the BattleTechApWorld repository), then
describe what you want to add. Update both files when a decision changes.

State on 31 December 2026: every kind of item and check works, and winning with "Showdown" was tested in the game.

## The three parts

| Part | Where | Job |
|---|---|---|
| Mod (C#, .NET Framework 4.7.2, ModTek) | this repository | Changes the game, reports checks, grants items |
| Client (Python, `CommonClient`) | `worlds/battletech/client` in BattleTechApWorld | Connects the mod to the Archipelago server |
| ApWorld (Python) | `worlds/battletech` in BattleTechApWorld | Options, item pool, locations, logic |

- The client listens on `127.0.0.1:38295` and the mod connects to it. The messages are in
  [docs/protocol.md](docs/protocol.md).
- The mod only knows the game's own IDs. Only the ApWorld and the client know Archipelago's IDs, from `game_data.json`.
  Never hardcode an Archipelago ID.
- `game_data.json` is generated from the CSV files in `data` by `ApWorld/build_apworld_data.py`. Do not edit it by hand,
  because the next run would undo it.

## How the mod works

- `Core` has all Archipelago logic and no game code, so the tests run without the game. `Game` has everything else.
- `Core/ApSession.cs` decides what to send and grant. `Game/Mod.cs` connects it to the game and contains the main loop.
- **State instead of events.** The save stores the received items, how many were granted, and all checks. Missions,
  flashpoints, pilots and stores are always derived from that. Loading an old save, reconnecting and receiving everything
  twice therefore need no special handling. Build new features the same way.
- The state is JSON in the company statistic `Archipelago_SaveState`. New fields need a default value, so that older saves
  still load. `SaveState.CurrentVersion` only goes up if older mods must refuse the save.
- Everything is matched by the identity (seed, team, slot). Nothing is exchanged if the save and the room differ.

### Rules for game code

- Start every patch with `Mod.IsActive(sim)`. Careers without Archipelago must play like the normal game.
- Put the work inside `Main.Try(...)`. An error must be logged and must never crash the game or damage a save.
- Only touch the game from Unity's main thread. Network threads only fill a queue.
- Never guess the name of a class or method: confirm it in the decompiled `Assembly-CSharp.dll` (for example with
  ILSpy). Decompiled code must stay out of the repository.
- Private members can be used directly, because Krafs.Publicizer makes them accessible.

### Where things are

| File in `Game` | Content |
|---|---|
| `Mod.cs`, `Lifecycle.cs` | Main loop, linking a career, loading and saving, granting items, messages |
| `NewCompany.cs` | What a linked career starts with |
| `StoryMissions.cs`, `Objectives.cs` | The 17 story missions in a career, mission and objective checks |
| `Flashpoints.cs` | Offering and finishing flashpoints |
| `Equipment.cs`, `Pilots.cs`, `ArgoUpgrades.cs` | Granting these items; Argo purchases as checks |
| `Stores.cs`, `Rewards.cs` | Stock of stores, removed reward items, free ammunition |
| `CareerScore.cs`, `UnsupportedModes.cs` | Hidden score, campaign and Ironman turned off |
| `StatusPanel.cs` | The F2 window |

## Decisions

### Game and saves

- Career mode, without time limit, score, rank rewards or the Heavy Metal crate. The commander is created normally.
- A new career is linked by a question on its first day, if the client is connected to a room. It starts at Coromodir, the
  planet of the first mission, with 1,000,000 C-Bills.
- Campaign mode, Ironman mode and the choice of random starting 'Mechs are off while the mod is on.
- Bankruptcy ends the game like normal and is not a victory. The player loads an older save, or starts a new career and
  receives everything again.
- Random events stay as in the normal game.

### Missions

- The player has to travel to the planet. Story missions are in the Command Center everywhere, and the contract pays for
  the journey. Story conversations and videos between missions are skipped.
- Story missions are played in order. Showdown needs its item and `showdown_requirement` other missions.
- Objectives are sent at once, even if the mission is lost afterwards. Winning a mission sends all its objectives.
- Normal contracts are unlimited and are not checks.

### Flashpoints

- Available as soon as the item is received, without the game's own requirements. All at the same time, and they never
  expire. The game cannot add any others.
- A failed or abandoned flashpoint starts again from its first mission.
- The locations are those of the longest route. Finishing by any route sends all of them.
- Some can be skipped in a conversation. This never counts: at least one mission has to be played in the same attempt.

### Items

- Weapons and gear: one free copy, and permanently in stores. 'Mechs: the 'Mech, and its model in stores. If all bays are
  full, it goes to storage.
- Pilots: can be hired whenever they are not in the company, also after dying (without their experience). The rating and
  morale limits do not apply, but the barracks limit does. Hiring halls also have random pilots, but no other named ones.
- Argo upgrades: buying one only sends its check. Receiving one works at once. No upkeep for now, because receiving many
  at the end of a month could ruin the player.
- Second copies: half the price for an Argo upgrade, the hiring cost for a pilot, nothing for a mission or flashpoint.
- Loot boxes count as granted once their window is closed. Until then no other item is granted.

### Stores and rewards

- All stores sell everything received, unlimited, and nothing else. Faction stores and black markets are off, with one
  constant in `Stores.cs`.
- `ammo_sanity` on: stores also sell the ammunition of received weapons and of every weapon the company owns.
- `ammo_sanity` off: stores only sell received ammunition. A weapon found in salvage or a loot box that was not received
  comes with at least 2 tons.
- Contracts and flashpoints give no reward items. C-Bills, reputation and salvage stay.

### Goal

- Showdown and `goal_flashpoint_count` of `goal_flashpoints`. The mod decides when it is reached, and the client reports
  it. The player can keep playing afterwards.

## How to add something

### A new item of an existing kind

Add it to the CSV file in `data`, or change the filter in the generator. Run the generator, then the ApWorld's tests. The mod
needs no change if the game loads the item in careers. If it does not, the log says that the game does not have it.

### A new kind of item

1. Generator: an ID range in `ITEM_ID_BASE`, and the entries.
2. ApWorld: `items.py` and, for extra data, `game_data.py` and `client/protocol.py`. See its context file.
3. Mod: a constant in `ItemKinds` (`Core/Protocol.cs`) and a case in `Mod.Grant`. Decide what a second copy gives.
4. `docs/protocol.md`, tests, and the player guide.

### A new kind of location

1. Generator: an ID range in `LOCATION_ID_BASE`, and the entries. `parent` is the item that unlocks it, or is left out.
2. Client: `_location_key` and `get_location_id` in `client/protocol.py`.
3. Mod: a function in `Checks` (`Core/Protocol.cs`), and a patch that calls `Mod.Session.AddCheck(...)`. Sending a check
   twice is harmless.
4. ApWorld: a rule, if it needs more than its parent. More locations automatically mean more items in the pool.
5. `docs/protocol.md`, tests, and the player guide.

### A new option

Add it to `options.py` and to `fill_slot_data` in the ApWorld. The mod reads it from `SaveState.SlotData`, with a default for
rooms that were generated before it existed.

## Building and testing

- The [README](README.md) explains building. Every build copies the mod into the game, so close the game first. To only
  check that it compiles: `dotnet build BattleTechArchipelago -c Release -t:Compile`.
- `dotnet test BattleTechArchipelago.Tests` tests `Core`. Everything in `Game` has to be tried in the game.
- Work in small steps, and test each one in the game before the next.
- Useful commands in the server's window: `/send <player> <item>`, `/send_multiple 10 <player> Large C-Bill Payment`.
- For a short test of the goal, generate a game with `showdown_requirement: 1`, win the Tutorial, and send
  `Campaign Mission: Showdown`.
- Logs: `Mods\.modtek\battletech_log.txt` in the game folder (search for `BattleTechArchipelago`), and
  `logs\BattleTechClient_*.txt` of Archipelago.

## Facts about the game that took time to find

- The scripts of the DLC flashpoints are inside protected files, so their exact endings and rewards are unknown.
- A career does not load everything. Some pilots have to be requested first (`Pilots.IsReady`).
- The pilots Shoe and Trigger are unfinished test pilots, so they are not in the pool.
- Objective titles are filled in with names during a mission. The checks use the title from the mission's file.
- After some story missions the game leaves the screen empty and waits for the story. `StoryMissions.cs` handles this.
- The game supports only one flashpoint on each planet.

## Known limits

- If a conversation or event inside a flashpoint gives an item, it is probably not removed.
- The store filter of the star map still shows the stores of the normal game.
- The victory message says that all remaining items were released. A room can have that turned off.

## Ideas for later

- **DeathLink.** The protocol ignores unknown messages, so it can be added without a new protocol version. Still to
  decide: what counts as a death (a pilot, a lost mission, a lost 'Mech), and what receiving one does.
- **Traps**, such as damage to a 'Mech or lost C-Bills.
- Faction stores and the black market.
- Upkeep for Argo upgrades.
- Options for what stores and salvage can contain.
