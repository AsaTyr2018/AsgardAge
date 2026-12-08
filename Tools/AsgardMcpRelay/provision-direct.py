"""Provision the MCP token once over encrypted WinRM into Windows Credential Manager."""
import base64,json,os,re,sys
from pathlib import Path
from credentials import write_new_token
root=Path(__file__).resolve().parents[3];deps=root/'work'/'winrm-deps'
if deps.is_dir():sys.path.insert(0,str(deps))
from winrm.protocol import Protocol
secret_path=Path(os.environ.get('ASGARD_VM_SECRET',str(root/'Asgard10.secret')))
with secret_path.open(encoding='utf-8-sig') as f:secret=json.load(f)
script="$ErrorActionPreference='Stop';$c=Get-Content 'C:\\Asgard\\Server\\World\\Config.Local.json' -Raw | ConvertFrom-Json;if(!$c.Mcp.Enabled){throw 'MCP disabled'};[Console]::Write($c.Mcp.Token)"
encoded=base64.b64encode(script.encode('utf-16le')).decode()
p=Protocol(endpoint='http://'+secret['Address']+':5985/wsman',transport='ntlm',username='.\\'+secret['AdministratorUser'],password=secret['AdministratorPassword'],message_encryption='always',operation_timeout_sec=25,read_timeout_sec=40)
shell=p.open_shell()
try:
 cmd=p.run_command(shell,'powershell.exe',['-NoProfile','-NonInteractive','-EncodedCommand',encoded],skip_cmd_shell=True)
 out,err,code=p.get_command_output(shell,cmd);p.cleanup_command(shell,cmd)
 if code:raise RuntimeError('Could not provision MCP credential from VM')
 token=out.decode('utf-8').strip()
 if not re.fullmatch(r'[A-Za-z0-9+/]{64}',token):raise RuntimeError('Unexpected token format')
 write_new_token(token)
 print('Asgard MCP credential stored securely in Windows Credential Manager.')
finally:p.close_shell(shell)
