#!/bin/bash
# The half of build/build-appimage.ps1 that needs Linux: pack.sh <AppDir> <runtime> <out.AppImage>
# An AppImage is its starter with a compressed copy of the AppDir behind it.
set -euo pipefail
command -v mksquashfs > /dev/null || { echo "mksquashfs is missing. Install the squashfs-tools package in WSL." >&2; exit 1; }
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022   # the files made here, such as payload.manifest, are readable by all and writable by none but the owner
# A Windows folder has no permissions to carry over, so they are set on a copy.
cp -r "$1" "$work/AppDir"
find "$work/AppDir" -type d -exec chmod 755 {} +
find "$work/AppDir" -type f -exec chmod 644 {} +
chmod 755 "$work/AppDir/AppRun" "$work/AppDir/usr/lib/killerpdf/KillerPDF"
ln -s net.killerpdf.KillerPDF.png "$work/AppDir/.DirIcon"
# killerpdf --verify checks the app's files against this list: SHA-256, size and path, as the Windows payload has it.
manifest() { (cd "$1" && find . -type f ! -name payload.manifest -printf '%P\n' | LC_ALL=C sort | while IFS= read -r f; do
    printf '%s\t%s\t%s\n' "$(sha256sum "$f" | cut -c1-64)" "$(stat -c %s "$f")" "$f"; done) > "$1/payload.manifest"; }
manifest "$work/AppDir/usr/lib/killerpdf"
mksquashfs "$work/AppDir" "$work/files" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet
cat "$2" "$work/files" > "$work/out"
mkdir -p "$(dirname "$3")"
cp "$work/out" "$3"
chmod 755 "$3" 2> /dev/null || true
