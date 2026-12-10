#!/bin/bash
# =============================================================================
#  Zepwire Remote Management Agent - macOS Apple Silicon (arm64) Installer
#  Version  : 7.8.0
#  Platform : macOS 12+ Monterey and later - Apple Silicon arm64
#
#  NOTE: HostName= and Organization= below are injected by the Zepwire server
#  at download time. Do not rename those variables.
# =============================================================================
set -euo pipefail

ZEPWIRE_VERSION="7.8.0"
AGENT_BIN="Zepwire_Agent"
SERVER_BIN="Zepwire_Server"
INSTALL_DIR="/Library/Application Support/Zepwire"
AGENT_DIR="$INSTALL_DIR/Agent"
SERVER_DIR="$INSTALL_DIR/Server"
LAUNCH_DAEMONS="/Library/LaunchDaemons"
AGENT_PLIST_ID="com.zepwire.agent"
SERVER_PLIST_ID="com.zepwire.server"
ZIP_FILENAME="Zepwire-MacOS-arm64.zip"

# ── Server-injected values (DO NOT RENAME these variables) ────────────────────
HostName=
Organization=

# ── Colour helpers ────────────────────────────────────────────────────────────
RED='\033[0;31m'; GREEN='\033[0;32m'; YELLOW='\033[1;33m'
CYAN='\033[0;36m'; NC='\033[0m'
info()    { echo -e "${CYAN}[INFO]${NC}  $*"; }
success() { echo -e "${GREEN}[OK]${NC}    $*"; }
warn()    { echo -e "${YELLOW}[WARN]${NC}  $*"; }
die()     { echo -e "${RED}[ERROR]${NC} $*" >&2; exit 1; }

# ── Banner ────────────────────────────────────────────────────────────────────
echo ""
echo -e "${CYAN}============================================================${NC}"
echo -e "${CYAN}  Zepwire Remote Management Agent v$ZEPWIRE_VERSION${NC}"
echo -e "${CYAN}  Platform : macOS Apple Silicon arm64${NC}"
echo -e "${CYAN}============================================================${NC}"
echo ""

# ── Pre-flight ────────────────────────────────────────────────────────────────
[ "$EUID" -ne 0 ] && die "Must be run as root. Use: sudo bash $0"
[ -z "$HostName" ] && die "HostName not set. Download this script from your Zepwire dashboard."
HostName="${HostName%/}"
[ -z "$Organization" ] && Organization="0"

[ "$(uname -m)" != "arm64" ] && die "This script is for Apple Silicon arm64 Macs. For Intel x64 use Install-MacOS-x64.sh"

for cmd in curl unzip launchctl uuidgen; do
    command -v "$cmd" >/dev/null 2>&1 || die "Required tool '$cmd' not found."
done

info "Server  : $HostName"
info "Org ID  : $Organization"

# ── Download ──────────────────────────────────────────────────────────────────
echo ""; info "[1/6] Downloading $ZIP_FILENAME ..."
TMPDIR="$(mktemp -d /tmp/zepwire-install-XXXXXX)"
trap 'rm -rf "$TMPDIR"' EXIT

curl -fsSL --retry 3 --retry-delay 5 \
     -A "ZepwireInstaller/$ZEPWIRE_VERSION (macOS arm64)" \
     -o "$TMPDIR/$ZIP_FILENAME" \
     "$HostName/Content/$ZIP_FILENAME" \
  || die "Failed to download from $HostName/Content/$ZIP_FILENAME"

EXPECTED_SHA=$(curl -fsSL --retry 3 --retry-delay 2 "$HostName/api/AgentUpdate/DownloadPackage/macos-arm64/sha256" | tr -d '[:space:]' | cut -d' ' -f1 | tr '[:upper:]' '[:lower:]')
ACTUAL_SHA=$(shasum -a 256 "$TMPDIR/$ZIP_FILENAME" | awk '{print $1}' | tr '[:upper:]' '[:lower:]')
[ -n "$EXPECTED_SHA" ] && [ "$EXPECTED_SHA" = "$ACTUAL_SHA" ] \
  || die "SHA-256 verification failed for $ZIP_FILENAME (expected=$EXPECTED_SHA actual=$ACTUAL_SHA)"
success "Downloaded & verified $(du -sh "$TMPDIR/$ZIP_FILENAME" | cut -f1)."

# ── Stop services ─────────────────────────────────────────────────────────────
echo ""; info "[2/6] Stopping existing services ..."
launchctl bootout system "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist"  2>/dev/null || true
launchctl bootout system "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist" 2>/dev/null || true
launchctl unload "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist"  2>/dev/null || true
launchctl unload "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist" 2>/dev/null || true
pkill -f "$AGENT_BIN"  2>/dev/null || true
pkill -f "$SERVER_BIN" 2>/dev/null || true
sleep 1

# ── Extract & install ─────────────────────────────────────────────────────────
echo ""; info "[3/6] Extracting and installing ..."
mkdir -p "$TMPDIR/payload"
unzip -q "$TMPDIR/$ZIP_FILENAME" -d "$TMPDIR/payload"
mkdir -p "$AGENT_DIR" "$SERVER_DIR"

if [ -d "$TMPDIR/payload/Agent" ]; then
    cp -Rf "$TMPDIR/payload/Agent/." "$AGENT_DIR/"
elif [ -d "$TMPDIR/payload/MacOS-arm64" ]; then
    cp -Rf "$TMPDIR/payload/MacOS-arm64/." "$AGENT_DIR/"
else
    cp -Rf "$TMPDIR/payload/." "$AGENT_DIR/"
fi
[ -d "$TMPDIR/payload/Server" ] && cp -Rf "$TMPDIR/payload/Server/." "$SERVER_DIR/"

chmod +x "$AGENT_DIR/$AGENT_BIN"   2>/dev/null || true
chmod +x "$SERVER_DIR/$SERVER_BIN" 2>/dev/null || true
xattr -rd com.apple.quarantine "$AGENT_DIR/$AGENT_BIN"   2>/dev/null || true
xattr -rd com.apple.quarantine "$SERVER_DIR/$SERVER_BIN" 2>/dev/null || true

DEVICE_ID="$(uuidgen | tr '[:upper:]' '[:lower:]')"
cat > "$AGENT_DIR/ConnectionInfo.json" <<EOF
{
  "DeviceID": "$DEVICE_ID",
  "Host": "$HostName",
  "OrganizationID": "$Organization"
}
EOF
chmod 600 "$AGENT_DIR/ConnectionInfo.json"
success "Binaries installed and connection profile written."

# ── LaunchDaemon plists ───────────────────────────────────────────────────────
echo ""; info "[4/6] Installing LaunchDaemon plists ..."
cat > "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key><string>$SERVER_PLIST_ID</string>
    <key>ProgramArguments</key>
    <array><string>$SERVER_DIR/$SERVER_BIN</string></array>
    <key>RunAtLoad</key><true/>
    <key>KeepAlive</key><true/>
    <key>WorkingDirectory</key><string>$SERVER_DIR</string>
    <key>StandardOutPath</key><string>$SERVER_DIR/server.log</string>
    <key>StandardErrorPath</key><string>$SERVER_DIR/server-error.log</string>
</dict>
</plist>
PLIST

cat > "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key><string>$AGENT_PLIST_ID</string>
    <key>ProgramArguments</key>
    <array><string>$AGENT_DIR/$AGENT_BIN</string></array>
    <key>RunAtLoad</key><true/>
    <key>KeepAlive</key><true/>
    <key>WorkingDirectory</key><string>$AGENT_DIR</string>
    <key>StandardOutPath</key><string>$AGENT_DIR/agent.log</string>
    <key>StandardErrorPath</key><string>$AGENT_DIR/agent-error.log</string>
</dict>
</plist>
PLIST

chmod 644 "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist" "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist"
success "LaunchDaemon plists written."

# ── Start services ────────────────────────────────────────────────────────────
echo ""; info "[5/6] Starting Zepwire services ..."
launchctl load -w "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist" 2>/dev/null \
  || launchctl bootstrap system "$LAUNCH_DAEMONS/$SERVER_PLIST_ID.plist" 2>/dev/null || true
sleep 2
launchctl load -w "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist"  2>/dev/null \
  || launchctl bootstrap system "$LAUNCH_DAEMONS/$AGENT_PLIST_ID.plist"  2>/dev/null || true
sleep 2

# ── macOS Permissions ─────────────────────────────────────────────────────────
echo ""; info "[6/6] Requesting macOS privacy permissions ..."
echo -e "${YELLOW}  IMPORTANT: Grant Accessibility and Screen Recording access${NC}"
echo -e "${YELLOW}  to 'Zepwire_Agent' in the System Settings panes that open.${NC}"
sleep 1
open "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"  2>/dev/null || true
sleep 1
open "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture" 2>/dev/null || true

echo ""
echo -e "${GREEN}============================================================${NC}"
echo -e "${GREEN}  Zepwire Agent v$ZEPWIRE_VERSION installed successfully!${NC}"
echo -e "${GREEN}  Server : $HostName | Org : $Organization${NC}"
echo -e "${GREEN}============================================================${NC}"
echo ""
