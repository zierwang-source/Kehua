#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
app="dist/可划.app"
res="$app/Contents/Resources"
mkdir -p "$res" "$app/Contents/MacOS"
cp assistant/Skins/* assistant/almanac.txt LICENSE macOS/可划MCP.py "$res/"
cp macOS/Info.plist "$app/Contents/"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -O -target "${arch}-apple-macosx13.0" -sdk "$(xcrun --show-sdk-path)" macOS/*.swift -o "Kehua-$arch"
done
lipo -create Kehua-arm64 Kehua-x86_64 -output "$app/Contents/MacOS/Kehua"
codesign --force --sign - "$app"
ln -s /Applications dist/Applications
hdiutil create -volname 可划 -srcfolder dist -format UDZO -ov Kehua.dmg
