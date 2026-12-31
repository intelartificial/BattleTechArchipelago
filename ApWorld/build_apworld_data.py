"""
Converts the CSV files in BattleTechArchipelago/data into worlds/battletech/data/game_data.json.

Run this again whenever the CSV files change:
    python build_apworld_data.py [csv folder] [output json]

IDs already present in the output file are kept, so existing item and location IDs never change.
"""
import csv
import json
import re
import sys
from collections import defaultdict
from collections.abc import Iterable
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CSV_DIR = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "data"
OUTPUT = (
    Path(sys.argv[2]) if len(sys.argv) > 2
    else ROOT.parent / "BattleTechApWorld" / "worlds" / "battletech" / "data" / "game_data.json"
)

# First ID of every kind of item and location.
ITEM_ID_BASE = {
    "campaign": 1000, "flashpoint": 2000, "weapon": 3000, "gear": 4000, "ammo": 5000,
    "mech": 6000, "pilot": 7000, "argo": 8000, "cash": 9000, "loot_box": 9500,
}
LOCATION_ID_BASE = {"campaign": 10000, "flashpoint": 20000, "argo": 30000}

CASH = {"Small C-Bill Payment": 100_000, "C-Bill Payment": 250_000, "Large C-Bill Payment": 500_000}

# Generic boxes of the "reward" category. Boxes that hold one fixed 'Mech or nothing are left out.
LOOT_BOXES = {
    "itemCollection_loot_careerReward_1": "Green Career Reward",
    "itemCollection_loot_careerReward_2": "Regular Career Reward",
    "itemCollection_loot_careerReward_3": "Veteran Career Reward",
    "itemCollection_loot_careerReward_4": "Elite Career Reward",
    "itemCollection_loot_careerReward_5": "Legendary Career Reward",
    "itemCollection_loot_careerReward_6": "Kerensky Career Reward",
    "itemCollection_loot_Item_uncommon": "Uncommon Item",
    "itemCollection_loot_Item_rare": "Rare Item",
    "itemCollection_loot_ItemDouble_rare": "Two Rare Items",
    "itemCollection_loot_Upgrade_uncommon": "Uncommon 'Mech Upgrade",
    "itemCollection_loot_Upgrade_rare": "Rare 'Mech Upgrade",
    "itemCollection_loot_Weapon_uncommon": "Uncommon Weapon",
    "itemCollection_loot_Weapon_rare": "Rare Weapon",
    "itemCollection_loot_FP_generic_uncommon_double": "Uncommon Flashpoint Reward",
    "itemCollection_loot_FP_generic_rare": "Rare Flashpoint Reward",
    "itemCollection_loot_FP_generic_rare_double": "Double Rare Flashpoint Reward",
    "itemCollection_loot_FP_generic_SLDF": "LosTech Flashpoint Reward",
    "itemCollection_loot_FP_generic_SLDF_double": "Double LosTech Flashpoint Reward",
}

# Weapon subtypes that share the ammunition of another weapon family.
AMMO_BY_SUBTYPE = {
    "AC2": ["AC2"], "AC5": ["AC5"], "AC10": ["AC10"], "AC20": ["AC20"],
    "UAC2": ["AC2"], "UAC5": ["AC5"], "UAC10": ["AC10"], "UAC20": ["AC20"],
    "LB2X": ["LB2X"], "LB5X": ["LB5X"], "LB10X": ["LB10X"], "LB20X": ["LB20X"],
    "Gauss": ["GAUSS"], "MachineGun": ["MG", "MG_Half"], "Narc": ["Narc"],
    "LRM5": ["LRM"], "LRM10": ["LRM"], "LRM15": ["LRM"], "LRM20": ["LRM"],
    "SRM2": ["SRM"], "SRM4": ["SRM"], "SRM6": ["SRM"],
}
AMMO_PREFIX = "Ammo_AmmunitionBox_Generic_"


def read(name: str) -> list[dict[str, str]]:
    with open(CSV_DIR / f"{name}.csv", encoding="utf-8-sig", newline="") as file:
        return list(csv.DictReader(file))


def weapon_name(row: dict[str, str]) -> str:
    name = re.sub(r"(?<=\+) (?=\+)", "", row["name"])
    name = re.sub(r"\b([SML]) (Laser|Pulse)", lambda m: f"{dict(S='Small', M='Medium', L='Large')[m[1]]} {m[2]}", name)
    if row["id"].endswith("-STOCK"):
        return name
    if "+" not in name:  # the Gauss Rifle variants all share one name and manufacturer
        return f"{name} ({row['id'].rsplit('-', 1)[1]})"
    return f"{name} ({row['manufacturer']})"


def longest_path(steps: list[dict[str, str]], objectives: dict[str, list[str]]) -> list[dict[str, str]]:
    """Pick the path with the most missions, then the most objectives, then the first branch."""
    common = [m for m in steps if not m["branch"]]
    branches: dict[str, list[dict[str, str]]] = defaultdict(list)
    for mission in steps:
        if mission["branch"]:
            branches[mission["branch"]].append(mission)
    # A branch that only starts after the others have ended continues them, it is not an alternative.
    for name in sorted(branches):
        others = [int(m["step"]) for other, ms in branches.items() if other != name for m in ms]
        if others and min(int(m["step"]) for m in branches[name]) > max(others):
            common += branches.pop(name)
    paths = [common + branches[name] for name in sorted(branches)] or [common]
    best = max(paths, key=lambda path: (len(path), sum(len(objectives[m["contract_id"]]) for m in path)))
    return sorted(best, key=lambda m: int(m["step"]))


def clean_mission_name(name: str) -> str:
    return name.title() if name.isupper() else name


def main() -> None:
    old = json.loads(OUTPUT.read_text(encoding="utf-8")) if OUTPUT.exists() else {"items": [], "locations": []}
    known_ids = {
        table: {(e["kind"], e["game_id"], e.get("objective")): e["id"] for e in old[table]}
        for table in ("items", "locations")
    }

    def assign_ids(table: str, entries: list[dict], bases: dict[str, int]) -> None:
        used = set(known_ids[table].values())
        for entry in entries:
            key = (entry["kind"], entry["game_id"], entry.get("objective"))
            new_id = known_ids[table].get(key)
            if new_id is None:
                new_id = bases[entry["kind"]]
                while new_id in used:
                    new_id += 1
                used.add(new_id)
            entry["id"] = new_id

    def check_unique(entries: Iterable[dict], field: str) -> None:
        seen: set = set()
        for entry in entries:
            if entry[field] in seen:
                raise ValueError(f"Duplicate {field}: {entry[field]}")
            seen.add(entry[field])

    objectives: dict[str, list[str]] = defaultdict(list)
    for row in read("mission_objectives"):
        title = row["title"].strip().rstrip(".")
        if row["level"] == "contract" and title not in objectives[row["contract_id"]]:
            objectives[row["contract_id"]].append(title)

    missions = read("missions")
    items: list[dict] = []
    locations: list[dict] = []

    def add_mission(mission: dict[str, str], kind: str, label: str, parent: str) -> None:
        contract = mission["contract_id"]
        locations.append({"kind": kind, "game_id": contract, "parent": parent, "name": f"{label} - Mission Complete"})
        for title in objectives[contract]:
            locations.append({
                "kind": kind, "game_id": contract, "objective": title, "parent": parent, "name": f"{label} - {title}",
            })

    campaign = []
    for mission in sorted((m for m in missions if m["type"] == "campaign"), key=lambda m: int(m["order"])):
        name = f"Campaign Mission: {clean_mission_name(mission['mission_name'])}"
        campaign.append(name)
        items.append({"kind": "campaign", "game_id": mission["contract_id"], "name": name})
        label = f"Campaign {int(mission['order']):02}: {clean_mission_name(mission['mission_name'])}"
        add_mission(mission, "campaign", label, name)

    flashpoints = []
    for row in read("flashpoints"):
        name = f"Flashpoint: {row['name']}"
        steps = [m for m in missions if m["storyline_id"] == row["id"]]
        path = longest_path(steps, objectives)
        items.append({"kind": "flashpoint", "game_id": row["id"], "name": name})
        flashpoints.append({
            "name": name, "game_id": row["id"], "heavy_metal": row["source"] == "Heavy Metal",
            "difficulty": int(row["difficulty"]),
            "path": [m["contract_id"] for m in path],
        })
        for mission in path:
            add_mission(mission, "flashpoint", mission["mission_name"], name)

    for row in read("equipment"):
        entry = {"game_id": row["id"]}
        if row["component_type"] == "AmmunitionBox":
            if row["category"] == "internal":
                continue
            half = " (Half Ton)" if row["id"].endswith("_Half") else ""
            items.append({"kind": "ammo", **entry, "name": row["name"] + half})
        elif row["category"] in ("standard", "lostech"):
            if row["component_type"] == "Weapon":
                ammo = [AMMO_PREFIX + a for a in AMMO_BY_SUBTYPE.get(row["weapon_subtype"], [])]
                items.append({"kind": "weapon", **entry, "name": weapon_name(row), **({"ammo": ammo} if ammo else {})})
            else:
                items.append({"kind": "gear", **entry, "name": row["name"]})

    for row in read("mechs"):
        if row["category"] in ("standard", "special"):
            items.append({
                "kind": "mech", "game_id": row["id"], "name": f"'Mech: {row['ui_name']}",
                "weight_class": row["weight_class"].title(), "special": row["category"] == "special",
            })
    for row in read("pilots"):
        if row["category"] in ("ronin", "starter", "backer_ronin") and row["is_ronin"] == "true":
            items.append({
                "kind": "pilot", "game_id": row["id"], "name": f"Pilot: {row['callsign']}",
                "starter": row["category"] == "starter",
            })
    for row in read("argo_upgrades"):
        if int(row["purchase_cost"]) > 0:
            items.append({"kind": "argo", "game_id": row["id"], "name": f"Argo Upgrade: {row['name']}"})
            locations.append({"kind": "argo", "game_id": row["id"], "name": f"Argo: Buy {row['name']}"})

    items += [{"kind": "cash", "game_id": n, "name": n, "amount": amount} for n, amount in CASH.items()]
    box_ids = {row["id"] for row in read("loot_boxes")}
    if missing := LOOT_BOXES.keys() - box_ids:
        raise ValueError(f"Unknown loot boxes: {missing}")
    items += [{"kind": "loot_box", "game_id": i, "name": f"Loot Box: {name}"} for i, name in LOOT_BOXES.items()]

    ammo_ids = {i["game_id"] for i in items if i["kind"] == "ammo"}
    for item in items:
        if unknown := set(item.get("ammo", [])) - ammo_ids:
            raise ValueError(f"{item['name']} uses unknown ammo {unknown}")

    assign_ids("items", items, ITEM_ID_BASE)
    assign_ids("locations", locations, LOCATION_ID_BASE)
    for table in (items, locations):
        check_unique(table, "name")
        check_unique(table, "id")

    # One entry per line keeps diffs readable.
    sections = {"campaign": campaign, "flashpoints": flashpoints, "items": items, "locations": locations}
    body = ",\n".join(
        f'"{key}": [\n' + ",\n".join(json.dumps(e, ensure_ascii=False) for e in entries) + "\n]"
        for key, entries in sections.items()
    )
    OUTPUT.write_text("{\n" + body + "\n}\n", encoding="utf-8", newline="\n")
    counts: dict[str, int] = defaultdict(int)
    for item in items:
        counts[item["kind"]] += 1
    print(f"{len(items)} items {dict(counts)}, {len(locations)} locations -> {OUTPUT}")


if __name__ == "__main__":
    main()
