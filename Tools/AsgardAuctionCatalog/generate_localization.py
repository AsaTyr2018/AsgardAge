"""Export English server display names from the supplied client database.

Usage: python generate_localization.py CLIENT.sqlite3 OUTPUT.json
Output is a deployment asset for Data/Localization/en_us.json.
"""
import json
import sqlite3
import sys
from pathlib import Path

if len(sys.argv) != 3:
    raise SystemExit(__doc__)
source, target = map(Path, sys.argv[1:])
db = sqlite3.connect(source.resolve().as_uri() + '?mode=ro', uri=True)
tables = {'npcs', 'items', 'doodad_almighties', 'npc_nicknames', 'slaves'}
entries = {f'{table}:{column}:{idx}': value for table, column, idx, value in db.execute(
    "SELECT tbl_name,tbl_column_name,idx,en_us FROM localized_texts WHERE tbl_column_name='name' AND length(trim(en_us))>0")
    if table in tables}
target.write_text(json.dumps(entries, ensure_ascii=False), encoding='utf-8')
print(f'Exported {len(entries)} English display names')
