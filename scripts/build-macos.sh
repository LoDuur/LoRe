#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
version="${1:-$(tr -d '[:space:]' < "$repo_root/plugin/Version.txt")}"
sparkle_public_key="${SPARKLE_PUBLIC_KEY:-}"
signing_identity="${CODESIGN_IDENTITY:--}"

build_dir="$repo_root/build/macos"
app="$build_dir/LoSpoof.app"
contents="$app/Contents"

rm -rf "$app"
mkdir -p "$contents/MacOS" "$contents/Frameworks" "$contents/Resources"

(cd "$repo_root" && CGO_ENABLED=0 GOOS=darwin GOARCH=arm64 \
  go build -trimpath -ldflags "-s -w -X main.Version=$version" -o "$contents/MacOS/lospoof-engine" ./cmd/lospoof)

(cd "$repo_root/apps/macos" && swift build -c release --arch arm64)
products="$(cd "$repo_root/apps/macos" && swift build -c release --arch arm64 --show-bin-path)"
cp "$products/LoSpoof" "$contents/MacOS/LoSpoof"
ditto "$products/Sparkle.framework" "$contents/Frameworks/Sparkle.framework"

iconset="$build_dir/AppIcon.iconset"
rm -rf "$iconset" && mkdir -p "$iconset"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$repo_root/assets/IconFullRes.png" --out "$iconset/icon_${size}x${size}.png" >/dev/null
  sips -z $((size * 2)) $((size * 2)) "$repo_root/assets/IconFullRes.png" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$iconset" -o "$contents/Resources/AppIcon.icns"

cat > "$contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>LoSpoof</string>
  <key>CFBundleDisplayName</key><string>LoSpoof</string>
  <key>CFBundleIdentifier</key><string>com.loduur.lospoof</string>
  <key>CFBundleExecutable</key><string>LoSpoof</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$version</string>
  <key>CFBundleVersion</key><string>$version</string>
  <key>LSMinimumSystemVersion</key><string>14.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.developer-tools</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>SUFeedURL</key><string>https://github.com/LoDuur/LoRe/releases/latest/download/appcast.xml</string>
  <key>SUPublicEDKey</key><string>$sparkle_public_key</string>
  <key>SUEnableAutomaticChecks</key><true/>
</dict>
</plist>
PLIST

codesign_flags=(--force --sign "$signing_identity")
if [[ "$signing_identity" != "-" ]]; then
  codesign_flags+=(--options runtime --timestamp)
fi
codesign "${codesign_flags[@]}" "$contents/MacOS/lospoof-engine"
codesign "${codesign_flags[@]}" --deep "$contents/Frameworks/Sparkle.framework"
codesign "${codesign_flags[@]}" "$app"

rm -rf "$iconset"
echo "$app"
