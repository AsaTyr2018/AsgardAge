param([string]$ServerRoot='C:\Asgard\Server',[string]$Package='C:\Asgard\Temp\bilingual-companion.zip',
      [string]$Stage='C:\Asgard\Temp\BilingualCompanion',[string]$Backup='C:\Asgard\Backups\bilingual-companion')
$ErrorActionPreference='Stop'
if((Test-Path -LiteralPath $Stage) -or (Test-Path -LiteralPath $Backup)){throw 'Stage or backup exists; inspect before retrying'}
function Assert-NoPlayers {
    if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; maintenance cancelled'}
}
Assert-NoPlayers
Expand-Archive -LiteralPath $Package -DestinationPath $Stage
$manifest=Get-Content -LiteralPath (Join-Path $Stage 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$allowed=@('World/AAEmu.World.dll','World/AAEmu.Game.dll','World/AAEmu.Commons.dll','Login/AAEmu.Commons.dll','World/Data/Companion/items.json','World/Data/Companion/project.json')
$projectPath=Join-Path $ServerRoot 'World/Data/Companion/project.json'
$expected=(Get-Content -LiteralPath (Join-Path $Stage 'previous-project.sha256') -Raw).Trim()
if((Get-FileHash -LiteralPath $projectPath).Hash.ToLowerInvariant() -ne $expected){throw 'Project changed after preparation; regenerate translations'}
$oldProject=Get-Content -LiteralPath $projectPath -Raw -Encoding UTF8 | ConvertFrom-Json
$newProject=Get-Content -LiteralPath (Join-Path $Stage 'World/Data/Companion/project.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if((($oldProject.Tasks.Id | Sort-Object) -join ',') -cne (($newProject.Tasks.Id | Sort-Object) -join ',')){throw 'Project task identities changed'}
foreach($task in $oldProject.Tasks){
    $next=@($newProject.Tasks | Where-Object {$_.Id -ceq $task.Id})
    if($next.Count -ne 1 -or $next[0].Status -cne $task.Status){throw 'Project status changed'}
}
$files=@()
foreach($entry in $manifest.PSObject.Properties){
    if($allowed -notcontains $entry.Name){throw 'Unexpected package path'}
    $source=Join-Path $Stage $entry.Name;$target=Join-Path $ServerRoot $entry.Name
    if((Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Package hash mismatch'}
    $files+=@{Name=$entry.Name;Source=$source;Target=$target;Hash=$entry.Value}
}
if($files.Count -ne $allowed.Count){throw 'Incomplete package'}
New-Item -ItemType Directory -Path $Backup | Out-Null
foreach($file in $files){
    $save=Join-Path $Backup $file.Name;New-Item -ItemType Directory -Path (Split-Path $save) -Force | Out-Null
    Copy-Item -LiteralPath $file.Target -Destination $save
}
$tasks=@('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage');$stopped=$false
try {
    Assert-NoPlayers
    if((Get-FileHash -LiteralPath $projectPath).Hash.ToLowerInvariant() -ne $expected){throw 'Project changed during staging'}
    foreach($task in $tasks){Stop-ScheduledTask -TaskName $task};$stopped=$true;Start-Sleep -Seconds 4
    if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
    foreach($file in $files){
        Copy-Item -LiteralPath $file.Source -Destination $file.Target -Force
        if((Get-FileHash -LiteralPath $file.Target).Hash.ToLowerInvariant() -ne $file.Hash){throw 'Installed hash mismatch'}
    }
    foreach($task in $tasks){Start-ScheduledTask -TaskName $task}
    Write-Output 'Bilingual companion installed; runtime, catalog and preserved task identities verified. Live acceptance required.'
} catch {
    if($stopped){
        foreach($task in $tasks){Stop-ScheduledTask -TaskName $task};Start-Sleep -Seconds 4
        foreach($file in $files){Copy-Item -LiteralPath (Join-Path $Backup $file.Name) -Destination $file.Target -Force}
        foreach($task in $tasks){Start-ScheduledTask -TaskName $task}
    }
    throw
}
