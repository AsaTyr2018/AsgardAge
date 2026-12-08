"""Produce a reviewed 10.x catalog correction from a read-only live SKU export.

Usage: curate_marketplace.py compact.sqlite3 live-audit.tsv output.sql audit.json
Only shop metadata, SKU grouping/order and menu categories are changed. Player
inventories, purchase audits and currency balances are never rewritten.
"""
import json,sqlite3,sys
from collections import defaultdict
from pathlib import Path
c=sqlite3.connect(Path(sys.argv[1]).resolve().as_uri()+'?mode=ro',uri=True)
names={r[0]:r[1] for r in c.execute("select idx,en_us from localized_texts where tbl_name='items' and tbl_column_name='name'")}
items={r[0]:r[1] for r in c.execute('select id,impl_id from items')}
groups=defaultdict(list)
for line in Path(sys.argv[2]).read_text(encoding='utf-8-sig').splitlines():
 row=line.split('\t')
 if row[0]!='SKU':continue
 shop,sku,pos,item,count,currency,price,discount,display=map(int,row[1:10])
 assert currency==2 and price>0 and item in items and names.get(item),(shop,sku,item)
 groups[shop].append(dict(sku=sku,pos=pos,item=item,count=count))
def category(item):
 name=names[item].lower();impl=items[item]
 if impl in (2,3):return (5,2) if 'crest' in name else (5,1)
 if impl==14:return 5,4
 if impl==30:return 3,3
 if impl==11:return 3,2
 if impl==28:return 3,5
 if impl in (5,):return 4,4
 if impl in (6,18):return (4,2) if any(w in name for w in ('crest','canvas','frame')) else (4,1)
 if impl==9 or any(w in name for w in ('seed','sapling','flowerbed')):return 4,3
 if impl==8 or impl==20:
  return (3,6) if any(w in name for w in ('wagon','cart','hauler','freighter','roadster','coupe','c200')) else (3,4)
 if 'glider' in name or 'magithopter' in name:return 3,1
 if 'tax cert' in name:return 4,4
 if 'upgrade ticket' in name:return 3,6
 if 'boost scroll' in name or 'tonic' in name:return 3,7
 if 'bear certificate' in name:return 3,2
 if 'restoration' in name or 'sunpoint' in name or 'moonpoint' in name:return 2,1
 if 'crest brainstorm' in name:return 5,2
 if impl==12:return 4,4
 if impl in (15,21,29,33) or 'expansion' in name:return 2,1
 return 2,2
def quote(s):return "'"+s.replace('\\','\\\\').replace("'","''")+"'"
sql=['-- Asgard 10.x canonical products; all prices remain Loyalty.','START TRANSACTION;']
audit=[];position=defaultdict(int)
sql.append('DELETE FROM ics_menu WHERE shop_id BETWEEN 2000000 AND 2200000;')
for shop,skus in sorted(groups.items()):
 byitem=defaultdict(list)
 for s in sorted(skus,key=lambda s:(s['pos'],s['sku'])):byitem[s['item']].append(s)
 for groupindex,(item,variants) in enumerate(byitem.items()):
  canonical=shop if groupindex==0 else 2100000+variants[0]['sku']%100000
  if canonical!=shop:
   sql.append(f'INSERT INTO ics_shop_items (shop_id,display_item_id,name,limited_type,limited_stock_max,level_min,level_max,buy_restrict_type,buy_restrict_id,is_sale,is_hidden,sale_start,sale_end,shop_buttons,remaining) SELECT {canonical},{item},{quote(names[item])},limited_type,limited_stock_max,level_min,level_max,buy_restrict_type,buy_restrict_id,is_sale,is_hidden,sale_start,sale_end,shop_buttons,remaining FROM ics_shop_items WHERE shop_id={shop} ON DUPLICATE KEY UPDATE display_item_id=VALUES(display_item_id),name=VALUES(name);')
  sql.append(f'UPDATE ics_shop_items SET display_item_id={item},name={quote(names[item])} WHERE shop_id={canonical};')
  for index,variant in enumerate(variants):
   sql.append(f"UPDATE ics_skus SET shop_id={canonical},position={index},is_default={int(index==0)} WHERE sku={variant['sku']} AND item_id={item};")
  main,sub=category(item);pos=position[main,sub];position[main,sub]+=1
  sql.append(f'INSERT INTO ics_menu (id,main_tab,sub_tab,tab_pos,shop_id) VALUES ({100000000+canonical},{main},{sub},{pos},{canonical});')
  audit.append(dict(shop=canonical,item=item,name=names[item],main=main,sub=sub,variants=variants))
sql+=['COMMIT;','SELECT \'catalog\',COUNT(*) FROM ics_shop_items;','SELECT \'canonical_menu\',COUNT(*),COUNT(DISTINCT shop_id) FROM ics_menu;']
Path(sys.argv[3]).write_text('\n'.join(sql)+'\n',encoding='utf-8')
Path(sys.argv[4]).write_text(json.dumps(audit,ensure_ascii=False,indent=2),encoding='utf-8')
print('Canonical products:',len(audit),'variants:',sum(len(v) for v in groups.values()),'categories:',len(position))
