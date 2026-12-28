#!/bin/bash
# The half of build/build-deb.ps1 that makes the .rpm: pack.sh <killerpdf .deb> <version> <out.rpm>
# The RPM carries the files of the .deb it is given, taken out of it, so the two cannot differ. Its libraries are named by
# soname, which Fedora and openSUSE Leap 16 both provide, and rpmbuild adds the glibc and libstdc++ versions it reads from the files.
# It runs no scripts when it is installed or removed: rpm's own triggers pick up the menu entry and the icon.
set -euo pipefail
command -v rpmbuild > /dev/null || { echo "rpmbuild is missing. Install the rpm package in WSL." >&2; exit 1; }
deb=$(realpath "$1") version=$2 out=$3
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
umask 022
root=$work/root
dpkg-deb --extract "$deb" "$root"
[ "$(dpkg-deb --field "$deb" Version)" = "$version" ] || { echo "The .deb is not version $version." >&2; exit 1; }
id=net.killerpdf.KillerPDF
# The app carries its own copy of every library listed here, so nothing outside the package has to provide them.
bundled=$(find "$root/usr/lib/killerpdf" -name '*.so*' -printf '%f\n' | sed 's/\.so.*//' | sort -u | sed 's/\./[.]/g' | paste -sd'|')
icu=$(for n in 78 77 76 75 74 73 72 71 70; do printf 'libicuuc.so.%s()(64bit) or ' "$n"; done)
top=$work/rpm
mkdir -p "$top/SPECS" "$top/RPMS"
cat > "$top/SPECS/killerpdf.spec" <<'EOF'
Name: killerpdf
Version: @VERSION@
Release: 1
Summary: PDF editor
License: GPL-3.0-only
URL: https://killerpdf.net
ExclusiveArch: x86_64
AutoReqProv: yes
%global __provides_exclude_from ^/usr/lib/killerpdf/.*$
%global __requires_exclude ^(@BUNDLED@)[.]so.*$
%global debug_package %{nil}
%global __strip /bin/true
%global __brp_strip /bin/true
%global __os_install_post %{nil}
%global _binary_payload w7.xzdio
Requires: ca-certificates, (tzdata or timezone)
Requires: (@ICU@)
Requires: libssl.so.3()(64bit), libfontconfig.so.1()(64bit), libX11.so.6()(64bit), libICE.so.6()(64bit), libSM.so.6()(64bit)
Requires: libXcursor.so.1()(64bit), libXext.so.6()(64bit), libXfixes.so.3()(64bit), libXi.so.6()(64bit), libXrandr.so.2()(64bit)
Recommends: cups-client, sane-backends, xdg-utils, liberation-fonts
Recommends: libnss3.so()(64bit)
Recommends: (google-noto-sans-fonts or noto-sans-fonts)
Recommends: (google-noto-sans-cjk-fonts or noto-sans-cjk-fonts)

%description
KillerPDF views, edits, annotates, merges, splits, compares, redacts and
signs PDF files, fills in forms, reads text from scans, and compresses,
converts and prints documents. It also opens EPUB and DjVu books.

The killerpdf command does the same work from a terminal or a script.

%install
cp -a "@ROOT@/usr" %{buildroot}/

%files
%defattr(-,root,root,-)
/usr/lib/killerpdf
/usr/bin/killerpdf
/usr/share/man/man1/killerpdf.1.gz
/usr/share/applications/@ID@.desktop
/usr/share/kio/servicemenus/@ID@.SaveAs.desktop
/usr/share/kio/servicemenus/@ID@.Print.desktop
/usr/share/nemo/actions/@ID@.SaveAs.nemo_action
/usr/share/nemo/actions/@ID@.Print.nemo_action
/usr/share/file-manager/actions/@ID@.SaveAs.desktop
/usr/share/file-manager/actions/@ID@.Print.desktop
/usr/share/thumbnailers/@ID@.thumbnailer
/usr/share/metainfo/@ID@.metainfo.xml
/usr/share/icons/hicolor/256x256/apps/@ID@.png
%doc /usr/share/doc/killerpdf
EOF
# The list of libraries has bars in it, so the substitutions use another separator.
sed -i -e "s#@VERSION@#$version#" -e "s#@BUNDLED@#$bundled#" -e "s#@ICU@#${icu% or }#" -e "s#@ROOT@#$root#g" -e "s#@ID@#$id#g" "$top/SPECS/killerpdf.spec"
rpmbuild --quiet -bb --define "_topdir $top" --define "_build_id_links none" --define "_buildhost localhost" "$top/SPECS/killerpdf.spec" > "$work/rpm.log" 2>&1 \
    || { cat "$work/rpm.log" >&2; exit 1; }
mkdir -p "$(dirname "$out")"
cp --no-preserve=all "$top/RPMS/x86_64/killerpdf-$version-1.x86_64.rpm" "$out"
