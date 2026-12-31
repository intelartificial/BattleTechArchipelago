# Protocol between the mod and the client

The BATTLETECH Client listens on `127.0.0.1` (port 38295 by default), so it cannot be reached from other computers. The
mod connects to it and tries again every two seconds. Both can be started, closed and restarted in any order.

- Every message is one JSON object on one line, encoded as UTF-8, with a text in `type`.
- Both sides ignore types and fields they do not know. New messages, for example for DeathLink, can therefore be added
  without a new version. The version (`protocol`, currently 1) only changes if older programs would misunderstand it.
- Messages contain the game's own IDs. Only the client knows Archipelago's IDs, from the ApWorld's `game_data.json`.
- Nothing needs to be confirmed. Everything is sent again after connecting, and both sides ignore what they already have.

## Identity

`{"seed": "123", "team": 0, "slot": 1}` identifies a player of a multiworld. Every save is linked to one. Items are only
granted and checks are only sent if the save and the room have the same identity.

## From the mod

| Type | Fields | Meaning |
|---|---|---|
| `hello` | `protocol`, `version` | First message, with the version of the mod. |
| `state` | `save`: null, or `identity`, `slot_name`, `granted`, `checks`, `goal` | The loaded save. Sent after connecting and whenever another save is loaded. Null if no Archipelago save is loaded. |
| `checks` | `identity`, `checks`, `goal` | New checks of the loaded save. `goal` is true once the goal is reached. |
| `sync` | | Asks for all items, because some are missing. |

Checks are texts:

- `mission:<contract ID>`: a story or flashpoint mission was won.
- `objective:<contract ID>:<title>`: a contract objective was completed. The title is the one in the mission's file. The
  client ignores formatting such as `<i>` in it.
- `argo:<upgrade ID>`: an Argo upgrade was bought.
- `flashpoint:<flashpoint ID>`: a flashpoint was finished by any route. The client sends all locations of its longest
  route for it. It also counts towards the goal.

Missions and objectives of a flashpoint's shorter routes have no locations. The client ignores them.

## From the client

| Type | Fields | Meaning |
|---|---|---|
| `hello` | `protocol` | First message. |
| `room` | `room`: null, or `identity`, `slot_name`, `slot_data` | The connected room. Null if there is none. All items are sent again afterwards. |
| `items` | `start`, `items` | Received items in the server's order. `start` is the position of the first one. |

An item has `kind`, `game_id`, `name`, `sender`, `starting` (whether the player started with it) and, depending on its
kind, `amount` or `ammo`. Unknown items have the kind `unknown`, because the positions have to stay correct.

## Saves

The mod keeps its data as JSON in the company statistic `Archipelago_SaveState`. It contains the identity, the slot data,
all received items, how many of them were granted, and all checks. Loading an older save therefore grants the missing items
again, and it also sends checks that were made while nothing was connected.
