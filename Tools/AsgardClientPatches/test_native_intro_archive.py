"""Synthetic bounded archive installation/removal and guard checks; no game assets."""
from pathlib import Path
import subprocess,sys,tempfile,hashlib,json

tool=str(Path(sys.argv[1]).resolve())
with tempfile.TemporaryDirectory(prefix='asgard-native-intro-') as name:
    root=Path(name);pak=root/'pak';media=root/'intro.avi';journal=root/'media.json'
    subprocess.run(['dotnet',tool,'--selftest',str(pak)],check=True,capture_output=True)
    archive=pak/'game_pak';data=b'RIFF'+(16).to_bytes(4,'little')+b'AVI '+bytes(range(16));media.write_bytes(data);digest=hashlib.sha256(data).hexdigest()
    def run(*args,ok=True):
        p=subprocess.run(['dotnet',tool,*map(str,args)],capture_output=True)
        assert (p.returncode==0)==ok,p.stderr.decode(errors='replace');return p
    before=hashlib.sha256(archive.read_bytes()).hexdigest()
    run('--intro-media',archive,media,'0'*64,journal,ok=False)
    assert hashlib.sha256(archive.read_bytes()).hexdigest()==before and not journal.exists()
    run('--intro-media',archive,media,digest,journal)
    after=hashlib.sha256(archive.read_bytes()).hexdigest()
    run('--intro-media',archive,media,digest,root/'duplicate.json',ok=False)
    assert hashlib.sha256(archive.read_bytes()).hexdigest()==after
    bad=root/'bad.json';bad.write_text(json.dumps({'Entry':'game/objects/machinima/avi/asgardage_intro_v1.avi','Sha256':'0'*64}))
    run('--remove-intro-media',archive,bad,ok=False);assert hashlib.sha256(archive.read_bytes()).hexdigest()==after
    run('--remove-intro-media',archive,journal)
    run('--intro-media',archive,media,digest,root/'again.json')
    run('--remove-intro-media',archive,root/'again.json')
print('Native intro archive guards, install, removal and repeat installation passed; unrelated entries preserved.')
