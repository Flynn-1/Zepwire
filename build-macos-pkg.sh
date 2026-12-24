#!/bin/bash
# =============================================================================
#  Zepwire macOS Package Builder
#  Version  : 7.8.0
#  Output   : Zepwire-7.8.0-macOS-{arch}.pkg  +  Zepwire-7.8.0-macOS-{arch}.dmg
#
#  Requirements (run on macOS):
#    - Xcode Command Line Tools (pkgbuild, productbuild, hdiutil)
#    - Published Zepwire Agent binaries for the target arch
#
#  Usage:
#    chmod +x build-macos-pkg.sh
#    ./build-macos-pkg.sh                    # builds for host arch
#    ./build-macos-pkg.sh arm64              # build for Apple Silicon (M1/M2/M3/M4)
#    ./build-macos-pkg.sh x86_64             # build for Intel (or x64)
#    ./build-macos-pkg.sh all                # build BOTH Apple Silicon and Intel
# =============================================================================
set -euo pipefail

ZEPWIRE_VERSION="7.8.0"
BUNDLE_ID="com.zepwire.agent"
IDENTIFIER_PREFIX="com.zepwire"
INSTALL_LOCATION="/"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# ── Colour helpers ────────────────────────────────────────────────────────────
CYAN='\033[0;36m'; GREEN='\033[0;32m'; YELLOW='\033[1;33m'; RED='\033[0;31m'; NC='\033[0m'
info()    { echo -e "${CYAN}[INFO]${NC}  $*"; }
success() { echo -e "${GREEN}[OK]${NC}    $*"; }
warn()    { echo -e "${YELLOW}[WARN]${NC}  $*"; }
die()     { echo -e "${RED}[ERROR]${NC} $*" >&2; exit 1; }

# ── Verify tools ──────────────────────────────────────────────────────────────
for tool in pkgbuild productbuild hdiutil unzip; do
    command -v "$tool" >/dev/null 2>&1 || die "'$tool' not found. Run on macOS with command line tools installed."
done

build_arch() {
    local TARGET_ARCH="$1"
    local PKG_ARCH_TAG=""
    local DIST_ARCH=""
    local ZIP_NAME=""

    if [ "$TARGET_ARCH" = "arm64" ]; then
        ZIP_NAME="Zepwire-MacOS-arm64.zip"
        PKG_ARCH_TAG="arm64"
        DIST_ARCH="arm64"
    else
        ZIP_NAME="Zepwire-MacOS-x64.zip"
        PKG_ARCH_TAG="x64"
        DIST_ARCH="x86_64"
    fi

    local PKG_NAME="Zepwire-${ZEPWIRE_VERSION}-macOS-${PKG_ARCH_TAG}.pkg"
    local DMG_NAME="Zepwire-${ZEPWIRE_VERSION}-macOS-${PKG_ARCH_TAG}.dmg"
    local BUILD_DIR="$SCRIPT_DIR/macos_build_${PKG_ARCH_TAG}"

    echo ""
    echo -e "${CYAN}============================================================${NC}"
    echo -e "${CYAN}  Zepwire macOS Package Builder v$ZEPWIRE_VERSION${NC}"
    echo -e "${CYAN}  Architecture : $DIST_ARCH ($PKG_ARCH_TAG)${NC}"
    echo -e "${CYAN}============================================================${NC}"
    echo ""

    # ── Prepare staging area ──────────────────────────────────────────────────
    info "Preparing build directory: $BUILD_DIR"
    rm -rf "$BUILD_DIR"
    local APP_STAGING="$BUILD_DIR/payload/Applications/Zepwire Agent.app"
    mkdir -p "$APP_STAGING/Contents/MacOS"
    mkdir -p "$APP_STAGING/Contents/Resources"
    mkdir -p "$BUILD_DIR/payload/Library/Application Support/Zepwire/Agent"
    mkdir -p "$BUILD_DIR/payload/Library/Application Support/Zepwire/Server"
    mkdir -p "$BUILD_DIR/payload/Library/Application Support/Zepwire/Tray"
    mkdir -p "$BUILD_DIR/payload/Library/LaunchDaemons"
    mkdir -p "$BUILD_DIR/payload/Library/LaunchAgents"
    mkdir -p "$BUILD_DIR/scripts"
    mkdir -p "$BUILD_DIR/resources"
    mkdir -p "$BUILD_DIR/pkg_components"
    mkdir -p "$BUILD_DIR/dmg_staging"

    # ── Stage Agent binaries (from source or archive) ─────────────────────────
    local AGENT_SRC=""
    if [ -f "$SCRIPT_DIR/Agent/Agent.csproj" ]; then
        info "Publishing Zepwire Agent from source for osx-${PKG_ARCH_TAG} ..."
        local PUBLISH_DIR="$BUILD_DIR/agent_publish"
        mkdir -p "$PUBLISH_DIR"
        dotnet publish "$SCRIPT_DIR/Agent/Agent.csproj" \
            -c Release -f net10.0 -r "osx-${PKG_ARCH_TAG}" \
            -o "$PUBLISH_DIR" \
            --self-contained true \
            -p:PublishSingleFile=true \
            -nodeReuse:false
        AGENT_SRC="$PUBLISH_DIR"

        info "Publishing Zepwire Tray from source for osx-${PKG_ARCH_TAG} ..."
        local TRAY_PUBLISH_DIR="$BUILD_DIR/tray_publish"
        mkdir -p "$TRAY_PUBLISH_DIR"
        dotnet publish "$SCRIPT_DIR/Desktop.Mac/Desktop.Mac.csproj" \
            -c Release -f net10.0 -r "osx-${PKG_ARCH_TAG}" \
            -o "$TRAY_PUBLISH_DIR" \
            --self-contained true \
            -p:PublishSingleFile=true \
            -nodeReuse:false
        if command -v zip &>/dev/null; then
            info "Updating $ZIP_NAME with fresh build ..."
            (cd "$AGENT_SRC" && zip -rq "$SCRIPT_DIR/$ZIP_NAME" .) || true
        fi
    else
        local ZIP_PATH=""
        for candidate in \
            "$SCRIPT_DIR/$ZIP_NAME" \
            "$SCRIPT_DIR/Server/wwwroot/Content/$ZIP_NAME" \
            "$SCRIPT_DIR/../Server/wwwroot/Content/$ZIP_NAME" \
            "$SCRIPT_DIR/Zepwire.Web/public/Content/$ZIP_NAME"; do
            if [ -f "$candidate" ]; then
                ZIP_PATH="$candidate"
                break
            fi
        done

        [ -z "$ZIP_PATH" ] && die "Cannot find $ZIP_NAME. Please publish agent or place zip in Server/wwwroot/Content/."
        info "Using archive: $ZIP_PATH"
        local EXTRACT_DIR="$BUILD_DIR/extracted"
        mkdir -p "$EXTRACT_DIR"
        unzip -q "$ZIP_PATH" -d "$EXTRACT_DIR"

        AGENT_SRC="$EXTRACT_DIR"
        if [ -d "$EXTRACT_DIR/Agent" ]; then
            AGENT_SRC="$EXTRACT_DIR/Agent"
        elif [ -d "$EXTRACT_DIR/MacOS-${PKG_ARCH_TAG}" ]; then
            AGENT_SRC="$EXTRACT_DIR/MacOS-${PKG_ARCH_TAG}"
        fi

        # Copy Server if present in archive
        [ -d "$EXTRACT_DIR/Server" ] && cp -Rf "$EXTRACT_DIR/Server/." "$BUILD_DIR/payload/Library/Application Support/Zepwire/Server/"
    fi

    # Stage Agent into /Applications/Zepwire Agent.app
    cp -Rf "$AGENT_SRC/." "$APP_STAGING/Contents/MacOS/"
    chmod +x "$APP_STAGING/Contents/MacOS/Zepwire_Agent" 2>/dev/null || true

    # Compile native ScreenCaptureKit library
    clang -dynamiclib -fobjc-arc -framework Foundation -framework CoreGraphics -framework ScreenCaptureKit -framework CoreMedia -framework CoreVideo -framework VideoToolbox -arch "$DIST_ARCH" -mmacosx-version-min=13.0 "$SCRIPT_DIR/Desktop.Native/Mac/MacCapturer.m" -o "$APP_STAGING/Contents/MacOS/libZepwireMacNative.dylib" || warn "Failed to compile libZepwireMacNative.dylib"

    # ── Create standalone Zepwire Tray.app ─────────────────────────────────────
    # Installed separately at /Library/Application Support/Zepwire/Tray/Zepwire Tray.app
    # (same pattern as ManageEngine UEMS dcagenttrayicon.app under bin/)
    # The key is it must be OUTSIDE the Agent.app bundle so macOS treats it as
    # a completely independent process with its own LSUIElement=true policy.
    info "Creating standalone Zepwire Tray.app bundle..."
    local TRAY_DIR="$BUILD_DIR/payload/Library/Application Support/Zepwire/Tray"
    local TRAY_APP_STAGING="$TRAY_DIR/Zepwire Tray.app"
    mkdir -p "$TRAY_APP_STAGING/Contents/MacOS"
    mkdir -p "$TRAY_APP_STAGING/Contents/Resources"

    if [ -d "$BUILD_DIR/tray_publish" ]; then
        cp -Rf "$BUILD_DIR/tray_publish/." "$TRAY_APP_STAGING/Contents/MacOS/"
    fi

    # Rename binary
    if [ -f "$TRAY_APP_STAGING/Contents/MacOS/Zepwire_Desktop_Mac" ]; then
        mv "$TRAY_APP_STAGING/Contents/MacOS/Zepwire_Desktop_Mac" "$TRAY_APP_STAGING/Contents/MacOS/Zepwire_Tray"
    fi
    chmod +x "$TRAY_APP_STAGING/Contents/MacOS/Zepwire_Tray" 2>/dev/null || true

    # Copy native dylib into tray bundle
    cp -f "$APP_STAGING/Contents/MacOS/libZepwireMacNative.dylib" "$TRAY_APP_STAGING/Contents/MacOS/libZepwireMacNative.dylib" 2>/dev/null || true

    # Create symlink in Library/Application Support/Zepwire/Agent/ so legacy paths work
    ln -sf "/Applications/Zepwire Agent.app/Contents/MacOS/Zepwire_Agent" "$BUILD_DIR/payload/Library/Application Support/Zepwire/Agent/Zepwire_Agent"
    chmod +x "$BUILD_DIR/payload/Library/Application Support/Zepwire/Server/Zepwire_Server" 2>/dev/null || true
    success "Binaries staged into application bundle."


    # ── Write App Bundle metadata (Info.plist, PkgInfo, AppIcon.icns) ─────────
    info "Creating macOS Application Bundle metadata ..."
    echo "APPL????" > "$APP_STAGING/Contents/PkgInfo"

    if [ -f "$SCRIPT_DIR/Assets/AppIcon.icns" ]; then
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$APP_STAGING/Contents/Resources/AppIcon.icns"
        chmod 644 "$APP_STAGING/Contents/Resources/AppIcon.icns" 2>/dev/null || true
    fi

    cat > "$APP_STAGING/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key>
    <string>com.zepwire.agent</string>
    <key>CFBundleName</key>
    <string>Zepwire Agent</string>
    <key>CFBundleDisplayName</key>
    <string>Zepwire Agent</string>
    <key>CFBundleExecutable</key>
    <string>Zepwire_Agent</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIconName</key>
    <string>AppIcon</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSBackgroundOnly</key>
    <true/>
    <key>NSScreenCaptureUsageDescription</key>
    <string>Zepwire requires screen recording permission to allow remote screen viewing and remote control by your administrator.</string>
    <key>NSAppleEventsUsageDescription</key>
    <string>Zepwire requires system automation permissions to simulate keyboard and mouse input during remote control.</string>
    <key>NSAccessibilityUsageDescription</key>
    <string>Zepwire requires Accessibility permission to simulate keyboard and mouse input during remote control sessions.</string>
</dict>
</plist>
EOF

    # Create Tray Info.plist
    echo "APPL????" > "$TRAY_APP_STAGING/Contents/PkgInfo"
    if [ -f "$SCRIPT_DIR/Assets/AppIcon.icns" ]; then
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$TRAY_APP_STAGING/Contents/Resources/AppIcon.icns"
    fi
    cat > "$TRAY_APP_STAGING/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key>
    <string>com.zepwire.tray</string>
    <key>CFBundleName</key>
    <string>Zepwire Tray</string>
    <key>CFBundleDisplayName</key>
    <string>Zepwire Tray</string>
    <key>CFBundleExecutable</key>
    <string>Zepwire_Tray</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIconName</key>
    <string>AppIcon</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSUIElement</key>
    <true/>
</dict>
</plist>
EOF

    # ── Sign Application Bundle with stable identifier and designated requirement ─
    info "Signing macOS Application Bundle with stable identifier $BUNDLE_ID ..."
    rm -rf "$APP_STAGING/Contents/MacOS/runtimes/win" "$APP_STAGING/Contents/MacOS/runtimes/linux" 2>/dev/null || true
    rm -f "$APP_STAGING/Contents/MacOS/"*.pdb 2>/dev/null || true
    mkdir -p "$APP_STAGING/Contents/Resources"
    if [ -d "$APP_STAGING/Contents/MacOS/runtimes" ]; then
        mv "$APP_STAGING/Contents/MacOS/runtimes" "$APP_STAGING/Contents/Resources/runtimes"
        ln -sf "../Resources/runtimes" "$APP_STAGING/Contents/MacOS/runtimes"
    fi
    for f in "$APP_STAGING/Contents/MacOS/"*.json "$APP_STAGING/Contents/MacOS/"*.xml "$APP_STAGING/Contents/MacOS/"*.txt; do
        if [ -f "$f" ]; then
            fname=$(basename "$f")
            mv -f "$f" "$APP_STAGING/Contents/Resources/$fname"
            ln -sf "../Resources/$fname" "$APP_STAGING/Contents/MacOS/$fname"
        fi
    done
    cat > "$BUILD_DIR/entitlements.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>com.apple.security.cs.disable-library-validation</key>
    <true/>
    <key>com.apple.security.device.audio-input</key>
    <true/>
    <key>com.apple.security.automation.apple-events</key>
    <true/>
</dict>
</plist>
EOF

    find "$APP_STAGING/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - --options runtime --identifier "$BUNDLE_ID" -r "=designated => identifier \"$BUNDLE_ID\"" {} \; 2>/dev/null || true

    # Sign the main executable explicitly
    codesign --force --sign - --options runtime --entitlements "$BUILD_DIR/entitlements.plist" --identifier "$BUNDLE_ID" -r "=designated => identifier \"$BUNDLE_ID\"" "$APP_STAGING/Contents/MacOS/Zepwire_Agent"
    
    # Sign the bundle
    codesign --force --sign - --options runtime --entitlements "$BUILD_DIR/entitlements.plist" --identifier "$BUNDLE_ID" -r "=designated => identifier \"$BUNDLE_ID\"" "$APP_STAGING"
    
    # Sign Tray app
    rm -rf "$TRAY_APP_STAGING/Contents/MacOS/runtimes/win" "$TRAY_APP_STAGING/Contents/MacOS/runtimes/linux" 2>/dev/null || true
    rm -f "$TRAY_APP_STAGING/Contents/MacOS/"*.pdb 2>/dev/null || true
    if [ -d "$TRAY_APP_STAGING/Contents/MacOS/runtimes" ]; then
        mv "$TRAY_APP_STAGING/Contents/MacOS/runtimes" "$TRAY_APP_STAGING/Contents/Resources/runtimes"
        ln -sf "../Resources/runtimes" "$TRAY_APP_STAGING/Contents/MacOS/runtimes"
    fi
    for f in "$TRAY_APP_STAGING/Contents/MacOS/"*.json "$TRAY_APP_STAGING/Contents/MacOS/"*.xml "$TRAY_APP_STAGING/Contents/MacOS/"*.txt; do
        if [ -f "$f" ]; then
            fname=$(basename "$f")
            mv -f "$f" "$TRAY_APP_STAGING/Contents/Resources/$fname"
            ln -sf "../Resources/$fname" "$TRAY_APP_STAGING/Contents/MacOS/$fname"
        fi
    done
    find "$TRAY_APP_STAGING/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - --options runtime --identifier "com.zepwire.tray" -r "=designated => identifier \"com.zepwire.tray\"" {} \; 2>/dev/null || true
    
    # Sign the tray executable explicitly
    codesign --force --sign - --options runtime --entitlements "$BUILD_DIR/entitlements.plist" --identifier "com.zepwire.tray" -r "=designated => identifier \"com.zepwire.tray\"" "$TRAY_APP_STAGING/Contents/MacOS/Zepwire_Tray"
    
    # Sign the tray bundle
    codesign --force --sign - --options runtime --entitlements "$BUILD_DIR/entitlements.plist" --identifier "com.zepwire.tray" -r "=designated => identifier \"com.zepwire.tray\"" "$TRAY_APP_STAGING"
    
    success "Signed Application Bundle ($BUNDLE_ID)."

    # ── Copy plists into payload and resources ────────────────────────────────
    for plist in com.zepwire.agent.plist com.zepwire.server.plist com.zepwire.tray.plist; do
        for candidate in \
            "$SCRIPT_DIR/$plist" \
            "$SCRIPT_DIR/Setup/$plist" \
            "$SCRIPT_DIR/../Setup/$plist" \
            "$SCRIPT_DIR/Server/wwwroot/Content/$plist" \
            "$SCRIPT_DIR/../Server/wwwroot/Content/$plist"; do
            if [ -f "$candidate" ]; then
                cp "$candidate" "$BUILD_DIR/resources/$plist"
                if [ "$plist" = "com.zepwire.tray.plist" ]; then
                    cp "$candidate" "$BUILD_DIR/payload/Library/LaunchAgents/$plist"
                else
                    cp "$candidate" "$BUILD_DIR/payload/Library/LaunchDaemons/$plist"
                fi
                if [ "$plist" = "com.zepwire.agent.plist" ]; then
                    cp "$candidate" "$BUILD_DIR/payload/Library/Application Support/Zepwire/Agent/$plist"
                fi
                if [ "$plist" = "com.zepwire.server.plist" ] && [ -d "$BUILD_DIR/payload/Library/Application Support/Zepwire/Server" ]; then
                    cp "$candidate" "$BUILD_DIR/payload/Library/Application Support/Zepwire/Server/$plist"
                fi
                break
            fi
        done
    done

    # ── Write PKG preinstall script ───────────────────────────────────────────
    cat > "$BUILD_DIR/scripts/preinstall" <<'SCRIPT'
#!/bin/bash
set -euo pipefail
# Stop existing daemons gracefully before install
launchctl bootout system /Library/LaunchDaemons/com.zepwire.agent.plist  2>/dev/null || true
launchctl bootout system /Library/LaunchDaemons/com.zepwire.server.plist 2>/dev/null || true
launchctl unload /Library/LaunchDaemons/com.zepwire.agent.plist  2>/dev/null || true
launchctl unload /Library/LaunchDaemons/com.zepwire.server.plist 2>/dev/null || true

# Stop existing LaunchAgent for active GUI users
ACTIVE_UID=$(id -u $(stat -f "%Su" /dev/console 2>/dev/null || echo "") 2>/dev/null || echo "")
if [ -n "$ACTIVE_UID" ] && [ "$ACTIVE_UID" != "0" ]; then
    launchctl bootout "gui/$ACTIVE_UID" /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
    launchctl asuser "$ACTIVE_UID" launchctl unload /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
fi

pkill -f Zepwire_Tray  2>/dev/null || true
pkill -f Zepwire_Agent  2>/dev/null || true
pkill -f Zepwire_Server 2>/dev/null || true
sleep 1
exit 0
SCRIPT

    # ── Write PKG postinstall script ──────────────────────────────────────────
    cat > "$BUILD_DIR/scripts/postinstall" <<'SCRIPT'
#!/bin/bash
set -euo pipefail

APP_DIR="/Applications/Zepwire Agent.app"
INSTALL_DIR="/Library/Application Support/Zepwire"
AGENT_DIR="$INSTALL_DIR/Agent"
SERVER_DIR="$INSTALL_DIR/Server"
LAUNCH_DAEMONS="/Library/LaunchDaemons"
LAUNCH_AGENTS="/Library/LaunchAgents"

# Ensure directories exist
mkdir -p "$AGENT_DIR"
mkdir -p "$LAUNCH_DAEMONS"
mkdir -p "$LAUNCH_AGENTS"

# Remove legacy loose binary in /Library/Application Support/Zepwire/Agent/
# so macOS only registers the bundled "Zepwire Agent" app (with proper icon)
if [ -f "$AGENT_DIR/Zepwire_Agent" ] && [ ! -L "$AGENT_DIR/Zepwire_Agent" ]; then
    rm -f "$AGENT_DIR/Zepwire_Agent"
fi
rm -rf "$AGENT_DIR/runtimes" 2>/dev/null || true
ln -sf "$APP_DIR/Contents/MacOS/Zepwire_Agent" "$AGENT_DIR/Zepwire_Agent"

# Fix permissions so regular GUI user and daemons can execute
chmod -R 755 "$APP_DIR" 2>/dev/null || true
chmod 755 "$INSTALL_DIR" 2>/dev/null || true
chmod -R 755 "$AGENT_DIR" 2>/dev/null || true
chmod 644 "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
chmod 644 "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true

chown -R root:wheel "$APP_DIR" 2>/dev/null || true
chown -R root:wheel "$INSTALL_DIR" 2>/dev/null || true
chown root:wheel "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
chown root:wheel "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true

# Remove quarantine flags
xattr -rd com.apple.quarantine "$APP_DIR" 2>/dev/null || true
xattr -rd com.apple.quarantine "$INSTALL_DIR" 2>/dev/null || true

# Re-sign installed bundle with stable designated requirement
rm -rf "$APP_DIR/Contents/MacOS/runtimes/win" "$APP_DIR/Contents/MacOS/runtimes/linux" 2>/dev/null || true
rm -f "$APP_DIR/Contents/MacOS/"*.pdb 2>/dev/null || true
mkdir -p "$APP_DIR/Contents/Resources"
if [ -d "$APP_DIR/Contents/MacOS/runtimes" ] && [ ! -L "$APP_DIR/Contents/MacOS/runtimes" ]; then
    mv "$APP_DIR/Contents/MacOS/runtimes" "$APP_DIR/Contents/Resources/runtimes" 2>/dev/null || true
    ln -sf "../Resources/runtimes" "$APP_DIR/Contents/MacOS/runtimes" 2>/dev/null || true
fi
for f in "$APP_DIR/Contents/MacOS/"*.json "$APP_DIR/Contents/MacOS/"*.xml "$APP_DIR/Contents/MacOS/"*.txt; do
    if [ -f "$f" ] && [ ! -L "$f" ]; then
        fname=$(basename "$f")
        mv -f "$f" "$APP_DIR/Contents/Resources/$fname" 2>/dev/null || true
        ln -sf "../Resources/$fname" "$APP_DIR/Contents/MacOS/$fname" 2>/dev/null || true
    fi
done
find "$APP_DIR/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - {} \; 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.agent" -r '=designated => identifier "com.zepwire.agent"' "$APP_DIR" 2>/dev/null || true
if [ -f "$SERVER_DIR/Zepwire_Server" ]; then
    chmod +x "$SERVER_DIR/Zepwire_Server" 2>/dev/null || true
    xattr -rd com.apple.quarantine "$SERVER_DIR/Zepwire_Server" 2>/dev/null || true
    if [ -f "$LAUNCH_DAEMONS/com.zepwire.server.plist" ]; then
        chmod 644 "$LAUNCH_DAEMONS/com.zepwire.server.plist"
        chown root:wheel "$LAUNCH_DAEMONS/com.zepwire.server.plist" 2>/dev/null || true
    fi
fi

TRAY_DIR="$INSTALL_DIR/Tray"
TRAY_APP="$TRAY_DIR/Zepwire Tray.app"

# Fix permissions so regular GUI user can execute the tray app
mkdir -p "$TRAY_DIR"
chmod -R 755 "$TRAY_APP" 2>/dev/null || true
chown -R root:wheel "$TRAY_APP" 2>/dev/null || true
xattr -rd com.apple.quarantine "$TRAY_APP" 2>/dev/null || true

# Re-sign the standalone tray bundle
find "$TRAY_APP/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - {} \; 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.tray" -r '=designated => identifier "com.zepwire.tray"' "$TRAY_APP" 2>/dev/null || true

# Also register the tray app with LaunchServices so macOS recognises it
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$TRAY_APP" 2>/dev/null || true

# Preserve or generate ConnectionInfo.json / identity.json
CONN_INFO="$AGENT_DIR/ConnectionInfo.json"
IDENTITY_FILE="$INSTALL_DIR/identity.json"

if [ -f "$IDENTITY_FILE" ]; then
    cp -f "$IDENTITY_FILE" "$CONN_INFO" 2>/dev/null || true
elif [ -f "$CONN_INFO" ]; then
    cp -f "$CONN_INFO" "$IDENTITY_FILE" 2>/dev/null || true
elif [ ! -f "$CONN_INFO" ]; then
    DEVICE_ID="$(uuidgen | tr '[:upper:]' '[:lower:]')"
    cat > "$CONN_INFO" <<EOF
{
  "DeviceID": "$DEVICE_ID",
  "Host": "http://localhost:5000",
  "OrganizationID": "0"
}
EOF
    cat > "$IDENTITY_FILE" <<EOF
{
  "DeviceID": "$DEVICE_ID",
  "Host": "http://localhost:5000",
  "OrganizationID": "0"
}
EOF
fi
chmod 600 "$IDENTITY_FILE" 2>/dev/null || true
chmod 600 "$CONN_INFO" 2>/dev/null || true
chmod 755 "$INSTALL_DIR" "$AGENT_DIR" 2>/dev/null || true

# Also sync ConnectionInfo to the app bundle and ensure world-readable for GUI user
cp -f "$CONN_INFO" "$APP_DIR/Contents/MacOS/ConnectionInfo.json" 2>/dev/null || true
cp -f "$CONN_INFO" "$APP_DIR/Contents/Resources/ConnectionInfo.json" 2>/dev/null || true
chmod 644 "$APP_DIR/Contents/MacOS/ConnectionInfo.json" 2>/dev/null || true
chmod 644 "$APP_DIR/Contents/Resources/ConnectionInfo.json" 2>/dev/null || true



# Load daemon(s)
if [ -f "$LAUNCH_DAEMONS/com.zepwire.server.plist" ] && [ -f "$SERVER_DIR/Zepwire_Server" ]; then
    launchctl bootout system "$LAUNCH_DAEMONS/com.zepwire.server.plist" 2>/dev/null || true
    launchctl bootstrap system "$LAUNCH_DAEMONS/com.zepwire.server.plist" 2>/dev/null \
      || launchctl load -w "$LAUNCH_DAEMONS/com.zepwire.server.plist" 2>/dev/null || true
fi

if [ -f "$LAUNCH_DAEMONS/com.zepwire.agent.plist" ]; then
    launchctl bootout system "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
    launchctl bootstrap system "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null \
      || launchctl load -w "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
fi

# ── Register bundle and prompt for permissions in active GUI user session ──────
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$APP_DIR" 2>/dev/null || true

ACTIVE_USER=$(stat -f "%Su" /dev/console 2>/dev/null || echo "")
ACTIVE_UID=$(id -u "$ACTIVE_USER" 2>/dev/null || echo "")

if [ -n "$ACTIVE_USER" ] && [ "$ACTIVE_USER" != "root" ] && [ -n "$ACTIVE_UID" ]; then
    # Bootstrap tray LaunchAgent in active user session
    if [ -f "$LAUNCH_AGENTS/com.zepwire.tray.plist" ]; then
        launchctl bootout "gui/$ACTIVE_UID" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true
        launchctl bootstrap "gui/$ACTIVE_UID" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null \
          || launchctl asuser "$ACTIVE_UID" launchctl load -w "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true
    fi

    # Do a quick asynchronous permission request to register the app in TCC databases via LaunchServices
    launchctl asuser "$ACTIVE_UID" open -n -a "$APP_DIR" --args --request-permissions 2>/dev/null || true

    # Create an AppleScript Permissions Wizard inside root-owned Application Support (never /tmp)
    WIZARD_SCRIPT="$INSTALL_DIR/ZepwireSetupWizard.scpt"
    PERMS_TMP="$(mktemp -d)"
    cat > "$WIZARD_SCRIPT" <<EOF
    delay 2
    repeat
        set isAx to false
        set isSr to false
        
        try
            do shell script "open -W -n --env DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp -a '/Applications/Zepwire Agent.app' --args --check-permissions-file '$PERMS_TMP/zep_perms.txt'"
            set axCheck to do shell script "cat '$PERMS_TMP/zep_perms.txt'"
            if axCheck contains "[2] Accessibility Permission    : GRANTED" then set isAx to true
            if axCheck contains "[1] Screen Recording Permission : GRANTED" then set isSr to true
        end try
        
        if isAx and isSr then
            display dialog "✅ Screen Recording\n✅ Accessibility\n\nAll permissions granted! Zepwire Agent is ready." with title "Zepwire Setup" buttons {"Finish"} default button "Finish" with icon note
            exit repeat
        else
            set msg to "Zepwire needs permissions to enable Remote Control:\n\n"
            if isSr then
                set msg to msg & "✅ Screen Recording\n"
            else
                set msg to msg & "❌ Screen Recording (Required for viewing screen)\n"
            end if
            if isAx then
                set msg to msg & "✅ Accessibility\n"
            else
                set msg to msg & "❌ Accessibility (Required for keyboard/mouse control)\n"
            end if
            
            set btn to button returned of (display dialog msg with title "Zepwire Setup" buttons {"Open System Settings", "Check Again"} default button "Check Again" with icon caution)
            
            if btn is "Open System Settings" then
                if not isSr then
                    try
                        do shell script "open 'x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_ScreenCapture'"
                    end try
                else if not isAx then
                    try
                        do shell script "open 'x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_Accessibility'"
                    end try
                end if
            end if
        end if
    end repeat
EOF
    chmod 644 "$WIZARD_SCRIPT"
    # Launch the setup wizard asynchronously as the active user so the installer can finish
    launchctl asuser "$ACTIVE_UID" osascript "$WIZARD_SCRIPT" >/dev/null 2>&1 &
fi

exit 0
SCRIPT

    chmod +x "$BUILD_DIR/scripts/preinstall" "$BUILD_DIR/scripts/postinstall"

    # ── Write Distribution.xml ────────────────────────────────────────────────
    cat > "$BUILD_DIR/Distribution.xml" <<XML
<?xml version="1.0" encoding="utf-8" standalone="no"?>
<installer-gui-script minSpecVersion="2">
    <title>Zepwire Remote Management Agent ${ZEPWIRE_VERSION}</title>
    <organization>com.zepwire</organization>
    <domains enable_localSystem="true"/>
    <options customize="never" require-scripts="true" rootVolumeOnly="true" hostArchitectures="arm64,x86_64"/>
    <welcome file="welcome.html" mime-type="text/html"/>
    <license file="LICENSE.txt" mime-type="text/plain"/>
    <choices-outline>
        <line choice="com.zepwire.agent.pkg"/>
    </choices-outline>
    <choice id="com.zepwire.agent.pkg" visible="true" title="Zepwire Agent" description="Installs the Zepwire remote management agent." start_selected="true">
        <pkg-ref id="com.zepwire.agent.pkg"/>
    </choice>
    <pkg-ref id="com.zepwire.agent.pkg" version="${ZEPWIRE_VERSION}" onConclusion="none">ZepwireAgent.pkg</pkg-ref>
</installer-gui-script>
XML

    # Architecture display label
    local ARCH_LABEL="Intel (x86_64)"
    [ "$DIST_ARCH" = "arm64" ] && ARCH_LABEL="Apple Silicon (arm64)"

    # ── Write welcome HTML (with dark mode support) ───────────────────────────
    cat > "$BUILD_DIR/resources/welcome.html" <<HTML
<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8"/>
<meta name="color-scheme" content="light dark"/>
<style>
:root {
  color-scheme: light dark;
}
body {
  font-family: -apple-system, BlinkMacSystemFont, "SF Pro Text", Helvetica, Arial, sans-serif;
  margin: 12px 14px;
  font-size: 13px;
  line-height: 1.6;
  color: #1e293b;
}
.version-tag {
  display: inline-block;
  font-weight: 600;
  font-size: 12px;
  padding: 3px 9px;
  border-radius: 6px;
  background-color: rgba(0, 0, 0, 0.06);
  color: #334155;
  margin-bottom: 14px;
}
p {
  margin: 0 0 10px 0;
  color: inherit;
}
ul {
  margin: 8px 0 14px 0;
  padding-left: 20px;
}
li {
  margin-bottom: 8px;
  color: inherit;
}
code {
  font-family: Menlo, Monaco, "SF Mono", monospace;
  font-size: 11.5px;
  padding: 2px 6px;
  border-radius: 4px;
  background-color: rgba(0, 0, 0, 0.07);
  color: #0f172a;
  word-break: break-all;
}
@media (prefers-color-scheme: dark) {
  body {
    color: #e2e8f0;
  }
  .version-tag {
    background-color: rgba(255, 255, 255, 0.12);
    color: #e2e8f0;
  }
  code {
    background-color: rgba(255, 255, 255, 0.14);
    color: #f1f5f9;
    border: 1px solid rgba(255, 255, 255, 0.15);
  }
}
</style>
</head>
<body>
<div class="version-tag">Version ${ZEPWIRE_VERSION} (${ARCH_LABEL})</div>
<p>This package installs the Zepwire Agent service on your Mac. After installation:</p>
<ul>
<li>Grant <strong>Accessibility</strong> and <strong>Screen Recording</strong> permissions when prompted by macOS.</li>
<li>The agent will automatically start and connect in the background.</li>
<li>Remote control keyboard and mouse input is natively supported via macOS CoreGraphics — no extra software needed.</li>
<li>To adjust server settings, edit: <code>/Library/Application Support/Zepwire/Agent/ConnectionInfo.json</code></li>
</ul>
<p style="margin-top: 14px; font-size: 12px; opacity: 0.85;">Requires macOS 12 Monterey or later.</p>
</body>
</html>
HTML

    # Copy LICENSE
    for lic in "$SCRIPT_DIR/LICENSE" "$SCRIPT_DIR/../LICENSE"; do
        if [ -f "$lic" ]; then
            cp "$lic" "$BUILD_DIR/resources/LICENSE.txt"
            break
        fi
    done
    [ -f "$BUILD_DIR/resources/LICENSE.txt" ] || echo "Zepwire Networks. All rights reserved." > "$BUILD_DIR/resources/LICENSE.txt"

    # ── Build component PKG ───────────────────────────────────────────────────
    info "Building component package ..."
    pkgbuild \
        --root "$BUILD_DIR/payload" \
        --scripts "$BUILD_DIR/scripts" \
        --identifier "$BUNDLE_ID" \
        --version "$ZEPWIRE_VERSION" \
        --install-location "$INSTALL_LOCATION" \
        "$BUILD_DIR/pkg_components/ZepwireAgent.pkg"

    success "Component package built."

    # ── Build product PKG ─────────────────────────────────────────────────────
    info "Building product package: $PKG_NAME ..."
    productbuild \
        --distribution "$BUILD_DIR/Distribution.xml" \
        --resources "$BUILD_DIR/resources" \
        --package-path "$BUILD_DIR/pkg_components" \
        "$SCRIPT_DIR/$PKG_NAME"

    # ── Sign Product PKG (Production) ─────────────────────────────────────────
    if [ -n "${DEVELOPER_ID_INSTALLER:-}" ]; then
        info "Signing package with Developer ID: $DEVELOPER_ID_INSTALLER ..."
        productsign --sign "$DEVELOPER_ID_INSTALLER" "$SCRIPT_DIR/$PKG_NAME" "$BUILD_DIR/signed.pkg"
        mv -f "$BUILD_DIR/signed.pkg" "$SCRIPT_DIR/$PKG_NAME"
        success "Signed PKG with Developer ID."

        if [ -n "${APPLE_ID:-}" ] && [ -n "${APPLE_PASSWORD:-}" ] && [ -n "${APPLE_TEAM_ID:-}" ]; then
            info "Submitting PKG to Apple Notary Service (notarytool) ..."
            xcrun notarytool submit "$SCRIPT_DIR/$PKG_NAME" \
                --apple-id "$APPLE_ID" \
                --password "$APPLE_PASSWORD" \
                --team-id "$APPLE_TEAM_ID" \
                --wait
            xcrun stapler staple "$SCRIPT_DIR/$PKG_NAME"
            success "Notarized and stapled PKG."
        else
            warn "APPLE_ID / APPLE_PASSWORD / APPLE_TEAM_ID not set. Skipping Apple Notarization."
        fi
    fi

    # ── Build DMG ─────────────────────────────────────────────────────────────
    info "Building DMG: $DMG_NAME ..."
    local DMG_STAGING="$BUILD_DIR/dmg_staging"
    cp "$SCRIPT_DIR/$PKG_NAME" "$DMG_STAGING/"

    # Copy install-mac.sh into DMG for CLI installs
    for sh in \
        "$SCRIPT_DIR/Server/wwwroot/Content/install-mac.sh" \
        "$SCRIPT_DIR/../Server/wwwroot/Content/install-mac.sh" \
        "$SCRIPT_DIR/Setup/install-mac.sh"; do
        [ -f "$sh" ] && cp "$sh" "$DMG_STAGING/Install.sh" && chmod +x "$DMG_STAGING/Install.sh" && break
    done

    # Copy uninstall-mac.sh into DMG for easy uninstallation
    for sh in \
        "$SCRIPT_DIR/Server/wwwroot/Content/uninstall-mac.sh" \
        "$SCRIPT_DIR/../Server/wwwroot/Content/uninstall-mac.sh" \
        "$SCRIPT_DIR/Zepwire.Web/public/Content/uninstall-mac.sh"; do
        [ -f "$sh" ] && cp "$sh" "$DMG_STAGING/Uninstall.sh" && chmod +x "$DMG_STAGING/Uninstall.sh" && break
    done

    cat > "$DMG_STAGING/README.txt" <<README
Zepwire Remote Management Agent v${ZEPWIRE_VERSION} (${DIST_ARCH})
====================================================

QUICK INSTALL (recommended):
  Double-click ${PKG_NAME} and follow on-screen instructions.

CLI INSTALL (optional custom host):
  sudo ZEPWIRE_HOST=http://your-server-ip:5000 bash Install.sh

COMPLETE UNINSTALL (if needed):
  sudo bash Uninstall.sh

After installation:
  1. Grant Accessibility and Screen Recording permissions when macOS prompts.
  2. Configuration file: /Library/Application Support/Zepwire/Agent/ConnectionInfo.json

Platform: macOS 12 Monterey or later (${DIST_ARCH}).
README

    # ── DMG creation skipped by default (set BUILD_DMG=1 to re-enable) ────────
    if [ "${BUILD_DMG:-0}" = "1" ]; then
        local TEMP_DMG="$BUILD_DIR/temp.dmg"
        rm -f "$SCRIPT_DIR/$DMG_NAME" "$TEMP_DMG"
        hdiutil create \
            -volname "Zepwire ${ZEPWIRE_VERSION}" \
            -srcfolder "$DMG_STAGING" \
            -ov \
            -format UDRW \
            -size 300m \
            "$TEMP_DMG"

        hdiutil convert "$TEMP_DMG" \
            -format UDZO \
            -imagekey zlib-level=9 \
            -o "$SCRIPT_DIR/$DMG_NAME"

        rm -f "$TEMP_DMG"
        success "DMG created: $SCRIPT_DIR/$DMG_NAME"

        if [ -n "${DEVELOPER_ID_APPLICATION:-}" ]; then
            info "Signing DMG with Developer ID: $DEVELOPER_ID_APPLICATION ..."
            codesign --sign "$DEVELOPER_ID_APPLICATION" --timestamp "$SCRIPT_DIR/$DMG_NAME"
            success "Signed DMG."

            if [ -n "${APPLE_ID:-}" ] && [ -n "${APPLE_PASSWORD:-}" ] && [ -n "${APPLE_TEAM_ID:-}" ]; then
                info "Submitting DMG to Apple Notary Service (notarytool) ..."
                xcrun notarytool submit "$SCRIPT_DIR/$DMG_NAME" \
                    --apple-id "$APPLE_ID" \
                    --password "$APPLE_PASSWORD" \
                    --team-id "$APPLE_TEAM_ID" \
                    --wait
                xcrun stapler staple "$SCRIPT_DIR/$DMG_NAME"
                success "Notarized and stapled DMG."
            fi
        fi
    else
        info "Skipping DMG generation (PKG-only mode; set BUILD_DMG=1 to also build DMG)."
    fi

    # ── Move to Zepwire.Web/public/Content directory ───────────────────────────
    local TARGET_WEB_DIR="$SCRIPT_DIR/Zepwire.Web/public/Content"
    local TARGET_SERVER_DIR="$SCRIPT_DIR/Server/wwwroot/Content"
    mkdir -p "$TARGET_WEB_DIR"
    mkdir -p "$TARGET_SERVER_DIR"
    
    # Copy to Server wwwroot so the backend can serve updates
    cp -f "$SCRIPT_DIR/$PKG_NAME" "$TARGET_SERVER_DIR/"
    [ "${BUILD_DMG:-0}" = "1" ] && [ -f "$SCRIPT_DIR/$DMG_NAME" ] && cp -f "$SCRIPT_DIR/$DMG_NAME" "$TARGET_SERVER_DIR/"
    [ -f "$SCRIPT_DIR/$ZIP_NAME" ] && cp -f "$SCRIPT_DIR/$ZIP_NAME" "$TARGET_SERVER_DIR/"

    # Move to Web public so the frontend can serve direct downloads
    mv "$SCRIPT_DIR/$PKG_NAME" "$TARGET_WEB_DIR/"
    [ "${BUILD_DMG:-0}" = "1" ] && [ -f "$SCRIPT_DIR/$DMG_NAME" ] && mv "$SCRIPT_DIR/$DMG_NAME" "$TARGET_WEB_DIR/"
    [ -f "$SCRIPT_DIR/$ZIP_NAME" ] && mv "$SCRIPT_DIR/$ZIP_NAME" "$TARGET_WEB_DIR/"
    
    success "Synced $PKG_NAME and $ZIP_NAME to both Zepwire.Web and Server Content directories"

    # ── Cleanup temporary build directory ─────────────────────────────────────
    rm -rf "$BUILD_DIR"

    # ── Summary ───────────────────────────────────────────────────────────────
    echo ""
    echo -e "${GREEN}============================================================${NC}"
    echo -e "${GREEN}  Build complete for $DIST_ARCH!${NC}"
    echo -e "${GREEN}  PKG : $TARGET_SERVER_DIR/$PKG_NAME${NC}"
    echo -e "${GREEN}============================================================${NC}"
    echo ""
}

build_universal() {
    local ARM_ZIP="$SCRIPT_DIR/Zepwire-MacOS-arm64.zip"
    local X64_ZIP="$SCRIPT_DIR/Zepwire-MacOS-x64.zip"
    [ -f "$ARM_ZIP" ] || ARM_ZIP="$SCRIPT_DIR/Server/wwwroot/Content/Zepwire-MacOS-arm64.zip"
    [ -f "$X64_ZIP" ] || X64_ZIP="$SCRIPT_DIR/Server/wwwroot/Content/Zepwire-MacOS-x64.zip"
    [ -f "$ARM_ZIP" ] || die "Missing $ARM_ZIP (needed for universal build)."
    [ -f "$X64_ZIP" ] || die "Missing $X64_ZIP (needed for universal build)."

    local TRAY_ARM_ZIP="$SCRIPT_DIR/Server/wwwroot/Content/MacOS-arm64/Zepwire_Desktop.zip"
    local TRAY_X64_ZIP="$SCRIPT_DIR/Server/wwwroot/Content/MacOS-x64/Zepwire_Desktop.zip"
    local TRAY_ARM_DIR="$SCRIPT_DIR/macos_desktop_arm64"
    local TRAY_X64_DIR="$SCRIPT_DIR/macos_desktop_x64"

    local UNI_DIR="/tmp/zepwire_pkg_universal_$$"
    local PAYLOAD_ROOT="$UNI_DIR/payload"
    local STAGE_AGENT="$PAYLOAD_ROOT/Library/Application Support/Zepwire/Staging/agent"
    local STAGE_TRAY="$PAYLOAD_ROOT/Library/Application Support/Zepwire/Staging/tray"
    local AGENT_DATA_DIR="$PAYLOAD_ROOT/Library/Application Support/Zepwire/Agent"
    local APP_BUNDLE="$PAYLOAD_ROOT/Applications/Zepwire Agent.app"
    local TRAY_APP="$PAYLOAD_ROOT/Library/Application Support/Zepwire/Tray/Zepwire Tray.app"
    local UNINSTALL_APP="$PAYLOAD_ROOT/Applications/Uninstall Zepwire.app"
    local LAUNCH_DAEMONS_DIR="$PAYLOAD_ROOT/Library/LaunchDaemons"
    local LAUNCH_AGENTS_DIR="$PAYLOAD_ROOT/Library/LaunchAgents"
    local PKG_NAME="Zepwire-${ZEPWIRE_VERSION}-macOS-Universal.pkg"

    info "Building client-only Universal PKG ($PKG_NAME) with full Agent, Tray, Permissions Wizard & Uninstaller..."
    rm -rf "$UNI_DIR"
    mkdir -p "$UNI_DIR/unpack_agent_arm64" "$UNI_DIR/unpack_agent_x64" \
             "$UNI_DIR/unpack_tray_arm64" "$UNI_DIR/unpack_tray_x64" \
             "$STAGE_AGENT/common" "$STAGE_AGENT/arm64" "$STAGE_AGENT/x64" \
             "$STAGE_TRAY/common" "$STAGE_TRAY/arm64" "$STAGE_TRAY/x64" \
             "$AGENT_DATA_DIR" \
             "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources" \
             "$TRAY_APP/Contents/MacOS" "$TRAY_APP/Contents/Resources" \
             "$UNINSTALL_APP/Contents/MacOS" "$UNINSTALL_APP/Contents/Resources" \
             "$LAUNCH_DAEMONS_DIR" "$LAUNCH_AGENTS_DIR" \
             "$UNI_DIR/scripts" "$UNI_DIR/resources"

    dedupe_dirs() {
        local src_arm="$1" src_x64="$2" dest="$3"
        local shared=0 arm_only=0 x64_only=0
        while IFS= read -r -d '' file; do
            local rel="${file#$src_arm/}"
            if [ -f "$src_x64/$rel" ]; then
                local h1 h2
                h1="$(shasum -a 256 "$file" | awk '{print $1}')"
                h2="$(shasum -a 256 "$src_x64/$rel" | awk '{print $1}')"
                if [ "$h1" = "$h2" ]; then
                    mkdir -p "$dest/common/$(dirname "$rel")"
                    cp -p "$file" "$dest/common/$rel"
                    shared=$((shared + 1))
                    continue
                fi
            fi
            mkdir -p "$dest/arm64/$(dirname "$rel")"
            cp -p "$file" "$dest/arm64/$rel"
            arm_only=$((arm_only + 1))
        done < <(find "$src_arm" -type f -not -name "*.pdb" -not -name "*Zepwire_Server*" -print0)

        while IFS= read -r -d '' file; do
            local rel="${file#$src_x64/}"
            [ -f "$dest/common/$rel" ] && continue
            mkdir -p "$dest/x64/$(dirname "$rel")"
            cp -p "$file" "$dest/x64/$rel"
            x64_only=$((x64_only + 1))
        done < <(find "$src_x64" -type f -not -name "*.pdb" -not -name "*Zepwire_Server*" -print0)

        info "Deduplicated $(basename "$dest"): common=$shared, arm64-only=$arm_only, x64-only=$x64_only"
    }

    unzip -qo "$ARM_ZIP" -d "$UNI_DIR/unpack_agent_arm64" -x "*.pdb" "*Zepwire_Server*" 2>/dev/null || true
    unzip -qo "$X64_ZIP" -d "$UNI_DIR/unpack_agent_x64" -x "*.pdb" "*Zepwire_Server*" 2>/dev/null || true
    dedupe_dirs "$UNI_DIR/unpack_agent_arm64" "$UNI_DIR/unpack_agent_x64" "$STAGE_AGENT"

    if [ -d "$TRAY_ARM_DIR" ] && [ -d "$TRAY_X64_DIR" ]; then
        cp -Rf "$TRAY_ARM_DIR/." "$UNI_DIR/unpack_tray_arm64/"
        cp -Rf "$TRAY_X64_DIR/." "$UNI_DIR/unpack_tray_x64/"
        dedupe_dirs "$UNI_DIR/unpack_tray_arm64" "$UNI_DIR/unpack_tray_x64" "$STAGE_TRAY"
    elif [ -f "$TRAY_ARM_ZIP" ] && [ -f "$TRAY_X64_ZIP" ]; then
        unzip -qo "$TRAY_ARM_ZIP" -d "$UNI_DIR/unpack_tray_arm64" -x "*.pdb" "*Zepwire_Server*" 2>/dev/null || true
        unzip -qo "$TRAY_X64_ZIP" -d "$UNI_DIR/unpack_tray_x64" -x "*.pdb" "*Zepwire_Server*" 2>/dev/null || true
        dedupe_dirs "$UNI_DIR/unpack_tray_arm64" "$UNI_DIR/unpack_tray_x64" "$STAGE_TRAY"
    else
        warn "Tray binaries not found — Zepwire Tray.app will be empty."
    fi

    if [ -f "$SCRIPT_DIR/Desktop.Native/Mac/MacCapturer.m" ]; then
        clang -dynamiclib -fobjc-arc -framework Foundation -framework CoreGraphics -framework ScreenCaptureKit -framework CoreMedia -framework CoreVideo -framework VideoToolbox -arch arm64 -mmacosx-version-min=13.0 "$SCRIPT_DIR/Desktop.Native/Mac/MacCapturer.m" -o "$UNI_DIR/lib_arm64.dylib" 2>/dev/null || true
        clang -dynamiclib -fobjc-arc -framework Foundation -framework CoreGraphics -framework ScreenCaptureKit -framework CoreMedia -framework CoreVideo -framework VideoToolbox -arch x86_64 -mmacosx-version-min=13.0 "$SCRIPT_DIR/Desktop.Native/Mac/MacCapturer.m" -o "$UNI_DIR/lib_x64.dylib" 2>/dev/null || true
        if [ -f "$UNI_DIR/lib_arm64.dylib" ] && [ -f "$UNI_DIR/lib_x64.dylib" ]; then
            lipo -create "$UNI_DIR/lib_arm64.dylib" "$UNI_DIR/lib_x64.dylib" -output "$UNI_DIR/libZepwireMacNative.dylib"
            cp -f "$UNI_DIR/libZepwireMacNative.dylib" "$STAGE_AGENT/common/libZepwireMacNative.dylib"
            cp -f "$UNI_DIR/libZepwireMacNative.dylib" "$STAGE_TRAY/common/libZepwireMacNative.dylib"
        fi
    fi

    echo "APPL????" > "$APP_BUNDLE/Contents/PkgInfo"
    echo "APPL????" > "$TRAY_APP/Contents/PkgInfo"
    echo "APPL????" > "$UNINSTALL_APP/Contents/PkgInfo"
    if [ -f "$SCRIPT_DIR/Assets/AppIcon.icns" ]; then
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$APP_BUNDLE/Contents/Resources/AppIcon.icns"
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$TRAY_APP/Contents/Resources/AppIcon.icns"
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$UNINSTALL_APP/Contents/Resources/AppIcon.icns"
    fi

    cat > "$APP_BUNDLE/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key>
    <string>com.zepwire.agent</string>
    <key>CFBundleName</key>
    <string>Zepwire Agent</string>
    <key>CFBundleDisplayName</key>
    <string>Zepwire Agent</string>
    <key>CFBundleExecutable</key>
    <string>Zepwire_Agent</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIconName</key>
    <string>AppIcon</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSBackgroundOnly</key>
    <true/>
    <key>NSScreenCaptureUsageDescription</key>
    <string>Zepwire requires screen recording permission to allow remote screen viewing and remote control by your administrator.</string>
    <key>NSAppleEventsUsageDescription</key>
    <string>Zepwire requires system automation permissions to simulate keyboard and mouse input during remote control.</string>
    <key>NSAccessibilityUsageDescription</key>
    <string>Zepwire requires Accessibility permission to simulate keyboard and mouse input during remote control sessions.</string>
</dict>
</plist>
EOF

    cat > "$TRAY_APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key>
    <string>com.zepwire.tray</string>
    <key>CFBundleName</key>
    <string>Zepwire Tray</string>
    <key>CFBundleDisplayName</key>
    <string>Zepwire Tray</string>
    <key>CFBundleExecutable</key>
    <string>Zepwire_Tray</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleIconName</key>
    <string>AppIcon</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSUIElement</key>
    <true/>
</dict>
</plist>
EOF

    cat > "$UNINSTALL_APP/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>uninstall-launcher</string>
    <key>CFBundleIdentifier</key>
    <string>${BUNDLE_ID}.uninstaller</string>
    <key>CFBundleName</key>
    <string>Uninstall Zepwire</string>
    <key>CFBundleDisplayName</key>
    <string>Uninstall Zepwire</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${ZEPWIRE_VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${ZEPWIRE_VERSION}</string>
</dict>
</plist>
EOF

    if [ -f "$SCRIPT_DIR/Server/wwwroot/Content/uninstall-mac.sh" ]; then
        cp -f "$SCRIPT_DIR/Server/wwwroot/Content/uninstall-mac.sh" "$AGENT_DATA_DIR/uninstall-mac.sh"
        chmod +x "$AGENT_DATA_DIR/uninstall-mac.sh"
    fi

    cat > "$UNINSTALL_APP/Contents/MacOS/uninstall-launcher" <<'UNINSTALL_LAUNCHER'
#!/bin/bash
set -uo pipefail

UNINSTALL_META="/Library/Application Support/Zepwire/Branding/uninstall-meta.json"
CONN_INFO="/Library/Application Support/Zepwire/Agent/ConnectionInfo.json"
UNINSTALL_SCRIPT="/Library/Application Support/Zepwire/Agent/uninstall-mac.sh"

read_json_key() {
    local file="$1" key="$2"
    /usr/bin/plutil -extract "$key" raw -o - "$file" 2>/dev/null || \
        /usr/bin/sed -n "s/.*\"$key\"[[:space:]]*:[[:space:]]*\"\([^\"]*\)\".*/\1/p" "$file" | head -n 1
}

show_error() {
    local msg="$1"
    /usr/bin/osascript -e "display dialog \"$msg\" buttons {\"OK\"} default button \"OK\" with icon stop with title \"Uninstall Zepwire\"" >/dev/null 2>&1 || true
}

META_FILE=""
if [ -r "$UNINSTALL_META" ]; then
    META_FILE="$UNINSTALL_META"
elif [ -r "$CONN_INFO" ]; then
    META_FILE="$CONN_INFO"
fi

if [ -z "$META_FILE" ]; then
    show_error "Cannot read Zepwire organization configuration. Removal was cancelled."
    exit 1
fi

HOST="$(read_json_key "$META_FILE" "Host" | sed 's:/*$::')"
ORG_ID="$(read_json_key "$META_FILE" "OrganizationID")"

if [ -z "$HOST" ] || [ -z "$ORG_ID" ]; then
    show_error "Zepwire organization configuration is incomplete. Removal was cancelled."
    exit 1
fi

TMP_RESP="$(mktemp /tmp/zepwire_uninstall_resp.XXXXXX)"
HTTP_CODE="$(curl -sS --max-time 8 -o "$TMP_RESP" -w "%{http_code}" \
    -X POST \
    -H "Content-Type: application/json" \
    -H "X-Requested-With: XMLHttpRequest" \
    -d "{\"organizationId\":\"$ORG_ID\",\"token\":\"\"}" \
    "$HOST/api/UninstallProtection/verify" 2>/dev/null || echo "000")"
CHECK_JSON="$(cat "$TMP_RESP" 2>/dev/null || echo "")"
rm -f "$TMP_RESP"

if [ "$HTTP_CODE" != "200" ]; then
    show_error "Could not verify uninstall protection with $HOST (HTTP $HTTP_CODE). Removal was cancelled."
    exit 1
fi

COMPACT_CHECK="$(printf '%s' "$CHECK_JSON" | tr -d '[:space:]')"
if printf '%s' "$COMPACT_CHECK" | grep -q '"required":true'; then
    USER_TOKEN="$(/usr/bin/osascript -e 'text returned of (display dialog "Enter your organization uninstall password/token to remove Zepwire Agent:" default answer "" with hidden answer buttons {"Cancel", "Continue"} default button "Continue" with title "Uninstall Zepwire")' 2>/dev/null || exit 0)"
    if [ -z "$USER_TOKEN" ]; then
        show_error "Uninstall password/token is required. Removal was cancelled."
        exit 1
    fi

    ESCAPED_TOKEN="$(printf '%s' "$USER_TOKEN" | /usr/bin/sed 's/\\/\\\\/g; s/"/\\"/g')"
    TMP_VER="$(mktemp /tmp/zepwire_uninstall_ver.XXXXXX)"
    VER_CODE="$(curl -sS --max-time 8 -o "$TMP_VER" -w "%{http_code}" \
        -X POST \
        -H "Content-Type: application/json" \
        -H "X-Requested-With: XMLHttpRequest" \
        -d "{\"organizationId\":\"$ORG_ID\",\"token\":\"$ESCAPED_TOKEN\"}" \
        "$HOST/api/UninstallProtection/verify" 2>/dev/null || echo "000")"
    VERIFY_JSON="$(cat "$TMP_VER" 2>/dev/null || echo "")"
    rm -f "$TMP_VER"

    COMPACT_VERIFY="$(printf '%s' "$VERIFY_JSON" | tr -d '[:space:]')"
    if [ "$VER_CODE" != "200" ] || ! printf '%s' "$COMPACT_VERIFY" | grep -q '"valid":true'; then
        show_error "Invalid uninstall password/token. Removal was cancelled."
        exit 1
    fi
elif ! printf '%s' "$COMPACT_CHECK" | grep -q '"required":false'; then
    show_error "Unexpected response while verifying uninstall protection. Removal was cancelled."
    exit 1
fi

/usr/bin/osascript -e "do shell script \"bash '$UNINSTALL_SCRIPT' && rm -rf '/Applications/Uninstall Zepwire.app'\" with administrator privileges" || exit 1
/usr/bin/osascript -e 'display dialog "Zepwire Agent has been completely removed." buttons {"OK"} default button "OK" with title "Uninstall Zepwire"' >/dev/null 2>&1 || true
UNINSTALL_LAUNCHER
    chmod +x "$UNINSTALL_APP/Contents/MacOS/uninstall-launcher"

    for plist in com.zepwire.agent.plist com.zepwire.tray.plist; do
        for candidate in \
            "$SCRIPT_DIR/$plist" \
            "$SCRIPT_DIR/Setup/$plist" \
            "$SCRIPT_DIR/Server/wwwroot/Content/$plist"; do
            if [ -f "$candidate" ]; then
                if [ "$plist" = "com.zepwire.tray.plist" ]; then
                    cp "$candidate" "$LAUNCH_AGENTS_DIR/$plist"
                else
                    cp "$candidate" "$LAUNCH_DAEMONS_DIR/$plist"
                    cp "$candidate" "$AGENT_DATA_DIR/$plist"
                fi
                break
            fi
        done
    done

    cat > "$UNI_DIR/scripts/preinstall" <<'SCRIPT'
#!/bin/bash
set -euo pipefail
launchctl bootout system /Library/LaunchDaemons/com.zepwire.agent.plist 2>/dev/null || true
launchctl unload /Library/LaunchDaemons/com.zepwire.agent.plist 2>/dev/null || true

ACTIVE_UID=$(id -u $(stat -f "%Su" /dev/console 2>/dev/null || echo "") 2>/dev/null || echo "")
if [ -n "$ACTIVE_UID" ] && [ "$ACTIVE_UID" != "0" ]; then
    launchctl bootout "gui/$ACTIVE_UID" /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
    launchctl asuser "$ACTIVE_UID" launchctl unload /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true
fi

pkill -f Zepwire_Tray 2>/dev/null || true
pkill -f Zepwire_Agent 2>/dev/null || true
sleep 1
exit 0
SCRIPT

    cat > "$UNI_DIR/scripts/postinstall" <<'SCRIPT'
#!/bin/bash
set -euo pipefail

APP_DIR="/Applications/Zepwire Agent.app"
INSTALL_DIR="/Library/Application Support/Zepwire"
AGENT_DIR="$INSTALL_DIR/Agent"
TRAY_DIR="$INSTALL_DIR/Tray"
TRAY_APP="$TRAY_DIR/Zepwire Tray.app"
STAGING_DIR="$INSTALL_DIR/Staging"
UNINSTALL_APP="/Applications/Uninstall Zepwire.app"
LAUNCH_DAEMONS="/Library/LaunchDaemons"
LAUNCH_AGENTS="/Library/LaunchAgents"

if [ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" = "1" ]; then
    TARGET_ARCH="arm64"
else
    TARGET_ARCH="x64"
fi

echo "[Zepwire Universal] Assembling Agent & Tray for $TARGET_ARCH"
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources" "$TRAY_APP/Contents/MacOS" "$TRAY_APP/Contents/Resources" "$AGENT_DIR" "$LAUNCH_DAEMONS" "$LAUNCH_AGENTS"

if [ -d "$STAGING_DIR/agent/common" ]; then
    cp -Rf "$STAGING_DIR/agent/common/." "$APP_DIR/Contents/MacOS/"
fi
if [ -d "$STAGING_DIR/agent/$TARGET_ARCH" ]; then
    cp -Rf "$STAGING_DIR/agent/$TARGET_ARCH/." "$APP_DIR/Contents/MacOS/"
fi
if [ -d "$STAGING_DIR/tray/common" ]; then
    cp -Rf "$STAGING_DIR/tray/common/." "$TRAY_APP/Contents/MacOS/"
fi
if [ -d "$STAGING_DIR/tray/$TARGET_ARCH" ]; then
    cp -Rf "$STAGING_DIR/tray/$TARGET_ARCH/." "$TRAY_APP/Contents/MacOS/"
fi
if [ -f "$TRAY_APP/Contents/MacOS/Zepwire_Desktop_Mac" ]; then
    mv -f "$TRAY_APP/Contents/MacOS/Zepwire_Desktop_Mac" "$TRAY_APP/Contents/MacOS/Zepwire_Tray"
fi
rm -rf "$STAGING_DIR"

if [ -f "$AGENT_DIR/Zepwire_Agent" ] && [ ! -L "$AGENT_DIR/Zepwire_Agent" ]; then
    rm -f "$AGENT_DIR/Zepwire_Agent"
fi
rm -rf "$AGENT_DIR/runtimes" 2>/dev/null || true
ln -sf "$APP_DIR/Contents/MacOS/Zepwire_Agent" "$AGENT_DIR/Zepwire_Agent"

chmod -R 755 "$APP_DIR" "$TRAY_APP" "$UNINSTALL_APP" "$AGENT_DIR" 2>/dev/null || true
chmod 755 "$INSTALL_DIR" "$TRAY_DIR" 2>/dev/null || true
chmod +x "$APP_DIR/Contents/MacOS/Zepwire_Agent" "$TRAY_APP/Contents/MacOS/Zepwire_Tray" 2>/dev/null || true
chmod 644 "$LAUNCH_DAEMONS/com.zepwire.agent.plist" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true
chown -R root:wheel "$APP_DIR" "$INSTALL_DIR" "$UNINSTALL_APP" 2>/dev/null || true
chown root:wheel "$LAUNCH_DAEMONS/com.zepwire.agent.plist" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true

xattr -rd com.apple.quarantine "$APP_DIR" "$INSTALL_DIR" "$UNINSTALL_APP" 2>/dev/null || true

CONN_INFO="$AGENT_DIR/ConnectionInfo.json"
IDENTITY_FILE="$INSTALL_DIR/identity.json"
PKG_SOURCE="${1:-}"
EMBEDDED_HOST=""
EMBEDDED_ORG=""
if [ -n "$PKG_SOURCE" ] && command -v /usr/bin/python3 >/dev/null 2>&1; then
    PARSED="$(/usr/bin/python3 - "$PKG_SOURCE" <<'PYEOF' 2>/dev/null || true
import base64, os, re, sys
name = os.path.splitext(os.path.basename(sys.argv[1]))[0]
s, e = name.rfind('['), name.rfind(']')
if s == -1 or e <= s:
    sys.exit(0)
b64 = name[s+1:e].replace('_', '/').replace('-', '+')
b64 += '=' * ((4 - len(b64) % 4) % 4)
raw = base64.b64decode(b64)
url_m = re.search(rb'https?://[^\x00-\x1f\x7f-\xff]+', raw)
host = url_m.group(0).decode('utf-8', 'ignore') if url_m else ''
idx = raw.find(b'OrganizationId')
org = ''
if idx != -1:
    after = raw[idx + len(b'OrganizationId'):]
    if after:
        b = after[0]
        if 0xa0 <= b <= 0xbf:
            n = b & 0x1f
            org = after[1:1+n].decode('utf-8', 'ignore')
        elif b == 0xd9 and len(after) > 1:
            n = after[1]
            org = after[2:2+n].decode('utf-8', 'ignore')
if host:
    print(host)
    print(org)
PYEOF
)"
    EMBEDDED_HOST="$(printf '%s\n' "$PARSED" | sed -n '1p')"
    EMBEDDED_ORG="$(printf '%s\n' "$PARSED" | sed -n '2p')"
fi

if [ -f "$IDENTITY_FILE" ]; then
    cp -f "$IDENTITY_FILE" "$CONN_INFO" 2>/dev/null || true
elif [ -f "$CONN_INFO" ]; then
    cp -f "$CONN_INFO" "$IDENTITY_FILE" 2>/dev/null || true
elif [ ! -f "$CONN_INFO" ]; then
    DEVICE_ID="$(uuidgen | tr '[:upper:]' '[:lower:]')"
    cat > "$CONN_INFO" <<EOF
{
  "DeviceID": "$DEVICE_ID",
  "Host": "${EMBEDDED_HOST:-http://localhost:5000}",
  "OrganizationID": "${EMBEDDED_ORG:-0}"
}
EOF
    cp -f "$CONN_INFO" "$IDENTITY_FILE" 2>/dev/null || true
fi

if [ -n "$EMBEDDED_HOST" ] && [ -f "$CONN_INFO" ] && command -v /usr/bin/python3 >/dev/null 2>&1; then
    /usr/bin/python3 - "$CONN_INFO" "$EMBEDDED_HOST" "$EMBEDDED_ORG" <<'PYEOF' 2>/dev/null || true
import json, sys
path, host, org = sys.argv[1], sys.argv[2], sys.argv[3]
with open(path, 'r', encoding='utf-8') as f:
    d = json.load(f)
d['Host'] = host
if org:
    d['OrganizationID'] = org
with open(path, 'w', encoding='utf-8') as f:
    json.dump(d, f, indent=2)
PYEOF
    cp -f "$CONN_INFO" "$IDENTITY_FILE" 2>/dev/null || true
fi
mkdir -p "$INSTALL_DIR/Branding"
chmod 755 "$INSTALL_DIR/Branding" 2>/dev/null || true
if [ -f "$CONN_INFO" ] && command -v /usr/bin/python3 >/dev/null 2>&1; then
    /usr/bin/python3 - "$CONN_INFO" "$INSTALL_DIR/Branding/uninstall-meta.json" <<'PYEOF' 2>/dev/null || true
import json, sys
src, dst = sys.argv[1], sys.argv[2]
with open(src, 'r', encoding='utf-8') as f:
    d = json.load(f)
with open(dst, 'w', encoding='utf-8') as f:
    json.dump({'Host': d.get('Host', ''), 'OrganizationID': d.get('OrganizationID', '')}, f, indent=2)
PYEOF
    chmod 644 "$INSTALL_DIR/Branding/uninstall-meta.json" 2>/dev/null || true
fi
chmod 644 "$CONN_INFO" 2>/dev/null || true
chmod 600 "$IDENTITY_FILE" 2>/dev/null || true
rm -f "$APP_DIR/Contents/MacOS/ConnectionInfo.json" "$APP_DIR/Contents/Resources/ConnectionInfo.json" 2>/dev/null || true

for bundle in "$APP_DIR" "$TRAY_APP"; do
    rm -rf "$bundle/Contents/MacOS/runtimes/win" "$bundle/Contents/MacOS/runtimes/linux" "$bundle/Contents/MacOS/BuildHost-net472" 2>/dev/null || true
    rm -f "$bundle/Contents/MacOS/"*.pdb 2>/dev/null || true
    for dir in runtimes BuildHost-netcore; do
        if [ -d "$bundle/Contents/MacOS/$dir" ] && [ ! -L "$bundle/Contents/MacOS/$dir" ]; then
            mv "$bundle/Contents/MacOS/$dir" "$bundle/Contents/Resources/$dir" 2>/dev/null || true
            ln -sf "../Resources/$dir" "$bundle/Contents/MacOS/$dir" 2>/dev/null || true
        fi
    done
    for f in "$bundle/Contents/MacOS/"*.json "$bundle/Contents/MacOS/"*.xml "$bundle/Contents/MacOS/"*.txt; do
        if [ -f "$f" ] && [ ! -L "$f" ]; then
            fname=$(basename "$f")
            mv -f "$f" "$bundle/Contents/Resources/$fname" 2>/dev/null || true
            ln -sf "../Resources/$fname" "$bundle/Contents/MacOS/$fname" 2>/dev/null || true
        fi
    done
    find "$bundle/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - {} \; 2>/dev/null || true
done
codesign --force --sign - --identifier "com.zepwire.agent" -r '=designated => identifier "com.zepwire.agent"' "$APP_DIR/Contents/MacOS/Zepwire_Agent" 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.agent" -r '=designated => identifier "com.zepwire.agent"' "$APP_DIR" 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.tray" -r '=designated => identifier "com.zepwire.tray"' "$TRAY_APP/Contents/MacOS/Zepwire_Tray" 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.tray" -r '=designated => identifier "com.zepwire.tray"' "$TRAY_APP" 2>/dev/null || true
codesign --force --sign - --identifier "com.zepwire.agent.uninstaller" "$UNINSTALL_APP" 2>/dev/null || true

/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$APP_DIR" 2>/dev/null || true
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$TRAY_APP" 2>/dev/null || true
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$UNINSTALL_APP" 2>/dev/null || true

if [ -f "$LAUNCH_DAEMONS/com.zepwire.agent.plist" ]; then
    launchctl bootout system "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
    launchctl bootstrap system "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null \
      || launchctl load -w "$LAUNCH_DAEMONS/com.zepwire.agent.plist" 2>/dev/null || true
fi

ACTIVE_USER=$(stat -f "%Su" /dev/console 2>/dev/null || echo "")
ACTIVE_UID=$(id -u "$ACTIVE_USER" 2>/dev/null || echo "")

if [ -n "$ACTIVE_USER" ] && [ "$ACTIVE_USER" != "root" ] && [ -n "$ACTIVE_UID" ]; then
    if [ -f "$LAUNCH_AGENTS/com.zepwire.tray.plist" ]; then
        launchctl bootout "gui/$ACTIVE_UID" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true
        launchctl bootstrap "gui/$ACTIVE_UID" "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null \
          || launchctl asuser "$ACTIVE_UID" launchctl load -w "$LAUNCH_AGENTS/com.zepwire.tray.plist" 2>/dev/null || true
    fi

    TD_POST="$(mktemp -d /tmp/zepwire_perms_post.XXXXXX)"
    chmod 777 "$TD_POST" 2>/dev/null || true
    launchctl asuser "$ACTIVE_UID" open -W -n --env DOTNET_BUNDLE_EXTRACT_BASE_DIR="$TD_POST" -a "$APP_DIR" --args --check-permissions-file "$TD_POST/perms.txt" >/dev/null 2>&1 || true

    HAS_SR=0
    HAS_AX=0
    if [ -f "$TD_POST/perms.txt" ]; then
        grep -q "\[1\] Screen Recording Permission : GRANTED" "$TD_POST/perms.txt" && HAS_SR=1 || true
        grep -q "\[2\] Accessibility Permission    : GRANTED" "$TD_POST/perms.txt" && HAS_AX=1 || true
    fi
    rm -rf "$TD_POST" 2>/dev/null || true

    if [ "$HAS_SR" -eq 1 ] && [ "$HAS_AX" -eq 1 ]; then
        true
    else
        TD_REQ="$(mktemp -d /tmp/zepwire_req.XXXXXX)"
        chmod 777 "$TD_REQ" 2>/dev/null || true
        launchctl asuser "$ACTIVE_UID" open -n --env DOTNET_BUNDLE_EXTRACT_BASE_DIR="$TD_REQ" -a "$APP_DIR" --args --request-permissions >/dev/null 2>&1 || true

        WIZARD_SCRIPT="$INSTALL_DIR/ZepwireSetupWizard.scpt"
        cat > "$WIZARD_SCRIPT" <<'EOF'
    delay 2
    repeat
        set isAx to false
        set isSr to false
        try
            set axCheck to do shell script "TD=$(mktemp -d /tmp/zepwire_chk.XXXXXX) && chmod 777 \"$TD\" && open -W -n --env DOTNET_BUNDLE_EXTRACT_BASE_DIR=\"$TD\" -a '/Applications/Zepwire Agent.app' --args --check-permissions-file \"$TD/perms.txt\" >/dev/null 2>&1 || true; cat \"$TD/perms.txt\" 2>/dev/null || true; rm -rf \"$TD\""
            if axCheck contains "[2] Accessibility Permission    : GRANTED" then set isAx to true
            if axCheck contains "[1] Screen Recording Permission : GRANTED" then set isSr to true
        end try
        if isAx and isSr then
            display dialog "✅ Screen Recording\n✅ Accessibility\n\nAll permissions granted! Zepwire Agent is ready." with title "Zepwire Setup" buttons {"Finish"} default button "Finish" with icon note
            exit repeat
        else
            set msg to "Zepwire needs permissions to enable Remote Control:\n\n"
            if isSr then
                set msg to msg & "✅ Screen Recording\n"
            else
                set msg to msg & "❌ Screen Recording (Required for viewing screen)\n"
            end if
            if isAx then
                set msg to msg & "✅ Accessibility\n"
            else
                set msg to msg & "❌ Accessibility (Required for keyboard/mouse control)\n"
            end if
            set btn to button returned of (display dialog msg with title "Zepwire Setup" buttons {"Open System Settings", "Check Again"} default button "Check Again" with icon caution)
            if btn is "Open System Settings" then
                if not isSr then
                    try
                        do shell script "open 'x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_ScreenCapture'"
                    end try
                else if not isAx then
                    try
                        do shell script "open 'x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension?Privacy_Accessibility'"
                    end try
                end if
            end if
        end if
    end repeat
EOF
        chmod 644 "$WIZARD_SCRIPT"
        launchctl asuser "$ACTIVE_UID" osascript "$WIZARD_SCRIPT" >/dev/null 2>&1 &
    fi
fi

exit 0
SCRIPT
    chmod +x "$UNI_DIR/scripts/preinstall" "$UNI_DIR/scripts/postinstall"

    pkgbuild \
        --root "$PAYLOAD_ROOT" \
        --scripts "$UNI_DIR/scripts" \
        --identifier "${BUNDLE_ID}.universal" \
        --version "$ZEPWIRE_VERSION" \
        --install-location "$INSTALL_LOCATION" \
        --min-os-version 12.0 \
        --compression latest \
        "$UNI_DIR/component.pkg"

    cat > "$UNI_DIR/distribution.xml" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<installer-gui-script minSpecVersion="2">
    <title>Zepwire Remote Management Agent ${ZEPWIRE_VERSION}</title>
    <organization>com.zepwire</organization>
    <domains enable_localSystem="true"/>
    <options customize="never" require-scripts="true" rootVolumeOnly="true" hostArchitectures="arm64,x86_64"/>
    <choices-outline>
        <line choice="default">
            <line choice="${BUNDLE_ID}.universal"/>
        </line>
    </choices-outline>
    <choice id="default"/>
    <choice id="${BUNDLE_ID}.universal" visible="true" title="Zepwire Agent" description="Installs the Zepwire remote management agent, Tray, and Uninstaller." start_selected="true">
        <pkg-ref id="${BUNDLE_ID}.universal"/>
    </choice>
    <pkg-ref id="${BUNDLE_ID}.universal" version="${ZEPWIRE_VERSION}" onConclusion="none">component.pkg</pkg-ref>
</installer-gui-script>
EOF

    productbuild \
        --distribution "$UNI_DIR/distribution.xml" \
        --package-path "$UNI_DIR" \
        "$SCRIPT_DIR/$PKG_NAME"

    local TARGET_SERVER_DIR="$SCRIPT_DIR/Server/wwwroot/Content"
    local TARGET_PUBLIC_DIR="$SCRIPT_DIR/Zepwire.Web/public/Content"
    mkdir -p "$TARGET_SERVER_DIR" "$TARGET_PUBLIC_DIR"
    cp -f "$SCRIPT_DIR/$PKG_NAME" "$TARGET_SERVER_DIR/"
    cp -f "$SCRIPT_DIR/$PKG_NAME" "$TARGET_PUBLIC_DIR/"
    rm -f "$SCRIPT_DIR/$PKG_NAME"
    success "Created client-only Universal PKG: $TARGET_SERVER_DIR/$PKG_NAME ($(du -h "$TARGET_SERVER_DIR/$PKG_NAME" | awk '{print $1}'))"

    rm -rf "$UNI_DIR"
}

# ── Entry point ───────────────────────────────────────────────────────────────
TARGET="${1:-$(uname -m)}"

if [ "$TARGET" = "universal" ]; then
    build_universal
elif [ "$TARGET" = "all" ]; then
    info "Building both Apple Silicon (arm64) and Intel (x86_64) packages..."
    build_arch "arm64"
    build_arch "x86_64"
elif [ "$TARGET" = "arm64" ]; then
    build_arch "arm64"
elif [ "$TARGET" = "x86_64" ] || [ "$TARGET" = "x64" ]; then
    build_arch "x86_64"
else
    # Default to host arch
    if [ "$TARGET" = "arm64" ]; then
        build_arch "arm64"
    else
        build_arch "x86_64"
    fi
fi

chmod +x "$SCRIPT_DIR/build-macos-pkg.sh" 2>/dev/null || true
