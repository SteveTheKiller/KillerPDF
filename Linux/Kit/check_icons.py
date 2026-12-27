"""Lists every icon an app's source uses that its Linux icon font cannot draw, and exits 1 if there are any.

On Linux, Segoe MDL2 Assets maps to KillerIcons.ttf, and a codepoint the font lacks draws as nothing, so a toolbar
button looks empty with no error anywhere. Run this after adding an icon to an app, and after changing icons.py.

  python check_icons.py <app folder> [<font>]

The font defaults to <app>/Linux/KillerIcons.ttf when the app draws its own, else <app>/Linux/Kit/KillerIcons.ttf.
It reads .cs and .xaml outside bin, obj, gen, engine and test folders. A private-use character an app keeps for
another job, such as a line-break stand-in, goes in KEEP below. It needs fontTools.
"""
import os
import re
import sys

from fontTools.ttLib import TTFont

KEEP = {0xE000, 0xF000, 0xF8FF}   # 0xF000 is a mask for the top four bits
SKIP = {"bin", "obj", "gen", "engine", ".git", "node_modules"}
# Windows' own message numbers (SC_CLOSE = 0xF060), comparisons and masks come first and have no group: they are not icons.
CODE = re.compile(r"\bSC_\w+\s*=\s*0x\w+|(?:(?<!=)[<>]=?|&|\|)\s*0x[EF]\w{3}\b"
                  r"|\\u([EF][0-9A-Fa-f]{3})|&#x([EF][0-9A-Fa-f]{3});|\b0x([EF][0-9A-Fa-f]{3})\b")


def used(root):
    found = {}
    for folder, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if d not in SKIP and not d.endswith("Tests") and "landing" not in d.lower()]
        for name in files:
            if not name.endswith((".cs", ".xaml")):
                continue
            path = os.path.join(folder, name)
            text = open(path, encoding="utf-8", errors="ignore").read()
            codes = [int(next(g for g in m.groups() if g), 16) for m in CODE.finditer(text) if any(m.groups())]
            codes += [ord(c) for c in text if 0xE000 <= ord(c) <= 0xF8FF]
            for code in codes:
                if 0xE000 <= code <= 0xF8FF and code not in KEEP:
                    found.setdefault(code, set()).add(os.path.relpath(path, root))
    return found


def main(argv):
    if not argv:
        print(__doc__)
        return 2
    root = argv[0]
    font = argv[1] if len(argv) > 1 else next(
        (p for p in (os.path.join(root, "Linux", "KillerIcons.ttf"), os.path.join(root, "Linux", "Kit", "KillerIcons.ttf")) if os.path.exists(p)), None)
    if not font:
        print(f"No KillerIcons.ttf under {root}/Linux")
        return 2
    have = set(TTFont(font).getBestCmap())
    missing = {c: f for c, f in used(root).items() if c not in have}
    for code, files in sorted(missing.items()):
        print(f"  {code:X}  " + ", ".join(sorted(files)[:3]))
    print(f"{len(missing)} icons missing from {font}")
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
