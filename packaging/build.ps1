$ErrorActionPreference='Stop'
$version="0.6.$env:GITHUB_RUN_NUMBER"
$root=(Resolve-Path artifacts/Download).Path
$dist=(New-Item dist -ItemType Directory -Force).FullName
$archive="$dist/Lumen-Windows-x64.7z"
Copy-Item runtime/* $root -Recurse -Force
Copy-Item packaging/README.txt $root
Set-Content "$root/version.txt" "$version $env:GITHUB_SHA"
foreach ($file in 'Download.exe','browser-host/Lumen.BrowserHost.exe','ffmpeg.exe','licenses/ffmpeg-source.tar.gz','licenses/COPYING.LGPLv2.1','themes/builtin/light.json','themes/builtin/dark.json','extension/manifest.json','firefox/manifest.json','coreclr.dll') {
  if(!(Test-Path "$root/$file")){throw "Missing $file"}
}
function Check-Tree($target){
  foreach($file in Get-ChildItem $root -Recurse -File){
    $rel=[IO.Path]::GetRelativePath($root,$file.FullName)
    if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$target/$rel").Hash){throw "Mismatch $rel"}
  }
}
$compiler="${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if(!(Test-Path $compiler)){choco install innosetup -y --no-progress}
& $compiler /Qp "/DVersion=$version" packaging/Lumen.iss
if($LASTEXITCODE){throw 'Inno Setup failed'}
Push-Location $dist
7z a -t7z -mx=3 -mmt=2 -bso0 $archive 'LumenSetup.exe'
if($LASTEXITCODE){throw 'Archive creation failed'}
Pop-Location
7z t $archive
if($LASTEXITCODE){throw 'Archive test failed'}
7z x -bso0 $archive "-o$env:RUNNER_TEMP/extracted"
if($LASTEXITCODE){throw 'Archive extraction failed'}
if((Get-ChildItem "$env:RUNNER_TEMP/extracted").Count -ne 1 -or (Get-FileHash "$env:RUNNER_TEMP/extracted/LumenSetup.exe").Hash -ne (Get-FileHash "$dist/LumenSetup.exe").Hash){throw 'Installer hash mismatch'}
$target="$env:RUNNER_TEMP\Lumen Test"
function Invoke-Setup($file,$options){
  $process=Start-Process $file -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $options" -PassThru -Wait
  if($process.ExitCode){throw "Installer exit $($process.ExitCode)"}
}
$profileDir="$env:LOCALAPPDATA\Download"
New-Item $profileDir -ItemType Directory -Force | Out-Null
Set-Content "$profileDir/upgrade-check" 'retain'
foreach($pass in 1,2){
  Invoke-Setup "$dist/LumenSetup.exe" "/DIR=`"$target`""
  Check-Tree $target
  foreach($browser in 'Google\Chrome','Microsoft\Edge','Mozilla','BraveSoftware\Brave-Browser','Opera Software'){
    $key="HKCU:\Software\$browser\NativeMessagingHosts\com.lumen.download"
    $manifest=(Get-Item $key).GetValue('')
    $hostInfo=Get-Content $manifest -Raw|ConvertFrom-Json
    if($hostInfo.path -ne "$target\browser-host\Lumen.BrowserHost.exe"){throw 'Host path mismatch'}
  }
}
./packaging/check-desktop.ps1 -Target $target
$desktop=Start-Process "$target\Download.exe" -PassThru
try{
  for($i=0;$i -lt 30;$i++){
    Start-Sleep -Seconds 1
    $desktop.Refresh()
    if($desktop.HasExited){throw "Installed app exited with $($desktop.ExitCode)"}
    if($desktop.MainWindowHandle -ne 0){break}
  }
  if(!$desktop.MainWindowHandle){throw 'No Lumen window'}
  $second=Start-Process "$target\Download.exe" -PassThru
  if(!$second.WaitForExit(15000)){throw 'Second instance remained open'}
  node tests/browser/installed.cjs $target
  if($LASTEXITCODE){throw 'Native bridge test failed'}
  # Upgrade while the desktop process is still running; setup must request a
  # real exit rather than treating a hidden window as a closed application.
  Invoke-Setup "$dist/LumenSetup.exe" "/DIR=`"$target`""
  if(!$desktop.WaitForExit(15000)){throw 'Upgrade did not close the running Lumen process'}
  Check-Tree $target

}finally{
  if(!$desktop.HasExited){Stop-Process -Id $desktop.Id -Force; $desktop.WaitForExit()}
}
Invoke-Setup "$target/unins000.exe" ''
if((Test-Path "$target/Download.exe") -or (Test-Path $key) -or !(Test-Path "$profileDir/upgrade-check")){throw 'Uninstall verification failed'}
Get-Item "$dist/LumenSetup.exe","$dist/Lumen-Windows-x64.7z" | ForEach-Object { "$((Get-FileHash $_.FullName).Hash.ToLower())  $($_.Name)" } | Set-Content "$dist/SHA256SUMS.txt" -Encoding ascii
@"
Lumen $version — Windows x64 development preview
Commit $env:GITHUB_SHA

Run LumenSetup.exe directly or extract the identical installer from Lumen-Windows-x64.7z. Setup includes the self-contained Windows runtime, FFmpeg with source and notices, browser host, extensions and themes. See README.txt for browser setup.

Unsigned test build. Only save media you have permission to download. Clear on-demand streams only. Browser extensions require user activation. Live site support and interactive Windows compatibility are still under test.
"@ | Set-Content "$dist/ReleaseNotes.txt"
