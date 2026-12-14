#!/bin/bash
# The half of build/build-appimage.ps1 that needs Linux: pack.sh <AppDir> <runtime> <out.AppImage>
# An AppImage is its starter with a compressed copy of the AppDir behind it.
set -euo pipefail
command -v mksquashfs > /dev/null || { echo "mksquashfs is missing. Install the squashfs-tools package in WSL." >&2; exit 1; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
# A Windows folder has no permissions to carry over, so they are set on a copy.
cp -r "$1" "$work/AppDir"
find "$work/AppDir" -type d -exec chmod 755 {} +
find "$work/AppDir" -type f -exec chmod 644 {} +
chmod 755 "$work/AppDir/AppRun" "$work/AppDir/usr/lib/killerpdf/KillerPDF"
ln -s net.killerpdf.KillerPDF.png "$work/AppDir/.DirIcon"
mksquashfs "$work/AppDir" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet
cat "$2" "$work/files" > "$work/out"
mkdir -p "$(dirname "$3")"
cp "$work/out" "$3"
chmod 755 "$3" 2> /dev/null || true
