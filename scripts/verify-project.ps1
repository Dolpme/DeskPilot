[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$required = @(
    "README.md",
    "README.zh-CN.md",
    "DeskPilot.sln",
    "Directory.Build.props",
    "Directory.Packages.props",
    "docs\PRD.md",
    "docs\ARCHITECTURE.md",
    "docs\DATA-MODEL.md",
    "docs\UI-DESIGN-SYSTEM.md",
    "docs\USER-GUIDE.md",
    "global.json"
)

$missing = @()
foreach ($item in $required) {
    if (-not (Test-Path (Join-Path $repoRoot $item))) { $missing += $item }
}
if ($missing.Count -gt 0) {
    throw "Missing required project files: $($missing -join ', ')"
}

$csprojFiles = Get-ChildItem -Path (Join-Path $repoRoot "src"), (Join-Path $repoRoot "tests") -Filter *.csproj -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
foreach ($file in $csprojFiles) {
    [xml]$projectXml = Get-Content -Raw $file.FullName
}

Write-Host "Project structure and project XML files passed basic verification."
Write-Host "This script does not replace dotnet restore/build/test."
