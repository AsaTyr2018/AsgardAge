param([string]$ServerRoot='C:\Asgard\Server',[string]$Package='C:\Asgard\Temp\journal-companion.zip',
      [string]$Stage='C:\Asgard\Temp\JournalCompanion',[string]$Backup='C:\Asgard\Backups\journal-companion')
$ErrorActionPreference='Stop'
if((Test-Path -LiteralPath $Stage) -or (Test-Path -LiteralPath $Backup)){throw 'Stage or backup exists; inspect before retrying'}
if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; maintenance cancelled'}
Expand-Archive -LiteralPath $Package -DestinationPath $Stage
$manifest=Get-Content -LiteralPath (Join-Path $Stage 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$runtime=@('World/AAEmu.World.dll','World/AAEmu.Game.dll','World/AAEmu.Commons.dll','Login/AAEmu.Commons.dll')
$files=@()
foreach($entry in $manifest.PSObject.Properties){
    $name=$entry.Name
    if($runtime -notcontains $name -and $name -ne 'World/Data/Companion/items.json' -and $name -notmatch '^World/Data/Companion/Icons/[0-9]+\.png$'){throw 'Unexpected package path'}
    $source=[IO.Path]::GetFullPath((Join-Path $Stage $name));$target=[IO.Path]::GetFullPath((Join-Path $ServerRoot $name))
    if(-not $source.StartsWith([IO.Path]::GetFullPath($Stage)+'\',[StringComparison]::OrdinalIgnoreCase) -or
       -not $target.StartsWith([IO.Path]::GetFullPath($ServerRoot)+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Path outside deployment roots'}
    if((Get-FileHash -LiteralPath $source).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Package hash mismatch'}
    $files+=@{Name=$name;Source=$source;Target=$target;Hash=$entry.Value;Existed=(Test-Path -LiteralPath $target)}
}
New-Item -ItemType Directory -Path $Backup | Out-Null
foreach($file in $files | Where-Object {$_.Existed}){
    $save=Join-Path $Backup $file.Name;New-Item -ItemType Directory -Path (Split-Path $save) -Force | Out-Null
    Copy-Item -LiteralPath $file.Target -Destination $save
}
$files | Select-Object Name,Existed | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Backup 'files.json') -Encoding UTF8
$projectPath=Join-Path $ServerRoot 'World/Data/Companion/project.json'
Copy-Item -LiteralPath $projectPath -Destination (Join-Path $Backup 'project.json')
$project=Get-Content -LiteralPath $projectPath -Raw -Encoding UTF8 | ConvertFrom-Json
$stopped=$false
try {
    if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected after staging; maintenance cancelled'}
    foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
    $stopped=$true;Start-Sleep -Seconds 4
    if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
    foreach($file in $files){
        New-Item -ItemType Directory -Path (Split-Path $file.Target) -Force | Out-Null
        Copy-Item -LiteralPath $file.Source -Destination $file.Target -Force
        if((Get-FileHash -LiteralPath $file.Target).Hash.ToLowerInvariant() -ne $file.Hash){throw 'Installed hash mismatch'}
    }
    $project.Version='0.3.0';$project.UpdatedAt=[DateTimeOffset]::UtcNow.ToString('o')
    $project | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $projectPath -Encoding UTF8
    foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
    Write-Output ('Installed and hash-checked '+$files.Count+' files. Player databases and task entries unchanged; live verification required.')
} catch {
    if($stopped){
        foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
        Start-Sleep -Seconds 4
        foreach($file in $files | Where-Object {$_.Existed}){Copy-Item -LiteralPath (Join-Path $Backup $file.Name) -Destination $file.Target -Force}
        Copy-Item -LiteralPath (Join-Path $Backup 'project.json') -Destination $projectPath -Force
        foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
    }
    throw
}
