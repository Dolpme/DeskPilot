param([switch]$NoRestore)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
function Remove-UnusedSatelliteResources([string]$directory) {
    $publishRoot = (Resolve-Path -LiteralPath $directory).Path
    foreach ($culture in @('cs','de','es','fr','it','ja','ko','pl','pt-BR','ru','tr','zh-Hant')) {
        $candidate = Join-Path $publishRoot $culture
        if (-not (Test-Path -LiteralPath $candidate -PathType Container)) { continue }
        $resolved = (Resolve-Path -LiteralPath $candidate).Path
        if (-not $resolved.StartsWith($publishRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Satellite cleanup escaped the publish directory.'
        }
        $files = @(Get-ChildItem -LiteralPath $resolved -Recurse -File)
        if ($files | Where-Object { $_.Name -notlike '*.resources.dll' }) {
            throw "Unexpected content in satellite directory: $culture"
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
Push-Location $root
try {
    New-Item -ItemType Directory -Force -Path artifacts/staging,artifacts/logs | Out-Null
    $extra=@();if($NoRestore){$extra+=@('--no-restore')}
    & dotnet publish src/DeskPilot.Desktop -c Release -r win-x64 --self-contained true -o artifacts/staging/release @extra *> artifacts/logs/publish-desktop.log
    if($LASTEXITCODE -ne 0){throw 'Desktop publish failed. See artifacts/logs/publish-desktop.log'}
    Remove-UnusedSatelliteResources (Join-Path $root 'artifacts/staging/release')
    & (Join-Path $PSScriptRoot 'third-party-notices.ps1')
    $payload=Join-Path $root 'artifacts/staging/payload.zip'
    if(Test-Path -LiteralPath $payload){Remove-Item -LiteralPath $payload}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'artifacts/staging/release'),$payload,[IO.Compression.CompressionLevel]::Optimal,$false)
    & dotnet publish src/DeskPilot.Installer -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/staging/installer @extra *> artifacts/logs/publish-installer.log
    if($LASTEXITCODE -ne 0){throw 'Installer publish failed. See artifacts/logs/publish-installer.log'}
} finally {Pop-Location}
