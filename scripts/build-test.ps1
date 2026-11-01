[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Solution = (Join-Path $PSScriptRoot "..\DeskPilot.sln"),
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$logDir = Join-Path $repoRoot "artifacts\logs"
New-Item -ItemType Directory -Force -Path $logDir | Out-Null

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw ".NET SDK was not found. Install the .NET 10 SDK before running this script."
}

$version = dotnet --version
"SDK: $version" | Tee-Object -FilePath (Join-Path $logDir "sdk.txt")

if (!$NoRestore) {
    dotnet restore $Solution -r win-x64 2>&1 | Tee-Object -FilePath (Join-Path $logDir "restore.log")
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed with exit code $LASTEXITCODE" }
}

dotnet build $Solution -c $Configuration --no-restore 2>&1 | Tee-Object -FilePath (Join-Path $logDir "build.log")
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }

foreach($project in @('Core','Infrastructure','Windows','Desktop')) {
    dotnet test (Join-Path $repoRoot "tests/DeskPilot.$project.Tests") -c $Configuration --no-build --no-restore --logger "trx;LogFileName=final-$project.trx" --results-directory (Join-Path $repoRoot 'artifacts/test-results') 2>&1 | Tee-Object -FilePath (Join-Path $logDir "final-test-$project.log")
    if ($LASTEXITCODE -ne 0) { throw "$project tests failed with exit code $LASTEXITCODE" }
}

Write-Host "Build and test completed. Raw logs: $logDir"
