#!/bin/bash
# Build the menu bar app as a real app bundle: .build/Telic Desktop.app (LSUIElement, so no Dock icon).
# It does NOT install anything: no /Applications copy, no login item. Run it with: open ".build/Telic Desktop.app"
# A bundle gives the app one name in System Settings > Privacy & Security, and lets it post notices.
# The bundle is signed ad hoc. A new build has a new signature, so macOS may ask for Accessibility and Screen Recording again.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
cd "$here"
swift build -c release
bin="$(swift build -c release --show-bin-path)/TelicDesktop"
app="$here/.build/Telic Desktop.app"
rm -rf "$app"
mkdir -p "$app/Contents/MacOS"
cp "$bin" "$app/Contents/MacOS/TelicDesktop"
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
  <key>CFBundleShortVersionString</key><string>0.29.0</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSUIElement</key><true/>
  <key>NSScreenCaptureUsageDescription</key><string>Telic takes a small picture of the part you point at, and keeps it on this computer.</string>
</dict></plist>
PLIST
codesign --force --sign - "$app" >/dev/null
echo "Built: $app"
