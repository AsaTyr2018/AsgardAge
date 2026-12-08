"""Prepare display/access flags for real main-world gameplay zones; no player DB involved.

Usage: open_world_zones.py <current-client.sqlite3> <server.sqlite3> <main-zone-catalog.json> <new-output-dir>
The catalog is exported from the matching client's main_world/world.xml. Server zone
groups distinguish gameplay from placeholders; lock volumes remain closed.
"""
import hashlib,json,sqlite3,sys
from pathlib import Path
source,server,catalog,dest=map(Path,sys.argv[1:])
definitions=json.loads(catalog.read_text(encoding='utf-8-sig'))
with sqlite3.connect(server.resolve().as_uri()+'?mode=ro',uri=True) as db:
    grouped={row[0] for row in db.execute('SELECT zone_key FROM zones WHERE group_id IS NOT NULL AND group_id > 0')}
ids=sorted({x['Id'] for x in definitions if x['Id'] in grouped and not x['Name'].lower().startswith('lock_')})
if not ids:raise SystemExit('No matching gameplay zones')
dest.mkdir(parents=True,exist_ok=False)
original_hash=hashlib.sha256(source.read_bytes()).hexdigest()
output=dest/'compact.sqlite3'
with sqlite3.connect(source.resolve().as_uri()+'?mode=ro',uri=True) as src,sqlite3.connect(output) as dst:
    src.backup(dst)
    placeholders=','.join('?'*len(ids))
    before=list(dst.execute(f'SELECT zone_key,closed,closed_to_foreigner FROM zones WHERE zone_key IN ({placeholders})',ids))
    if {r[0] for r in before}!=set(ids):raise SystemExit('Client/server zone key mismatch')
    dst.execute(f"UPDATE zones SET closed='f',closed_to_foreigner='f' WHERE zone_key IN ({placeholders})",ids)
    dst.commit()
    if dst.execute('PRAGMA integrity_check').fetchone()[0]!='ok':raise SystemExit('SQLite integrity check failed')
(dest/'original-zone-flags.json').write_text(json.dumps(before),encoding='utf-8')
(dest/'opened-zone-ids.json').write_text(json.dumps(ids),encoding='utf-8')
manifest=[dict(Entry='game/db/compact.sqlite3',OriginalSha256=original_hash,
               PatchedSha256=hashlib.sha256(output.read_bytes()).hexdigest(),File='compact.sqlite3')]
(dest/'manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
print(f'Prepared access/display flags for {len(ids)} gameplay zones; placeholders and lock volumes unchanged.')
