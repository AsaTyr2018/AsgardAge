$ErrorActionPreference='Stop'
if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; maintenance refused'}
$stage='C:\Asgard\Temp\CompanionStage';$backup='C:\Asgard\Backups\companion-20261208'
if((Test-Path $stage) -or (Test-Path $backup)){throw 'Stage/backup already exists'}
Expand-Archive 'C:\Asgard\Temp\asgard-companion-runtime.zip' $stage
$manifest=Get-Content (Join-Path $stage 'manifest.json') -Raw | ConvertFrom-Json
$allowed=@('World/AAEmu.Game.dll','World/AAEmu.World.dll','World/AAEmu.Commons.dll','Login/AAEmu.Login.dll','Login/AAEmu.Commons.dll')
if(@($manifest.PSObject.Properties).Count -ne 5){throw 'Unexpected manifest'}
foreach($p in $manifest.PSObject.Properties){if($p.Name -notin $allowed -or (Get-FileHash (Join-Path $stage $p.Name)).Hash.ToLowerInvariant() -ne $p.Value){throw 'Invalid package hash'}}
$config='C:\Asgard\Server\World\Config.Local.json'
$c=Get-Content $config -Raw | ConvertFrom-Json
$l=Get-Content 'C:\Asgard\Server\Login\Config.Local.json' -Raw | ConvertFrom-Json
if(-not $c.SecretKey -or $c.SecretKey -cne $l.SecretKey){throw 'Login/World shared secret mismatch'}
New-Item $backup -ItemType Directory | Out-Null
Copy-Item $config (Join-Path $backup 'Config.Local.json')
foreach($name in $allowed){$to=Join-Path $backup $name;New-Item (Split-Path $to) -ItemType Directory -Force | Out-Null;Copy-Item (Join-Path 'C:\Asgard\Server' $name) $to}
foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
Start-Sleep -Seconds 3
if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain after task stop'}
$c | Add-Member -NotePropertyName Companion -NotePropertyValue ([pscustomobject]@{Enabled=$true;LoginBridgeUrl='http://127.0.0.1:1238/';LoginHost='192.168.1.63';LoginPort=1237}) -Force
[IO.File]::WriteAllText($config,($c | ConvertTo-Json -Depth 40),(New-Object Text.UTF8Encoding($false)))
foreach($name in $allowed){Copy-Item (Join-Path $stage $name) (Join-Path 'C:\Asgard\Server' $name) -Force}
foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
Write-Output 'Companion runtime installed; protected rollback retained. Login/World/Mirage restarting.'
