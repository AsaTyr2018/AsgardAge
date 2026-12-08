"""Build a conservative 10.x catalog from a 1.2 catalog and both 10.x databases.

Usage: python generate.py OLD.json CLIENT.sqlite3 SERVER.sqlite3 OUTPUT.json
Names and IDs must match; bound, expiring, quest and non-tradeable items are excluded.
Prices are copper per listed stack, not a real-money currency.
"""
import json
import sqlite3
import sys
from pathlib import Path

if len(sys.argv) != 5:
    raise SystemExit(__doc__)
old_path, client_path, server_path, output_path = map(Path, sys.argv[1:])
old = json.loads(old_path.read_text(encoding='utf-8-sig'))['catalog']
client = sqlite3.connect(client_path.resolve().as_uri() + '?mode=ro', uri=True)
server = sqlite3.connect(server_path.resolve().as_uri() + '?mode=ro', uri=True)
names = dict(client.execute('select idx,en_us from localized_texts where tbl_name=? and tbl_column_name=?',
                            ('items', 'name')))
extras = [
    (8008, 'Raw Stone', 100, 10000), (8343, 'Stone Brick', 100, 4500),
    (8017, 'Log', 100, 10000), (8337, 'Lumber', 100, 45000),
    (8022, 'Iron Ore', 100, 10000), (8318, 'Iron Ingot', 100, 9000),
    (42446, 'Wrapped Farm Wagon', 1, 2000000),
    (46989, 'Wrapped Beanstalk House', 1, 10000000),
]
old = [dict(templateId=template, name=name, quantity=quantity, grade=0, buyout=buyout)
       for template, name, quantity, buyout in extras] + old

query = '''select bind_id,sellable,max_stack_size,auction_a_category_id,
                  exp_abs_lifetime,exp_online_lifetime,exp_date,loot_quest_id,gradable
           from items where id=?'''
result = []
seen = set()
for entry in old:
    template = entry['templateId']
    name = names.get(template)
    item = server.execute(query, (template,)).fetchone()
    if not name or name != entry['name'] or not item:
        continue
    bind, sellable, stack, category, absolute, online, end, quest, gradable = item
    quantity, grade, buyout = entry['quantity'], entry['grade'], entry['buyout']
    if (template, grade) in seen or bind not in (1, 3) or sellable not in ('t', 1) or not category:
        continue
    if absolute or online or end or quest or not 1 <= quantity <= stack or not 1 <= buyout <= 2147483647:
        continue
    if grade > 11 or (grade and gradable not in ('t', 1)):
        continue
    seen.add((template, grade))
    result.append(dict(templateId=template, name=name, quantity=quantity, grade=grade, buyout=buyout))

if not all(any(e['templateId'] == template for e in result) for template, _, _, _ in extras):
    raise SystemExit('A required baseline item did not pass validation; no file written')
# Keep construction materials stocked even when many different items share 2,000 slots.
materials = {template for template, _, _, _ in extras[:6]}
unique_count = len(result)
result.extend(dict(entry) for entry in list(result) if entry['templateId'] in materials for _ in range(7))
output_path.write_text(json.dumps({'targetCount': 2000, 'catalog': result}, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
print(f'Validated {unique_count} distinct entries; excluded {len(old) - unique_count}; {len(result)} weighted entries')
