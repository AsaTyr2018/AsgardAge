"""Export resource metadata from the matching decrypted gameplay database (read only).

Usage: python resource_types.py database.sqlite3 english-names.json types.json
The names file uses keys such as doodad_almighties:name:1671. No game assets are bundled.
"""
import json
import sqlite3
import sys
from pathlib import Path


def export(database, names_path):
    names = json.loads(Path(names_path).read_text(encoding="utf-8-sig"))
    with sqlite3.connect(Path(database).resolve().as_uri() + "?mode=ro", uri=True) as db:
        rows = db.execute("SELECT id, name, group_id FROM doodad_almighties WHERE group_id IN (2,3,4) ORDER BY id").fetchall()
    categories = {2: "Trees", 3: "Plants", 4: "Mining"}
    result = []
    for ident, raw, group in rows:
        name = names.get(f"doodad_almighties:name:{ident}", raw or "")
        if not name or any("\u3400" <= c <= "\u9fff" or "\uac00" <= c <= "\ud7af" for c in name):
            name = f"{categories[group]} #{ident}"
        result.append(dict(Id=ident, Name=name, Category=categories[group]))
    return result


if __name__ == "__main__":
    types = export(*sys.argv[1:3])
    Path(sys.argv[3]).write_text(json.dumps({"Types": types}, ensure_ascii=False), encoding="utf-8")
    print(f"Exported {len(types)} resource types.")
