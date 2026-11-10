# build-all.ps1
# Full Release build of all Zepwire projects.
# Produces production-ready binaries at version defined in Directory.Build.props.

$ErrorActionPreference = "Stop"

[xml]$props    = Get-Content "$PSScriptRoot\Directory.Build.props"
$appVersion    = $props.Project.PropertyGroup.Version
Write-Host "=== Zepwire v$appVersion -- Full Release Build ===" -ForegroundColor Cyan

dotnet build Desktop.Win/Desktop.Win.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build Agent/Agent.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet build Server/Server.csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

dotnet publish Setup/Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "`n=== Build complete for v$appVersion ===" -ForegroundColor Green
