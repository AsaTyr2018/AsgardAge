param(
 [Parameter(Mandatory=$true)][string]$ClientGamePath,
 [Parameter(Mandatory=$true)][string]$TypesPath,
 [Parameter(Mandatory=$true)][string]$OutputPath,
 [string[]]$WorldNames=@('main_world')
)
# Export authored gathering locations. This never loads zones or changes doodads.
# Ignored/event-only placements are excluded; presence and harvest readiness are unknown.
$ErrorActionPreference='Stop'
$manifest=Get-Content -LiteralPath $TypesPath -Raw -Encoding UTF8 | ConvertFrom-Json
$types=$manifest.Types
if(-not $manifest.MapWorldsByZoneKey){throw 'Regenerate the resource manifest with resource_types.py: native map assignments are required'}
$lookup=@{};foreach($type in $types){$lookup[[string]$type.Id]=$true}
$nodes=New-Object 'System.Collections.Generic.List[object]'
$used=@{};$nextId=0
$pattern='(?ms)^doodad\r?\n(?<body>.*?)(?=^doodad\r?\n|\z)'
$pos='\bpos\s*\(\s*x\s+([-\d.eE+]+)\s*,\s*y\s+([-\d.eE+]+)\s*,\s*z\s+([-\d.eE+]+)\s*\)'
$culture=[Globalization.CultureInfo]::InvariantCulture
foreach($world in $WorldNames){
 if($world -notmatch '^[a-zA-Z0-9_]+$'){throw 'Invalid world name'}
 $cells=Join-Path $ClientGamePath ('worlds/'+$world+'/level_design/cells')
 if(-not(Test-Path -LiteralPath $cells)){throw ('Missing cells for '+$world)}
 # Match the game's explicit 64 m sector ownership, including partial cells.
 # Cell rectangles overlap across zones and cannot safely assign a map group.
 $xml=New-Object Xml.XmlDocument
 $xml.Load((Join-Path $ClientGamePath ('worlds/'+$world+'/world.xml')))
 $sectors=@{}
 foreach($zone in $xml.SelectNodes('//Zone')){
  $property=$manifest.MapWorldsByZoneKey.PSObject.Properties[[string]$zone.id]
  $mapWorld=if($property){[string]$property.Value}else{$world}
  foreach($cellNode in $zone.SelectNodes('cellList/cell')){
   foreach($sector in $cellNode.SelectNodes('sectorList/sector')){
    $sx=[int]$cellNode.x*16+[int]$sector.x;$sy=[int]$cellNode.y*16+[int]$sector.y
    $sectors[($sx.ToString()+','+$sy.ToString())]=@([uint32]$zone.id,$mapWorld)
   }
  }
 }
 foreach($cell in Get-ChildItem -LiteralPath $cells -Directory | Sort-Object Name){
  if($cell.Name -notmatch '^(\d+)_(\d+)$'){continue}
  $cx=[int]$Matches[1];$cy=[int]$Matches[2];$path=Join-Path $cell.FullName 'doodad.g'
  if(-not(Test-Path -LiteralPath $path)){continue}
  $ignored=@{}
  foreach($file in Get-ChildItem -LiteralPath $cell.FullName -Filter '*.g' | Where-Object {$_.Name -like 'doodad_open*' -or ($_.Name -like '*ignore*' -and $_.Name -like '*doodad*')}){
   foreach($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName),'\bdoodadType\s+(\d+)')){$ignored[$match.Groups[1].Value]=$true}
  }
  foreach($block in [regex]::Matches([IO.File]::ReadAllText($path),$pattern)){
   $body=$block.Groups['body'].Value;$type=[regex]::Match($body,'\btype\s+(\d+)').Groups[1].Value
   if(-not $lookup.ContainsKey($type) -or $ignored.ContainsKey($type)){continue}
   $p=[regex]::Match($body,$pos);if(-not $p.Success){continue}
   $x=$cx*1024+[double]::Parse($p.Groups[1].Value,$culture);$y=$cy*1024+[double]::Parse($p.Groups[2].Value,$culture);$z=[double]::Parse($p.Groups[3].Value,$culture)
   if([double]::IsNaN($x) -or [double]::IsInfinity($x) -or [double]::IsNaN($y) -or [double]::IsInfinity($y) -or [double]::IsNaN($z) -or [double]::IsInfinity($z)){throw 'Invalid resource coordinate'}
   $nextId++;$used[$type]=$true
   $owner=$sectors[(([Math]::Floor($x/64)).ToString($culture)+','+([Math]::Floor($y/64)).ToString($culture))]
   $zoneKey=0;$mapWorld=$world
   if($owner){$zoneKey=$owner[0];$mapWorld=$owner[1]}
   $nodes.Add([pscustomobject]@{Id=$nextId;TemplateId=[uint32]$type;World=$world;X=$x;Y=$y;Z=$z;ZoneKey=$zoneKey;MapWorld=$mapWorld})
  }
 }
}
if($nodes.Count -eq 0){throw 'No resource locations exported'}
$catalog=[ordered]@{Types=@($types | Where-Object {$used.ContainsKey([string]$_.Id)});Nodes=@($nodes.ToArray());GeneratedAt=[DateTimeOffset]::UtcNow.ToString('o');Source='Matching gameplay database and client level-pack placements; potential locations, not live harvest status.'}
$full=[IO.Path]::GetFullPath($OutputPath);$candidate=$full+'.candidate'
if((Test-Path -LiteralPath $full) -or (Test-Path -LiteralPath $candidate)){throw 'Output or candidate already exists; choose a fresh staging path'}
[IO.File]::WriteAllText($candidate,($catalog|ConvertTo-Json -Depth 6 -Compress),(New-Object Text.UTF8Encoding($false)))
Move-Item -LiteralPath $candidate -Destination $full
[pscustomobject]@{Types=$catalog.Types.Count;Nodes=$nodes.Count;Sha256=(Get-FileHash -LiteralPath $full).Hash}|ConvertTo-Json -Compress
