#!/bin/bash
# The half of build/build-deb.ps1 that makes the .tar.gz: pack.sh <killerpdf .deb> <version> <out.tar.gz>
# The tarball is one KillerPDF folder holding the files of the .deb it is given: the app, its libraries, the menu entry, the
# icon and the notices. It needs no installing; ./KillerPDF starts it where it was unpacked.
set -euo pipefail
deb=$(realpath "$1") version=$2 out=$3
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022
root=$work/root
dpkg-deb --extract "$deb" "$root"
[ "$(dpkg-deb --field "$deb" Version)" = "$version" ] || { echo "The .deb is not version $version." >&2; exit 1; }
id=net.killerpdf.KillerPDF
tree=$work/tar/KillerPDF
mkdir -p "$tree"
cp -a "$root/opt/KillerPDF/." "$tree/"
cp -a "$root/usr/share/applications/$id.desktop" "$root/usr/share/icons/hicolor/256x256/apps/$id.png" "$tree/"
cp -a "$root/usr/share/doc/killerpdf" "$tree/doc"
mkdir -p "$(dirname "$out")"
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -cf - KillerPDF | gzip -9n > "$work/out"
cp --no-preserve=all "$work/out" "$out"
