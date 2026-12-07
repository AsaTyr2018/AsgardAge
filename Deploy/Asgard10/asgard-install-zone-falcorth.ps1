$ErrorActionPreference='Stop'
$name='Asgard10-Zone-Falcorth';$path='C:\Asgard\Run\start-zone-falcorth.ps1';$source='C:\Asgard\Run\start-zone-gweonid.ps1'
if((Get-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath $path)){throw 'Falcorth task or script already exists; refusing overwrite'}
if(-not (Get-NetTCPConnection -State Listen -LocalPort 1240 -ErrorAction SilentlyContinue)){throw 'World zone relay not ready'}
$script=Get-Content -LiteralPath $source -Raw
if(($script -split 'w_gweonid_forest_1').Count -ne 3 -or -not $script.Contains("C:\Asgard\ZoneLogs\primary") -or -not $script.Contains('+sv_port 65000')){throw 'Existing zone start script differs from expected'}
$script=$script.Replace('w_gweonid_forest_1','e_falcony_plateau_2').Replace('C:\Asgard\ZoneLogs\primary','C:\Asgard\ZoneLogs\falcorth').Replace('+sv_port 65000','+sv_port 65001')
[IO.File]::WriteAllText($path,$script,[Text.Encoding]::ASCII)
$trigger=New-ScheduledTaskTrigger -AtStartup
$principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
$action=New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$path+'"') -WorkingDirectory 'C:\Asgard\Run'
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Internal Asgard 10 Falcorth zone' | Out-Null
Start-ScheduledTask -TaskName $name
for($i=0;$i -lt 100;$i++){
 Start-Sleep -Seconds 1
 $lines=@(Get-Content 'C:\Asgard\Server\World\Logs\Server.log' -Tail 4000 -ErrorAction SilentlyContinue | Where-Object {$_ -match 'ZoneLoaded zoneId=184\b'})
 if($lines.Count){Write-Output 'Falcorth zone 184 reports ZoneLoaded';exit 0}
}
Write-Output 'Zone task created but ZoneLoaded was not observed; inspect logs before retry.'
exit 2
