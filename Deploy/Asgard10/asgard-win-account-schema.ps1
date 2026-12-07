$ErrorActionPreference='Stop'
$secrets=[Console]::In.ReadLine() | ConvertFrom-Json
function Invoke-WorldSql([string]$sql) {
 $psi=New-Object Diagnostics.ProcessStartInfo
 $psi.FileName='C:\Asgard\MySQLPackage\mysql-8.0.46-winx64\bin\mysql.exe'
 $psi.Arguments='--protocol=tcp --host=127.0.0.1 --batch --skip-column-names --user=asgard_world aaemu_game'
 $psi.UseShellExecute=$false;$psi.RedirectStandardInput=$true;$psi.RedirectStandardOutput=$true;$psi.RedirectStandardError=$true;$psi.CreateNoWindow=$true
 $psi.EnvironmentVariables['MYSQL_PWD']=$secrets.DbWorldPassword
 $p=[Diagnostics.Process]::Start($psi);$stdout=$p.StandardOutput.ReadToEndAsync();$stderr=$p.StandardError.ReadToEndAsync()
 $p.StandardInput.WriteLine($sql);$p.StandardInput.Close();$p.WaitForExit()
 if($p.ExitCode -ne 0){throw ('World schema operation failed, exit '+$p.ExitCode)}
 return $stdout.Result.Trim()
}
$dir='C:\Asgard\Source\SQL\updates'
$first=Get-Content -LiteralPath (Join-Path $dir '2026-07-30_aaemu_game_account_attributes.sql') -Raw
[void](Invoke-WorldSql $first)
$check=Invoke-WorldSql "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='aaemu_game' AND table_name='account_attributes' AND column_name='starts';"
if($check -eq '0') {
 $second=Get-Content -LiteralPath (Join-Path $dir '2026-07-30_zz_aaemu_game_account_attribute_starts.sql') -Raw
 [void](Invoke-WorldSql $second)
} elseif($check -ne '1'){throw 'Unexpected account attribute column count'}
$check=Invoke-WorldSql "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema='aaemu_game' AND table_name='account_attributes' AND column_name='starts';"
if($check -ne '1'){throw 'Account attribute migration verification failed'}
Write-Output 'Required account_attributes table and starts column verified.'
