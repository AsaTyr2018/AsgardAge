$ErrorActionPreference='Stop'
$secrets=[Console]::In.ReadLine() | ConvertFrom-Json
$file='C:\Asgard\Server\World\Config.Local.json'
if(Test-Path -LiteralPath $file){throw 'World local configuration exists; refusing overwrite'}
$config=@{
 Id=1;SecretKey=$secrets.ServerSecretKey
 Network=@{Host='192.168.1.63';Port=1239;NumConnections=10}
 ZoneNetwork=@{Host='127.0.0.1';Port=1240}
 GameBridge=@{Enabled=$false;Host='127.0.0.1';Port=1241}
 ClientNetwork=@{Enabled=$false;Host='127.0.0.1';Port=1239}
 PublicNetwork=@{Host='192.168.1.63';Port=1239}
 StreamNetwork=@{Host='192.168.1.63';Port=1250}
 WebApiNetwork=@{Host='127.0.0.1';Port=1280}
 LoginNetwork=@{Host='127.0.0.1';Port=1234}
 Connections=@{MySQLProvider=@{Database='aaemu_game';Host='127.0.0.1';Password=$secrets.DbWorldPassword;Port='3306';User='asgard_world'}}
 ClientData=@{Sources=@('C:/Asgard/Client/game_pak')}
} | ConvertTo-Json -Depth 10
$security=New-Object System.Security.AccessControl.FileSecurity
$security.SetAccessRuleProtection($true,$false)
foreach($sid in @('S-1-5-18','S-1-5-32-544')) {
 $id=New-Object System.Security.Principal.SecurityIdentifier($sid)
 $rule=New-Object System.Security.AccessControl.FileSystemAccessRule($id,'FullControl','Allow')
 [void]$security.AddAccessRule($rule)
}
$fs=New-Object System.IO.FileStream($file,[IO.FileMode]::CreateNew,[System.Security.AccessControl.FileSystemRights]::Write,[IO.FileShare]::None,4096,[IO.FileOptions]::None,$security)
try {$bytes=(New-Object Text.UTF8Encoding($false)).GetBytes($config);$fs.Write($bytes,0,$bytes.Length)} finally {$fs.Dispose()}
$configCheck=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
if($configCheck.Network.Host -ne '192.168.1.63' -or $configCheck.StreamNetwork.Host -ne '192.168.1.63' -or $configCheck.ZoneNetwork.Host -ne '127.0.0.1'){throw 'Config validation failed'}
if(Get-NetFirewallRule -Name 'Asgard10-World-LAN','Asgard10-Stream-LAN' -ErrorAction SilentlyContinue){throw 'World or stream firewall rule exists; inspect before proceeding'}
New-NetFirewallRule -Name 'Asgard10-World-LAN' -DisplayName 'Asgard 10 World LAN' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 1239 -LocalAddress 192.168.1.63 -RemoteAddress 192.168.1.0/24 -Profile Any | Out-Null
New-NetFirewallRule -Name 'Asgard10-Stream-LAN' -DisplayName 'Asgard10 Stream LAN' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 1250 -LocalAddress 192.168.1.63 -RemoteAddress 192.168.1.0/24 -Profile Any | Out-Null
Write-Output 'World and stream LAN bindings and firewall configured; internal communication on loopback; client data and ZoneHost setup pending.'
