"""Check tracked source for deployment-only material. Prints paths, never matched values."""
import re
import subprocess
from pathlib import Path

root=Path(__file__).resolve().parents[1]
patterns=[rb'(?i)https?://[^\s"\x27<>]+\.(?:internal|lan|local)(?=[:/\s"\x27<>]|$)',
          rb'(?<![\d.])192\.168\.\d{1,3}\.\d{1,3}',
          rb'-----BEGIN\s+(?:CERTIFICATE|[^\n]*PRIVATE KEY)-----',
          rb'gh[pousr]_[A-Za-z0-9]{20,}|glpat-[a-zA-Z0-9_-]{15,}']
failures=[]
for raw in subprocess.check_output(['git','ls-files','-z'],cwd=root).split(b'\0'):
    if not raw:continue
    name=raw.decode();path=root/name
    if not path.exists():continue
    if path.name in ('.secret','server.local.json','mcp.local.json','deployment.local.json') or path.suffix=='.secret':
        failures.append(name);continue
    data=path.read_bytes()
    if any(re.search(pattern,data) for pattern in patterns):failures.append(name)
if failures:
    print('Deployment-only material in tracked files:\n'+'\n'.join(failures));raise SystemExit(1)
print('Tracked source checks passed.')
