#!/bin/bash
# Build a self-contained Finder application for this Mac.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
destination=${1:-"$root/src/Ignite.Desktop/bin/publish"}
mkdir -p "$destination"
destination=$(cd "$destination" && pwd)
target="$destination/Ignite.app"
if [[ -e "$target" || -L "$target" ]]; then
    bundle_id=$(/usr/libexec/PlistBuddy -c 'Print CFBundleIdentifier' "$target/Contents/Info.plist" 2>/dev/null || true)
    [[ ! -L "$target" && "$bundle_id" == local.ignite.launcher ]] || { echo "Another application occupies $target" >&2; exit 1; }
fi
stage=$(mktemp -d "$destination/.ignite-package.XXXXXXXX")
trap 'if [[ -d "$stage/previous.app" && ! -e "$target" ]]; then mv "$stage/previous.app" "$target"; fi; rm -rf "$stage"' EXIT
case $(uname -m) in
    arm64) rid=osx-arm64 ;;
    x86_64) rid=osx-x64 ;;
    *) echo "Unsupported macOS architecture" >&2; exit 1 ;;
esac
app="$stage/Ignite.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cd "$root"
dotnet publish src/Ignite.Desktop/Ignite.Desktop.csproj -c Release -r "$rid" --self-contained true -o "$app/Contents/MacOS"
cp packaging/macos/Info.plist "$app/Contents/Info.plist"
cp packaging/macos/Ignite.icns "$app/Contents/Resources/"
codesign --force --deep --sign - "$app"
codesign --verify --deep "$app"
if [[ -d "$target" ]]; then mv "$target" "$stage/previous.app"; fi
mv "$app" "$target"
echo "$target"
