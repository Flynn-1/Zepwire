# build-bin.ps1
# Builds self-contained ManageEngine-style Zepwire_LinuxAgent_x64.bin installer for Linux.

$ErrorActionPreference = "Stop"
$version = "7.8.0"
$contentDir = "$PSScriptRoot/Server/wwwroot/Content"
$webPublicContentDir = "$PSScriptRoot/Zepwire.Web/public/Content"
$outputBinPath = "$contentDir/Zepwire_LinuxAgent_x64.bin"
$webOutputBinPath = "$webPublicContentDir/Zepwire_LinuxAgent_x64.bin"

Write-Host "=== Building Zepwire Agent Linux .bin Installer v$version ===" -ForegroundColor Cyan

# 1. Publish Linux Agent & Desktop.Linux binaries
$agentPublishDir = "$PSScriptRoot/Agent/bin/Release/net10.0/linux-x64/publish"
$desktopPublishDir = "$agentPublishDir/Desktop"

Write-Host "Publishing Agent for linux-x64..." -ForegroundColor Yellow
dotnet publish "$PSScriptRoot/Agent/Agent.csproj" -c Release -f net10.0 -r linux-x64 --no-self-contained -o $agentPublishDir

Write-Host "Publishing Desktop.Linux for linux-x64..." -ForegroundColor Yellow
dotnet publish "$PSScriptRoot/Desktop.Linux/Desktop.Linux.csproj" -c Release -r linux-x64 --no-self-contained -o $desktopPublishDir

# 2. Create tar.gz payload in a temporary location
$tempTarPath = "$env:TEMP/zepwire-linux-payload.tar.gz"
if (Test-Path $tempTarPath) { Remove-Item $tempTarPath -Force }

Write-Host "Creating tar.gz archive of published agent..." -ForegroundColor Yellow
# Using tar command available in Windows PowerShell / Command Line
tar -czf $tempTarPath -C $agentPublishDir .

# 3. Create self-extracting bash installer header
$headerScript = @"
#!/bin/bash
# =============================================================================
#  Zepwire Remote Management Agent - Universal Linux (x64) Installer
#  Version  : $version
#  Platform : Universal Linux (x86_64) - Systemd
#
#  ManageEngine-style self-contained installer script.
#  HostName= and Organization= below are dynamically set or overridden by args.
# =============================================================================
set -e

ZEPWIRE_VERSION="$version"
PRODUCT_NAME="Zepwire Agent"
INSTALL_DIR="/usr/local/zepwire/Agent"
SYSTEMD_DIR="/etc/systemd/system"
SERVICE_NAME="zepwire-agent.service"

# Dynamic or injected configuration
HostName=""
Organization=""

# Color Output
RED='\033[1;31m'
GREEN='\033[1;32m'
YELLOW='\033[1;33m'
CYAN='\033[1;36m'
NC='\033[0m'

info()    { echo -e "\${CYAN}[INFO]\${NC}  $*"; }
success() { echo -e "\${GREEN}[OK]\${NC}    $*"; }
warn()    { echo -e "\${YELLOW}[WARN]\${NC}  $*"; }
die()     { echo -e "\${RED}[ERROR]\${NC} $*" >&2; exit 1; }

# Parse arguments if passed
while [[ `$# -gt 0 ]]; do
  case `$1 in
    --server|--host|-s)
      HostName="`$2"
      shift 2
      ;;
    --org|--org-id|-o)
      Organization="`$2"
      shift 2
      ;;
    --dir|-d)
      INSTALL_DIR="`$2"
      shift 2
      ;;
    --help|-h)
      echo "Usage: sudo bash `$0 [--server <URL>] [--org <ORG_ID>] [--dir <INSTALL_PATH>]"
      exit 0
      ;;
    *)
      shift
      ;;
  esac
done

echo ""
echo -e "\${CYAN}============================================================\${NC}"
echo -e "\${CYAN}  \$PRODUCT_NAME Installer v\$ZEPWIRE_VERSION\${NC}"
echo -e "\${CYAN}  Platform : Universal Linux x64\${NC}"
echo -e "\${CYAN}============================================================\${NC}"
echo ""

# Pre-flight check
[ "`$EUID" -ne 0 ] && die "Must be run as root. Use: sudo bash `$0"

if [ -z "\$HostName" ]; then
    read -p "Enter Zepwire Server URL (e.g. https://zepwire.yourdomain.com:5000): " HostName
fi
[ -z "\$HostName" ] && die "Server URL is required."
HostName="\${HostName%/}"

if [ -z "\$Organization" ]; then
    Organization="0"
fi

info "Server  : \$HostName"
info "Org ID  : \$Organization"
info "Target  : \$INSTALL_DIR"

# Ensure dependencies
info "[1/4] Checking system dependencies..."
if command -v apt-get >/dev/null 2>&1; then
    export DEBIAN_FRONTEND=noninteractive
    apt-get update -qq || true
    apt-get install -y -qq curl libicu-dev libssl-dev uuid-runtime tar >/dev/null 2>&1 || true
elif command -v dnf >/dev/null 2>&1; then
    dnf install -y -q libicu openssl tar >/dev/null 2>&1 || true
elif command -v yum >/dev/null 2>&1; then
    yum install -y -q libicu openssl tar >/dev/null 2>&1 || true
elif command -v pacman >/dev/null 2>&1; then
    pacman -Sy --noconfirm icu openssl tar >/dev/null 2>&1 || true
fi

# Stop existing service if running
info "[2/4] Stopping existing service if active..."
systemctl stop \$SERVICE_NAME 2>/dev/null || true

# Extract self-contained payload
info "[3/4] Extracting payload to \$INSTALL_DIR..."
mkdir -p "\$INSTALL_DIR"

payload_line=`$(grep --text --line-number '^::tar::$' "`$0" | cut -d ':' -f 1)
if [ -z "\$payload_line" ]; then
    die "Corrupted installer package: tar payload marker missing."
fi

payload_start=`$((payload_line + 1))
tail -n +\$payload_start "`$0" | tar -xzf - -C "\$INSTALL_DIR" || die "Failed to extract package payload."

chmod +x "\$INSTALL_DIR/Zepwire_Agent" 2>/dev/null || true
if [ -d "\$INSTALL_DIR/Desktop" ]; then
    chmod +x "\$INSTALL_DIR/Desktop/Zepwire_Desktop" 2>/dev/null || true
fi

# Write ConnectionInfo.json with cryptographically generated Device ID
if [ -r /proc/sys/kernel/random/uuid ]; then
    DEVICE_ID="`$(cat /proc/sys/kernel/random/uuid)"
elif command -v uuidgen >/dev/null 2>&1; then
    DEVICE_ID="`$(uuidgen | tr '[:upper:]' '[:lower:]')"
else
    die "Unable to generate a random Device ID (missing /proc/sys/kernel/random/uuid and uuidgen)."
fi
cat > "\$INSTALL_DIR/ConnectionInfo.json" <<EOF
{
  "DeviceID": "\$DEVICE_ID",
  "Host": "\$HostName",
  "OrganizationID": "\$Organization"
}
EOF
chmod 600 "\$INSTALL_DIR/ConnectionInfo.json" 2>/dev/null || true
success "Binaries extracted and connection profile generated."

# Create CollectLogs.sh helper script in install directory
cat > "\$INSTALL_DIR/CollectLogs.sh" <<'LOGEOF'
#!/bin/bash
LOG_DIR="/usr/local/zepwire/Agent/logs"
WORK_DIR="`$(mktemp -d /var/log/zepwire_collect_XXXXXX)"
chmod 700 "$WORK_DIR"
OUT_FILE="/var/log/zepwire_agent_logs_`$(date +%Y%m%d_%H%M%S).tar.gz"
echo "Collecting Zepwire agent logs..."
journalctl -u zepwire-agent.service --no-pager -n 500 > "$WORK_DIR/zepwire_journal.log" 2>&1 || true
tar -czf "$OUT_FILE" "$LOG_DIR" "$WORK_DIR/zepwire_journal.log" 2>/dev/null || true
chmod 600 "$OUT_FILE" 2>/dev/null || true
rm -rf "$WORK_DIR"
echo "Logs collected at: $OUT_FILE"
LOGEOF
chmod 700 "\$INSTALL_DIR/CollectLogs.sh" 2>/dev/null || true

# Configure systemd service
info "[4/4] Configuring systemd service..."

# Detect DOTNET_ROOT from trusted system locations only
DOTNET_ROOT_VAL=""
for candidate in /usr/share/dotnet /usr/local/share/dotnet /root/.dotnet; do
    if [ -d "\$candidate/shared/Microsoft.NETCore.App" ]; then
        DOTNET_ROOT_VAL="\$candidate"
        break
    fi
done
[ -z "\$DOTNET_ROOT_VAL" ] && DOTNET_ROOT_VAL="/usr/share/dotnet"

cat > "\$SYSTEMD_DIR/\$SERVICE_NAME" <<EOF
[Unit]
Description=Zepwire Remote Management Agent Service
After=network.target network-online.target

[Service]
Type=simple
WorkingDirectory=\$INSTALL_DIR
ExecStart=\$INSTALL_DIR/Zepwire_Agent
Restart=always
RestartSec=5
User=root
Environment=DOTNET_ROOT=\${DOTNET_ROOT_VAL}
Environment=PATH=\${DOTNET_ROOT_VAL}:/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin

[Install]
WantedBy=multi-user.target
EOF

systemctl daemon-reload
systemctl enable \$SERVICE_NAME 2>/dev/null || true
systemctl restart \$SERVICE_NAME 2>/dev/null || true

sleep 2
if systemctl is-active --quiet \$SERVICE_NAME; then
    STATUS_STR="\${GREEN}Active (Running)\${NC}"
else
    STATUS_STR="\${RED}Inactive (Check journalctl -u \$SERVICE_NAME)\${NC}"
fi

echo ""
echo -e "\${GREEN}============================================================\${NC}"
echo -e "\${GREEN}  Zepwire Agent v\$ZEPWIRE_VERSION installed successfully!\${NC}"
echo -e "  Installation Path : \$INSTALL_DIR"
echo -e "  Service Name      : \$SERVICE_NAME"
echo -e "  Service Status    : \$STATUS_STR"
echo -e "  Server Connection : \$HostName (Org: \$Organization)"
echo -e "\${GREEN}============================================================\${NC}"
echo ""

exit 0

::tar::$
"@

# Normalize LF line endings for Linux bash execution
$headerContent = $headerScript.Replace("`r`n", "`n")

# 4. Write header script to temporary file
$tempHeaderPath = "$env:TEMP/zepwire-header.sh"
[System.IO.File]::WriteAllText($tempHeaderPath, $headerContent, [System.Text.Encoding]::UTF8)

# 5. Concatenate header script and tar.gz binary payload to create .bin file
Write-Host "Assembling $outputBinPath..." -ForegroundColor Yellow
if (-not (Test-Path $contentDir)) { New-Item -ItemType Directory -Path $contentDir -Force | Out-Null }
if (-not (Test-Path $webPublicContentDir)) { New-Item -ItemType Directory -Path $webPublicContentDir -Force | Out-Null }

$headerBytes = [System.IO.File]::ReadAllBytes($tempHeaderPath)
$payloadBytes = [System.IO.File]::ReadAllBytes($tempTarPath)

$combinedBytes = New-Object byte[] ($headerBytes.Length + $payloadBytes.Length)
[Array]::Copy($headerBytes, 0, $combinedBytes, 0, $headerBytes.Length)
[Array]::Copy($payloadBytes, 0, $combinedBytes, $headerBytes.Length, $payloadBytes.Length)

[System.IO.File]::WriteAllBytes($outputBinPath, $combinedBytes)
[System.IO.File]::WriteAllBytes($webOutputBinPath, $combinedBytes)

Write-Host "=== Successfully created Zepwire_LinuxAgent_x64.bin ===" -ForegroundColor Green
Get-Item $outputBinPath | ForEach-Object {
  Write-Host "$($_.Name) => $([math]::Round($_.Length/1MB, 2)) MB"
}
