#!/bin/bash
# Build the menu bar app as a real app bundle: .build/Telic Desktop.app (LSUIElement, so no Dock icon).
# It does NOT install anything: no /Applications copy, no login item. Run it with: open ".build/Telic Desktop.app"
# A bundle gives the app one name in System Settings > Privacy & Security, and lets it post notices.
# The bundle is signed with the local key from scripts/make-signing-key.sh when it exists, so the permission
# switches carry over to each new build. Without that key it is signed ad hoc, and macOS asks again after each build.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
cd "$here"
swift build -c release
bin="$(swift build -c release --show-bin-path)/TelicDesktop"
app="$here/.build/Telic Desktop.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp "$bin" "$app/Contents/MacOS/TelicDesktop"
cp Resources/AppIcon.icns "$app/Contents/Resources/AppIcon.icns"   # the Telic logo (from .claude-plugin/icon.png)
cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>CFBundleName</key><string>Telic Desktop</string>
  <key>CFBundleDisplayName</key><string>Telic Desktop</string>
  <key>CFBundleIdentifier</key><string>app.telic.desktop</string>
  <key>CFBundleExecutable</key><string>TelicDesktop</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleVersion</key><string>1</string>
  <key>CFBundleShortVersionString</key><string>0.30.19</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSUIElement</key><true/>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>NSScreenCaptureUsageDescription</key><string>Telic takes a small picture of the part you point at, and keeps it on this computer.</string>
</dict></plist>
PLIST
# Sign with the local key from scripts/make-signing-key.sh if this Mac has it: one signature for every
# build, so the permission switches stay on. Without it, ad hoc (each build is new to macOS).
kc="$HOME/Library/Keychains/telic-signing.keychain-db"; pass="$HOME/.config/telic/signing/keychain-pass"
if [ -f "$kc" ] && [ -f "$pass" ] && security unlock-keychain -p "$(cat "$pass")" "$kc" 2>/dev/null \
   && codesign --force --timestamp=none --keychain "$kc" --sign "Telic Local Signing" "$app" 2>/dev/null; then
  echo "Signed: Telic Local Signing (the permission switches carry over)"
else
  codesign --force --sign - "$app" >/dev/null
  echo "Signed: ad hoc (run scripts/make-signing-key.sh once to keep permissions across builds)"
fi
echo "Built: $app"
