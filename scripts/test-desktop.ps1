param([string]$Executable = (Join-Path $PSScriptRoot '../src/DeskPilot.Desktop/bin/Release/net10.0-windows/DeskPilot.exe'))
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Executable)) { throw 'DeskPilot production executable is missing.' }
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $root ('artifacts/test-data/desktop-' + [Guid]::NewGuid().ToString('N'))
$p = Start-Process -FilePath $Executable -ArgumentList @('--isolated', '--data-dir', ('"' + $data + '"')) -PassThru -WindowStyle Normal
try {
    $deadline = (Get-Date).AddSeconds(20)
    do { Start-Sleep -Milliseconds 250; $p.Refresh() } while (!$p.HasExited -and $p.MainWindowTitle -notlike '*DeskPilot*' -and (Get-Date) -lt $deadline)
    if ($p.HasExited) { throw "DeskPilot exited unexpectedly: $($p.ExitCode)" }
    if ($p.MainWindowTitle -notlike '*DeskPilot*') { throw 'DeskPilot did not expose its main window.' }
    $duplicate = Start-Process -FilePath $Executable -ArgumentList @('--isolated', '--data-dir', ('"' + $data + '"')) -PassThru -WindowStyle Hidden
    if (!$duplicate.WaitForExit(5000) -or $duplicate.ExitCode -ne 0) { throw 'Duplicate instance was not rejected cleanly.' }
    if (!(Test-Path (Join-Path $data 'deskpilot.db'))) { throw 'The local database was not created.' }
    [pscustomobject]@{ MainWindow=$p.MainWindowTitle; DuplicateExitCode=$duplicate.ExitCode; DataDirectory=$data; PrivateBytes=$p.PrivateMemorySize64 } | ConvertTo-Json
    & $Executable --isolated --data-dir $data --exit
    if(!$p.WaitForExit(10000)){throw 'Graceful shutdown did not finish.'}
    if(!(Select-String -LiteralPath (Join-Path $data 'runtime.log') -Pattern 'Clean shutdown' -Quiet)){throw 'Pending state was not flushed on exit.'}
} finally { if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() } }
