#!/bin/bash
# =============================================================================
#  Zepwire - Deploy installer Content to Docker volume host path
#
#  Run this script once (or after any installer rebuild) to copy the
#  pre-built installer binaries to the host path that is bind-mounted
#  into the zepwire container at /app/wwwroot/Content.
#
#  Usage:
#    chmod +x deploy-content.sh
#    sudo ./deploy-content.sh [SOURCE_DIR] [DEST_DIR]
#
#  Defaults:
#    SOURCE_DIR = ./Server/wwwroot/Content   (relative to repo root)
#    DEST_DIR   = /var/www/zepwire/Content   (matches docker-compose.yml mount)
# =============================================================================
set -euo pipefail

SOURCE_DIR="${1:-./Server/wwwroot/Content}"
DEST_DIR="${2:-/var/www/zepwire/Content}"

echo "Deploying Zepwire installer content..."
echo "  Source : $SOURCE_DIR"
echo "  Dest   : $DEST_DIR"
echo ""

if [ ! -d "$SOURCE_DIR" ]; then
  echo "ERROR: Source directory not found: $SOURCE_DIR"
  exit 1
fi

mkdir -p "$DEST_DIR"

# Use rsync if available (faster, shows progress), fallback to cp
if command -v rsync &>/dev/null; then
  rsync -ah --progress "$SOURCE_DIR/" "$DEST_DIR/"
else
  cp -rv "$SOURCE_DIR/." "$DEST_DIR/"
fi

echo ""
echo "Done! Content deployed to $DEST_DIR"
echo "Files:"
ls -lh "$DEST_DIR" | tail -n +2
