"""The keeper: a small hooded figure with a lantern. Written as an .aseprite file with tags, durations, events and a layer that glows."""
from pixel import *

W, H, FEET, MID = 44, 36, 34, 20   # feet at the bottom, a little room below for poses
C = {"o": "#1c0f1e", "d": "#5a1a2c", "r": "#8e2a35", "R": "#c0453c", "L": "#e87a4e", "k": "#140c1a", "w": "#ffe9a0", "s": "#e9b48a", "b": "#2b1c30", "B": "#4a3346", "g": "#6b4c5a", "y": "#d99a3a", "c": "#f3c25a"}
EYE = {"w"}

HOOD = """
..oo........
.oRRooooo...
.oRLRRRRroo.
..oRLRRrrrdo
.oRLRrrrrrdo
oRLRrddddddo
oRRrdkkkkkko
oRrrdkkwkwko
odrrdkkwkwko
.odrrdkkkko.
..ooddddoo..
"""
HOOD_BLINK = HOOD.replace("oRrrdkkwkwko", "oRrrdkkkkkko")
HOOD_SHUT = HOOD_BLINK.replace("odrrdkkwkwko", "odrrdkkkkkko")
BODY = """
...oRRrro...
..oRLRrrdo..
..oRRRrrdo..
.oRLRrrrrdo.
.oRRRrrrrdo.
.oRRrrrrddo.
odRrrrrrrddo
odddrrdrddo.
"""
SWAY = """
...oRRrro...
..oRLRrrdo..
..oRRRrrdo..
.oRLRrrrdo..
.oRRRrrrrdo.
oRRrrrrrddo.
odRrrrrrddo.
.oddrdrrdo..
"""
RUSH = """
....oRRrro..
...oRLRrrdo.
..oRRRrrrdo.
.oRLRrrrrdo.
oRRRrrrrrdo.
oRRrrrrrdo..
odrrrrrddo..
.odddrdoo...
"""
FLOAT = """
...oRRrro...
..oRLRrrdo..
..oRRRrrdo..
.oRLRrrrrdo.
oRRRrrrrrrdo
oRRrrrrrrddo
odddrrrddddo
.o.oddo.oo..
"""
# Legs: back one darker. Drawn from the hip down, 12 wide.
LEGS = {
    "stand": "....bB.bB...\n....bB.bB...\n....oBgoBgo.",
    "a": "...bB..BB...\n..bB....BB..\n.oB......BBg\n.oo.......oo",
    "b": "...bbB.B....\n..ob..BB....\n..ob...BB...\n.......oBg..",
    "c": "....bBBB....\n....b.BB....\n...ob.BB....\n......oBg...",
    "d": ".....BBb....\n....BBbb....\n....BB.bo...\n....oBg.....",
    "e": "....BBbb....\n...BB..bb...\n..oB....bbB.\n..oo.....oo.",
    "f": "...BB..b....\n..oB..bb....\n..oB...bb...\n.......obB..",
    "g": "....BBbb....\n....B.bb....\n...oB.bb....\n......obB...",
    "h": ".....bbB....\n....bbBB....\n....bb.Bo...\n....obB.....",
    "tuck": "...bB..BB...\n...obB.oBBg.\n....oo..ooo.",
    "reach": "...bB.BB....\n...bB..BB...\n..obB...BBg.\n..oo.....oo.",
    "crouch": "..obBB.BBg..\n..ooooooooo.",
    "wide": "..bB....BB..\n.obB.....BBg\n.ooo.....ooo",
    "wall": "....BB.BBg..\n....b..BBgo.\n...ob...oo..\n...obB......",
}
LAMP = """
..yy..
.y..y.
.yccy.
oywwyo
oywwyo
oyccyo
.oyyo.
"""

def frame(hood=HOOD, body=BODY, legs="stand", dy=0, head=(0, 0), lamp=(8, 10), arm=True, lean=0, squash=0):
    """One pose. dy lifts the whole figure, head moves the hood, lamp is where the lantern hangs, from the middle of the feet."""
    c, glow = canvas(W, H), canvas(W, H); l = draw(LEGS[legs], C); lh = l.shape[0]; base = FEET - dy; paste(c, l, MID - 6, base - lh); top = base - lh - 7 + squash
    b = draw(body, C); lx, ly = MID + lamp[0], base - lamp[1]; la = draw(LAMP, C)
    paste(c, b, MID - 6 + lean, top); hx, hy = MID - 6 + lean + head[0], top - 10 + head[1]
    if arm:                                                                                                       # sleeve and hand to the handle
        sx, sy = MID + 1 + lean, top + 3; line(c, sx, sy, lx + 2, ly - 1, C["d"], 3); line(c, sx, sy, lx + 1, ly - 1, C["r"], 1.6); c[ly - 1:ly + 1, lx + 2:lx + 4, :] = rgb(C["s"])
    paste(c, draw(hood, C), hx, hy); paste(c, la, lx, ly)
    glow[ly + 2:ly + 6, lx + 1:lx + 5] = c[ly + 2:ly + 6, lx + 1:lx + 5]; warm = np.all(c[..., :3] == rgb(C["w"])[:3], axis=2); glow[warm] = c[warm]; warm = np.all(c[..., :3] == rgb(C["c"])[:3], axis=2); glow[warm] = c[warm]
    return c, glow, (lx + 2, ly + 3), (MID + lean + head[0] - 1, top)

def make():
    f, secs, tags, notes = [], [], [], {}
    def move(name, frames, loops=True, each=.1, events=None):
        tags.append((name, len(f), len(f) + len(frames) - 1, loops))
        for i, e in (events or {}).items(): notes[len(f) + i] = e
        for i, p in enumerate(frames): secs.append(p.pop("t", each)); f.append(frame(**p))
    P = dict
    move("idle", [P(t=.55), P(squash=1, head=(0, 0), lamp=(8, 9), body=SWAY, t=.28), P(squash=1, lamp=(8, 9), t=.5), P(lamp=(8, 10), body=SWAY, t=.28), P(hood=HOOD_SHUT, t=.12), P(t=.4)])
    move("run", [P(legs="a", lean=1, dy=0, body=RUSH, lamp=(9, 11)), P(legs="b", lean=1, dy=0, body=RUSH, squash=0, head=(0, 1), lamp=(10, 10)), P(legs="c", lean=1, dy=1, body=RUSH, lamp=(10, 9)), P(legs="d", lean=1, dy=2, body=RUSH, lamp=(9, 10)),
                 P(legs="e", lean=1, dy=0, body=RUSH, lamp=(8, 11)), P(legs="f", lean=1, dy=0, body=RUSH, head=(0, 1), lamp=(9, 10)), P(legs="g", lean=1, dy=1, body=RUSH, lamp=(10, 9)), P(legs="h", lean=1, dy=2, body=RUSH, lamp=(9, 10))], each=.075, events={1: "step", 5: "step"})
    move("jump", [P(legs="reach", body=SWAY, dy=0, lamp=(7, 13), t=.08), P(legs="tuck", body=SWAY, dy=1, head=(1, 0), lamp=(7, 14))], False)
    move("fall", [P(legs="tuck", body=FLOAT, dy=1, lamp=(8, 16), t=.1), P(legs="reach", body=FLOAT, dy=0, head=(0, -1), lamp=(7, 18)), P(legs="reach", body=FLOAT, dy=0, lamp=(7, 17))])
    move("land", [P(legs="crouch", squash=1, head=(0, 1), lamp=(9, 6), t=.06), P(legs="crouch", lamp=(9, 8), t=.06)], False)
    move("wall", [P(legs="wall", body=SWAY, lean=-1, lamp=(-10, 12), head=(0, 0))])
    move("dash", [P(legs="wide", body=RUSH, lean=2, head=(1, 1), dy=1, lamp=(-12, 11))])
    move("flare", [P(legs="crouch", head=(-1, 1), lamp=(-9, 8), t=.05), P(legs="wide", lean=1, head=(1, 0), body=RUSH, lamp=(11, 14), t=.05), P(legs="wide", lean=2, head=(1, 0), body=RUSH, lamp=(12, 13), t=.12), P(legs="stand", lean=1, body=RUSH, lamp=(10, 12), t=.08)], False, events={1: "flare"})
    move("hurt", [P(legs="wide", hood=HOOD_SHUT, lean=-2, head=(-2, 0), body=FLOAT, dy=1, lamp=(-12, 15), t=.3)], False)
    move("rest", [P(legs="crouch", hood=HOOD_SHUT, squash=2, head=(0, 1), lamp=(9, 7), t=.6), P(legs="crouch", hood=HOOD_SHUT, squash=1, head=(0, 1), lamp=(9, 7), t=.6)])
    aseprite("keeper", {"keeper": [p[0] for p in f], "glow": [p[1] for p in f]}, secs, tags, notes, pivot=(MID, FEET), spots={"lamp": [p[2] for p in f], "neck": [p[3] for p in f]}); return [p[0] for p in f], tags

if __name__ == "__main__":
    import sys; frames, tags = make()
    if len(sys.argv) > 1:
        cols = 8; rows = []
        for n, a, b, _ in tags: row = frames[a:b + 1]; rows.append(np.concatenate(row + [canvas(W, H)] * (cols - len(row)), 1))
        s = np.concatenate(rows, 0); bg = np.full(s.shape, 255, np.uint8); bg[..., :3] = (70, 80, 110); paste(bg, s, 0, 0); Image.fromarray(bg).resize((s.shape[1] * 4, s.shape[0] * 4), 0).save(sys.argv[1])
