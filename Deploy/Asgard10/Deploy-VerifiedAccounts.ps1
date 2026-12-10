param(
 [Parameter(Mandatory=$true)][string]$Package,
 [Parameter(Mandatory=$true)][string]$Stage,
 [Parameter(Mandatory=$true)][string]$Backup,
 [string]$ServerRoot='C:\Asgard\Server'
)
# The private Registration object arrives only on stdin, never in arguments/packages.
$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue'
function No-Players {
 if(@(Get-NetTCPConnection -State Established -LocalPort 1239 -ErrorAction SilentlyContinue|Where-Object {$_.RemoteAddress -ne '127.0.0.1'}).Count){throw 'Player connected; maintenance cancelled'}
}
function Protect([string]$path){
 if((Get-Item -LiteralPath $path).PSIsContainer){& icacls.exe $path /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' | Out-Null}
 else{& icacls.exe $path /inheritance:r /grant:r '*S-1-5-18:F' '*S-1-5-32-544:F' | Out-Null}
 if($LASTEXITCODE -ne 0){throw 'Protected file ACL failed'}
}
$private=[Console]::In.ReadToEnd()|ConvertFrom-Json
if($private.Registration.Enabled -ne $true -or -not $private.Registration.SmtpHost -or -not $private.Registration.SmtpUsername -or -not $private.Registration.SmtpPassword -or -not $private.Registration.FromAddress){throw 'Incomplete private registration configuration'}
$private=[pscustomobject]@{Registration=$private.Registration}
if((Get-ScheduledTask -TaskName 'Asgard10-Login').Principal.UserId -notin @('SYSTEM','S-1-5-18','NT AUTHORITY\SYSTEM')){throw 'Configure service-account ACLs before deploying'}
No-Players
if((Test-Path -LiteralPath $Stage) -or (Test-Path -LiteralPath $Backup)){throw 'Stage or backup exists'}
Expand-Archive -LiteralPath $Package -DestinationPath $Stage
$manifest=Get-Content (Join-Path $Stage 'manifest.json') -Raw -Encoding UTF8|ConvertFrom-Json
$allowed=@('Login/AAEmu.Login.dll','Login/AAEmu.Commons.dll','World/AAEmu.Game.dll','World/AAEmu.Commons.dll')
if(@($manifest.Files.PSObject.Properties).Count -ne $allowed.Count){throw 'Unexpected runtime file count'}
foreach($name in $allowed){
 if(-not $manifest.Files.$name -or (Get-FileHash (Join-Path $Stage $name)).Hash.ToLowerInvariant() -ne $manifest.Files.$name){throw 'Package hash mismatch'}
 if((Get-FileHash (Join-Path $ServerRoot $name)).Hash.ToLowerInvariant() -ne $manifest.Before.$name){throw 'Runtime changed since preflight'}
}
$config=Join-Path $ServerRoot 'Login/Config.Local.json';$registration=Join-Path $ServerRoot 'Login/Registration.Local.json'
if((Get-FileHash -LiteralPath $config).Hash.ToLowerInvariant() -ne $manifest.LoginConfigBefore){throw 'Login configuration changed since preflight'}
New-Item -ItemType Directory -Path $Backup|Out-Null;Protect $Backup
$saved=@();$added=@()
foreach($name in @($allowed)+@('Login/Config.Local.json','Login/Registration.Local.json')){
 $target=Join-Path $ServerRoot $name
 if(Test-Path -LiteralPath $target){$save=Join-Path $Backup $name;New-Item -ItemType Directory -Force -Path (Split-Path $save)|Out-Null;Copy-Item -LiteralPath $target -Destination $save;$saved+=@{Target=$target;Save=$save}}
 else{$added+=$target}
}
$tasks=@('Asgard10-Zone-Mirage','Asgard10-World','Asgard10-Login');$stopped=$false;$candidates=@()
try{
 No-Players;$stopped=$true;foreach($task in $tasks){Stop-ScheduledTask -TaskName $task};Start-Sleep -Seconds 4
 if(Get-CimInstance Win32_Process -Filter "Name='AAEmu.ZoneHost.exe'"){throw 'Native hosts remain'}
 foreach($name in $allowed){$target=Join-Path $ServerRoot $name;Copy-Item -LiteralPath (Join-Path $Stage $name) -Destination $target -Force;if((Get-FileHash $target).Hash.ToLowerInvariant() -ne $manifest.Files.$name){throw 'Installed runtime mismatch'}}
 $settings=Get-Content -LiteralPath $config -Raw -Encoding UTF8|ConvertFrom-Json
 $settings|Add-Member -NotePropertyName AutoAccount -NotePropertyValue $false -Force
 foreach($entry in @(@{Path=$config;Value=$settings},@{Path=$registration;Value=$private})){
  $candidate=$entry.Path+'.accounts-candidate';if(Test-Path -LiteralPath $candidate){throw 'Configuration candidate exists'}
  New-Item -ItemType File -Path $candidate|Out-Null;$candidates+=$candidate;Protect $candidate
  [IO.File]::WriteAllText($candidate,($entry.Value|ConvertTo-Json -Depth 30),(New-Object Text.UTF8Encoding($false)))
  Move-Item -LiteralPath $candidate -Destination $entry.Path -Force;Protect $entry.Path
 }
 foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 [pscustomobject]@{Installed=$true;RuntimeFiles=$allowed.Count;AutoAccount=$false;RegistrationEnabled=$true;PrivateConfigurationProtected=$true;Acceptance='Live checks pending'}|ConvertTo-Json -Compress
}catch{
 if($stopped){
  foreach($task in $tasks){Stop-ScheduledTask -TaskName $task};Start-Sleep -Seconds 4
  foreach($file in $saved){Copy-Item -LiteralPath $file.Save -Destination $file.Target -Force}
  foreach($path in $added){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
  foreach($path in $candidates){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
  # A runtime rollback must not reopen password-based automatic signup.
  $previous=Get-Content -LiteralPath $config -Raw -Encoding UTF8|ConvertFrom-Json
  $previous|Add-Member -NotePropertyName AutoAccount -NotePropertyValue $false -Force
  Protect $config
  [IO.File]::WriteAllText($config,($previous|ConvertTo-Json -Depth 30),(New-Object Text.UTF8Encoding($false)))
  foreach($task in @('Asgard10-Login','Asgard10-World','Asgard10-Zone-Mirage')){Start-ScheduledTask -TaskName $task}
 }
 throw
}
