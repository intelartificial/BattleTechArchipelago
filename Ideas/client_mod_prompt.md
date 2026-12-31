<role>You are a senior C# and Python developer with experience in Unity modding, Harmony and Archipelago clients.</role>

<goal>
Build the Archipelago integration for the PC game BATTLETECH (2018, Harebrained Schemes). It has two separate parts:

1. **The game mod**: a C# mod loaded by ModTek. It changes the game, reports what the player did and grants what the
   player receives. It never talks to the Archipelago server itself.
2. **The Archipelago client**: a separate program with its own window. It connects to the Archipelago server and passes
   information between the server and the mod.

The Archipelago side (the "ApWorld", which generates the multiworld) already exists and is tested. The mod is only a
template and the client does not exist yet. You are done when a player can start a new game, connect to a room, send
every kind of check, receive every kind of item, save, load, reconnect, and win.
</goal>

<resources>
- `E:\GitHub\BattleTechArchipelago`: the mod repository.
  - `ModTemplate\`: the setup I already started (csproj, `Main.cs`, `mod.json`, an example Harmony patch). Build on it and
    rename it to `BattleTechArchipelago`.
  - `Directory.Build.props`: holds the game path.
  - `data\*.csv`: data exported from the game (missions, objectives, flashpoints, equipment, mechs, pilots, Argo upgrades,
    loot boxes).
- `E:\GitHub\BattleTechApWorld`: a full Archipelago checkout (0.6.9). The world is in `worlds\battletech`.
  - `worlds\battletech\data\game_data.json`: every item and location, with its Archipelago ID and its ID in the game.
    Use it for all lookups and never hardcode Archipelago IDs. It is generated, so don't edit it.
  - `worlds\battletech\world.py`, `items.py`, `rules.py` and `docs\en_BATTLETECH.md`: the behaviour the mod and the client
    must match. If they disagree with this prompt, the prompt is right, but tell me.
  - `docs\adding games.md` (the "Client" section, whose hard requirements all apply) and `docs\network protocol.md`.
- `E:\SteamLibrary\steamapps\common\BATTLETECH`: the game, version 1.9.1. Its definitions are in
  `BattleTech_Data\StreamingAssets\data` (see `milestones`, `flashpoints`, `contracts`, `shipUpgrades`, `itemCollections`).
- ModTek: https://github.com/BattletechModders/ModTek (start with `INSTALL.md` and the `doc` folder)
- Archipelago's own client framework: `CommonClient.py` in the Archipelago checkout. `worlds\apquest\client` and
  `worlds\apquest\components.py` are a commented example of a client that is part of an ApWorld.
</resources>

<known_facts>
Checked on 2026-12-30:
- ModTek is not installed: the game has no `Mods` folder. The latest release was v4.5.2. It loads through UnityDoorstop
  and uses HarmonyX.
- The game runs on Unity's Mono with .NET Framework 4.7.2, so the mod must target `net472`.
- .NET SDK 10.0.405 is installed. The template does not compile as it is, because `LangVersion` 15 is not supported by
  that SDK. With `latest` it builds.
- The template's copy step only copies the mod DLL and `mod.json`, and only if the mod's folder already exists in `Mods`.
  Any other file the mod needs must be copied too.
- The Archipelago checkout has a working Python 3.13 environment in `.venv`.
- Career mode starts with the Argo, and campaign mode with the Leopard. The career settings are in the `CareerMode`
  section of `simGameConstants\SimGameConstants.json`, including a `GameLength` of 1200 days.
- Campaign progress is tracked with the company stat `NextStoryMilestone`. The game contains test milestones that skip
  ahead, such as `quickstart_argo.json`, which starts with the Argo.
- Between "Three Years Later" and "Capture the Argo" the story has a "Benefactor" step (`milestone_121` to
  `milestone_130`). It is only a conversation, not a mission, so it has no item or location.
- No decompiler is installed.
</known_facts>

<architecture>
My recommendation, which you may challenge when you ask your questions:
- Write the client in Python on top of `CommonClient`, in `worlds\battletech\client`, and register it in the Archipelago
  Launcher. It then ships inside `battletech.apworld` and gets the connection window, reconnecting and `wss` for free.
- The client and the mod talk over a local connection on the same computer that accepts no outside connections. Propose
  the protocol, give it a version number, and document it in the mod repository.
- The mod only uses game IDs. The client translates them to and from Archipelago IDs with `game_data.json`.
- The game's save is the source of truth. The mod stores there which checks were done and how many received items were
  granted. Whenever the mod and the client connect, the mod sends all of that again and the client fills in the rest.
- The game, the client and the server can each be started, stopped or restarted in any order without losing anything.
</architecture>

<game_start>
An Archipelago game always starts with the Argo, with every purchase screen available, no matter which story missions are
done. There are two ways to get there. Research both and recommend one before you build on it:
- **Career mode**, with the 17 story missions added to it. The time limit must not end the game.
- **Campaign mode**, forced to start with the Argo and with the story's own order replaced by the received items.

Conversations and cutscenes must never block a mission that the player is allowed to play.
</game_start>

<ap_contract>
Archipelago game name: `BATTLETECH`. All three DLCs (Flashpoint, Urban Warfare, Heavy Metal) are assumed to be owned.

Slot data:
- `goal`: 0 = campaign, 1 = campaign and Heavy Metal, 2 = campaign and flashpoints
- `goal_flashpoints`: game IDs of the flashpoints that count towards the goal (empty for goal 0)
- `goal_flashpoint_count`: how many of those must be completed
- `showdown_requirement`: how many other campaign missions must be completed before "Showdown" (1 to 16)
- `flashpoints`: game IDs of all flashpoints in this seed, including the 4 from Heavy Metal
- `ammo_sanity`: 1 = a weapon also unlocks its ammunition, 0 = ammunition boxes are separate items
- `flashpoint_count` and `flashpoint_requirement`: the player's options. Use the `goal_*` values for the goal instead.

Winning: complete "Showdown" and at least `goal_flashpoint_count` of `goal_flashpoints`, then the client
sends the goal status.

`game_data.json` has four lists: `campaign` (mission item names in story order), `flashpoints`, `items` and `locations`.
`kind` tells you what an entry is, and `game_id` is its ID in the game.
</ap_contract>

<items>
| kind | What receiving it does |
|---|---|
| campaign | Allows that story mission to be played. The previous story mission must also be completed. Exception: "Showdown" needs its item and `showdown_requirement` completed missions. |
| flashpoint | Makes the flashpoint playable immediately, ignoring the game's own requirements such as faction alliances. This may change later, so keep that bypass in one place. |
| weapon, gear | Gives one free copy and permanently adds it to the stores. With `ammo_sanity` on, a weapon also adds the ammunition in its `ammo` list. |
| ammo | Gives one box and permanently adds it to the stores. Only in the pool if `ammo_sanity` is off. |
| mech | Gives the 'Mech and permanently adds that model to the stores. |
| pilot | Makes the pilot available to hire (see `<economy>`). The pilot does not join automatically. |
| argo | Gives the benefit of the Argo upgrade (see `<argo_upgrades>`). |
| cash | Adds `amount` C-Bills. |
| loot_box | Opens the item collection `game_id` and gives its contents. |

- Starting items (4 mechs, 4 pilots, basic weapons, the "Tutorial" mission and 1 flashpoint) arrive as normal received
  items when connecting. They replace what a new game normally gives.
  The client only gets them with `items_handling = 0b111`, and the server marks them with location `-2`.
  The 4 starting pilots are the exception to the hiring rule: they join for free, because the first mission needs a lance.
- Any item can arrive more than once, at any time, without a sender or location.
- Items are only granted at a safe moment, such as outside combat, and show the player what arrived and from whom.
- The number of items already granted must be stored inside the game's save, so loading an older save grants the missing
  items again, without duplicates.
</items>

<economy>
- **Stores** sell only what the player has received: equipment, ammunition and 'Mechs. Everything received is always in
  stock, in every store and in unlimited quantity, as long as the player has the C-Bills. Stores sell nothing else.
- **Faction stores and the black market** are disabled for now. This may change later, so keep it in one place.
- **Pilots:** a received pilot can be hired in every hiring hall, for the normal hiring cost, until the player hires them.
- **Salvage and loot boxes** work exactly as in the normal game. They can give things the player has not received yet, but
  only in the limited quantities the game rolls. This does not add them to the stores and does not send a check.
- Everything the player owns can be used, whether or not it was received as an item.
- **Mission and flashpoint rewards:** the normal reward items and loot of contracts and flashpoints are disabled, because
  their checks replace them. Salvage is not a reward and stays. Contracts still pay C-Bills and change reputation as in
  the normal game.
</economy>

<argo_upgrades>
Every Argo upgrade exists twice, and the two are independent of each other:

- **The purchase (a location).** The player buys the upgrade in the game's normal Argo screen. All normal game
  restrictions apply: the player pays the normal price, and the upgrades it requires must have been **bought** before.
  Buying sends the check and gives **no** benefit.
- **The benefit (an item).** Receiving the item gives the upgrade's effect, whether or not the player bought that upgrade
  or has the benefit of the ones it normally requires.

So received benefits never count as bought: they don't open further purchases, and an upgrade whose benefit was already
received can still be bought. The 5 upgrades that cost nothing are not part of the randomizer. Treat them as already
bought and active, as in the normal game.

Example: the player buys "Repaired Power Conduits". That sends a check and makes "Improved Power Conduits" available to
buy, but the ship does not improve. Later they receive "Argo Upgrade: Mech Bay 2" and get the extra 'Mech bay, although
they never bought it.
</argo_upgrades>

<locations>
- **Mission complete:** entries of kind campaign or flashpoint without an `objective`. `game_id` is the contract ID.
- **Contract objectives:** entries with an `objective`. These are the objectives listed on the contract, not the detailed
  in-mission ones. Titles in the JSON have trailing periods removed and duplicates merged, so match them through
  `objective_guid` in `data\mission_objectives.csv` (rows where `level` is `contract`), after checking that it is reliable.
- Completing a mission sends all of its remaining objectives.
- **Flashpoint paths:** only the missions in a flashpoint's `path` (its longest route) have locations. Completing the
  flashpoint by any route sends the locations of its whole `path`.
- **Argo upgrades:** buying an upgrade sends its check (see `<argo_upgrades>`).
- Checks made while the client or the server is not connected must be sent on the next connection.
</locations>

<requirements>
- The client connects with host, port, slot name and password, over `ws` and `wss`, and lets the player change them, since
  the port of a room can change. It reconnects automatically.
- The client shows whether the game is connected, and the game shows whether the client and the server are connected.
- Tie each save to its seed and slot, and refuse to exchange anything if they don't match the connected room.
- In the mod, messages from the client arrive on other threads. Only touch the game from Unity's main thread.
- A failed connection, an invalid message or an unknown item must never crash the game or damage a save. Log it instead.
- Saves of players who are not using Archipelago must behave exactly as without the mod.
- Keep the Archipelago logic (what to send, what to grant, whether the goal is reached) separate from the game code, so it
  can be unit tested without the game.
- Out of scope: traps. DeathLink is also out of scope for now but will be added later, so make sure the protocol can be
  extended.
</requirements>

<how_to_work>
1. **Research first.** Read the resources above, then decompile the game's `Assembly-CSharp.dll` to find the right places
   to hook. Never guess a class or method name: confirm it in the decompiled code. Keep decompiled code out of the
   repository. Check the latest versions and actual API of ModTek and `CommonClient` rather than relying on memory.
2. **Then ask.** Send me one numbered list of everything that is unclear, grouped by topic, with your recommendation for
   each, so I can answer in one go. Repeat until nothing important is open. Include at least the topics below.
3. **Prove the risky parts early**, before building the rest:
   a. The mod and the client can exchange messages while the game runs, including after either one restarts.
   b. A new game can start with the Argo while the story missions are playable (see `<game_start>`).
   c. Story missions can be held back until their item arrives, and "Showdown" can be played early while the remaining
      story missions stay playable.
   d. Buying an Argo upgrade and getting its benefit can be separated, as described in `<argo_upgrades>`.
   If one of these does not work, stop and tell me your options.
4. **Then build in small steps** that I can test in the game: client and connection, game start, checks, items,
   mission and flashpoint gating, stores and rewards, Argo upgrades, goal.
5. **Testing.** You can't play the game, so after each step give me a short checklist of what to try and what I should
   see. Ask me for the log files when something fails. Be clear about what you tested yourself and what only I can confirm.

Ask me before you install anything, change anything in the game folder, or change the ApWorld repository outside the new
client folder and its registration. Don't commit unless I ask.
</how_to_work>

<topics_to_ask_about>
- Which kind of game to build on (see `<game_start>`).
- Whether career rank rewards are given, if you build on career mode.
- How the player gets ammunition for a salvaged weapon whose ammunition is not in the stores yet.
- Whether hiring halls also offer the game's normal pilots, or only received ones.
- Whether a received pilot who was dismissed or killed can be hired again.
- What the player does if all available missions are done but the next item has not arrived (for example, normal
  contracts to earn money).
- What a second copy of an item that can't be owned twice gives, such as an Argo upgrade.
- How the player sees which missions, flashpoints and upgrades are locked, received or already bought.
</topics_to_ask_about>

<testing_setup>
Run these in PowerShell from `E:\GitHub\BattleTechApWorld` to create and host a test game. Put `BATTLETECH.yaml` (a copy
is in `E:\GitHub\BattleTechArchipelago\ApWorld`) in the `Players` folder first.

    $env:SKIP_REQUIREMENTS_UPDATE = "1"
    .\.venv\Scripts\python.exe Generate.py
    .\.venv\Scripts\python.exe MultiServer.py output\<generated file>.zip

`SKIP_REQUIREMENTS_UPDATE` avoids installing packages for other games. Four unrelated worlds print loading errors, which
can be ignored. The server console can send test items with `/send <player> <item name>`. For quick tests, use
`showdown_requirement: 1` and `flashpoint_count: 1`.
</testing_setup>
