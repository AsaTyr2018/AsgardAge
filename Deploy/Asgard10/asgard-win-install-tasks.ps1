$ErrorActionPreference='Stop'
$names=@('Asgard10-Login','Asgard10-World','Asgard10-Zone-Gweonid')
foreach($name in $names){if(Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue){throw ('Scheduled task already exists: '+$name)}}
$dir='C:\Asgard\Run'
if(Test-Path -LiteralPath $dir){throw 'Run directory already exists'}
New-Item -ItemType Directory -Path $dir | Out-Null
$login=@'
$ErrorActionPreference='Stop'
for($i=0;$i -lt 180;$i++) {if(Get-NetIPAddress -IPAddress '192.168.1.63' -ErrorAction SilentlyContinue){break};Start-Sleep -Seconds 2}
if(-not (Get-NetIPAddress -IPAddress '192.168.1.63' -ErrorAction SilentlyContinue)){exit 1}
Set-Location 'C:\Asgard\Server\Login'
& 'C:\Asgard\Runtime\dotnet.exe' 'C:\Asgard\Server\Login\AAEmu.Login.dll'
exit $LASTEXITCODE
'@
$world=@'
$ErrorActionPreference='Stop'
for($i=0;$i -lt 180;$i++){if(Get-NetTCPConnection -State Listen -LocalPort 1234 -ErrorAction SilentlyContinue){break};Start-Sleep -Seconds 2}
if(-not (Get-NetTCPConnection -State Listen -LocalPort 1234 -ErrorAction SilentlyContinue)){exit 1}
Set-Location 'C:\Asgard\Server\World'
& 'C:\Asgard\Runtime\dotnet.exe' 'C:\Asgard\Server\World\AAEmu.World.dll'
exit $LASTEXITCODE
'@
$zone=@'
$ErrorActionPreference='Stop'
for($i=0;$i -lt 240;$i++){if((Get-NetTCPConnection -State Listen -LocalPort 1239 -ErrorAction SilentlyContinue) -and (Get-NetTCPConnection -State Listen -LocalPort 1240 -ErrorAction SilentlyContinue)){break};Start-Sleep -Seconds 2}
if(-not (Get-NetTCPConnection -State Listen -LocalPort 1239 -ErrorAction SilentlyContinue)){exit 1}
$env:AAEMU_ZONE_SAVE_DIR='C:\Asgard\ZoneLogs\primary'
$env:AAEMU_ZONE_DLL='C:\Asgard\Client\Bin64\x2game-dev_dedicate.dll'
New-Item -ItemType Directory -Path $env:AAEMU_ZONE_SAVE_DIR -Force | Out-Null
Set-Location 'C:\Asgard\Client\Bin64'
& '.\AAEmu.ZoneHost.exe' -dedicated +world_ip 127.0.0.1 +world_port 1240 +world_serveraddr 127.0.0.1 +world_serverport 1240 +zone w_gweonid_forest_1 +sv_map w_gweonid_forest_1 +sv_port 65000 +db_location game/db/game_decrypted.sqlite3 +e_render 0 +r_Driver Null
exit $LASTEXITCODE
'@
foreach($item in @(@{Name='start-login.ps1';Text=$login},@{Name='start-world.ps1';Text=$world},@{Name='start-zone-gweonid.ps1';Text=$zone})) {[IO.File]::WriteAllText((Join-Path $dir $item.Name),$item.Text,[Text.Encoding]::ASCII)}
$trigger=New-ScheduledTaskTrigger -AtStartup
$principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
$scripts=@('start-login.ps1','start-world.ps1','start-zone-gweonid.ps1')
for($i=0;$i -lt $names.Count;$i++){
 $action=New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+(Join-Path $dir $scripts[$i])+'"') -WorkingDirectory $dir
 Register-ScheduledTask -TaskName $names[$i] -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Internal Asgard 10.x server component' | Out-Null
}
foreach($name in $names){Start-ScheduledTask -TaskName $name}
Write-Output 'Login, World and Gweonid Zone tasks installed and started; readiness verification pending.'
