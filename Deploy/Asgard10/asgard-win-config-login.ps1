$ErrorActionPreference='Stop'
$secrets=[Console]::In.ReadLine() | ConvertFrom-Json
$file='C:\Asgard\Server\Login\Config.Local.json'
if(Test-Path -LiteralPath $file){throw 'Login local configuration exists; refusing overwrite'}
$config=@{
 SecretKey=$secrets.ServerSecretKey; AutoAccount=$false; SkipHostResolve=$true
 InternalNetwork=@{Host='127.0.0.1';Port=1234}
 Network=@{Host='127.0.0.1';Port=1237;NumConnections=10}
 KoreaAuth=@{Enabled=$true;Rounds=100000}
 Connections=@{MySQLProvider=@{Database='aaemu_login';Host='127.0.0.1';Password=$secrets.DbLoginPassword;Port='3306';User='asgard_login'}}
 GameServers=@(@{Host='192.168.1.63';Id=1;Name='Asgard';Port=1239})
} | ConvertTo-Json -Depth 10
$dir=Split-Path $file
$security=New-Object System.Security.AccessControl.FileSecurity
$security.SetAccessRuleProtection($true,$false)
foreach($sid in @('S-1-5-18','S-1-5-32-544')) {
 $id=New-Object System.Security.Principal.SecurityIdentifier($sid)
 $rule=New-Object System.Security.AccessControl.FileSystemAccessRule($id,'FullControl','Allow')
 [void]$security.AddAccessRule($rule)
}
$fs=New-Object System.IO.FileStream($file,[IO.FileMode]::CreateNew,[System.Security.AccessControl.FileSystemRights]::Write,[IO.FileShare]::None,4096,[IO.FileOptions]::None,$security)
try { $bytes=(New-Object Text.UTF8Encoding($false)).GetBytes($config);$fs.Write($bytes,0,$bytes.Length) } finally {$fs.Dispose()}
$parsed=Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
if($parsed.AutoAccount -or $parsed.Network.Host -ne '127.0.0.1'){throw 'Config validation failed'}
Write-Output 'Login configuration created with restricted ACL, local database, auto-account disabled, and loopback-only listeners.'
