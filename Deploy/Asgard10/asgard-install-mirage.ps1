$ErrorActionPreference='Stop'
$name='Asgard10-Zone-Mirage';$path='C:\Asgard\Run\start-zone-mirage.ps1';$source='C:\Asgard\Run\start-zone-gweonid.ps1'
if((Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath $path)){throw 'Mirage task or script already exists'}
$free=[math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1024);if($free -lt 5120){throw 'Not enough free VM memory'}
if(Get-NetTCPConnection -State Listen -LocalPort 65005 -ErrorAction SilentlyContinue){throw 'Zone port already in use'}
$script=Get-Content -LiteralPath $source -Raw
if(($script -split 'w_gweonid_forest_1').Count -ne 3 -or -not $script.Contains('C:\Asgard\ZoneLogs\primary') -or -not $script.Contains('+sv_port 65000')){throw 'Unexpected baseline zone script'}
$script=$script.Replace('w_gweonid_forest_1','arche_mall').Replace('C:\Asgard\ZoneLogs\primary','C:\Asgard\ZoneLogs\mirage').Replace('+sv_port 65000','+instance 1 +sv_port 65005')
[IO.File]::WriteAllText($path,$script,[Text.Encoding]::ASCII)
$trigger=New-ScheduledTaskTrigger -AtStartup;$principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
$action=New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$path+'"') -WorkingDirectory 'C:\Asgard\Run'
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Internal Asgard 10 Mirage Isle' | Out-Null
Start-ScheduledTask -TaskName $name
for($i=0;$i -lt 120;$i++){Start-Sleep -Seconds 1;$found=Get-Content 'C:\Asgard\Server\World\Logs\Server.log' -Tail 4000 -ErrorAction SilentlyContinue | Where-Object {$_ -match 'ZoneLoaded zoneId=260 instanceId=1\b'};if($found){Write-Output 'Mirage zone 260 instance 1 reports ZoneLoaded';exit 0}}
Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue
throw 'Mirage task did not register the expected zone and instance; task stopped'
