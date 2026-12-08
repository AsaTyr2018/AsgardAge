"""Direct HTTPS MCP stdio bridge; credentials stay in Windows Credential Manager."""
import hashlib,json,os,ssl,sys,urllib.request,urllib.error
from pathlib import Path
from credentials import read_token

sys.stdin.reconfigure(encoding='utf-8')
sys.stdout.reconfigure(encoding='utf-8')
CA=Path(os.environ.get('ASGARD_MCP_CA',r'E:\CodexDev\LanSec\pki\public\root_ca.crt'))
EXPECTED='d794fe0153b64418a829484ac7bef9ff6b32188563cd3cc0c6f74507c05036eb'
der=ssl.PEM_cert_to_DER_cert(CA.read_text(encoding='ascii'))
if hashlib.sha256(der).hexdigest()!=EXPECTED:raise SystemExit('Internal CA fingerprint mismatch')
context=ssl.create_default_context(cafile=str(CA))
token=read_token()
if not token:raise SystemExit('Asgard MCP credential is not installed')
opener=urllib.request.build_opener(urllib.request.ProxyHandler({}),urllib.request.HTTPSHandler(context=context))
session=None
for line in sys.stdin:
 obj=None
 try:
  obj=json.loads(line);headers={'Content-Type':'application/json','Accept':'application/json, text/event-stream','Authorization':'Bearer '+token}
  if session:headers['Mcp-Session-Id']=session
  req=urllib.request.Request('https://asgard10.lenz.internal:1281/mcp',data=json.dumps(obj,ensure_ascii=False).encode(),headers=headers,method='POST')
  with opener.open(req,timeout=60) as response:
   session=response.headers.get('Mcp-Session-Id',session);body=response.read().decode('utf-8');kind=response.headers.get('Content-Type','')
  if 'text/event-stream' in kind:
   for row in body.splitlines():
    if row.startswith('data:'):print(row[5:].strip(),flush=True)
  elif body.strip():print(body.strip(),flush=True)
 except Exception as exc:
  if isinstance(obj,dict) and 'id' in obj:print(json.dumps({'jsonrpc':'2.0','id':obj['id'],'error':{'code':-32603,'message':'Asgard MCP request failed: '+type(exc).__name__}}),flush=True)
