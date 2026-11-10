#!/bin/bash
# =============================================================================
#  Zepwire Agent — Complete Uninstaller
#  Run with: sudo bash uninstall-agent.sh
# =============================================================================
set -uo pipefail

CYAN='\033[0;36m'; GREEN='\033[0;32m'; YELLOW='\033[1;33m'; RED='\033[0;31m'; NC='\033[0m'
info()    { echo -e "${CYAN}[INFO]${NC}  $*"; }
success() { echo -e "${GREEN}[OK]${NC}    $*"; }
warn()    { echo -e "${YELLOW}[WARN]${NC}  $*"; }

if [ "$(id -u)" -ne 0 ]; then
    echo -e "${RED}[ERROR]${NC} Run with sudo: sudo bash uninstall-agent.sh" >&2
    exit 1
fi

echo ""
echo -e "${CYAN}============================================================${NC}"
echo -e "${CYAN}  Zepwire Agent — Complete Uninstaller${NC}"
echo -e "${CYAN}============================================================${NC}"
echo ""

# ── Step 1: Stop & unload launch daemons ─────────────────────────────────────
info "Stopping Zepwire daemons..."

for plist in com.zepwire.agent.plist com.zepwire.server.plist; do
    PLIST_PATH="/Library/LaunchDaemons/$plist"
    if [ -f "$PLIST_PATH" ]; then
        launchctl bootout system "$PLIST_PATH" 2>/dev/null || true
        launchctl unload -w "$PLIST_PATH"       2>/dev/null || true
        rm -f "$PLIST_PATH"
        success "Unloaded and removed $plist"
    fi
done

ACTIVE_USER=$(stat -f "%Su" /dev/console 2>/dev/null || echo "")
ACTIVE_UID=$(id -u "$ACTIVE_USER" 2>/dev/null || echo "")
if [ -n "$ACTIVE_UID" ] && [ -f "/Library/LaunchAgents/com.zepwire.tray.plist" ]; then
    launchctl bootout "gui/$ACTIVE_UID" "/Library/LaunchAgents/com.zepwire.tray.plist" 2>/dev/null || true
    launchctl asuser "$ACTIVE_UID" launchctl unload "/Library/LaunchAgents/com.zepwire.tray.plist" 2>/dev/null || true
fi
if [ -f "/Library/LaunchAgents/com.zepwire.tray.plist" ]; then
    rm -f "/Library/LaunchAgents/com.zepwire.tray.plist"
    success "Removed com.zepwire.tray.plist"
fi

# ── Step 2: Kill any running Zepwire processes ────────────────────────────────
info "Terminating running Zepwire processes..."
pkill -f "Zepwire_Agent"      2>/dev/null || true
pkill -f "Zepwire_Server"     2>/dev/null || true
pkill -f "Zepwire.Desktop.UI" 2>/dev/null || true
pkill -f "Zepwire Agent"      2>/dev/null || true
sleep 1
info "Removing app bundle..."
if [ -d "/Applications/Zepwire Agent.app" ]; then
    rm -rf "/Applications/Zepwire Agent.app"
    success "Removed /Applications/Zepwire Agent.app"
else
    warn "App bundle not found"
fi

# ── Step 5: Remove Agent & Server support files ───────────────────────────────
info "Removing /Library/Application Support/Zepwire/..."
if [ -d "/Library/Application Support/Zepwire" ]; then
    rm -rf "/Library/Application Support/Zepwire"
    success "Removed /Library/Application Support/Zepwire"
else
    warn "Support directory not found"
fi

# ── Step 6: Remove cliclick symlink ──────────────────────────────────────────
info "Removing cliclick symlink..."
if [ -L "/usr/local/bin/cliclick" ] || [ -f "/usr/local/bin/cliclick" ]; then
    rm -f "/usr/local/bin/cliclick"
    success "Removed /usr/local/bin/cliclick"
else
    warn "cliclick symlink not found"
fi

# ── Step 7: Remove PKG receipt so macOS doesn't block reinstall ──────────────
info "Removing PKG receipt..."
pkgutil --forget com.zepwire.agent 2>/dev/null && success "Forgot PKG receipt: com.zepwire.agent" || warn "No PKG receipt found"

# ── Step 8: Remove logs and user data ─────────────────────────────────────────
info "Removing log directories..."
rm -rf /Library/Logs/Zepwire /var/log/zepwire 2>/dev/null || true
for user_home in /Users/*; do
    [ -d "$user_home/Library/Logs/Zepwire" ] && rm -rf "$user_home/Library/Logs/Zepwire" 2>/dev/null || true
    [ -d "$user_home/Library/Application Support/Zepwire" ] && rm -rf "$user_home/Library/Application Support/Zepwire" 2>/dev/null || true
    [ -d "$user_home/Library/Application Support/ZepwireAgent" ] && rm -rf "$user_home/Library/Application Support/ZepwireAgent" 2>/dev/null || true
done
success "Cleaned up log and user directories."

echo ""
echo -e "${GREEN}============================================================${NC}"
echo -e "${GREEN}  Uninstall complete! All Zepwire Agent files removed.${NC}"
echo -e "${GREEN}============================================================${NC}"
echo ""
echo "You can now install the new version:"
echo "  sudo installer -pkg Zepwire-7.8.0-macOS-x64.pkg -target /"
echo ""
