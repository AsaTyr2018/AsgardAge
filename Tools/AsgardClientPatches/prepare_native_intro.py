"""Compile a bounded replacement of the actual native startup UI function.

Usage: prepare_native_intro.py <original-component.alb> <new-output-dir>
Preparation dependency: lupa==2.6 (Lua 5.1). Client assets are never distributed in Git.
"""
from pathlib import Path
import hashlib,json,sys
from lupa.lua51 import LuaRuntime
from lua51_chunk import Chunk,at

EXPECTED='36ccdfa1486b9592126afb188afd5d1843f229ce10b22e6f91241cabe999c067'
ENTRY='game/scriptsbin64/x2ui/loginstage_new/connect/component.alb'

def prepare(original):
    if hashlib.sha256(original).hexdigest()!=EXPECTED:raise ValueError('Unknown startup UI; refusing patch')
    tree=Chunk(original);target=at(tree.root,[2])
    if target.upvalues!=0 or target.parameters!=2 or b'GAME_GRADE_BG' not in target.constants:raise ValueError('Unexpected rating window signature')
    lua=LuaRuntime(encoding=None,unpack_returned_tuples=True)
    source=Path(__file__).with_name('native_intro.lua').read_bytes()
    dump=lua.eval(b'string.dump')(lua.execute(source));compiled=Chunk(dump)
    if dump[:11]!=original[:11] or compiled.root.upvalues or compiled.root.parameters!=2:raise ValueError('Incompatible Lua compiler layout')
    changed=original[:target.start]+dump[12:]+original[target.end:]
    check=Chunk(changed);new=at(check.root,[2])
    assert new.code==compiled.root.code and new.constants==compiled.root.constants
    assert changed[:new.start]==original[:target.start] and changed[new.end:]==original[target.end:]
    return changed,dump

if __name__=='__main__':
    original=Path(sys.argv[1]).read_bytes();changed,dump=prepare(original)
    output=Path(sys.argv[2]);output.mkdir(parents=True,exist_ok=False)
    (output/'component.alb').write_bytes(changed);(output/'rating-function.luac').write_bytes(dump)
    manifest=[{'Entry':ENTRY,'OriginalSha256':EXPECTED,'PatchedSha256':hashlib.sha256(changed).hexdigest(),'File':'component.alb'}]
    (output/'manifest.json').write_text(json.dumps(manifest,indent=2))
    print(json.dumps({'prepared':True,'onlyRatingFunctionChanged':True,'manifest':manifest}))
