$ErrorActionPreference='Stop'
$client='C:\Asgard\Client';$cfg=Join-Path $client 'game\config\dedicated.cfg'
if(-not (Test-Path -LiteralPath (Join-Path $client 'game\worlds'))){throw 'World data directory missing'}
if(-not (Test-Path -LiteralPath $cfg)){throw 'Baseline dedicated config missing'}
$content=@'
sys_dedicated_server = 1
e_render = 0
r_Driver = "Null"
r_Width = 64
r_Height = 64
world_serveraddr = "127.0.0.1"
world_serverport = 1240
log_Verbosity = 3
db_location = "game/db/game_decrypted.sqlite3"
locale = "en_us"
bot_account = Test
cl_account = Test
cl_shadow = 1234
cl_account_id = 1
cl_serveraddr = 192.168.1.63
auth_serveraddr = 192.168.1.63
auth_serverport = 1237
editor_serveraddr = 127.0.0.1
editor_server_branch_addr = 127.0.0.1
cl_serverport = 1239
e_cbuffer = 0
e_time_of_day_engine_update = 0
e_phys_foliage = 0
e_vegetation_min_size = 1
e_vegetation_create_collision_only = 1
e_stream_cgf = 1
prefab_use_mmf = 1
p_notify_epsilon_living = 0.05
ca_thread = 0
ca_UnloadAnim = 0
min_time_step = 0
log_includeMemory = 1
sys_console_draw_always = 0
'@
[IO.File]::WriteAllText($cfg,$content,[Text.Encoding]::ASCII)
$world='C:\Asgard\Server\World\Config.Local.json'
$o=Get-Content -LiteralPath $world -Raw | ConvertFrom-Json
$o | Add-Member -NotePropertyName 'GameContentRoot' -NotePropertyValue 'C:\Asgard\Server\World' -Force
$o | Add-Member -NotePropertyName 'ZoneGameDataRoot' -NotePropertyValue 'C:\Asgard\Client\game' -Force
$zone=@{Enabled=$true;Executable='C:\Asgard\Client\Bin64\AAEmu.ZoneHost.exe';WorkingDirectory='C:\Asgard\Client\Bin64';NativeDll='C:\Asgard\Client\Bin64\x2game-dev_dedicate.dll';DbLocation='game/db/game_decrypted.sqlite3';WorldIp='127.0.0.1';WorldPort=1240;RuntimeLogRoot='C:\Asgard\ZoneLogs'}
$o | Add-Member -NotePropertyName 'ZoneHost' -NotePropertyValue $zone -Force
[IO.File]::WriteAllText($world,($o | ConvertTo-Json -Depth 10),(New-Object Text.UTF8Encoding($false)))
Write-Output 'ZoneHost and internal relay configuration prepared; world LAN address unchanged.'
Get-ChildItem (Join-Path $client 'game\worlds') -Directory | Select-Object -First 12 -ExpandProperty Name
