#!/bin/bash
# Check the killerpdf packages and run the command line from each, without installing anything.
#   Linux/test-packages.sh <folder build\build-deb.ps1 wrote to> <version>
# Needs dpkg-deb, rpm, rpm2cpio, cpio and tar.
set -euo pipefail
folder=$(realpath "$1") version=$2
package=$folder/KillerPDF-linux-amd64.deb
rpmfile=$folder/KillerPDF-linux-x86_64.rpm
tarball=$folder/KillerPDF-linux-x86_64.tar.gz
for f in "$package" "$rpmfile" "$tarball"; do [ -f "$f" ] || { echo "FAIL: $f was not built" >&2; exit 1; }; done
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
fail() { echo "FAIL: $1" >&2; exit 1; }
id=net.killerpdf.KillerPDF

dpkg-deb --contents "$package" > "$work/contents"
if awk '$2 != "root/root"' "$work/contents" | grep -q .; then fail "a packaged file does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/contents" | grep -q .; then fail "another account can change a packaged file"; fi
if grep -E '\.(dbg|pdb|xml)$' "$work/contents" | grep -qv '/usr/share/metainfo/'; then fail "the package carries debug files"; fi
[ "$(dpkg-deb --field "$package" Version)" = "$version" ] || fail "the package version is not $version"
scripts=$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -E '/(pre|post)(inst|rm)$' || true)
[ -z "$scripts" ] || fail "the package runs scripts as root: $scripts"
depends=$(dpkg-deb --field "$package" Depends)
# Ubuntu 22.04 has glibc 2.35 and ICU 70, and Debian 12 has glibc 2.36 and ICU 72.
needs=$(sed -n 's/.*libc6 (>= \([0-9.]*\)).*/\1/p' <<< "$depends")
[ -n "$needs" ] && dpkg --compare-versions "$needs" le 2.35 || fail "the app needs glibc ${needs:-of an unknown version}, and Ubuntu 22.04 has 2.35"
for icu in libicu70 libicu72; do grep -q "$icu\b" <<< "$depends" || fail "the package does not accept $icu"; done

root=$work/root
dpkg-deb --extract "$package" "$root"
app=$root/usr/lib/killerpdf
[ "$(readlink "$root/usr/bin/killerpdf")" = /usr/lib/killerpdf/KillerPDF ] || fail "killerpdf is not on the PATH"
# man killerpdf shows the command line's own help, and reads without a formatting warning.
manual=$root/usr/share/man/man1/killerpdf.1.gz
[ -f "$manual" ] || fail "the package has no killerpdf man page"
manual_text=$(zcat "$manual")   # held whole: grep -q quitting early would break the pipe under pipefail
grep -q 'killerpdf merge <out.pdf>' <<< "$manual_text" || fail "the man page does not list the commands"
if command -v groff > /dev/null; then
    [ -z "$(zcat "$manual" | groff -man -Tutf8 -ww -z 2>&1)" ] || fail "the man page has formatting errors: $(zcat "$manual" | groff -man -Tutf8 -ww -z 2>&1 | head -3)"
fi
entry=$root/usr/share/applications/$id.desktop
[ "$(sed -n 's/^Exec=\([^ ]*\).*/\1/p' "$entry" | sort -u)" = killerpdf ] || fail "the menu entry does not start killerpdf"
# Its New Window action is the Linux Shift+Enter: the running copy opens the files in a window of their own.
grep -qx 'Actions=new-window;' "$entry" && sed -n '/^\[Desktop Action new-window\]/,$p' "$entry" | grep -qx 'Exec=killerpdf --new-window %U' \
    || fail "the menu entry has no New Window action"
# The file managers' right-click entries are there, start killerpdf, and are menu entries only: the app's own entry claims no
# picture type, and nothing else claims a type as an app, so no default changes.
for menu in kio/servicemenus/$id.SaveAs.desktop kio/servicemenus/$id.Print.desktop nemo/actions/$id.SaveAs.nemo_action \
    nemo/actions/$id.Print.nemo_action file-manager/actions/$id.SaveAs.desktop file-manager/actions/$id.Print.desktop; do
    [ -f "$root/usr/share/$menu" ] || fail "the package has no $menu"
    grep -q '^Exec=killerpdf --' "$root/usr/share/$menu" || fail "$menu does not start killerpdf"
done
thumbs=$root/usr/share/thumbnailers/$id.thumbnailer
grep -qx 'Exec=killerpdf --thumbnail %i %o --size %s' "$thumbs" || fail "the package's thumbnailer does not run killerpdf --thumbnail"
grep -q '^MimeType=.*application/pdf;' "$thumbs" || fail "the thumbnailer does not cover PDF"
# GNOME Files and Nemo run a thumbnailer in a sandbox that shows /usr and nothing else, so the app must be in it.
target=$(readlink "$root/usr/bin/killerpdf")
case $target in /usr/*) ;; *) fail "killerpdf points at $target, outside /usr, where the thumbnail sandbox cannot see it" ;; esac
printf '%%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%%%EOF\n' > "$work/s.pdf"
mkdir -p "$work/sandbox-out"
if command -v bwrap > /dev/null; then
    # The system's /usr with the package's folder in it: a tmpfs takes the binds, since /usr itself is read-only.
    usr=(--tmpfs /usr)
    for part in /usr/*; do [ "$part" = /usr/lib ] || usr+=(--ro-bind "$part" "$part"); done
    for part in /usr/lib/*; do usr+=(--ro-bind "$part" "$part"); done
    bwrap "${usr[@]}" --ro-bind "$root$(dirname "$target")" "$(dirname "$target")" --symlink usr/lib /lib --symlink usr/lib64 /lib64 \
        --symlink usr/bin /bin --proc /proc --dev /dev --tmpfs /tmp --ro-bind "$work/s.pdf" /tmp/s.pdf --bind "$work/sandbox-out" /out \
        --unshare-all --die-with-parent --setenv HOME /nonexistent --chdir / \
        "$target" --thumbnail /tmp/s.pdf /out/s.png --size 64 > /dev/null 2>&1 || fail "the thumbnailer fails in a sandbox that shows only /usr"
    [ -s "$work/sandbox-out/s.png" ] || fail "the sandboxed thumbnailer wrote nothing"
else
    echo "SKIP: bwrap is not installed, so the thumbnailer was not run in a sandbox. Install bubblewrap to check it." >&2
fi
grep -q '^MimeType=.*image/\(png\|jpeg\|bmp\|gif\|tiff\);' "$entry" && fail "the app's menu entry claims pictures"
[ "$(grep -rl '^Type=Application' "$root/usr/share/applications" | wc -l)" = 1 ] || fail "the package has more than one app entry"
[ -x "$app/KillerPDF" ] || fail "the program is not in the package"
[ -f "$root/usr/share/icons/hicolor/256x256/apps/$(sed -n 's/^Icon=//p' "$entry").png" ] || fail "the menu entry's icon is missing"
for notice in copyright THIRD-PARTY-NOTICES.txt THIRD-PARTY-NOTICES-LINUX.txt; do
    [ -s "$root/usr/share/doc/killerpdf/$notice" ] || fail "$notice is missing"
done
grep -q "GNU GENERAL PUBLIC LICENSE" "$root/usr/share/doc/killerpdf/copyright" || fail "the license is incomplete"

# The command is started through a link, as it is from /usr/bin, with no display and a new account.
ln -s "$app/KillerPDF" "$work/killerpdf"
mkdir -p "$work/home" "$work/elsewhere"
cd "$work/elsewhere"
run() { env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 timeout 120 "$work/killerpdf" "$@"; }
[ "$(run --version)" = "$version" ] || fail "the installed app is version $(run --version)"
echo "PASS: the .deb is complete, belongs to root, runs no scripts, and its command line works."

# A launch hands its files to the copy already running, and --new-window marks them for a window of their own. A first launch
# with no display leaves its lock, named for the place, and a stand-in for the running copy takes both and writes down what comes.
run > /dev/null 2>&1 || true
lock=$(find "$work/home" -name '*.lock' | head -n 1)
[ -n "$lock" ] || fail "a launch leaves no single-instance lock"
printf '%%PDF-1.4\n' > a.pdf; printf '%%PDF-1.4\n' > b.pdf
python3 - "$lock" "$work/heard" <<'LISTEN' &
import fcntl, os, socket, sys
lock, heard = sys.argv[1], sys.argv[2]
held = open(lock, "a"); fcntl.flock(held, fcntl.LOCK_EX | fcntl.LOCK_NB)
place = lock[:-len(".lock")] + ".sock"
if os.path.exists(place): os.unlink(place)
server = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM); server.bind(place); server.listen(); server.settimeout(60)
open(heard + ".ready", "w").close()
with open(heard, "w") as out:
    messages = 0   # each file comes over a connection of its own: two, one, and the empty window
    while messages < 4:
        connection, _ = server.accept()
        with connection, connection.makefile("rb") as lines:
            for line in lines:
                out.write(line.decode()); out.flush(); connection.sendall(b"\x01"); messages += 1
LISTEN
listener=$!
for _ in $(seq 50); do [ -e "$work/heard.ready" ] && break; sleep 0.1; done
run --new-window a.pdf b.pdf || fail "a New Window launch does not reach the running copy"
run b.pdf || fail "a launch does not reach the running copy"
# The launcher's New Window with no file asks for an empty window, not just the running one.
run --new-window || fail "a New Window launch with no file does not reach the running copy"
wait "$listener" || fail "the stand-in for the running copy stopped"
marker=::KILLERPDF_NEW_WINDOW::
[ "$(cat "$work/heard")" = "$(printf '%s\n' "$marker$PWD/a.pdf" "$marker$PWD/b.pdf" "$PWD/b.pdf" "$marker")" ] \
    || fail "the running copy heard $(tr '\n' '|' < "$work/heard"), not both files for a new window, one for its own, then an empty window"
echo "PASS: a New Window launch hands its files to the running copy for a window of their own."

# The real window opens a PDF and takes the mouse wheel over its page, drawn with no display. The wheel moves the page
# 48 a notch and a touchpad's part of a notch moves it that part. Ctrl zooms, and Shift or a wheel tilted sideways goes
# across, 144 a notch. The keys are the wheel's own: one the app missed counts, and one let go elsewhere does not.
pdf=$work/elsewhere/wheel.pdf
printf '%%PDF-1.4\n' > "$pdf"
offsets=()
part() { offsets+=("$(wc -c < "$pdf")"); printf '%s 0 obj\n%s\nendobj\n' "${#offsets[@]}" "$1" >> "$pdf"; }
part '<</Type/Catalog/Pages 2 0 R>>'
part '<</Type/Pages/Kids[3 0 R 4 0 R 5 0 R]/Count 3/MediaBox[0 0 612 792]>>'
for _ in 1 2 3; do part '<</Type/Page/Parent 2 0 R/Resources<<>>>>'; done
table=$(wc -c < "$pdf")
{ printf 'xref\n0 6\n0000000000 65535 f \n'; printf '%010d 00000 n \n' "${offsets[@]}"; printf 'trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n%s\n%%%%EOF\n' "$table"; } >> "$pdf"
cat > "$work/elsewhere/wheel.txt" <<'SCRIPT'
size 1200 900
open wheel.pdf
wait 1000
wheel 700 450 -2
wheel 700 450 -0.25
down LeftCtrl
wheel 700 450 -1
up LeftCtrl
wheel 700 450 1 Control
zoom 3
wait 1000
state
wheel 700 450 -1 Shift
tilt 700 450 1
tilt 700 450 -0.25
SCRIPT
run --check wheel.txt > "$work/wheel-log" 2>&1 || fail "the wheel over a page stops with an error: $(grep -m 1 FAILED "$work/wheel-log" || tail -n 5 "$work/wheel-log")"
after() { grep -F " ms  $1  " "$work/wheel-log" | sed -n "s/.* $2 \([0-9.]*\) .*/\1/p"; }
[ "$(after 'wheel 700 450 -2' offset)" = 96 ] || fail "two notches of the wheel move the page to $(after 'wheel 700 450 -2' offset), not 96"
[ "$(after 'wheel 700 450 -0.25' offset)" = 108 ] || fail "a quarter notch more moves the page to $(after 'wheel 700 450 -0.25' offset), not 108"
[ "$(after 'wheel 700 450 -1' offset)" = 156 ] || fail "a notch without Ctrl, after a Ctrl let go elsewhere, moves the page to $(after 'wheel 700 450 -1' offset), not 156"
awk -v a="$(after 'wheel 700 450 -1' zoom)" -v b="$(after 'wheel 700 450 1 Control' zoom)" 'BEGIN { exit !(a > 0 && b > a) }' || fail "Ctrl and the wheel do not zoom in"
across() { echo $(($(after "$2" across) - $(after "$1" across))); }
[ "$(across state 'wheel 700 450 -1 Shift')" = 144 ] || fail "Shift and a notch move the page $(across state 'wheel 700 450 -1 Shift') to the right, not 144"
[ "$(across 'wheel 700 450 -1 Shift' 'tilt 700 450 1')" = 144 ] || fail "a notch to the right moves the page $(across 'wheel 700 450 -1 Shift' 'tilt 700 450 1'), not 144"
[ "$(across 'tilt 700 450 1' 'tilt 700 450 -0.25')" = -36 ] || fail "a quarter notch to the left moves the page $(across 'tilt 700 450 1' 'tilt 700 450 -0.25'), not -36"
echo "PASS: the wheel scrolls a page both ways and zooms it in the real window."

# At 110%, where parts end partway down a pixel: the tab bar has the theme's grain, the open tab runs into the page area
# with no line between them, and a dialog's card has round corners. 98SE has no grain and square corners.
mkdir -p "$work/look/.config/KillerPDF"
echo '{"AppScale":"1.1","Theme":"Dark"}' > "$work/look/.config/KillerPDF/settings.json"
cp wheel.pdf second.pdf
cat > look.txt <<'SCRIPT'
size 1280 760
theme Dark
open wheel.pdf
open second.pdf
wait 1500
colors 700 92 60 14
> colors 10 10 1 1
> colors 80 10 1 1
> key Escape
delete 2
theme 98SE
wait 800
colors 700 92 60 14
colors 394 112 6 27
SCRIPT
env -i HOME="$work/look" PATH=/usr/bin:/bin LANG=C.UTF-8 timeout 120 "$work/killerpdf" --check look.txt > "$work/look-log" 2>&1 || fail "the look check stops with an error: $(grep -m 1 FAILED "$work/look-log" || tail -n 5 "$work/look-log")"
colors() { grep -F "colors $1  " "$work/look-log" | sed -n "${2:-1}s/.*  \([0-9]*\) from \(.*\)/\1 \2/p"; }
[ "$(colors '700 92 60 14' | cut -d' ' -f1)" -gt 8 ] || fail "the tab bar has no grain in the Dark theme"
[ "$(colors '700 92 60 14' 2 | cut -d' ' -f1)" = 1 ] || fail "the tab bar has grain in the 98SE theme"
[ "$(colors '394 112 6 27' | cut -d' ' -f1)" = 1 ] || fail "a line shows between the open tab and the page area"
[ "$(colors '10 10 1 1')" != "$(colors '80 10 1 1')" ] || fail "a dialog has square corners"
echo "PASS: the tabs, their grain and the dialogs' round corners are drawn as on Windows."

# The RPM holds the same files as the .deb, runs no scripts, and asks for glibc 2.35 at most and libraries by soname.
# A Debian or Ubuntu builder has no RPM database, so queries use an empty one of their own.
mkdir "$work/rpmdb"
rpm() { command rpm --dbpath "$work/rpmdb" "$@"; }
[ "$(rpm -qp --qf '%{VERSION}' "$rpmfile")" = "$version" ] || fail "the RPM version is not $version"
[ -z "$(rpm -qp --scripts "$rpmfile")" ] || fail "the RPM runs scripts: $(rpm -qp --scripts "$rpmfile")"
rpm -qp --qf '[%{FILEUSERNAME}:%{FILEGROUPNAME} %{FILEMODES:perms} %{FILENAMES}\n]' "$rpmfile" > "$work/rpm-files"
if grep -v '^root:root ' "$work/rpm-files" | grep -q .; then fail "a file in the RPM does not belong to root"; fi
if awk '$2 !~ /^l/ && (substr($2, 6, 1) == "w" || substr($2, 9, 1) == "w")' "$work/rpm-files" | grep -q .; then fail "another account can change a file in the RPM"; fi
(cd "$root" && find usr ! -type d | sed 's:^:/:' | sort) > "$work/deb-list"
awk '$2 !~ /^d/ { print $3 }' "$work/rpm-files" | sort > "$work/rpm-list"
diff "$work/deb-list" "$work/rpm-list" > "$work/list-diff" || fail "the RPM and the .deb hold different files: $(head -20 "$work/list-diff")"
rpm -qp --requires "$rpmfile" > "$work/rpm-requires"
rneeds=$(grep -oP 'GLIBC_\K[0-9.]+' "$work/rpm-requires" | sort -V | tail -1)
dpkg --compare-versions "${rneeds:-9}" le 2.35 || fail "the RPM needs glibc ${rneeds:-of an unknown version}"
grep -q 'libicuuc.so.70' "$work/rpm-requires" && grep -q 'libicuuc.so.78' "$work/rpm-requires" || fail "the RPM does not accept ICU 70 to 78"
# Fedora calls the time zones tzdata and openSUSE calls them timezone. zypper refuses a package that asks for the wrong name.
grep -qxF '(tzdata or timezone)' "$work/rpm-requires" || fail "the RPM does not accept both tzdata and timezone"
# What the app carries itself is never asked of the system or offered to it.
bundled=$(find "$app" -name '*.so*' -printf '%f\n' | sed 's/\.so.*//' | sort -u)
for lib in $bundled; do
    if grep -q "^$lib\.so" "$work/rpm-requires"; then fail "the RPM asks for $lib, which it carries itself"; fi
done
if rpm -qp --provides "$rpmfile" | grep -q '\.so'; then fail "the RPM offers libraries it carries: $(rpm -qp --provides "$rpmfile")"; fi
mkdir "$work/rpmroot"
(cd "$work/rpmroot" && rpm2cpio "$rpmfile" | cpio -idm --quiet)
while IFS= read -r f; do
    [ -L "$root$f" ] || cmp -s "$root$f" "$work/rpmroot$f" || fail "$f differs between the RPM and the .deb"
done < "$work/deb-list"
echo "PASS: the RPM holds the .deb's files, belongs to root, runs no scripts, and its requirements are portable."

# The tarball is one KillerPDF folder owned by root, and the app runs from wherever it is unpacked.
tar -tvzf "$tarball" > "$work/tar-list"
if awk '$2 != "root/root" && $2 != "0/0"' "$work/tar-list" | grep -q .; then fail "a file in the tarball does not belong to root"; fi
if awk '$1 !~ /^l/ && (substr($1, 6, 1) == "w" || substr($1, 9, 1) == "w")' "$work/tar-list" | grep -q .; then fail "another account can change a file in the tarball"; fi
if tar -tzf "$tarball" | grep -v '^KillerPDF/' | grep -q .; then fail "the tarball has files outside its KillerPDF folder"; fi
mkdir "$work/untar"
tar -xzf "$tarball" -C "$work/untar"
for f in KillerPDF "$id.desktop" "$id.png" install-menu-entry.sh doc/copyright doc/THIRD-PARTY-NOTICES.txt; do [ -e "$work/untar/KillerPDF/$f" ] || fail "the tarball has no $f"; done
(cd "$app" && find . ! -type d | sort) > "$work/app-list"
(cd "$work/untar/KillerPDF" && find . ! -type d ! -path './doc/*' ! -path './file-manager-menus/*' ! -name "$id.desktop" ! -name "$id.png" ! -name install-menu-entry.sh | sort) > "$work/tar-app-list"
# The menu entry the script writes starts the app where it was unpacked, even from a folder whose name needs quoting.
odd="$work/odd \$folder \"100%\""
cp -a "$work/untar/KillerPDF" "$odd"
HOME="$work/menu-home" XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" > /dev/null || fail "the menu script failed"
menu=$work/menu/applications/$id.desktop
# The killerpdf command the packages put in /usr/bin, in this user's own ~/.local/bin, started from the unpacked folder.
[ "$(readlink "$work/menu-home/.local/bin/killerpdf")" = "$odd/KillerPDF" ] || fail "the menu script put no killerpdf command in ~/.local/bin"
[ -f "$work/menu/icons/hicolor/256x256/apps/$id.png" ] || fail "the menu script put no icon"
command -v desktop-file-validate > /dev/null && { desktop-file-validate "$menu" || fail "the menu entry the script wrote is not valid"; }
started=$(sed -n 's/^Exec="\(.*\)" .*/\1/p' "$menu" | head -n 1 | sed -e 's/%%/%/g' -e 's/\\\\/\\/g' -e 's/\\\(.\)/\1/g')
[ "$started" = "$odd/KillerPDF" ] || fail "the menu entry starts $started, not the unpacked app"
# The right-click entries start the unpacked app too: Dolphin's in the app menu's form, and may be run, as Dolphin asks of a
# user's own; Nemo's and Caja's as the shell reads them.
dolphin=$work/menu/kio/servicemenus/$id.SaveAs.desktop
[ -x "$dolphin" ] || fail "the menu script's Dolphin entry may not be run"
started=$(sed -n 's/^Exec="\(.*\)" .*/\1/p' "$dolphin" | sed -e 's/%%/%/g' -e 's/\\\\/\\/g' -e 's/\\\(.\)/\1/g')
[ "$started" = "$odd/KillerPDF" ] || fail "the Dolphin entry starts $started, not the unpacked app"
for right in nemo/actions/$id.Print.nemo_action file-manager/actions/$id.SaveAs.desktop; do
    started=$(eval "set -- $(sed -n 's/^Exec=//p' "$work/menu/$right")"; printf '%s' "$1")
    [ "$started" = "$odd/KillerPDF" ] || fail "$right starts $started, not the unpacked app"
done
# No thumbnailer: GNOME Files and Nemo run one in a sandbox that shows only /usr, so one in a user's folder pointing at an
# unpacked copy fails every PDF and hides the system's own. One an earlier script put there goes when it is run again.
thumbs=$work/menu/thumbnailers/$id.thumbnailer
[ -e "$thumbs" ] && fail "the tarball's menu script installs a thumbnailer the file manager's sandbox cannot run"
mkdir -p "$(dirname "$thumbs")"; : > "$thumbs"
HOME="$work/menu-home" XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" > /dev/null || fail "the menu script failed a second time"
[ -e "$thumbs" ] && fail "the menu script leaves the thumbnailer an earlier one installed"
HOME="$work/menu-home" XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" --remove > /dev/null && [ ! -e "$menu" ] || fail "the menu script did not take the entry out"
[ -z "$(find "$work/menu" "$work/menu-home" ! -type d)" ] || fail "the menu script left $(find "$work/menu" "$work/menu-home" ! -type d | head -n 1)"
# A killerpdf command that is not this script's link, such as another copy's, is left alone.
mkdir -p "$work/menu-home/.local/bin"; echo other > "$work/menu-home/.local/bin/killerpdf"
HOME="$work/menu-home" XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" > /dev/null || fail "the menu script failed beside another killerpdf"
HOME="$work/menu-home" XDG_DATA_HOME="$work/menu" "$odd/install-menu-entry.sh" --remove > /dev/null || fail "the menu script failed to remove beside another killerpdf"
[ "$(cat "$work/menu-home/.local/bin/killerpdf")" = other ] || fail "the menu script replaced or removed a killerpdf command it did not make"
rm -rf "$work/menu-home"
rm -rf "$odd"
diff "$work/app-list" "$work/tar-app-list" > /dev/null || fail "the tarball's app files are not the package's"
[ "$(env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 timeout 120 "$work/untar/KillerPDF/KillerPDF" --version)" = "$version" ] || fail "the unpacked app is not version $version"
echo "PASS: the tarball is one root-owned KillerPDF folder and its command line works."

# Portable mode, as KillerPDF-Portable.exe has it: with a KillerPDF-Data folder beside the KillerPDF file, a choice made in the
# window is kept there and the account's own settings are left alone.
mkdir -p "$work/stick" "$work/portable-home"
cp -a "$work/untar/KillerPDF" "$work/stick/"
mkdir "$work/stick/KillerPDF/KillerPDF-Data"
printf 'size 900 700\ntheme Light\n' > "$work/stick/theme.txt"
(cd "$work/stick" && env -i HOME="$work/portable-home" PATH=/usr/bin:/bin LANG=C.UTF-8 timeout 120 ./KillerPDF/KillerPDF --check theme.txt) > "$work/portable-log" 2>&1 \
    || fail "the portable copy stops: $(tail -n 3 "$work/portable-log")"
grep -q Light "$work/stick/KillerPDF/KillerPDF-Data/settings.json" 2>/dev/null || fail "the portable copy keeps its theme somewhere other than KillerPDF-Data"
[ -z "$(find "$work/portable-home" -name settings.json)" ] || fail "the portable copy writes settings into the account: $(find "$work/portable-home" -name settings.json)"
echo "PASS: a KillerPDF-Data folder beside the app keeps its settings there."

# The scan command picks a scanner's source, color and resolution, through SANE's own test scanner, which needs no hardware.
if command -v scanimage > /dev/null && [ -n "$(find /usr/lib -name 'libsane-test.so*' -print -quit 2> /dev/null)" ]; then
    mkdir -p "$work/sane"
    echo test > "$work/sane/dll.conf"
    scan() { env -i HOME="$work/home" PATH=/usr/bin:/bin LANG=C.UTF-8 SANE_CONFIG_DIR="$work/sane" timeout 120 "$work/untar/KillerPDF/KillerPDF" scan "$@"; }
    listed=$(scan --list 2>&1) || fail "scan --list failed: $listed"
    grep -qx '  Noname frontend-tester (test:0)' <<< "$listed" || fail "scan --list does not name the test scanner: $listed"
    grep -qx '    --mode Gray|Color' <<< "$listed" || fail "scan --list does not give the scanner's color choices: $listed"
    grep -q '^    --resolution .*|300|' <<< "$listed" || fail "scan --list does not give the scanner's resolutions: $listed"
    out=$(scan "$work/color.pdf" --scanner 'Noname frontend-tester (test:0)' --mode Color --resolution 75 2>&1) || fail "a color scan failed: $out"
    # The page's picture is gray or RGB; the PDF has RGB elsewhere too, so the gray one is the telling difference.
    grep -aq '/ColorSpace */DeviceGray' "$work/color.pdf" && fail "--mode Color scanned in gray"
    out=$(scan "$work/gray.pdf" --scanner 'Noname frontend-tester (test:0)' --mode Gray --resolution 75 2>&1) || fail "a gray scan failed: $out"
    grep -aq '/ColorSpace */DeviceGray' "$work/gray.pdf" || fail "--mode Gray did not scan in gray"
    set +e; out=$(scan "$work/bad.pdf" --scanner 'Noname frontend-tester (test:0)' --mode Sepia 2>&1); code=$?; set -e
    [ "$code" = 2 ] || fail "a color the scanner does not have gave exit $code: $out"
    grep -q 'Gray, Color' <<< "$out" || fail "a wrong --mode does not name the choices: $out"
    [ ! -e "$work/bad.pdf" ] || fail "a refused scan wrote a file"
    echo "PASS: the scan command lists and uses a scanner's source, color and resolution."
fi
