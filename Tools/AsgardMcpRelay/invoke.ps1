param([Parameter(Mandatory=$true)][Uri]$Endpoint,[Parameter(Mandatory=$true)][string]$ConfigPath)
$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue'
$raw=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String([Console]::In.ReadLine()))
$request=$raw | ConvertFrom-Json
if($request.jsonrpc -ne '2.0' -or $request.method -notin @('tools/list','tools/call')){throw 'Unsupported MCP request'}
$c=Get-Content -LiteralPath $ConfigPath -Raw | ConvertFrom-Json
if(-not $c.Mcp.Enabled -or $Endpoint.Scheme -ne 'https'){throw 'HTTPS MCP not configured'}
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$headers=@{Authorization=('Bearer '+$c.Mcp.Token);Accept='application/json, text/event-stream'}
$result=Invoke-WebRequest -Uri $Endpoint -Method Post -Headers $headers -ContentType 'application/json' -Body $raw -UseBasicParsing -TimeoutSec 30
Write-Output $result.Content
