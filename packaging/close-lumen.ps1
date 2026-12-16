param(
    [Parameter(Mandatory=$true)][string]$InstallDir,
    [switch]$ForceClose
)
$ErrorActionPreference='Stop'
try {
    $root=[IO.Path]::GetFullPath($InstallDir)
    $paths=@(
        [IO.Path]::Combine($root,'Download.exe'),
        [IO.Path]::Combine($root,'browser-host','Lumen.BrowserHost.exe')
    )
    function Get-LumenProcesses {
        Get-CimInstance Win32_Process -Filter "Name='Download.exe' OR Name='Lumen.BrowserHost.exe'" |
            Where-Object { $_.ExecutablePath -and ($paths -contains $_.ExecutablePath) }
    }
    function Wait-Closed([int]$Seconds){
        $timer=[Diagnostics.Stopwatch]::StartNew()
        do {
            $remaining=@(Get-LumenProcesses)
            if($remaining.Count -eq 0){return $true}
            Start-Sleep -Milliseconds 300
        } while($timer.Elapsed.TotalSeconds -lt $Seconds)
        return $false
    }
    $running=@(Get-LumenProcesses)
    if(!$running.Count){exit 0}
    $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    try {
        $signal=[Threading.EventWaitHandle]::OpenExisting("Local\Lumen.Shutdown.$sid")
        try { [void]$signal.Set() } finally { $signal.Dispose() }
    } catch [Threading.WaitHandleCannotBeOpenedException] {
        # Legacy versions do not support the signal.
    }
    if(Wait-Closed 15){exit 0}
    if(!$ForceClose){exit 2}
    # Explicitly approved fallback. Recheck paths immediately before termination.
    $running=@(Get-LumenProcesses)
    foreach($candidate in $running){
        $p=Get-Process -Id $candidate.ProcessId -ErrorAction SilentlyContinue
        if($p -and $p.Path -and ($paths -contains $p.Path)){
            Stop-Process -InputObject $p -Force -ErrorAction Stop
        }
    }
    if(Wait-Closed 5){exit 0}
    exit 2
} catch {
    Write-Error $_ -ErrorAction Continue
    exit 3
}
