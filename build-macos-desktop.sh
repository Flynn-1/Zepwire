#!/bin/bash
set -euo pipefail

ZEPWIRE_VERSION="7.8.0"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
TARGET_ARCH="${1:-all}"

build_desktop() {
    local ARCH="$1"
    local PKG_ARCH_TAG=""
    if [ "$ARCH" = "arm64" ]; then
        PKG_ARCH_TAG="arm64"
    else
        PKG_ARCH_TAG="x64"
    fi

    echo "Building Zepwire Desktop for macOS $PKG_ARCH_TAG..."
    local PUBLISH_DIR="$SCRIPT_DIR/macos_desktop_${PKG_ARCH_TAG}"
    rm -rf "$PUBLISH_DIR"
    
    dotnet publish "$SCRIPT_DIR/Desktop.Mac/Desktop.Mac.csproj" \
        -c Release -f net10.0 -r "osx-${PKG_ARCH_TAG}" \
        -o "$PUBLISH_DIR" \
        --self-contained true \
        -p:PublishSingleFile=true \
        -nodeReuse:false

    # Stage Desktop App
    local STAGING_DIR="$PUBLISH_DIR/staging/Zepwire Desktop.app"
    mkdir -p "$STAGING_DIR/Contents/MacOS"
    mkdir -p "$STAGING_DIR/Contents/Resources"

    cp -Rf "$PUBLISH_DIR/Zepwire_Desktop_Mac" "$STAGING_DIR/Contents/MacOS/Zepwire_Desktop"
    chmod +x "$STAGING_DIR/Contents/MacOS/Zepwire_Desktop"

    # Native library
    clang -dynamiclib -fobjc-arc -framework Foundation -framework CoreGraphics -framework ScreenCaptureKit -framework CoreMedia -framework CoreVideo -arch "${ARCH}" -mmacosx-version-min=13.0 "$SCRIPT_DIR/Desktop.Native/Mac/MacCapturer.m" -o "$STAGING_DIR/Contents/MacOS/libZepwireMacNative.dylib"

    # AppIcon
    if [ -f "$SCRIPT_DIR/Assets/AppIcon.icns" ]; then
        cp -f "$SCRIPT_DIR/Assets/AppIcon.icns" "$STAGING_DIR/Contents/Resources/AppIcon.icns"
    fi

    echo "APPL????" > "$STAGING_DIR/Contents/PkgInfo"

    cat > "$STAGING_DIR/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleIdentifier</key>
    <string>com.zepwire.desktop</string>
    <key>CFBundleName</key>
    <string>Zepwire Desktop</string>
    <key>CFBundleDisplayName</key>
    <string>Zepwire Desktop</string>
    <key>CFBundleExecutable</key>
    <string>Zepwire_Desktop</string>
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
    <key>NSScreenCaptureUsageDescription</key>
    <string>Zepwire requires screen recording permission to allow remote screen viewing and remote control by your administrator.</string>
    <key>NSAppleEventsUsageDescription</key>
    <string>Zepwire requires system automation permissions to simulate keyboard and mouse input during remote control.</string>
    <key>NSAccessibilityUsageDescription</key>
    <string>Zepwire requires Accessibility permission to simulate keyboard and mouse input during remote control sessions.</string>
</dict>
</plist>
EOF

    # Sign App
    find "$STAGING_DIR/Contents/MacOS" -type f -name "*.dylib" -exec codesign --force --sign - {} \; 2>/dev/null || true
    codesign --force --sign - --identifier "com.zepwire.desktop" -r "=designated => identifier \"com.zepwire.desktop\"" "$STAGING_DIR"

    # Package into ZIP
    local ZIP_NAME="Zepwire_Desktop.zip"
    local ZIP_PATH="$PUBLISH_DIR/$ZIP_NAME"
    (cd "$PUBLISH_DIR/staging" && zip -r -q "$ZIP_PATH" "Zepwire Desktop.app")

    # Copy to Server Content
    local CONTENT_DIR="$SCRIPT_DIR/Server/wwwroot/Content/MacOS-${PKG_ARCH_TAG}"
    mkdir -p "$CONTENT_DIR"
    cp -Rf "$ZIP_PATH" "$CONTENT_DIR/Zepwire_Desktop.zip"
    
    echo "Zepwire Desktop for macOS $PKG_ARCH_TAG built and copied to $CONTENT_DIR."
}

if [ "$TARGET_ARCH" = "arm64" ] || [ "$TARGET_ARCH" = "all" ]; then
    build_desktop "arm64"
fi

if [ "$TARGET_ARCH" = "x86_64" ] || [ "$TARGET_ARCH" = "all" ] || [ "$TARGET_ARCH" = "x64" ]; then
    build_desktop "x86_64"
fi

echo "Done."
