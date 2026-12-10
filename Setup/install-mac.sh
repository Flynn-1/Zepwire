#!/bin/bash
# =============================================================================
#  Zepwire Combined Agent & Server Installer — macOS
#  Version  : 7.6.1
#  Platform : macOS 12+ (Monterey and later) — Intel x64 & Apple Silicon arm64
#  Source   : Setup/install-mac.sh  (embedded in Zepwire_Installer.exe / .pkg)
# =============================================================================
set -euo pipefail

if [ "$EUID" -ne 0 ]; then
  echo "Error: Please run as root (sudo)."
  exit 1
fi

echo "================================================="
echo "  Zepwire Combined Agent & Server Installer     "
echo "================================================="

INSTALL_DIR="/Library/Application Support/Zepwire"
AGENT_DIR="$INSTALL_DIR/Agent"
SERVER_DIR="$INSTALL_DIR/Server"

# Stop and unload existing daemons if they are running
echo "Stopping existing services..."
if launchctl list | grep -q com.zepwire.agent; then
  launchctl unload /Library/LaunchDaemons/com.zepwire.agent.plist 2>/dev/null
fi
if launchctl list | grep -q com.zepwire.server; then
  launchctl unload /Library/LaunchDaemons/com.zepwire.server.plist 2>/dev/null
fi

# Create directories
mkdir -p "$AGENT_DIR"
mkdir -p "$SERVER_DIR"

# Copy files from app bundle / payload
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
echo "Copying Agent files..."
cp -R "$SCRIPT_DIR/Agent/"* "$AGENT_DIR/" 2>/dev/null || cp -R "$SCRIPT_DIR/../Resources/Agent/"* "$AGENT_DIR/" 2>/dev/null

echo "Copying Server files..."
cp -R "$SCRIPT_DIR/Server/"* "$SERVER_DIR/" 2>/dev/null || cp -R "$SCRIPT_DIR/../Resources/Server/"* "$SERVER_DIR/" 2>/dev/null

# Make binaries executable
chmod +x "$AGENT_DIR/Zepwire_Agent" 2>/dev/null
chmod +x "$SERVER_DIR/Zepwire_Server" 2>/dev/null

# Create ConnectionInfo.json with custom server URL and organization ID
HOST_VAL="${ZEPWIRE_HOST:-}"
ORG_VAL="${ZEPWIRE_ORG:-}"

# If not set via env variables, ask interactively (if stdin is a tty)
if [ -z "$HOST_VAL" ]; then
  if [ -t 0 ]; then
    read -p "Enter Zepwire Server URL [https://localhost:5000]: " HOST_VAL
  fi
  HOST_VAL=${HOST_VAL:-https://localhost:5000}
fi

if [ -z "$ORG_VAL" ]; then
  if [ -t 0 ]; then
    read -p "Enter Organization ID [0]: " ORG_VAL
  fi
  ORG_VAL=${ORG_VAL:-0}
fi

EXISTING_DEVICE_ID=""
EXISTING_TOKEN=""

# Check if identity already exists in /Library/Application Support/Zepwire/identity.json or existing ConnectionInfo.json
if [ -f "/Library/Application Support/Zepwire/identity.json" ]; then
  EXISTING_DEVICE_ID=$(grep -o '"DeviceID"[^,]*' "/Library/Application Support/Zepwire/identity.json" | cut -d'"' -f4 || echo "")
  EXISTING_TOKEN=$(grep -o '"ServerVerificationToken"[^,]*' "/Library/Application Support/Zepwire/identity.json" | cut -d'"' -f4 || echo "")
  if [ -z "$ORG_VAL" ]; then
    ORG_VAL=$(grep -o '"OrganizationID"[^,]*' "/Library/Application Support/Zepwire/identity.json" | cut -d'"' -f4 || echo "")
  fi
elif [ -f "$AGENT_DIR/ConnectionInfo.json" ]; then
  EXISTING_DEVICE_ID=$(grep -o '"DeviceID"[^,]*' "$AGENT_DIR/ConnectionInfo.json" | cut -d'"' -f4 || echo "")
  EXISTING_TOKEN=$(grep -o '"ServerVerificationToken"[^,]*' "$AGENT_DIR/ConnectionInfo.json" | cut -d'"' -f4 || echo "")
  if [ -z "$ORG_VAL" ]; then
    ORG_VAL=$(grep -o '"OrganizationID"[^,]*' "$AGENT_DIR/ConnectionInfo.json" | cut -d'"' -f4 || echo "")
  fi
fi

if [ -n "$EXISTING_DEVICE_ID" ]; then
  DEVICE_ID="$EXISTING_DEVICE_ID"
  echo "Preserving existing Device ID: $DEVICE_ID"
else
  DEVICE_ID=$(uuidgen | tr '[:upper:]' '[:lower:]')
  echo "Generated new Device ID: $DEVICE_ID"
fi

ORG_VAL=${ORG_VAL:-0}

json_escape() {
  printf '%s' "$1" | tr -d '\r\n' | sed 's/\\/\\\\/g; s/"/\\"/g'
}

ESC_DEVICE_ID=$(json_escape "$DEVICE_ID")
ESC_HOST_VAL=$(json_escape "$HOST_VAL")
ESC_ORG_VAL=$(json_escape "$ORG_VAL")
ESC_EXISTING_TOKEN=$(json_escape "$EXISTING_TOKEN")

# Create and secure /Library/Application Support/Zepwire persistent keystore
mkdir -p "/Library/Application Support/Zepwire"
chmod 755 "/Library/Application Support/Zepwire"

cat <<EOF > "/Library/Application Support/Zepwire/identity.json"
{
  "DeviceID": "$ESC_DEVICE_ID",
  "Host": "$ESC_HOST_VAL",
  "OrganizationID": "$ESC_ORG_VAL",
  "ServerVerificationToken": "$ESC_EXISTING_TOKEN"
}
EOF
chmod 600 "/Library/Application Support/Zepwire/identity.json"

cat <<EOF > "$AGENT_DIR/ConnectionInfo.json"
{
  "DeviceID": "$ESC_DEVICE_ID",
  "Host": "$ESC_HOST_VAL",
  "OrganizationID": "$ESC_ORG_VAL",
  "ServerVerificationToken": "$ESC_EXISTING_TOKEN"
}
EOF
chmod 600 "$AGENT_DIR/ConnectionInfo.json"

# Copy launch daemon and agent plists
echo "Installing launch services..."
cp "$SCRIPT_DIR/com.zepwire.agent.plist" /Library/LaunchDaemons/ 2>/dev/null || cp "$SCRIPT_DIR/../Resources/com.zepwire.agent.plist" /Library/LaunchDaemons/ 2>/dev/null
cp "$SCRIPT_DIR/com.zepwire.server.plist" /Library/LaunchDaemons/ 2>/dev/null || cp "$SCRIPT_DIR/../Resources/com.zepwire.server.plist" /Library/LaunchDaemons/ 2>/dev/null
mkdir -p /Library/LaunchAgents
cp "$SCRIPT_DIR/com.zepwire.tray.plist" /Library/LaunchAgents/ 2>/dev/null || cp "$SCRIPT_DIR/../Resources/com.zepwire.tray.plist" /Library/LaunchAgents/ 2>/dev/null

chmod 644 /Library/LaunchDaemons/com.zepwire.agent.plist 2>/dev/null || true
chmod 644 /Library/LaunchDaemons/com.zepwire.server.plist 2>/dev/null || true
chmod 644 /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true

# Load launch daemons
echo "Starting background services..."
launchctl load /Library/LaunchDaemons/com.zepwire.server.plist 2>/dev/null || true
launchctl load /Library/LaunchDaemons/com.zepwire.agent.plist 2>/dev/null || true

# Bootstrap tray LaunchAgent in active GUI user session
ACTIVE_USER=$(stat -f "%Su" /dev/console 2>/dev/null || echo "")
ACTIVE_UID=$(id -u "$ACTIVE_USER" 2>/dev/null || echo "")
if [ -n "$ACTIVE_USER" ] && [ "$ACTIVE_USER" != "root" ] && [ -n "$ACTIVE_UID" ] && [ -f /Library/LaunchAgents/com.zepwire.tray.plist ]; then
    echo "Starting tray icon service for user $ACTIVE_USER..."
    launchctl bootout "gui/$ACTIVE_UID" /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
    launchctl bootstrap "gui/$ACTIVE_UID" /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null \
      || launchctl asuser "$ACTIVE_UID" launchctl load -w /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
fi

# Request macOS permissions (Accessibility, Screen Recording & Full Disk Access)
echo "-------------------------------------------------"
echo "IMPORTANT: Zepwire requires Accessibility, Screen Recording, and"
echo "Full Disk Access permissions for remote control and file management."
echo "System Settings will now open. Please enable 'Zepwire_Agent'."
echo "-------------------------------------------------"

open "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
open "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture"
open "x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles"

echo "Installation complete!"
