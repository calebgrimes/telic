#!/bin/bash
# Make a local signing key once, so every build of Telic Desktop has the same signature.
# Why: macOS ties Accessibility and Screen Recording to an app's signature. An ad hoc build has a new
# signature each time, so a rebuild turns those switches off. With this key, make-app.sh signs every
# build with one certificate, and the switches stay on.
# What it makes, all on this Mac only (nothing goes to Apple or the network):
#   ~/Library/Keychains/telic-signing.keychain-db  its own keychain, apart from the login keychain
#   ~/.config/telic/signing/keychain-pass          that keychain's random password (mode 600)
# The certificate is self-signed ("Telic Local Signing"), good for this Mac only. Other Macs still use ad hoc.
# Run it again to check: it does nothing if the key exists. Undo: security delete-keychain <the keychain>; rm -r ~/.config/telic/signing
set -euo pipefail
NAME="Telic Local Signing"
KC="$HOME/Library/Keychains/telic-signing.keychain-db"
DIR="$HOME/.config/telic/signing"
PASS="$DIR/keychain-pass"

if [ -f "$KC" ] && [ -f "$PASS" ]; then
  security unlock-keychain -p "$(cat "$PASS")" "$KC"
  if security find-certificate -c "$NAME" "$KC" >/dev/null 2>&1; then echo "Key exists: $NAME in $KC"; exit 0; fi
fi

mkdir -p "$DIR"; chmod 700 "$DIR"
[ -f "$PASS" ] || { openssl rand -hex 24 > "$PASS"; chmod 600 "$PASS"; }
tmp="$(mktemp -d)"; trap 'rm -rf "$tmp"' EXIT
openssl req -x509 -newkey rsa:2048 -sha256 -days 3650 -nodes -subj "/CN=$NAME" \
  -addext "basicConstraints=critical,CA:false" -addext "keyUsage=critical,digitalSignature" \
  -addext "extendedKeyUsage=critical,codeSigning" -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
p12pw="$(openssl rand -hex 12)"
# macOS reads only the old p12 ciphers.
openssl pkcs12 -export -inkey "$tmp/key.pem" -in "$tmp/cert.pem" -name "$NAME" -passout "pass:$p12pw" \
  -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 -out "$tmp/id.p12"

[ -f "$KC" ] || security create-keychain -p "$(cat "$PASS")" "$KC"
security set-keychain-settings "$KC"   # no auto-lock
security unlock-keychain -p "$(cat "$PASS")" "$KC"
security import "$tmp/id.p12" -k "$KC" -P "$p12pw" -T /usr/bin/codesign >/dev/null
security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$(cat "$PASS")" "$KC" >/dev/null
echo "Made: $NAME in $KC"
