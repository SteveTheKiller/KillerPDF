"""Draws this app's KillerIcons.ttf: every icon of the kit's own (Kit/icons.py, never edited) and the comment bubble with its
lines of text, the one icon that is only this app's. Run it after changing either; it needs fontTools. The build uses the
finished font. A new icon goes into the kit, where every app gets it, and looks like the one on Windows."""
import os
HERE=os.path.dirname(os.path.abspath(__file__))
kit=open(os.path.join(HERE,'Kit','icons.py'),encoding='utf-8').read()
DRAWN_BY=kit.index('fb=FontBuilder(')   # the kit's drawings end here and its saving starts
exec(kit[:DRAWN_BY])
def comment(p):
    poly(p,[(128,1792),(1920,1792),(1920,620),(960,620),(520,180),(520,620),(128,620)]); poly(p,[(248,1672),(1800,1672),(1800,740),(905,740),(640,475),(640,740),(248,740)],True)
    rect(p,520,1340,1528,1450); rect(p,520,980,1240,1090)
G.update({0xE90A:comment})
os.chdir(HERE)
exec(kit[DRAWN_BY:])
