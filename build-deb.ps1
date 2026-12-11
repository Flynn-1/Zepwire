# build-deb.ps1
# Builds Debian/Ubuntu/Kali .deb package for Zepwire Agent.

$ErrorActionPreference = "Stop"
$version = "7.8.0"
$contentDir = "$PSScriptRoot/Server/wwwroot/Content"
$webPublicContentDir = "$PSScriptRoot/Zepwire.Web/public/Content"
$stagingDir = "$PSScriptRoot/build_output/deb_staging"

Write-Host "=== Building Zepwire Agent .deb Package v$version ===" -ForegroundColor Cyan

# 1. Publish Linux binaries if needed
$agentPublishDir = "$PSScriptRoot/Agent/bin/Release/net10.0/linux-x64/publish"
$desktopPublishDir = "$agentPublishDir/Desktop"

if (-not (Test-Path "$agentPublishDir/Zepwire_Agent")) {
    Write-Host "Publishing Agent for linux-x64..." -ForegroundColor Yellow
    dotnet publish "$PSScriptRoot/Agent/Agent.csproj" -c Release -f net10.0 -r linux-x64 --no-self-contained
}

if (-not (Test-Path "$desktopPublishDir/Zepwire_Desktop")) {
    Write-Host "Publishing Desktop.Linux for linux-x64..." -ForegroundColor Yellow
    dotnet publish "$PSScriptRoot/Desktop.Linux/Desktop.Linux.csproj" -c Release -r linux-x64 --no-self-contained -o $desktopPublishDir
}

# 2. Clean & recreate staging directory
if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
New-Item -ItemType Directory -Path "$stagingDir/DEBIAN" -Force | Out-Null
New-Item -ItemType Directory -Path "$stagingDir/usr/share/zepwire/Agent" -Force | Out-Null
New-Item -ItemType Directory -Path "$stagingDir/etc/systemd/system" -Force | Out-Null

# 3. Copy binaries into /usr/share/zepwire/Agent
Copy-Item "$agentPublishDir/*" "$stagingDir/usr/share/zepwire/Agent/" -Recurse -Force

# 4. Create DEBIAN/control
$controlContent = @"
Package: zepwire-agent
Version: $version
Section: utils
Priority: optional
Architecture: amd64
Depends: unzip, libicu-dev | libicu72 | libicu70 | libicu67 | libicu66, libssl-dev, uuid-runtime
Maintainer: Zepwire Support <support@zepwire.com>
Description: Zepwire Remote Management Agent
 Zepwire agent for remote monitoring, management, interactive terminal, chat, and remote control on Linux.

"@
[System.IO.File]::WriteAllText("$stagingDir/DEBIAN/control", $controlContent.Replace("`r`n", "`n"))

# 5. Create DEBIAN/postinst script
$postinstContent = @"
#!/bin/bash
set -e

chmod +x /usr/share/zepwire/Agent/Zepwire_Agent 2>/dev/null || true
chmod +x /usr/share/zepwire/Agent/Desktop/Zepwire_Desktop 2>/dev/null || true

systemctl daemon-reload 2>/dev/null || true
systemctl enable zepwire-agent.service 2>/dev/null || true

if [ -f /usr/share/zepwire/Agent/ConnectionInfo.json ]; then
    systemctl restart zepwire-agent.service 2>/dev/null || true
fi

exit 0
"@
[System.IO.File]::WriteAllText("$stagingDir/DEBIAN/postinst", $postinstContent.Replace("`r`n", "`n"))

# 6. Create systemd unit file
$systemdContent = @"
[Unit]
Description=Zepwire Agent Service
After=network.target

[Service]
Type=simple
WorkingDirectory=/usr/share/zepwire/Agent
ExecStart=/usr/share/zepwire/Agent/Zepwire_Agent
Restart=always
RestartSec=5
User=root
Environment=DOTNET_ROOT=/usr/share/dotnet
Environment=PATH=/usr/share/dotnet:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin

[Install]
WantedBy=multi-user.target
"@
[System.IO.File]::WriteAllText("$stagingDir/etc/systemd/system/zepwire-agent.service", $systemdContent.Replace("`r`n", "`n"))

# 7. Copy staging folder into running Docker container to run dpkg-deb
Write-Host "Building .deb package using dpkg-deb inside Docker..." -ForegroundColor Yellow
docker exec zepwire rm -rf /tmp/deb_staging 2>$null
docker cp "$stagingDir" zepwire:/tmp/deb_staging
docker exec zepwire chmod 755 /tmp/deb_staging/DEBIAN/postinst
docker exec zepwire chmod -R 755 /tmp/deb_staging/usr/share/zepwire/Agent
docker exec zepwire dpkg-deb --build /tmp/deb_staging /tmp/zepwire-agent_${version}_amd64.deb

# 8. Copy built .deb package back to host Content directories
$debFilename = "zepwire-agent_${version}_amd64.deb"
$debPath = "$contentDir/$debFilename"
$debAliasPath = "$contentDir/Zepwire-Ubuntu-x64.deb"

docker cp zepwire:/tmp/$debFilename $debPath
Copy-Item $debPath $debAliasPath -Force
Copy-Item $debPath "$webPublicContentDir/$debFilename" -Force
Copy-Item $debPath "$webPublicContentDir/Zepwire-Ubuntu-x64.deb" -Force

Write-Host "=== Successfully built .deb package ===" -ForegroundColor Green
Get-Item $debPath | ForEach-Object {
    Write-Host "$($_.Name) => $([math]::Round($_.Length/1MB, 1)) MB"
}
