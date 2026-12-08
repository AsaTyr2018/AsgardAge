"""Generate bounded map metadata from the matching client's compact database.

prepare_maps.py compact.sqlite3 manifest.json [extracted-texture-directory]
The optional final stage converts locally extracted DDS assets to PNG and drops
missing images from the manifest. No game assets are committed to the repository.
"""
import json,sqlite3,sys
from pathlib import Path
db=sqlite3.connect(Path(sys.argv[1]).resolve().as_uri()+'?mode=ro',uri=True);db.row_factory=sqlite3.Row
names={(r['tbl_name'],r['idx']):r['en_us'] for r in db.execute("select tbl_name,idx,en_us from localized_texts where tbl_column_name in ('name','display_text') and tbl_name in ('world_groups','zone_groups','sub_zones') and en_us != ''")}
def name(table,key,fallback):return names.get((table,key),fallback)
groups={r['id']:dict(r) for r in db.execute('select * from zone_groups')}
worlds={r['id']:dict(r) for r in db.execute('select * from world_groups')}
subs={r['id']:dict(r) for r in db.execute('select * from sub_zones')}
maps=[]
public_groups={r[0] for r in db.execute("select distinct group_id from zones where closed='f' and group_id>0")}
for r in db.execute('select * from map_resources order by id'):
 kind=r['map_target_type'];key=r['map_target_id']
 if not r['folder_name']:continue
 table,source,prefix={'WorldGroup':('world_groups',worlds,'w'),'ZoneGroup':('zone_groups',groups,'z'),'SubZone':('sub_zones',subs,'s')}[kind]
 bounds=source.get(key)
 if not bounds or bounds['w']<=0 or bounds['h']<=0:continue
 group=groups.get(bounds.get('linked_zone_group_id',key),{})
 wg=bounds.get('target_id',group.get('target_id',2)) if kind!='WorldGroup' else key
 # Public overworlds and the public Mirage shopping world, excluding private dungeons.
 group_id=bounds.get('linked_zone_group_id',key)
 if kind!='WorldGroup' and (r['folder_name'].startswith('instance_') or group_id not in public_groups and group_id!=49):continue
 world='arche_mall_world' if kind=='ZoneGroup' and key==49 or kind=='SubZone' and bounds.get('linked_zone_group_id')==49 else 'garden_world' if wg==7 else 'main_world'
 parent='' if prefix=='w' and key==2 else 'w2' if prefix=='w' else ('w'+str(wg) if prefix=='z' else 'z'+str(bounds['linked_zone_group_id']))
 maps.append(dict(Key=prefix+str(key),Name=name(table,key,r['folder_name'].replace('_',' ').title()),World=world,Parent=parent,
                  X=bounds['x'],Y=bounds['y'],Width=bounds['w'],Height=bounds['h'],Folder=r['folder_name']))
keys={m['Key'] for m in maps}
for m in maps:
 if m['Key']=='w2':m['Name']='Erenor'
 if m['Parent'] and m['Parent'] not in keys:m['Parent']='w2' if m['World']=='main_world' else ''
out=Path(sys.argv[2])
if len(sys.argv)>3:
 from PIL import Image
 root=Path(sys.argv[3]);kept=[]
 for m in maps:
  path=root/(m['Key']+'.dds')
  if not path.exists():continue
  with Image.open(path) as image:
   image.convert('RGB').save(root/(m['Key']+'.png'),optimize=True)
   m['ImageWidth'],m['ImageHeight']=image.size
  path.unlink();m.pop('Folder');kept.append(m)
 maps=kept
out.write_text(json.dumps(dict(Maps=maps,TransferIds=[r[0] for r in db.execute('select id from transfers')]),ensure_ascii=False,indent=2),encoding='utf-8')
print('Map metadata:',len(maps),'maps')
