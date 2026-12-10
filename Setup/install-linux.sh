#!/bin/bash
# =============================================================================
#  Zepwire Combined Agent & Server Installer — Linux
#  Version  : 7.6.1
#  Platform : Linux x64 (Ubuntu, Debian, Manjaro, Arch)
#  Source   : Setup/install-linux.sh  (embedded in Zepwire_Installer.exe)
# =============================================================================
set -euo pipefail

if [ "$EUID" -ne 0 ]; then
  echo "Error: Please run as root (sudo)."
  exit 1
fi

echo "================================================="
echo "  Zepwire Combined Agent & Server Installer     "
echo "================================================="

INSTALL_DIR="/usr/share/zepwire"
AGENT_DIR="$INSTALL_DIR/Agent"
SERVER_DIR="$INSTALL_DIR/Server"

# Stop existing services if running
echo "Stopping existing services..."
systemctl stop zepwire-agent 2>/dev/null
systemctl stop zepwire-server 2>/dev/null

# Create directories
mkdir -p "$AGENT_DIR"
mkdir -p "$SERVER_DIR"

# Copy files
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
echo "Copying Agent files..."
cp -R "$SCRIPT_DIR/Agent/"* "$AGENT_DIR/" 2>/dev/null

echo "Copying Server files..."
cp -R "$SCRIPT_DIR/Server/"* "$SERVER_DIR/" 2>/dev/null

# Make binaries executable
chmod +x "$AGENT_DIR/Zepwire_Agent" 2>/dev/null
chmod +x "$SERVER_DIR/Zepwire_Server" 2>/dev/null

# Create ConnectionInfo.json with custom server URL and organization ID
HOST_VAL="$ZEPWIRE_HOST"
ORG_VAL="$ZEPWIRE_ORG"

# If not set via env variables, ask interactively (if stdin is a tty)
if [ -z "$HOST_VAL" ]; then
  if [ -t 0 ]; then
    read -p "Enter Zepwire Server URL [http://localhost:5000]: " HOST_VAL
  fi
  HOST_VAL=${HOST_VAL:-http://localhost:5000}
fi

if [ -z "$ORG_VAL" ]; then
  if [ -t 0 ]; then
    read -p "Enter Organization ID [0]: " ORG_VAL
  fi
  ORG_VAL=${ORG_VAL:-0}
fi

EXISTING_DEVICE_ID=""
EXISTING_TOKEN=""

# Check if identity already exists in /etc/zepwire/identity.json or existing ConnectionInfo.json
if [ -f "/etc/zepwire/identity.json" ]; then
  EXISTING_DEVICE_ID=$(grep -o '"DeviceID"[^,]*' /etc/zepwire/identity.json | cut -d'"' -f4 || echo "")
  EXISTING_TOKEN=$(grep -o '"ServerVerificationToken"[^,]*' /etc/zepwire/identity.json | cut -d'"' -f4 || echo "")
  if [ -z "$ORG_VAL" ]; then
    ORG_VAL=$(grep -o '"OrganizationID"[^,]*' /etc/zepwire/identity.json | cut -d'"' -f4 || echo "")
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
  if [ -r /proc/sys/kernel/random/uuid ]; then
    DEVICE_ID=$(cat /proc/sys/kernel/random/uuid)
  elif command -v uuidgen >/dev/null 2>&1; then
    DEVICE_ID=$(uuidgen | tr '[:upper:]' '[:lower:]')
  elif command -v openssl >/dev/null 2>&1; then
    DEVICE_ID=$(openssl rand -hex 16 | sed 's/^\(........\)\(....\)\(....\)\(....\)\(............\)$/\1-\2-\3-\4-\5/')
  else
    echo "Error: Unable to generate a cryptographically random Device ID." >&2
    exit 1
  fi
  echo "Generated new Device ID: $DEVICE_ID"
fi

ORG_VAL=${ORG_VAL:-0}

# Create and secure /etc/zepwire persistent keystore
mkdir -p /etc/zepwire
chmod 700 /etc/zepwire

cat <<EOF > /etc/zepwire/identity.json
{
  "DeviceID": "$DEVICE_ID",
  "Host": "$HOST_VAL",
  "OrganizationID": "$ORG_VAL",
  "ServerVerificationToken": "$EXISTING_TOKEN"
}
EOF
chmod 600 /etc/zepwire/identity.json

cat <<EOF > "$AGENT_DIR/ConnectionInfo.json"
{
  "DeviceID": "$DEVICE_ID",
  "Host": "$HOST_VAL",
  "OrganizationID": "$ORG_VAL",
  "ServerVerificationToken": "$EXISTING_TOKEN"
}
EOF
chmod 600 "$AGENT_DIR/ConnectionInfo.json"

# Install systemd service files
echo "Installing systemd services..."
cat <<EOF > /etc/systemd/system/zepwire-server.service
[Unit]
Description=Zepwire Server Service
After=network.target

[Service]
Type=simple
WorkingDirectory=$SERVER_DIR
ExecStart=$SERVER_DIR/Zepwire_Server
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
EOF

cat <<EOF > /etc/systemd/system/zepwire-agent.service
[Unit]
Description=Zepwire Agent Service
After=network.target

[Service]
Type=simple
WorkingDirectory=$AGENT_DIR
ExecStart=$AGENT_DIR/Zepwire_Agent
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
EOF

# Reload and start daemons
echo "Starting services..."
systemctl daemon-reload
systemctl enable zepwire-server
systemctl start zepwire-server
systemctl enable zepwire-agent
systemctl start zepwire-agent

echo "Installation complete successfully!"
