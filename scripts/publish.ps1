param([switch]$NoRestore)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    New-Item -ItemType Directory -Force -Path artifacts/staging,artifacts/logs | Out-Null
    $extra=@();if($NoRestore){$extra+=@('--no-restore')}
    & dotnet publish src/DeskPilot.Desktop -c Release -r win-x64 --self-contained true -o artifacts/staging/release @extra *> artifacts/logs/publish-desktop.log
    if($LASTEXITCODE -ne 0){throw 'Desktop publish failed. See artifacts/logs/publish-desktop.log'}
    & (Join-Path $PSScriptRoot 'third-party-notices.ps1')
    $payload=Join-Path $root 'artifacts/staging/payload.zip'
    if(Test-Path -LiteralPath $payload){Remove-Item -LiteralPath $payload}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'artifacts/staging/release'),$payload,[IO.Compression.CompressionLevel]::Optimal,$false)
    & dotnet publish src/DeskPilot.Installer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/staging/installer @extra *> artifacts/logs/publish-installer.log
    if($LASTEXITCODE -ne 0){throw 'Installer publish failed. See artifacts/logs/publish-installer.log'}
} finally {Pop-Location}
