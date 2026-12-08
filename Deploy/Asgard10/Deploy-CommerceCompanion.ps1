$ErrorActionPreference='Stop'
$stage='C:\Asgard\Temp\CommerceCompanion020'
$backup='C:\Asgard\Backups\commerce-companion-20261208'
$package='C:\Asgard\Temp\commerce-companion-020.zip'
if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue | Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; no maintenance'}
if((Test-Path $stage) -or (Test-Path $backup)){throw 'Stage or backup already exists; inspect before retrying'}
Expand-Archive -LiteralPath $package -DestinationPath $stage
$manifest=Get-Content (Join-Path $stage 'manifest.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.PSObject.Properties){
 $path=[IO.Path]::GetFullPath((Join-Path $stage $entry.Name))
 if(-not $path.StartsWith($stage+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Unsafe package path'}
 if((Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant() -ne $entry.Value){throw 'Package hash mismatch'}
}
$files=@('World/AAEmu.World.dll','World/AAEmu.Game.dll','World/AAEmu.Commons.dll','Login/AAEmu.Commons.dll')
New-Item $backup -ItemType Directory | Out-Null
foreach($relative in $files){$target=Join-Path 'C:\Asgard\Server' $relative;$save=Join-Path $backup $relative;New-Item (Split-Path $save) -ItemType Directory -Force | Out-Null;Copy-Item -LiteralPath $target -Destination $save}
$c=Get-Content 'C:\Asgard\Server\World\Config.Local.json' -Raw | ConvertFrom-Json
function Db([string]$sql){
 $psi=New-Object Diagnostics.ProcessStartInfo
 $psi.FileName='C:\Asgard\MySQLPackage\mysql-8.0.46-winx64\bin\mysql.exe'
 $psi.Arguments='--protocol=tcp --host=127.0.0.1 --batch --skip-column-names --user=asgard_world aaemu_game'
 $psi.UseShellExecute=$false;$psi.RedirectStandardInput=$true;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true;$psi.CreateNoWindow=$true;$psi.EnvironmentVariables['MYSQL_PWD']=$c.Connections.MySQLProvider.Password
 $p=[Diagnostics.Process]::Start($psi);$stdout=$p.StandardOutput.ReadToEndAsync();$stderr=$p.StandardError.ReadToEndAsync();$p.StandardInput.WriteLine($sql);$p.StandardInput.Close();$p.WaitForExit()
 if($p.ExitCode -ne 0){throw ('Catalog operation failed: '+$p.ExitCode)}
 return $stdout.Result
}
$dump=New-Object Diagnostics.ProcessStartInfo
$dump.FileName='C:\Asgard\MySQLPackage\mysql-8.0.46-winx64\bin\mysqldump.exe'
$dump.Arguments='--protocol=tcp --host=127.0.0.1 --user=asgard_world --single-transaction --skip-lock-tables --no-tablespaces aaemu_game ics_menu ics_skus ics_shop_items'
$dump.UseShellExecute=$false;$dump.RedirectStandardOutput=$true;$dump.RedirectStandardError=$true;$dump.CreateNoWindow=$true;$dump.EnvironmentVariables['MYSQL_PWD']=$c.Connections.MySQLProvider.Password
$p=[Diagnostics.Process]::Start($dump);$out=$p.StandardOutput.ReadToEndAsync();$err=$p.StandardError.ReadToEndAsync();$p.WaitForExit()
if($p.ExitCode -ne 0 -or $out.Result.Length -lt 1000){throw 'Catalog backup failed'}
[IO.File]::WriteAllText((Join-Path $backup 'catalog.sql'),$out.Result)
Write-Output (Db "SELECT 'before',COUNT(*) FROM ics_shop_items; SELECT 'wallet',loyalty FROM accounts WHERE account_id=1; SELECT 'character',id,name,level FROM characters WHERE id=1001 AND deleted=0;")
$stopped=$false;$catalogApplied=$false
try {
 foreach($task in @('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login')){Stop-ScheduledTask -TaskName $task}
 $stopped=$true;Start-Sleep -Seconds 4
 if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
 foreach($relative in $files){Copy-Item -LiteralPath (Join-Path $stage $relative) -Destination (Join-Path 'C:\Asgard\Server' $relative) -Force}
 $destination='C:\Asgard\Server\World\Data\Companion'
 if(Test-Path $destination){throw 'Existing Companion data requires explicit backup before replacing'}
 New-Item $destination -ItemType Directory | Out-Null
 Copy-Item (Join-Path $stage 'Companion\*') $destination -Recurse
 $projectPath=Join-Path $destination 'project.json';$project=Get-Content $projectPath -Raw | ConvertFrom-Json;$project.UpdatedAt=[DateTimeOffset]::UtcNow.ToString('o');$project | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $projectPath -Encoding UTF8
 Write-Output (Db (Get-Content (Join-Path $stage 'catalog-fix.sql') -Raw))
 $catalogApplied=$true
 Write-Output (Db "SELECT 'sku',COUNT(*) FROM ics_skus; SELECT 'display_mismatch',COUNT(*) FROM ics_skus s JOIN ics_shop_items i ON s.shop_id=i.shop_id WHERE s.item_id<>i.display_item_id; SELECT 'non_loyalty',COUNT(*) FROM ics_skus WHERE currency<>2; SELECT 'wallet_after',loyalty FROM accounts WHERE account_id=1;")
 foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 Write-Output 'Commerce/Companion 0.2.0 installed; runtime and catalog backup retained. Live verification required.'
} catch {
 if($stopped){
  foreach($relative in $files){Copy-Item -LiteralPath (Join-Path $backup $relative) -Destination (Join-Path 'C:\Asgard\Server' $relative) -Force}
  if($catalogApplied){Db (Get-Content (Join-Path $backup 'catalog.sql') -Raw) | Out-Null}
  foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 }
 throw
}
