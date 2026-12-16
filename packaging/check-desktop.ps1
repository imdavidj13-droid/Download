param([string]$Target)
$ErrorActionPreference='Stop'
try {
  dotnet run --no-build --project tests/Download.Smoke/Download.Smoke.csproj -c Release -- --background-ci "$Target\Download.exe"
  if($LASTEXITCODE){throw 'Background operation failed'}
} catch {
  $log="$env:LOCALAPPDATA\Download\startup-diagnostic.log"
  if(Test-Path $log){Get-Content $log}
  Get-WinEvent -FilterHashtable @{LogName="Application";StartTime=(Get-Date).AddMinutes(-3)} -ErrorAction SilentlyContinue | Where-Object {$_.Message -like '*Download.exe*'} | Select-Object -First 4 -ExpandProperty Message
  throw
}
