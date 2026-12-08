"""Prepare a tested UI fallback for an invalid native Patron expiry date.

Usage: fix_patron_date.py <original-premium_service_view.alb> <new-output-dir>
Preparation/test dependency: lupa==2.6, specifically its Lua 5.1 runtime. No game
assets or dependencies need to be installed in the game client.
"""
import hashlib,json,sys
from pathlib import Path
from lupa.lua51 import LuaRuntime
from lua51_chunk import Chunk,at

original=Path(sys.argv[1]).read_bytes()
expected='14600234681c69620178ad246532f203a52901d19abd2f80cfce08a61cdc5b5d'
if hashlib.sha256(original).hexdigest()!=expected:raise SystemExit('Unknown Patron UI; refusing patch')
tree=Chunk(original);target=at(tree.root,[0,2])
if target.upvalues!=1 or target.parameters!=1 or b'GetDateToPremiumServiceFormat' not in target.constants:
    raise SystemExit('Unexpected Patron handler signature')
source=b'''
local label
return function(self)
    local premiumService = X2PremiumService:IsPremiumService()
    local endTime = X2PremiumService:GetPremiumSeviceEndTime()
    if not premiumService or endTime == nil then return end
    local df = endTime.payEnd
    if df == nil then return end
    if type(df.year) ~= "number" or df.year < 1970 then
        label:SetText("Patron active")
    else
        label:SetText(premiumServiceLocale.GetDateToPremiumServiceFormat(df))
    end
end
'''
lua=LuaRuntime(encoding=None,unpack_returned_tuples=True)
fn=lua.execute(source)
dump=lua.eval(b'string.dump')(fn)
compiled=Chunk(dump)
if dump[:11]!=original[:11] or compiled.root.upvalues!=1 or compiled.root.parameters!=1:
    raise SystemExit('Compiler layout does not match the client')
# Independently execute the dumped prototype in an actual Lua 5.1 VM, with UI API mocks.
fn=lua.eval(b'function(s) return assert(loadstring(s)) end')(dump)
lua.execute(b'''X2PremiumService={IsPremiumService=function(self) return _premium end,
GetPremiumSeviceEndTime=function(self) return _endTime end}
premiumServiceLocale={GetDateToPremiumServiceFormat=function(df)
 return string.format("Finish %d-%d-%d",df.year,df.month,df.day) end}''')
cases=[(False,2026,None),(True,None,None),(True,{},None),(True,{'payEnd':{}},b'Patron active'),
       (True,-1,b'Patron active'),(True,1899,b'Patron active'),
       (True,2026,b'Finish 2026-12-8'),(True,9999,b'Finish 9999-12-8')]
for premium,year,expected_text in cases:
    writes=[];label=lua.table();label[b'SetText']=lambda self,text:writes.append(text)
    lua.eval(b'debug.setupvalue')(fn,1,label)
    lua.globals()[b'_premium']=premium
    if year is None:end=None
    elif isinstance(year,dict):
        end=lua.table()
        if 'payEnd' in year:end[b'payEnd']=lua.table()
    else:end=lua.table_from({b'payEnd':lua.table_from({b'year':year,b'month':12,b'day':8})})
    lua.globals()[b'_endTime']=end;fn(label)
    assert writes==([] if expected_text is None else [expected_text]),(premium,year,writes)
changed=original[:target.start]+dump[12:]+original[target.end:]
check=at(Chunk(changed).root,[0,2])
assert check.code==compiled.root.code and check.constants==compiled.root.constants
dest=Path(sys.argv[2]);dest.mkdir(parents=True,exist_ok=False)
(dest/'premium_service_view.alb').write_bytes(changed)
manifest=[dict(Entry='game/scriptsbin64/x2ui/premiumservice/premium_service_view.alb',
 OriginalSha256=expected,PatchedSha256=hashlib.sha256(changed).hexdigest(),File='premium_service_view.alb')]
(dest/'manifest.json').write_text(json.dumps(manifest,indent=2),encoding='utf-8')
print('Patron fallback prepared; all 8 actual Lua 5.1 bytecode tests passed. Valid dates retain their formatter.')
