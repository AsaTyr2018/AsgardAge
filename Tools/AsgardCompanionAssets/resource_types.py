"""Export resource metadata from the matching decrypted gameplay database (read only).

Usage: python resource_types.py database.sqlite3 english-names.json types.json
The names file uses keys such as doodad_almighties:name:1671. No game assets are bundled.
"""
import json
import sqlite3
import sys
from contextlib import closing
from pathlib import Path

# Reviewed exceptions with a use interaction but no gathering profession on the skill.
# Keep this small: quest/interaction groups also contain scenery and corpses.
REVIEWED = {
    14672: ("Plants", "Quest", "Quest-tagged herbs. Time and quest conditions are not monitored."),
    16304: ("Mining", "Special", "Produces Mysthrane Haradium Pack. Activity and phase requirements may apply."),
}
PROFESSIONS = {6: "Plants", 8: "Trees", 9: "Plants", 13: "Mining"}
SPECIAL_GROUPS = {11, 12, 15, 24, 25, 39, 40}


def classify(ident, group, professions, has_loot, has_use):
    if group in (2, 3, 4):
        return ({2: "Trees", 3: "Plants", 4: "Mining"}[group], "Standard", "")
    if ident in REVIEWED and group == {14672: 11, 16304: 24}[ident] and has_use:
        return REVIEWED[ident]
    if group not in SPECIAL_GROUPS or not has_use or not has_loot:
        return None
    categories = {PROFESSIONS[p] for p in professions if p in PROFESSIONS}
    if len(categories) != 1:
        return None  # Do not guess about ambiguous or non-gathering interactions.
    kind = "Quest" if group == 11 else "Standard" if group == 12 else "Special"
    note = ("Marked as quest content in the game data. Availability and prerequisites are not monitored."
            if kind == "Quest" else "Special gathering interaction. Activity and phase requirements may apply."
            if kind == "Special" else "")
    return ("Marine" if group == 40 else categories.pop(), kind, note)


def export(database, names_path):
    names = json.loads(Path(names_path).read_text(encoding="utf-8-sig"))
    with closing(sqlite3.connect(Path(database).resolve().as_uri() + "?mode=ro", uri=True)) as db:
        rows = db.execute("SELECT id, name, group_id FROM doodad_almighties ORDER BY id").fetchall()
        skills = dict(db.execute("SELECT id, actability_group_id FROM skills"))
        uses = dict(db.execute("SELECT id, skill_id FROM doodad_func_uses"))
        fake_uses = {r[0]: r[1:] for r in db.execute("SELECT id,skill_id,fake_skill_id FROM doodad_func_fake_uses")}
        facts = {}
        for ident, kind, actual, skill in db.execute("""SELECT g.doodad_almighty_id,f.actual_func_type,f.actual_func_id,f.func_skill_id
            FROM doodad_funcs f JOIN doodad_func_groups g ON g.id=f.doodad_func_group_id"""):
            fact = facts.setdefault(ident, {"professions": set(), "has_loot": False, "has_use": False})
            if kind in ("DoodadFuncLootItem", "DoodadFuncLootPack") and actual:
                fact["has_loot"] = True
            if kind not in ("DoodadFuncUse", "DoodadFuncFakeUse"):
                continue
            fact["has_use"] = True
            candidates = [skill, uses.get(actual)] if kind == "DoodadFuncUse" else [skill, *fake_uses.get(actual, ())]
            fact["professions"].update(skills.get(s) for s in candidates if s)
    result = []
    for ident, raw, group in rows:
        fact = facts.get(ident, {"professions": set(), "has_loot": False, "has_use": False})
        classified = classify(ident, group, **fact)
        if classified is None:
            continue
        category, kind, note = classified
        name = names.get(f"doodad_almighties:name:{ident}", raw or "")
        if not name or any("\u3400" <= c <= "\u9fff" or "\uac00" <= c <= "\ud7af" for c in name):
            name = f"{category} #{ident}"
        result.append(dict(Id=ident, Name=name, Category=category, Kind=kind, Note=note))
    return result


def map_worlds(database):
    """Native zone keys belonging to a separate cartographic world group.

    Continents inherit main_world. Garden is a map group within main_world's
    native level pack; neither rectangles nor item-template guesses identify it.
    """
    with closing(sqlite3.connect(Path(database).resolve().as_uri() + "?mode=ro", uri=True)) as db:
        worlds = {r[0]: r[1:] for r in db.execute(
            "SELECT id,name,map_target_id,map_target_type FROM world_groups")}
        result = {}
        for zone, group in db.execute("""SELECT z.zone_key,g.target_id FROM zones z
                JOIN zone_groups g ON g.id=z.group_id WHERE z.zone_key IS NOT NULL"""):
            seen = set()
            while group in worlds and group not in seen:
                seen.add(group)
                name, parent, kind = worlds[group]
                if name.endswith("_world"):
                    if name != "main_world":
                        previous = result.setdefault(str(zone), name)
                        if previous != name:
                            raise ValueError(f"Conflicting map groups for zone key {zone}")
                    break
                if kind != "WorldGroup":
                    break
                group = parent
        return result


if __name__ == "__main__":
    types = export(*sys.argv[1:3])
    Path(sys.argv[3]).write_text(json.dumps({"Types": types, "MapWorldsByZoneKey": map_worlds(sys.argv[1])}, ensure_ascii=False), encoding="utf-8")
    print(f"Exported {len(types)} resource types.")
