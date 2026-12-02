#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd "$(dirname "$0")/.." && pwd)"
version="${1:?usage: package-release.sh <version>}"
repository="${GITHUB_REPOSITORY:-LoDuur/LoRe}"
private_key="${SPARKLE_PRIVATE_KEY:?SPARKLE_PRIVATE_KEY is required to sign the update}"

app="$repo_root/build/macos/LoSpoof.app"
dist="$repo_root/dist"
archive_name="LoSpoof-macOS.zip"
sign_update="$repo_root/apps/macos/.build/artifacts/sparkle/Sparkle/bin/sign_update"

rm -rf "$dist"
mkdir -p "$dist"
ditto -c -k --sequesterRsrc --keepParent "$app" "$dist/$archive_name"

signature="$(printf '%s' "$private_key" | "$sign_update" --ed-key-file - "$dist/$archive_name")"

cat > "$dist/appcast.xml" <<XML
<?xml version="1.0" encoding="utf-8"?>
<rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle">
  <channel>
    <title>LoSpoof</title>
    <item>
      <title>Version $version</title>
      <pubDate>$(LC_ALL=C date -u "+%a, %d %b %Y %H:%M:%S +0000")</pubDate>
      <link>https://github.com/$repository/releases/tag/v$version</link>
      <sparkle:version>$version</sparkle:version>
      <sparkle:shortVersionString>$version</sparkle:shortVersionString>
      <sparkle:minimumSystemVersion>14.0</sparkle:minimumSystemVersion>
      <enclosure url="https://github.com/$repository/releases/download/v$version/$archive_name" type="application/octet-stream" $signature />
    </item>
  </channel>
</rss>
XML

echo "$dist"
