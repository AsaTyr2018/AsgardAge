# Map/road-only update: no database commands, no player data replacement.
$ErrorActionPreference='Stop'
$stage='C:\Asgard\Temp\MapCompanion021'
$backup='C:\Asgard\Backups\maps-companion-20261208'
$package='C:\Asgard\Temp\maps-companion-021.zip'
$destination='C:\Asgard\Server\World\Data\Companion'
if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; no maintenance'}
if((Test-Path $stage) -or (Test-Path $backup)){throw 'Stage or backup already exists; inspect before retrying'}
Expand-Archive -LiteralPath $package -DestinationPath $stage
$manifest=Get-Content (Join-Path $stage 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($entry in $manifest.PSObject.Properties){
 $path=[IO.Path]::GetFullPath((Join-Path $stage $entry.Name))
 if(-not $path.StartsWith($stage+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe package path'}
 if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Package hash mismatch'}
}
$runtime=@('World/AAEmu.World.dll','World/AAEmu.Game.dll','World/AAEmu.Commons.dll','Login/AAEmu.Commons.dll')
$saved=@();$added=@()
foreach($entry in $manifest.PSObject.Properties){
 if($entry.Name.StartsWith('Companion/')){$target=Join-Path $destination $entry.Name.Substring(10)}
 elseif($runtime -contains $entry.Name){$target=Join-Path 'C:\Asgard\Server' $entry.Name}
 else{throw 'Unexpected package entry'}
 if(Test-Path -LiteralPath $target){
  $save=Join-Path $backup $entry.Name;New-Item (Split-Path $save) -ItemType Directory -Force | Out-Null
  Copy-Item -LiteralPath $target -Destination $save;$saved+=@{Target=$target;Save=$save}
 }else{$added+=$target}
}
New-Item $backup -ItemType Directory -Force | Out-Null
$added | ConvertTo-Json | Set-Content (Join-Path $backup 'added-files.json') -Encoding UTF8
$project=Get-Content (Join-Path $destination 'project.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$template=Get-Content (Join-Path $stage 'Companion/project.json') -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($id in @('MAP-02','PLAN-01')){
 $old=@($project.Tasks | Where-Object {$_.Id -eq $id});$new=@($template.Tasks | Where-Object {$_.Id -eq $id})
 if($old.Count -ne 1 -or $new.Count -ne 1){throw 'Roadmap task missing or ambiguous'}
 # Preserve live status, priority, unrelated tasks and GM changes.
 $old[0].Detail=$new[0].Detail;$old[0].Validation=$new[0].Validation
}
$project.Version=$template.Version;$project.UpdatedAt=[DateTimeOffset]::UtcNow.ToString('o')
$stopped=$false
try {
 foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
 $stopped=$true;Start-Sleep -Seconds 4
 if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
 foreach($entry in $manifest.PSObject.Properties){
  if($entry.Name -eq 'Companion/project.json'){continue}
  $target=if($entry.Name.StartsWith('Companion/')){Join-Path $destination $entry.Name.Substring(10)}else{Join-Path 'C:\Asgard\Server' $entry.Name}
  New-Item (Split-Path $target) -ItemType Directory -Force | Out-Null
  Copy-Item -LiteralPath (Join-Path $stage $entry.Name) -Destination $target -Force
  if((Get-FileHash -LiteralPath $target).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Installed hash mismatch'}
 }
 $project | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $destination 'project.json') -Encoding UTF8
 $maps=Get-Content (Join-Path $destination 'maps.json') -Raw -Encoding UTF8 | ConvertFrom-Json
 foreach($map in $maps.Maps){if(-not(Test-Path -LiteralPath (Join-Path $destination ('Maps/'+$map.Key+'.png')))){throw 'Missing catalog image'}}
 foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 Write-Output 'Map Companion 0.2.1 installed; runtime/map/roadmap backup retained. No database modified. Live verification required.'
} catch {
 if($stopped){
  foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
  Start-Sleep -Seconds 4
  foreach($file in $saved){Copy-Item -LiteralPath $file.Save -Destination $file.Target -Force}
  # Added map assets are harmless and intentionally kept for inspection.
  foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 }
 throw
}
