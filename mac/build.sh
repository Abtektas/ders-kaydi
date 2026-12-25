#!/bin/bash
# Builds "out/mac/Lectsave.app" for Apple silicon and a zip of it. Needs only the Xcode command line tools.
set -euo pipefail
cd "$(dirname "$0")/.."
app="out/mac/Lectsave.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
swiftc -O -swift-version 5 -target arm64-apple-macos14.0 mac/Sources/*.swift -o "$app/Contents/MacOS/Lectsave"
cp mac/Info.plist "$app/Contents/"
cp "${UPDATE_CERTIFICATE:-build/update.cer}" "$app/Contents/Resources/update.cer"
# For the update test, which has its own releases.
if [ -n "${TEST_VERSION:-}" ]; then
    plutil -replace CFBundleShortVersionString -string "$TEST_VERSION" "$app/Contents/Info.plist"
    plutil -replace Releases -string "$TEST_RELEASES" "$app/Contents/Info.plist"
    plutil -insert NSAppTransportSecurity -json '{"NSAllowsLocalNetworking": true}' "$app/Contents/Info.plist"
fi
cp -R mac/en.lproj mac/tr.lproj "$app/Contents/Resources/"
sips -s format icns -z 256 256 src/app.ico --out "$app/Contents/Resources/app.icns" >/dev/null
# An ad hoc signature: Apple silicon does not run unsigned programs. build/release.sh puts the real one in its place.
codesign --force --sign - "$app"
codesign --verify --strict "$app"
ditto -c -k --keepParent "$app" out/mac/Lectsave-mac.zip
