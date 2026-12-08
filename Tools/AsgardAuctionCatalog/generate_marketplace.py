"""Make a candidate loyalty-only 10.x catalog from the 1.2 seed.

Usage: python generate_marketplace.py OLD.sql OLD.sqlite3 CLIENT.sqlite3 SERVER.sqlite3 OUTPUT.sql
For review and isolated testing only. Never import over an existing catalog.
"""
import re
import sqlite3
import sys
from pathlib import Path

if len(sys.argv) != 6:
    raise SystemExit(__doc__)
seed, old_path, client_path, server_path, output_path = map(Path, sys.argv[1:])
memory = sqlite3.connect(':memory:')
memory.row_factory = sqlite3.Row
source = seed.read_text(encoding='utf-8-sig')
for table in ('ics_shop_items', 'ics_skus', 'ics_menu'):
    match = re.search(r'INSERT INTO `'+table+r'`\s*\(([^)]*)\)\s*VALUES\s*(.*?);', source, re.S)
    if not match:
        raise ValueError(f'Missing {table}')
    cols = [c.strip().strip('`') for c in match.group(1).split(',')]
    quoted = ','.join('"'+c+'"' for c in cols)
    memory.execute(f'CREATE TABLE {table} ({quoted})')
    memory.executescript(f'INSERT INTO {table} ({quoted}) VALUES {match.group(2)};')

def open_ro(path):
    return sqlite3.connect(path.resolve().as_uri() + '?mode=ro', uri=True)

def names(db):
    return dict(db.execute('select idx,en_us from localized_texts where tbl_name=? and tbl_column_name=?', ('items', 'name')))

old_names, new_names = names(open_ro(old_path)), names(open_ro(client_path))
valid = dict(open_ro(server_path).execute('select id,max_stack_size from items'))
def valid_item(item_id, count):
    return (item_id in valid and 0 < count <= valid[item_id] and old_names.get(item_id)
            and old_names[item_id] == new_names.get(item_id))

skus = []
for r in memory.execute('select * from ics_skus'):
    row = dict(r)
    if (row['currency'] != 2 or row['price'] <= 0 or row['discount_price'] or
            not valid_item(row['item_id'], row['item_count'])):
        continue
    if row['bonus_item_id'] and not valid_item(row['bonus_item_id'], row['bonus_item_count']):
        continue
    skus.append(row)
groups = {r['shop_id'] for r in skus}
for group in groups:
    variants = sorted((r for r in skus if r['shop_id'] == group), key=lambda r: r['position'])
    preferred = next((r for r in variants if r['is_default']), variants[0])
    for row in variants:
        row['is_default'] = int(row is preferred)
items = [dict(r) for r in memory.execute('select * from ics_shop_items') if r['shop_id'] in groups]
for row in items:
    if row['display_item_id'] and not valid_item(row['display_item_id'], 1):
        row['display_item_id'] = 0
menus = [dict(r) for r in memory.execute('select * from ics_menu') if r['shop_id'] in groups]

def value(v):
    if v is None:
        return 'NULL'
    if isinstance(v, (int, float)):
        return str(v)
    return "'" + str(v).replace('\\', '\\\\').replace("'", "''") + "'"

def insert(table, rows):
    if not rows:
        raise ValueError('Refusing to generate an empty catalog')
    cols = list(rows[0])
    return ('INSERT INTO `'+table+'` ('+', '.join('`'+c+'`' for c in cols)+') VALUES\n' +
            ',\n'.join('('+', '.join(value(r[c]) for c in cols)+')' for r in rows)+';\n')

output_path.write_text('-- Candidate: import only after backup, empty-table verification and isolated tests.\n'
                       '-- All prices are Loyalty Tokens.\nSTART TRANSACTION;\n' +
                       insert('ics_shop_items', items) + insert('ics_skus', skus) + insert('ics_menu', menus) +
                       'COMMIT;\n', encoding='utf-8')
print(f'{len(items)} products, {len(skus)} loyalty variants and {len(menus)} menu entries')
