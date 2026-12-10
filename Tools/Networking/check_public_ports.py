"""Explicit, limited external connectivity check for the operator's public host."""
import ipaddress
import json
import os
import re
import socket
import ssl
import urllib.request
from pathlib import Path

host=os.environ['TARGET_HOST']
if not re.fullmatch(r'[A-Za-z0-9](?:[A-Za-z0-9.-]{0,251}[A-Za-z0-9])?',host):
    raise SystemExit('Invalid hostname')
addresses=sorted({r[4][0] for r in socket.getaddrinfo(host,None,proto=socket.IPPROTO_TCP)})
if not addresses or any(not ipaddress.ip_address(a).is_global for a in addresses):
    raise SystemExit('This workflow accepts public destinations only')
results=[]
for port in [443,1237,1239,1250]:
    try:
        with socket.create_connection((host,port),timeout=8):
            results.append({'port':port,'tcpConnected':True})
    except OSError as error:
        results.append({'port':port,'tcpConnected':False,'error':type(error).__name__})
opener=urllib.request.build_opener(urllib.request.ProxyHandler({}),urllib.request.HTTPSHandler(context=ssl.create_default_context()))
try:
    with opener.open('https://'+host+'/',timeout=15) as response:
        https={'status':response.code,'body':response.read(256).decode(errors='replace'),'tlsVerified':True}
except OSError as error:
    https={'error':type(error).__name__,'tlsVerified':False}
report={'host':host,'addresses':addresses,'vantage':'GitHub-hosted runner outside the game LAN','ports':results,'https':https,'gameLoginTested':False}
Path('external-connectivity.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report,indent=2))
if not all(r['tcpConnected'] for r in results) or https.get('status')!=200:
    raise SystemExit(1)
