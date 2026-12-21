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
cp -a "$root/usr/lib/killerpdf/." "$tree/"
cp -a "$root/usr/share/applications/$id.desktop" "$root/usr/share/icons/hicolor/256x256/apps/$id.png" "$tree/"
cp -a "$root/usr/share/doc/killerpdf" "$tree/doc"
# The right-click menus of Dolphin, Nemo and Caja, by the paths the .deb puts them at under /usr/share.
for menu in kio nemo file-manager; do mkdir -p "$tree/file-manager-menus"; cp -a "$root/usr/share/$menu" "$tree/file-manager-menus/"; done
# The .deb's menu entry starts a command only the .deb installs, so this script puts it in the menu with the folder's own path.
# It is written here because the build hands this file to Linux on its own.
cat > "$tree/install-menu-entry.sh" << 'SCRIPT'
#!/bin/sh
# Puts KillerPDF in this user's app menu, started from the folder this script is in. Run it again after moving the folder.
# ./install-menu-entry.sh --remove takes it out again.
set -eu
id=net.killerpdf.KillerPDF
here=$(cd "$(dirname "$0")" && pwd -P)
[ -n "${XDG_DATA_HOME:-}${HOME:-}" ] || { echo "HOME is not set, so there is no app menu to change." >&2; exit 1; }
data=${XDG_DATA_HOME:-${HOME:-}/.local/share}
entry=$data/applications/$id.desktop
icon=$data/icons/hicolor/256x256/apps/$id.png
# Save as KillerPDF and Print with KillerPDF in the right-click menus of Dolphin, Nemo and Caja.
menus="kio/servicemenus/$id.SaveAs.desktop kio/servicemenus/$id.Print.desktop nemo/actions/$id.SaveAs.nemo_action
    nemo/actions/$id.Print.nemo_action file-manager/actions/$id.SaveAs.desktop file-manager/actions/$id.Print.desktop"
# The killerpdf command the packages put in /usr/bin goes in this user's ~/.local/bin, as a link to this folder's app. A
# killerpdf there that is not such a link, such as another install's, is left alone.
command=${HOME:+$HOME/.local/bin/killerpdf}
# Where the link leads, as the folder's own path is written (pwd -P): a relative link is read from the link's folder.
target() { if [ -e "$command" ]; then readlink -f "$command"; else t=$(readlink "$command")
    case $t in /*) printf '%s\n' "$t" ;; *) printf '%s\n' "${command%/*}/$t" ;; esac; fi; }
# Mine is a link to this folder's app, or a dangling one left when this folder was moved; --remove takes only that.
mine() { [ -n "$command" ] && [ -L "$command" ] && { [ ! -e "$command" ] || [ "$(target)" = "$here/KillerPDF" ]; }; }
# Ours is mine or a link to another unpacked copy, which has this script beside its app; installing takes that over.
ours() { mine || { [ -n "$command" ] && [ -L "$command" ] && target=$(target) && [ "${target##*/}" = KillerPDF ] \
    && [ -f "${target%/*}/install-menu-entry.sh" ]; }; }
# No thumbnailer: the file managers run one in a sandbox that shows only /usr, where an unpacked copy is not, and one in this
# folder would hide the system's own PDF thumbnails. An earlier version of this script installed one, so it goes either way.
rm -f "$data/thumbnailers/$id.thumbnailer"
if [ "${1:-}" = --remove ]; then
    rm -f "$entry" "$icon"
    for menu in $menus; do rm -f "$data/$menu"; done
    if mine; then rm -f "$command"; fi
    echo "KillerPDF is out of the app menu."
    exit 0
fi
[ -x "$here/KillerPDF" ] || { echo "KillerPDF is not next to this script." >&2; exit 1; }
# Inside the quotes of an Exec line these four are escaped, and the file format takes each backslash twice; % starts a field.
program=$(printf '%s' "$here/KillerPDF" | sed -e 's/\\/\\\\\\\\/g' -e 's/["`$]/\\\\&/g' -e 's/%/%%/g')
mkdir -p "$(dirname "$entry")" "$(dirname "$icon")"
cp "$here/$id.png" "$icon"
# awk reads the path from the environment, where no character in it means anything.
P=$program awk '/^TryExec=/ { next } /^Exec=[^ ]* / { sub(/^Exec=[^ ]* /, ""); print "Exec=\"" ENVIRON["P"] "\" " $0; next } { print }' \
    "$here/$id.desktop" > "$entry.new"
grep -q '^Exec="' "$entry.new" || { rm -f "$entry.new"; echo "The menu entry has no Exec line to change." >&2; exit 1; }
mv "$entry.new" "$entry"
# Nemo and Caja read their Exec line as the shell would, so the path is quoted that way there. Dolphin reads the app menu's form,
# and starts a menu file in a user's own folder only when it may be run.
shell=$(printf '%s' "$here/KillerPDF" | sed -e 's/[\\"`$]/\\&/g')
for menu in $menus; do
    case $menu in kio/*) P=$program ;; *) P=$shell ;; esac
    mkdir -p "$(dirname "$data/$menu")"
    # TryExec names the command only a package installs, so the copy here leaves it out.
    P=$P awk '/^TryExec=/ { next } /^Exec=killerpdf / { sub(/^Exec=killerpdf /, ""); print "Exec=\"" ENVIRON["P"] "\" " $0; next } { print }' \
        "$here/file-manager-menus/$menu" > "$data/$menu.new"
    mv "$data/$menu.new" "$data/$menu"
    case $menu in kio/*) chmod 755 "$data/$menu" ;; esac
done
command -v update-desktop-database > /dev/null && update-desktop-database "$data/applications" 2> /dev/null || true
echo "KillerPDF is in the app menu, started from $here."
if [ -z "$command" ]; then
    echo "HOME is not set, so no killerpdf command was added."
elif [ -e "$command" ] || [ -L "$command" ] && ! ours; then
    echo "$command is another program, so it was left as it is."
else
    mkdir -p "$(dirname "$command")"
    ln -sfn "$here/KillerPDF" "$command"
    case ":$PATH:" in *":$(dirname "$command"):"*) echo "The killerpdf command starts it from a terminal." ;;
        *) echo "The killerpdf command is in $(dirname "$command"), which is not on your PATH yet; it is after you sign in again." ;; esac
fi
SCRIPT
chmod 755 "$tree/install-menu-entry.sh"
# The .deb's list leaves out what this folder adds, so killerpdf --verify gets a new one over the whole folder.
manifest() { (cd "$1" && find . -type f ! -name payload.manifest -printf '%P\n' | LC_ALL=C sort | while IFS= read -r f; do
    printf '%s\t%s\t%s\n' "$(sha256sum "$f" | cut -c1-64)" "$(stat -c %s "$f")" "$f"; done) > "$1/payload.manifest"; }
manifest "$tree"
mkdir -p "$(dirname "$out")"
tar --owner=0 --group=0 --numeric-owner --sort=name -C "$work/tar" -cf - KillerPDF | gzip -9n > "$work/out"
cp --no-preserve=all "$work/out" "$out"
