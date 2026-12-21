#!/bin/bash
# The half of build/build-deb.ps1 that needs Linux: pack.sh <AppDir> <version> <out.deb>
# The package holds the files the AppImage does, in /usr/lib/killerpdf, where a file manager's thumbnail sandbox can see them. It runs no scripts when it is installed or removed:
# dpkg's own triggers pick up the menu entry and the icon.
set -euo pipefail
from=$1 version=$2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022
id=net.killerpdf.KillerPDF
root=$work/root app=$work/root/usr/lib/killerpdf doc=$work/root/usr/share/doc/killerpdf
mkdir -p "$root/usr/lib" "$root/usr/bin" "$root/usr/share" "$root/DEBIAN"
cp -r "$from/usr/lib/killerpdf" "$app"
cp -r "$from/usr/share/." "$root/usr/share/"
# The AppImage's own parts stay out of it.
rm "$doc/appimage-runtime-LICENSE.txt"
mv "$doc/LICENSE" "$doc/copyright"
sed -i -e '/^X-AppImage-/d' -e 's/^Exec=KillerPDF /Exec=killerpdf /' "$root/usr/share/applications/$id.desktop"
grep -qx 'Exec=killerpdf %U' "$root/usr/share/applications/$id.desktop"
# Save as KillerPDF on pictures and Print with KillerPDF on PDFs in the right-click menus of Dolphin, Nemo and Caja. They
# are menu entries only, so they change no file type's default app. GNOME Files takes none from a package (App Settings).
menus=$(dirname "$0")/FileManager   # build/build-deb.ps1 puts Linux/FileManager here
for pair in kio/servicemenus/$id.SaveAs.desktop:dolphin-images.desktop kio/servicemenus/$id.Print.desktop:dolphin-print.desktop \
    nemo/actions/$id.SaveAs.nemo_action:nemo-images.nemo_action nemo/actions/$id.Print.nemo_action:nemo-print.nemo_action \
    file-manager/actions/$id.SaveAs.desktop:caja-images.desktop file-manager/actions/$id.Print.desktop:caja-print.desktop; do
    mkdir -p "$(dirname "$root/usr/share/${pair%%:*}")"
    tr -d '\r' < "$menus/${pair#*:}" > "$root/usr/share/${pair%%:*}"
done
# The first page of a PDF, EPUB or DjVu book in place of its icon, in GNOME Files, Nemo, Caja and Thunar.
mkdir -p "$root/usr/share/thumbnailers"
tr -d '\r' < "$menus/$id.thumbnailer" > "$root/usr/share/thumbnailers/$id.thumbnailer"
ln -s /usr/lib/killerpdf/KillerPDF "$root/usr/bin/killerpdf"
# man killerpdf: the command line's own help, so the page and the help cannot differ. A line starting with a period or a quote,
# and a backslash, would mean something to man, so they are escaped.
mkdir -p "$root/usr/share/man/man1" "$work/home"
help=$(env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 "$from/usr/lib/killerpdf/KillerPDF" --help)
grep -q 'killerpdf merge <out.pdf>' <<< "$help" || { echo "killerpdf --help did not print the commands." >&2; exit 1; }
{
    printf '.TH KILLERPDF 1 "" "KillerPDF %s" "User Commands"\n.SH NAME\nkillerpdf \\- view, edit, convert and sign PDF files\n' "$version"
    printf '.SH SYNOPSIS\n.B killerpdf\n.RI [ file ...]\n.br\n.B killerpdf\n.I command\n.RI [ options ]\n'
    printf '.SH DESCRIPTION\nWith files or nothing, killerpdf opens the KillerPDF window. With a command, it does that work without a window and exits.\n'
    printf '.SH COMMANDS\n.nf\n'
    tail -n +2 <<< "$help" | sed -e 's/\\/\\e/g' -e 's/-/\\-/g' -e "s/^\\([.']\\)/\\\\\\&\\1/"
    printf '.fi\n.SH SEE ALSO\nhttps://killerpdf.net\n'
} | gzip -9n > "$root/usr/share/man/man1/killerpdf.1.gz"
# A Windows folder has no permissions to carry over.
find "$root" -type d -exec chmod 755 {} +
find "$root" -type f -exec chmod 644 {} +
chmod 755 "$app/KillerPDF"
# killerpdf --verify checks the app's files against this list: SHA-256, size and path, as the Windows payload has it.
manifest() { (cd "$1" && find . -type f ! -name payload.manifest -printf '%P\n' | LC_ALL=C sort | while IFS= read -r f; do
    printf '%s\t%s\t%s\n' "$(sha256sum "$f" | cut -c1-64)" "$(stat -c %s "$f")" "$f"; done) > "$1/payload.manifest"; }
manifest "$app"
chmod 644 "$app/payload.manifest"

glibc=$(objdump -T "$app/KillerPDF" "$app"/*.so | grep -oP 'GLIBC_\K[0-9.]+' | sort -V | tail -1)
# Ubuntu 22.04 has 2.35 and Debian 12 has 2.36.
dpkg --compare-versions "$glibc" le 2.35 || { echo "The app needs glibc $glibc, which Ubuntu 22.04 does not have." >&2; exit 1; }
# Most of these are opened by name while the app runs, so nothing in the files lists them. Recommended are printing, scanning,
# the certificates Firefox and Chrome keep, and fonts for the scripts the app's own fonts do not have. OCR brings its own.
cat > "$root/DEBIAN/control" <<EOF
Package: killerpdf
Version: $version
Architecture: amd64
Maintainer: Steve the Killer <steve@thekiller.net>
Section: text
Priority: optional
Homepage: https://killerpdf.net
Installed-Size: $(du -sk "$root/usr" | awk '{ total += $1 } END { print total }')
Depends: libc6 (>= $glibc), libgcc-s1, libstdc++6, ca-certificates, tzdata, libfontconfig1, libicu78 | libicu77 | libicu76 | libicu74 | libicu72 | libicu70, libssl3t64 | libssl3, libx11-6, libice6, libsm6, libxcursor1, libxext6, libxfixes3, libxi6, libxrandr2
Recommends: cups-client, sane-utils, libnss3, xdg-utils, fonts-liberation, fonts-noto-core, fonts-noto-cjk
Description: PDF editor
 KillerPDF views, edits, annotates, merges, splits, compares, redacts and
 signs PDF files, fills in forms, reads text from scans, and compresses,
 converts and prints documents. It also opens EPUB and DjVu books.
 .
 The killerpdf command does the same work from a terminal or a script.
EOF
(cd "$root" && find usr -type f -print0 | sort -z | xargs -0 md5sum) > "$root/DEBIAN/md5sums"
dpkg-deb --root-owner-group -Zxz --build "$root" "$work/out.deb" > /dev/null
mkdir -p "$(dirname "$3")"
cp "$work/out.deb" "$3"
