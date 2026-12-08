"""Build a read-only English item/recipe journal from matching server and client catalogs.

No player database is read or changed. Generated JSON/textures stay outside Git.
"""
import argparse
import hashlib
import json
import re
import sqlite3
from collections import defaultdict
from pathlib import Path


def build(server, client, output):
    db = sqlite3.connect(f"file:{Path(server).resolve().as_posix()}?mode=ro", uri=True)
    db.row_factory = sqlite3.Row
    lang = sqlite3.connect(f"file:{Path(client).resolve().as_posix()}?mode=ro", uri=True)
    translations = {(t, c, i): v for t, c, i, v in lang.execute(
        "SELECT tbl_name,tbl_column_name,idx,en_us FROM localized_texts WHERE en_us IS NOT NULL AND en_us<>''")}
    german = {(t,c,i):v for t,c,i,v in lang.execute(
        "SELECT tbl_name,tbl_column_name,idx,de FROM localized_texts WHERE de IS NOT NULL AND de<>''")}

    def english(value):
        return bool(value and not re.search(r"[\u3000-\u9fff\uac00-\ud7af]", value))

    def text(table, column, ident, fallback=""):
        value = translations.get((table, column, ident), "") or fallback
        if not english(value):
            return ""
        value = re.sub(r"\|c[0-9a-fA-F]{8}|\|r", "", value)
        return value.replace("\\n", "\n").strip()

    client_items = dict(lang.execute("SELECT id,icon_id FROM items"))
    icons = dict(lang.execute("SELECT id,filename FROM icons"))
    technical = re.compile(r"(?:^|[\s(\[])(?:test|unused|attr_test|debug|dummy|deprecated|테스트|미사용)(?:[\s)_\]:]|$)", re.I)
    categories = {1: "Weapons", 2: "Armor", 3: "Armor", 24: "Accessories", 8: "Ships & vehicles",
                  20: "Ships & vehicles", 11: "Mounts & pets", 30: "Mounts & pets", 5: "Housing & decor",
                  6: "Housing & decor", 13: "Materials", 33: "Materials", 12: "Designs", 7: "Tools",
                  15: "Enhancements", 21: "Enhancements", 22: "Trade packs"}
    bindings = {1: "Unbound", 2: "Bind on pickup", 3: "Bind on equip", 4: "Bind on unpack", 5: "Bind on pickup (pack)", 6: "Bind on auction win"}
    native_categories = {r["id"]: r["name"] for r in db.execute("SELECT id,name FROM item_categories")}
    descriptions, items, icon_manifest = {}, {}, {}
    de_names,de_descriptions,de_recipes,de_texts={},{},{},{}
    def de_text(table,column,ident):
        value=german.get((table,column,ident),"")
        return re.sub(r"\|c[0-9a-fA-F]{8}|\|r", "", value).replace("\\n","\n").strip() if english(value) else ""
    for row in db.execute("SELECT * FROM items"):
        ident = row["id"]
        name = text("items", "name", ident, row["name"])
        internal = not name or bool(technical.search(name) or technical.search(row["name"] or "") or
            technical.search(native_categories.get(row["category_id"], ""))) or name.lower() in ("non target", "none", "not used")
        name = name or f"Item #{ident} (English name unavailable)"
        icon = client_items.get(ident) or row["icon_id"] or 0
        if icon in icons:
            filename = icons[icon].replace("\\", "/")
            if not filename.startswith("game/"):
                filename = "game/ui/icon/" + filename
            if filename.startswith('game/ui/icon/') and filename.lower().endswith('.dds'):
                icon_manifest[str(icon)] = filename
        items[ident] = dict(Id=ident, Name=name, Level=row["level"] or 0,
            RequiredLevel=row["level_requirement"] or 0, Category=categories.get(row["impl_id"],
                {6:"Consumables",7:"Materials",4:"Instruments",5:"Armor",8:"Ships & vehicles"}.get(row["auction_a_category_id"],"Other")),
            StackSize=row["max_stack_size"] or 1, Binding=bindings.get(row["bind_id"], f"Binding {row['bind_id']}"),
            Sellable=row["sellable"] == "t", Gradable=row["gradable"] == "t", IconId=icon,
            RecipeCount=0, Internal=internal)
        description = text("items", "description", ident)
        if description:
            descriptions[str(ident)] = description
        localized_name=de_text("items","name",ident);localized_description=de_text("items","description",ident)
        if localized_name:de_names[str(ident)]=localized_name
        if localized_description:de_descriptions[str(ident)]=localized_description
    materials, products = defaultdict(list), defaultdict(list)
    for r in db.execute("SELECT * FROM craft_materials ORDER BY id"):
        materials[r["craft_id"]].append(dict(ItemId=r["item_id"], Amount=r["amount"], Rate=100, Grade=0))
    for r in db.execute("SELECT * FROM craft_products ORDER BY id"):
        products[r["craft_id"]].append(dict(ItemId=r["item_id"], Amount=r["amount"], Rate=r["rate"], Grade=r["item_grade_id"] if r["use_grade"] == "t" else 0))
    skills = {r["id"]: r for r in db.execute("SELECT id,actability_group_id,consume_lp FROM skills")}
    professions = {r["id"]: text("actability_groups", "name", r["id"], r["name"]) for r in db.execute("SELECT id,name FROM actability_groups")}
    doodads = {r["id"]: text("doodad_almighties", "name", r["id"], r["name"]) for r in db.execute("SELECT id,name FROM doodad_almighties")}
    interactions = dict(db.execute("SELECT id,name FROM enum_world_interactions"))
    recipes = []
    for r in db.execute("SELECT * FROM crafts ORDER BY id"):
        ident = r["id"]
        if r["enable"] != "t" or not products[ident]:
            continue
        if any(p["ItemId"] not in items or p["Amount"] <= 0 for p in products[ident] + materials[ident]):
            continue
        skill = skills.get(r["skill_id"])
        group = skill["actability_group_id"] if skill else 0
        workbench = doodads.get(r["req_doodad_id"], "") if r["req_doodad_id"] else ""
        if not workbench:
            workbench = f"Workbench #{r['req_doodad_id']}" if r["req_doodad_id"] else "Interaction: " + interactions.get(r["wi_id"], "crafting").replace("_", " ").capitalize()
        recipe = dict(Id=ident, Name=text("crafts", "title", ident) or items[products[ident][0]["ItemId"]]["Name"],
            Profession=professions.get(group) or (f"Profession #{group}" if group else "General crafting"),
            Proficiency=r["actability_limit"] or 0, Workbench=workbench, Labor=(skill["consume_lp"] or 0) if skill else 0,
            CastMilliseconds=r["cast_delay"] or 0, RecommendedLevel=r["recommend_level"] or 0,
            Materials=materials[ident], Products=products[ident],
            Note="Additional product-pack data is unresolved in this catalog." if r["products_pack_id"] else "")
        recipes.append(recipe)
        localized_title=de_text("crafts","title",ident) or de_names.get(str(products[ident][0]["ItemId"]),"")
        if localized_title:de_recipes[str(ident)]=localized_title
        for table,field,key,original in [("actability_groups","name",group,recipe['Profession']),
            ("doodad_almighties","name",r['req_doodad_id'],recipe['Workbench'])]:
            localized=de_text(table,field,key)
            if localized:de_texts[original]=localized
        for itemid in {p["ItemId"] for p in products[ident]}:
            items[itemid]["RecipeCount"] += 1
    output = Path(output)
    output.mkdir(parents=True, exist_ok=True)
    catalog = dict(Items=list(items.values()), Descriptions=descriptions, Recipes=recipes,
        Source="ArcheAge 10.0.2.13 server gameplay catalog + matching client English/German text and icon IDs",
        Languages={"de":dict(Names=de_names,Descriptions=de_descriptions,Recipes=de_recipes,Texts=de_texts)})
    (output / "items.json").write_text(json.dumps(catalog, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    (output / "icons-manifest.json").write_text(json.dumps(icon_manifest), encoding="utf-8")
    report = dict(items=len(items), playerItems=sum(not x["Internal"] for x in items.values()), recipes=len(recipes),
        craftableItems=sum(x["RecipeCount"] > 0 for x in items.values()), icons=len(icon_manifest),
        germanNames=len(de_names),germanDescriptions=len(de_descriptions),
        serverSha256=hashlib.file_digest(open(server, "rb"), "sha256").hexdigest())
    (output / "source.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report))


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("server"); p.add_argument("client"); p.add_argument("output")
    a = p.parse_args(); build(a.server, a.client, a.output)
