#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
app="dist/可划.app"
res="$app/Contents/Resources"
mkdir -p "$res" "$app/Contents/MacOS"
calendar=assistant
if [[ -d Skins ]]; then calendar=.; fi
cp "$calendar"/Skins/* "$calendar"/almanac.txt LICENSE macOS/可划MCP.py "$res/"
cp macOS/Info.plist "$app/Contents/"
mkdir -p Kehua.iconset
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" macOS/Icon.png --out "Kehua.iconset/icon_${size}x${size}.png" >/dev/null
    double=$((size*2))
    sips -z "$double" "$double" macOS/Icon.png --out "Kehua.iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns Kehua.iconset -o "$res/Kehua.icns"
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -whole-module-optimization -O -target "${arch}-apple-macosx13.0" -sdk "$(xcrun --show-sdk-path)" macOS/*.swift -o "Kehua-$arch"
done
lipo -create Kehua-arm64 Kehua-x86_64 -output "$app/Contents/MacOS/Kehua"
codesign --force --sign - "$app"
ln -sfn /Applications dist/Applications
hdiutil create -volname 可划 -srcfolder dist -format UDZO -ov Kehua.dmg

