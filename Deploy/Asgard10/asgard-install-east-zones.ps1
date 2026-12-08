$ErrorActionPreference='Stop'
$source='C:\Asgard\Run\start-zone-gweonid.ps1';$template=Get-Content -LiteralPath $source -Raw
if(($template -split 'w_gweonid_forest_1').Count -ne 3 -or -not $template.Contains('C:\Asgard\ZoneLogs\primary') -or -not $template.Contains('+sv_port 65000')){throw 'Unexpected baseline zone script'}
$zones=@(
 @{Short='Falcorth-West';Map='e_falcony_plateau_1';Key=156;Port=65002;Log='falcorth-west'},
 @{Short='Arcum-Iris-West';Map='e_rainbow_field_1';Key=146;Port=65003;Log='arcum-iris-west'},
 @{Short='Arcum-Iris-East';Map='e_rainbow_field_2';Key=187;Port=65004;Log='arcum-iris-east'}
)
foreach($z in $zones){
 $free=[math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1024)
 if($free -lt 5120){throw ('Stopped before '+$z.Short+': VM free RAM '+$free+' MiB below safety floor')}
 $task='Asgard10-Zone-'+$z.Short;$path='C:\Asgard\Run\start-zone-'+$z.Log+'.ps1'
 if((Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue) -or (Test-Path -LiteralPath $path)){throw ('Task or script already exists: '+$task)}
 if(Get-NetTCPConnection -State Listen -LocalPort $z.Port -ErrorAction SilentlyContinue){throw ('Zone port already in use: '+$z.Port)}
 $script=$template.Replace('w_gweonid_forest_1',$z.Map).Replace('C:\Asgard\ZoneLogs\primary',('C:\Asgard\ZoneLogs\'+$z.Log)).Replace('+sv_port 65000',('+sv_port '+$z.Port))
 [IO.File]::WriteAllText($path,$script,[Text.Encoding]::ASCII)
 $trigger=New-ScheduledTaskTrigger -AtStartup;$principal=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
 $settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 2) -MultipleInstances IgnoreNew
 $action=New-ScheduledTaskAction -Execute 'powershell.exe' -Argument ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "'+$path+'"') -WorkingDirectory 'C:\Asgard\Run'
 Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Description 'Internal Asgard 10 eastern zone' | Out-Null
 Start-ScheduledTask -TaskName $task;$ok=$false
 for($i=0;$i -lt 100;$i++){Start-Sleep -Seconds 1;$found=Get-Content 'C:\Asgard\Server\World\Logs\Server.log' -Tail 4000 -ErrorAction SilentlyContinue | Where-Object {$_ -match ('ZoneLoaded zoneId='+$z.Key+'\b')};if($found){$ok=$true;break}}
 if(-not $ok){Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue;throw ('Zone task did not become ready: '+$task)}
 Write-Output ($task+' zone '+$z.Key+' loaded; prestart free RAM '+$free+' MiB')
}
Write-Output ('Final free VM RAM MiB: '+[math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1024))
