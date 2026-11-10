$ErrorActionPreference = "Stop"
$contentDir = "Server/wwwroot/Content"
$webPublicContentDir = "Zepwire.Web/public/Content"

Write-Host "=== Publishing Agent & Desktop apps ===" -ForegroundColor Cyan

# 1. Publish Linux Agent & Desktop.Linux
$linuxAgentPublishDir = "Agent/bin/Release/net8.0/linux-x64/publish"
$linuxDesktopPublishDir = "$linuxAgentPublishDir/Desktop"

dotnet publish Agent/Agent.csproj -c Release -f net8.0 -r linux-x64 --no-self-contained
dotnet publish Desktop.Linux/Desktop.Linux.csproj -c Release -r linux-x64 --no-self-contained -o $linuxDesktopPublishDir

# Remove old zip files
@("Zepwire-Win-x64.zip", "Zepwire-Win-x86.zip", "Zepwire-Linux.zip") | ForEach-Object {
    $p1 = Join-Path $contentDir $_
    $p2 = Join-Path $webPublicContentDir $_
    if (Test-Path $p1) { Remove-Item $p1 -Force }
    if (Test-Path $p2) { Remove-Item $p2 -Force }
}

# Compress Linux agent package including Desktop binary
$linuxZipPath = "$contentDir/Zepwire-Linux.zip"
Compress-Archive -Path "$linuxAgentPublishDir/*" -DestinationPath $linuxZipPath -CompressionLevel Optimal
Write-Host "Packed Zepwire-Linux.zip" -ForegroundColor Green

# Sync to Zepwire.Web/public/Content
Copy-Item "$contentDir/*" "$webPublicContentDir/" -Recurse -Force
Write-Host "Synced installer files to $webPublicContentDir" -ForegroundColor Green

# Build Linux .bin installer package
& "$PSScriptRoot/build-bin.ps1"

Get-Item "$contentDir/Zepwire-Linux.zip", "$contentDir/Zepwire_LinuxAgent_x64.bin" | ForEach-Object {
    Write-Host "$($_.Name) => $([math]::Round($_.Length/1MB, 1)) MB"
}

