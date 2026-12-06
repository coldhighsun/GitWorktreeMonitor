#!/usr/bin/env bash
# Builds "Git Worktree Monitor.app" and a disk image from it. Run on macOS.
# Usage: build/macos/package.sh <osx-arm64|osx-x64> [version] [output directory]
# The version defaults to the one MinVer derives from the git tags.
set -euo pipefail

rid="${1:?usage: package.sh <osx-arm64|osx-x64> [version] [output directory]}"
out="${3:-dist}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
# Without an explicit version, ask MinVer (git tags) for the project's version.
version="${2:-$(dotnet msbuild "$root/src/GitWorktreeMonitor.Desktop" -restore -t:MinVer -getProperty:MinVerVersion | tail -n 1 | tr -d '[:space:]')}"
# The bundle version fields only allow digits and dots, so drop any pre-release suffix there.
bundle_version="${version%%[-+]*}"
name="Git Worktree Monitor"
exe="git-worktree-monitor-desktop"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

app="$work/$name.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

dotnet publish "$root/src/GitWorktreeMonitor.Desktop" -c Release -r "$rid" --self-contained \
  -p:PublishSingleFile=false -o "$work/publish"
cp -R "$work/publish/." "$app/Contents/MacOS/"
cp "$root/build/macos/AppIcon.icns" "$app/Contents/Resources/AppIcon.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>$name</string>
  <key>CFBundleDisplayName</key><string>$name</string>
  <key>CFBundleIdentifier</key><string>io.github.coldhighsun.gitworktreemonitor</string>
  <key>CFBundleExecutable</key><string>$exe</string>
  <key>CFBundleIconFile</key><string>AppIcon</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$bundle_version</string>
  <key>CFBundleVersion</key><string>$bundle_version</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSHumanReadableCopyright</key><string>Copyright (c) 2026 coldhighsun</string>
</dict>
</plist>
PLIST

# An ad-hoc signature keeps the bundle consistent (Apple silicon refuses unsigned code); it is not a Developer ID signature
codesign --force --deep --sign - "$app"

dmg="git-worktree-monitor-desktop-v$version-$rid.dmg"
stage="$work/dmg"
mkdir -p "$stage" "$out"
cp -R "$app" "$stage/"
ln -s /Applications "$stage/Applications"
rm -f "$out/$dmg"
hdiutil create -volname "$name" -srcfolder "$stage" -ov -format UDZO "$out/$dmg"
echo "$out/$dmg"
