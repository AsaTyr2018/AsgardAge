"""Add Loyalty to native cart/confirmation cost summaries, independent of provider.

Usage: fix_marketplace_totals.py common.alb new-output-dir
Requires lupa Lua 5.1; does not execute game assets.
"""
import hashlib,json,sys
from pathlib import Path
from lupa.lua51 import LuaRuntime
from lua51_chunk import Chunk,at

original=Path(sys.argv[1]).read_bytes();tree=Chunk(original);target=at(tree.root,[3])
expected='GetSecondPriceType'
if target.upvalues!=0 or target.parameters!=0 or expected.encode() not in target.constants:
    raise SystemExit('Unknown shop price-type handler')
lua=LuaRuntime(encoding=None,unpack_returned_tuples=True)
fn=lua.execute(b'''return function()
 local second=X2InGameShop:GetSecondPriceType()
 local types={PRICE_TYPE_AA_CASH,PRICE_TYPE_BM_MILEAGE}
 if second~=nil and second~=PRICE_TYPE_AA_CASH and second~=PRICE_TYPE_BM_MILEAGE then
  table.insert(types,second)
 end
 if X2Player:GetFeatureSet().aaPoint then
  local found=false
  for _,v in ipairs(types) do if v==PRICE_TYPE_AA_POINT then found=true end end
  if not found then table.insert(types,PRICE_TYPE_AA_POINT) end
 end
 return second,types
end''')
dump=lua.eval(b'string.dump')(fn);compiled=Chunk(dump)
assert dump[:11]==original[:11] and compiled.root.upvalues==0
lua.execute(b'''PRICE_TYPE_AA_CASH=0;PRICE_TYPE_BM_MILEAGE=2;PRICE_TYPE_AA_POINT=3
X2InGameShop={GetSecondPriceType=function() return _second end}
X2Player={GetFeatureSet=function() return {aaPoint=_points} end}''')
for second in (None,0,1,2,3):
 for points in (False,True):
  lua.globals()[b'_second']=second;lua.globals()[b'_points']=points
  result,types=fn();values=list(types.values())
  assert 0 in values and 2 in values and len(values)==len(set(values))
  assert result==second and (not points or 3 in values)
changed=original[:target.start]+dump[12:]+original[target.end:];Chunk(changed)
dest=Path(sys.argv[2]);dest.mkdir(parents=True,exist_ok=False)
(dest/'common.alb').write_bytes(changed)
(dest/'manifest.json').write_text(json.dumps([dict(Entry='game/scriptsbin64/x2ui/ingameshop/common.alb',
 OriginalSha256=hashlib.sha256(original).hexdigest(),PatchedSha256=hashlib.sha256(changed).hexdigest(),File='common.alb')],indent=2))
print('Cart/confirmation cost currencies patched; 10 Lua 5.1 cases passed.')
