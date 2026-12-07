$ErrorActionPreference='Stop'
$client='C:\Asgard\Client';$zone='C:\Asgard\ZoneHostPackage';$bin=Join-Path $client 'Bin64'
foreach($name in @('AAEmu.ZoneHost.exe','x2game-dev_dedicate.dll')) {
 $source=Join-Path $zone $name;$target=Join-Path $bin $name
 if(Test-Path -LiteralPath $target) {
  if((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
   if($name -ne 'x2game-dev_dedicate.dll'){throw ('Existing client binary differs: '+$name)}
   Copy-Item -LiteralPath $source -Destination $target -Force
  }
 } else {Copy-Item -LiteralPath $source -Destination $target}
 if((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw ('Zone host file mismatch: '+$name)}
 Write-Output ($name+' verified')
}
$dbDir=Join-Path $client 'game\db';New-Item -ItemType Directory -Path $dbDir -Force | Out-Null
$source='C:\Asgard\Content\game_decrypted.sqlite3';$target=Join-Path $dbDir 'game_decrypted.sqlite3'
if(Test-Path -LiteralPath $target){throw 'Zone database already exists'}
Copy-Item -LiteralPath $source -Destination $target
if((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw 'Zone database copy mismatch'}
Write-Output 'ZoneHost binaries and separate zone database installed and verified.'
