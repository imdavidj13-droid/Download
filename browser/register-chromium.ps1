param(
  [Parameter(Mandatory=$true)][ValidatePattern('^[a-p]{32}$')][string[]]$ExtensionIds
)
$ErrorActionPreference = 'Stop'
$hostExe = Join-Path $PSScriptRoot 'browser-host\Lumen.BrowserHost.exe'
if (-not (Test-Path -LiteralPath $hostExe -PathType Leaf)) { throw 'Run this from the extracted Windows preview folder.' }
$hostExe = (Resolve-Path -LiteralPath $hostExe).Path
$data = Join-Path $env:LOCALAPPDATA 'Download'
New-Item -ItemType Directory -Path $data -Force | Out-Null
$manifestPath = Join-Path $data 'native-host.json'
$manifest = @{
  name='com.lumen.download'
  description='Lumen native browser bridge'
  path=$hostExe
  type='stdio'
  allowed_origins=@($ExtensionIds | Sort-Object -Unique | ForEach-Object { "chrome-extension://$_/" })
}
$json=$manifest | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText($manifestPath,$json,[System.Text.UTF8Encoding]::new($false))
foreach ($key in @('HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.lumen.download','HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.lumen.download')) {
  New-Item -Path $key -Force | Out-Null
  Set-Item -Path $key -Value $manifestPath
}
Write-Host 'Lumen browser host registered for the supplied extension IDs. Keep the preview files in their current location.'
