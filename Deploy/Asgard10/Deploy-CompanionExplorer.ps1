param(
 [Parameter(Mandatory=$true)][string]$Package,
 [Parameter(Mandatory=$true)][string]$Stage,
 [Parameter(Mandatory=$true)][string]$Backup,
 [string]$ServerRoot='C:\Asgard\Server'
)
$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue'
function Assert-NoPlayers {
 if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue|Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; maintenance cancelled'}
}
Assert-NoPlayers
if((Test-Path -LiteralPath $Stage) -or (Test-Path -LiteralPath $Backup)){throw 'Stage or backup exists; inspect before retrying'}
Expand-Archive -LiteralPath $Package -DestinationPath $Stage
$manifest=Get-Content -LiteralPath (Join-Path $Stage 'manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
$allowed=@('World/AAEmu.Game.dll','World/AAEmu.Commons.dll','Login/AAEmu.Commons.dll','World/Data/Companion/resources.json')
if(@($manifest.Files.PSObject.Properties).Count -ne $allowed.Count){throw 'Unexpected file count'}
foreach($name in $allowed){
 if(-not $manifest.Files.$name -or (Get-FileHash -LiteralPath (Join-Path $Stage $name)).Hash.ToLowerInvariant() -ne $manifest.Files.$name){throw 'Package hash mismatch'}
}
foreach($entry in $manifest.Before.PSObject.Properties){
 if($allowed -notcontains $entry.Name){throw 'Unexpected precondition path'}
 if((Get-FileHash -LiteralPath (Join-Path $ServerRoot $entry.Name)).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Runtime changed since preflight'}
}
$catalog=Get-Content -LiteralPath (Join-Path $Stage 'World/Data/Companion/resources.json') -Raw -Encoding UTF8|ConvertFrom-Json
if($catalog.Nodes.Count -eq 0 -or $catalog.Types.Count -eq 0){throw 'Empty resource catalog'}
$saved=@();$added=@()
foreach($name in $allowed){
 $target=Join-Path $ServerRoot $name
 if(Test-Path -LiteralPath $target){
  $save=Join-Path $Backup $name;New-Item -ItemType Directory -Force -Path (Split-Path $save)|Out-Null
  Copy-Item -LiteralPath $target -Destination $save;$saved+=@{Target=$target;Save=$save}
 }else{$added+=$target}
}
$tasks=@('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login');$stopped=$false
try {
 Assert-NoPlayers;$stopped=$true
 foreach($task in $tasks){Stop-ScheduledTask -TaskName $task}
 Start-Sleep -Seconds 4
 if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
 foreach($name in $allowed){
  $target=Join-Path $ServerRoot $name;New-Item -ItemType Directory -Force -Path (Split-Path $target)|Out-Null
  Copy-Item -LiteralPath (Join-Path $Stage $name) -Destination $target -Force
  if((Get-FileHash -LiteralPath $target).Hash.ToLowerInvariant() -ne $manifest.Files.$name){throw 'Installed hash mismatch'}
 }
 foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 [pscustomobject]@{Installed=$true;Files=$allowed.Count;ResourceLocations=$catalog.Nodes.Count;Acceptance='Live checks pending'}|ConvertTo-Json -Compress
}catch{
 if($stopped){
  foreach($task in $tasks){Stop-ScheduledTask -TaskName $task};Start-Sleep -Seconds 4
  foreach($file in $saved){Copy-Item -LiteralPath $file.Save -Destination $file.Target -Force}
  foreach($path in $added){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
  foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 }
 throw
}
