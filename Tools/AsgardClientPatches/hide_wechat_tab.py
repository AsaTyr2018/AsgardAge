"""Hide only the unrelated CN publisher's WeChat promotion in the known 10.0.2.13 UI.

Requires an independently exported original eventcenter.alb. No game assets are bundled.
The single instruction is LOADBOOL R0 true -> LOADBOOL R0 false in the promotion's
validationCheckFunc (prototype 0.14, lines 77-79); all other bytecode stays identical.
"""
import hashlib,json,struct,sys
from pathlib import Path
original=Path(sys.argv[1]).read_bytes()
expected='c88d59e1423885c3de0609a303932c6e3439fcd11a16bdc2090f9e8187035603'
if hashlib.sha256(original).hexdigest()!=expected:
    raise SystemExit('Unknown client bytecode; refusing patch')
if struct.unpack_from('<III',original,3616)!=(8388610,16777246,8388638):
    raise SystemExit('Unexpected promotion validation function')
changed=bytearray(original)
struct.pack_into('<I',changed,3616,2)
assert sum(a!=b for a,b in zip(original,changed))==1
dest=Path(sys.argv[2]);dest.mkdir(parents=True,exist_ok=False)
(dest/'eventcenter.alb').write_bytes(changed)
patch=[dict(Entry='game/scriptsbin64/x2ui/eventcenter/eventcenter.alb',OriginalSha256=expected,
            PatchedSha256=hashlib.sha256(changed).hexdigest(),File='eventcenter.alb')]
(dest/'manifest.json').write_text(json.dumps(patch,indent=2),encoding='utf-8')
print('Prepared one-byte WeChat-tab visibility correction; other tabs unchanged.')
