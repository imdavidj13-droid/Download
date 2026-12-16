$ErrorActionPreference='Stop'
$env:LUMEN_REVIEW=(New-Item -ItemType Directory -Path review -Force).FullName
New-Item "$env:LOCALAPPDATA\Download" -ItemType Directory -Force | Out-Null
Copy-Item tests/visual/Review.cs src/Download.Desktop/
$file="src/Download.Desktop/App.xaml.cs"
(Get-Content $file -Raw).Replace('window.Activate();','window.Activate();window.RunReview();') | Set-Content $file
dotnet publish src/Download.Desktop/Download.Desktop.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained true -o review-build
if($LASTEXITCODE){throw 'Review build failed'}
$app=Start-Process "$PWD\review-build\Download.exe" -PassThru
if(!$app.WaitForExit(55000) -or $app.ExitCode){
  Get-Content "$env:LOCALAPPDATA\Download\startup-diagnostic.log"
  throw "Capture failed $($app.ExitCode)"
}
