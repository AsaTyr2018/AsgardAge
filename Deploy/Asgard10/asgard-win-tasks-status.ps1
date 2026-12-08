foreach($name in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Gweonid')) {
 $task=Get-ScheduledTask -TaskName $name; $info=Get-ScheduledTaskInfo -TaskName $name
 Write-Output ($name+' state='+$task.State+' lastResult='+$info.LastTaskResult)
}
Get-NetTCPConnection -State Listen -LocalPort 1234,1237,1239,1240 -ErrorAction SilentlyContinue | Select-Object LocalAddress,LocalPort,OwningProcess
$log='C:\Asgard\Server\World\Logs\Server.log'
if(Test-Path -LiteralPath $log){Select-String -LiteralPath $log -Pattern 'ZoneLoaded zoneId=129|Zone connect|Server started|Started.*server' | Select-Object -Last 8 | ForEach-Object {$_.Line}}
