param([string]$Installer=(Join-Path $PSScriptRoot '../artifacts/staging/installer/DeskPilot-Setup.exe'))
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $Installer)){throw 'Installer executable is missing.'}
$root=Split-Path $PSScriptRoot -Parent
$target=Join-Path $root ('artifacts/test-data/install-'+[Guid]::NewGuid().ToString('N'))
function Run-Installer([string[]]$Arguments) {
    $p=Start-Process -FilePath $Installer -ArgumentList ($Arguments+@('--quiet','--no-shell','--install-dir',('"'+$target+'"'))) -PassThru -WindowStyle Hidden
    if(!$p.WaitForExit(60000)){throw 'Installer timed out.'}
    if($p.ExitCode -ne 0){throw "Installer failed: $($p.ExitCode)"}
}
Run-Installer @()
if(!(Test-Path (Join-Path $target 'DeskPilot.exe'))){throw 'Installed executable is missing.'}
$first=(Get-FileHash (Join-Path $target 'DeskPilot.exe') -Algorithm SHA256).Hash
Run-Installer @()
if((Get-FileHash (Join-Path $target 'DeskPilot.exe') -Algorithm SHA256).Hash -ne $first){throw 'Upgrade changed identical payload unexpectedly.'}
& (Join-Path $PSScriptRoot 'test-desktop.ps1') -Executable (Join-Path $target 'DeskPilot.exe')
$sentinel=Join-Path $target 'personal-file.txt'
Set-Content -LiteralPath $sentinel -Value 'Preserve unknown files during uninstall.'
$uninstaller=Join-Path $target 'DeskPilot.Uninstall.exe'
$uninstall=Start-Process -FilePath $uninstaller -ArgumentList @('--quiet','--no-shell') -PassThru -WindowStyle Hidden
if(!$uninstall.WaitForExit(15000)-or $uninstall.ExitCode -ne 0){throw 'Installed uninstaller failed.'}
$deadline=(Get-Date).AddSeconds(20)
while((Test-Path (Join-Path $target 'DeskPilot.exe'))-and (Get-Date)-lt $deadline){Start-Sleep -Milliseconds 250}
if(Test-Path (Join-Path $target 'DeskPilot.exe')){throw 'Uninstall left the app executable.'}
if(!(Test-Path $sentinel)){throw 'Uninstall removed an unknown file.'}
[pscustomobject]@{Install='PASS';Upgrade='PASS';Uninstall='PASS';UnknownFilePreserved='PASS';Target=$target}|ConvertTo-Json
