"""Send one MCP JSON-RPC request via the encrypted Windows management channel.

Usage: echo a JSON object with method tools/list or tools/call to stdin.
Credentials are read locally and never included in the command line or output.
"""
import base64,json,os,sys
from pathlib import Path

root=Path(__file__).resolve().parents[3]
deps=root/'work'/'winrm-deps'
if deps.is_dir():sys.path.insert(0,str(deps))
from winrm.protocol import Protocol

request=json.load(sys.stdin)
if request.get('method') not in ('tools/list','tools/call'):
 raise SystemExit('Only tools/list and tools/call are supported')
request.setdefault('jsonrpc','2.0');request.setdefault('id',1)
secret_path=Path(os.environ.get('ASGARD_VM_SECRET',str(root/'Asgard10.secret')))
with secret_path.open(encoding='utf-8-sig') as f:secret=json.load(f)
script=(Path(__file__).with_name('invoke.ps1')).read_text(encoding='utf-8')
encoded=base64.b64encode(script.encode('utf-16le')).decode()
payload=base64.b64encode(json.dumps(request,ensure_ascii=False).encode())+b'\n'
p=Protocol(endpoint='http://'+secret['Address']+':5985/wsman',transport='ntlm',username='.\\'+secret['AdministratorUser'],password=secret['AdministratorPassword'],message_encryption='always',operation_timeout_sec=25,read_timeout_sec=40)
shell=p.open_shell()
try:
 command=p.run_command(shell,'powershell.exe',['-NoProfile','-NonInteractive','-EncodedCommand',encoded],console_mode_stdin=False,skip_cmd_shell=True)
 p.send_command_input(shell,command,payload,end=True)
 out,err,code=p.get_command_output(shell,command);p.cleanup_command(shell,command)
 if code:raise RuntimeError('Remote MCP request failed; inspect VM logs without printing credentials')
 print(out.decode('utf-8',errors='replace').strip())
finally:p.close_shell(shell)
