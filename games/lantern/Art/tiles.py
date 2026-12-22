"""The ground: mossy earth of the wood, cut stone of the halls, and the wall behind them. Every kind is a blob set of 47 tiles in 16 phases, so its stones run on for four metres before they repeat."""
from pixel import *

T, PHASES = 16, 4
BLOB = [0, 1, 4, 5, 7, 16, 17, 20, 21, 23, 28, 29, 31, 64, 65, 68, 69, 71, 80, 81, 84, 85, 87, 92, 93, 95, 112, 113, 116, 117, 119, 124, 125, 127, 193, 197, 199, 209, 213, 215, 221, 223, 241, 245, 247, 253, 255]
RING = [(0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1)]   # around a tile, down is +y here
BIG = T * PHASES

class Rock:
    """A repeating piece of rock 64 pixels wide: how bright and how high every pixel is."""
    def __init__(self, seed, size, squash, colors, crack=1.1, contrast=.5, brick=False):
        self.colors = colors; self.seed = seed; r = rng(seed)
        if brick:
            y, x = np.mgrid[0:BIG, 0:BIG]; row = y // 8; shift = (row % 2) * 8 + (row * 5 % 3) * 3; col = ((x + shift) % BIG) // 16; which = row * 8 + col
            bx, by = (x + shift) % 16, y % 8; edge = np.minimum(np.minimum(bx, 15 - bx), np.minimum(by, 7 - by)).astype(float); chip = noise(BIG, BIG, 4, seed + 3) > .74; edge = np.where(chip, edge - 1.4, edge); crack = .5
        else: which, edge = cells(BIG, BIG, size, seed, squash)
        tone = r.random(which.max() + 1)[which]; grain = noise(BIG, BIG, 4, seed + 1, 2); broad = noise(BIG, BIG, 32, seed + 2, 2); bevel = np.clip(edge / 3.2, 0, 1)
        self.crack = edge < crack; self.height = bevel * 2.2 + grain * .8 + tone * .7; light = relief(self.height, 1.0).astype(float); lean = (light[..., 1] - 128) / 127
        self.tone = .46 + (tone - .5) * .30 * contrast * 2 + (grain - .5) * .34 + (broad - .5) * .35 + lean * .34; self.tone[self.crack] = np.minimum(self.tone[self.crack] - .3, .16); self.height[self.crack] = 0
        self.top = noise(BIG, BIG, 8, seed + 5)[0]; self.side = noise(BIG, BIG, 8, seed + 6)[:, 0]; self.low = noise(BIG, BIG, 4, seed + 7)[0]

def solid_distance(mask):
    """For every pixel of a tile how far it is from the nearest empty neighbour, and which way that is."""
    y, x = np.mgrid[0:T, 0:T]; best = np.full((T, T), 99.0); nx = np.zeros((T, T)); ny = np.zeros((T, T))
    for n, (dx, dy) in enumerate(RING):
        if mask >> n & 1: continue
        x0, y0, x1, y1 = dx * T, dy * T, dx * T + T, dy * T + T; ex = np.maximum(np.maximum(x0 - (x + .5), x + .5 - x1), 0); ey = np.maximum(np.maximum(y0 - (y + .5), y + .5 - y1), 0); d = np.hypot(ex, ey); m = d < best
        best[m] = d[m]; vx = (np.clip(x + .5, x0, x1) - x - .5); vy = (np.clip(y + .5, y0, y1) - y - .5); l = np.maximum(np.hypot(vx, vy), .001); nx[m] = (vx / l)[m]; ny[m] = (vy / l)[m]
    return best, nx, ny

def block(rock, px, py, shape, dist, nx, ny, top, moss=None, depth=13.0, dark=.13, ragged=1.6, top_open=None, grow=0):
    """One tile. dist, nx, ny: to the nearest open side. top: the distance below open ground for every pixel, 99 for none."""
    ys, xs = np.mgrid[0:T, 0:T]; gx, gy = (xs + px * T) % BIG, (ys + py * T) % BIG; tone = rock.tone[gy, gx].copy(); height = rock.height[gy, gx].copy()
    # Broken edges on the sides and below, a firm one where one stands
    rough = np.where(np.abs(nx) > np.abs(ny), rock.side[gy], np.where(ny > 0, rock.low[gx], 0)) * ragged * 1.5; solid = shape & (dist > rough)
    inner = dist - rough; tone += np.clip(1 - inner / 2.2, 0, 1) * np.where(ny < -.3, .34, np.where(ny > .3, -.22, .06)); height += np.clip(inner / 3, 0, 1) * 2.2 - 2.2
    fade = np.clip((inner - 3.5) / depth, 0, 1); fade = np.floor(fade * 5 + (rock.tone[gy, gx] - .45) * 1.3) / 5; fade = np.clip(fade, 0, 1); c = canvas(T, T); col = shade(np.clip(tone, 0, .999), rock.colors); deep = np.array(rock.colors[0]) * .62
    c[..., :3] = np.clip(col * (1 - fade[..., None] * (1 - dark)) + deep[None, None] * fade[..., None] * dark, 0, 255); c[..., 3] = 255; height *= 1 - fade * .8
    line_ = solid & (inner < 1) & (ny > -.3); c[line_, :3] = (c[line_, :3] * .55).astype(np.uint8)
    if moss is not None:
        # Grass or moss that lies on top and hangs over the edge in strands
        hang = 2.2 + rock.top[gx] * 3.6 + (((gx * 7 + gx // 3 * 5) % 5) == 0) * 1.6 + grow; m = solid & (top < hang); t = .92 - top / np.maximum(hang, 1) * .72 + (rock.tone[gy, gx] - .45) * .35 - (((gx * 3) % 7) < 2) * .08; col = shade(np.clip(t, 0, .999), moss); c[m, :3] = col[m]; height = np.where(m, 2.6 + (1 - top / 7) * 1.4 + ((gx * 5) % 3) * .35, height)
        under = solid & ~m & (top < hang + 1.6); c[under, :3] = (c[under, :3] * .52).astype(np.uint8)
    c[~solid] = 0; height = np.where(solid, height, 0); return c, height

def blob_set(rock, moss=None, **more):
    """All 47 tiles in all phases as rows of an image."""
    rows = []; normals = []
    for phase in range(PHASES * PHASES):
        px, py = phase % PHASES, phase // PHASES; row = []; nrow = []
        for mask in BLOB:
            d, nx, ny = solid_distance(mask); y = np.mgrid[0:T, 0:T][0]; top = np.full((T, T), 99.0)
            if not mask & 1: top = y + .0
            else:
                xs = np.mgrid[0:T, 0:T][1]                                    # strands also come around an inner corner
                if mask & 4 and not mask & 2: top = np.where(xs > 13, y + (15 - xs) * 2.0, top)
                if mask & 64 and not mask & 128: top = np.where(xs < 2, y + xs * 2.0, top)
            c, h = block(rock, px, py, np.ones((T, T), bool), d, nx, ny, top, moss, **more); row.append(c); n = relief(np.pad(h, 0), .55); n[c[..., 3] == 0] = (128, 128, 255, 255); nrow.append(n)
        rows.append(np.concatenate(row, 1)); normals.append(np.concatenate(nrow, 1))
    return np.concatenate(rows, 0), np.concatenate(normals, 0)

def slopes(rock, moss=None, **more):
    """Up, down, then the two low and two high halves, each in four phases below each other."""
    sides = [(0, 1), (1, 0), (0, .5), (.5, 1), (1, .5), (.5, 0)]; rows = []; normals = []
    for phase in range(4):
        row = []; nrow = []
        for a, b in sides:
            y, x = np.mgrid[0:T, 0:T]; line_y = T - (a + (b - a) * (x + .5) / T) * T; d = (y + .5 - line_y); l = np.hypot(1, b - a); dist = d / l; shape = d > 0
            c, h = block(rock, phase, 0, shape, np.maximum(dist, 0), np.full((T, T), -(b - a) / l * 1.0), np.full((T, T), -1 / l), np.maximum(d, 0), moss, **more); row.append(c); n = relief(h, .55); n[c[..., 3] == 0] = (128, 128, 255, 255); nrow.append(n)
        pad = canvas(T * (47 - len(row)), T); npad = np.full(pad.shape, 255, np.uint8); npad[..., :2] = 128; rows.append(np.concatenate(row + [pad], 1)); normals.append(np.concatenate(nrow + [npad], 1))
    return np.concatenate(rows, 0), np.concatenate(normals, 0)

EARTH = ramp("1a1622 2a2230 3d3040 54414c 6f5757 8c7164 a98d74")
MOSS = ramp("16302e 1f4638 2f6040 477f48 6ba04e 9cc25c c9dc78")
STONE = ramp("171a28 232838 343b4d 4a5366 646e80 838c98 a7adb0")
HALL = ramp("141826 1d2334 29314a 38435c 4b5870 637186 8391a0")
LICHEN = ramp("14302f 1c4440 28594e 3b7560 5a9473 8bb58a b9d2a2")
BACK = ramp("0c0d16 191a26 292a38 3b3b4a 504e5c 686472 827c86")

def tufts(colors, seed, flowers=None):
    """Grass that grows on top, four pictures of it in the wind each."""
    out = []; r = rng(seed)
    for kind in range(6):
        blades = [(int(x), int(r.integers(2, 6 if kind < 4 else 9)), r.random(), int(r.integers(-1, 2))) for x in range(0, T) if r.random() < .72]; c = canvas(T, T)
        for x, h, tone, lean in blades:
            for k in range(h):
                px = x + (lean if k > h * .6 else 0)
                if 0 <= px < T: c[T - 1 - k, px, :3] = shade(np.array(min(.99, .25 + tone * .25 + k / h * .5)), colors); c[T - 1 - k, px, 3] = 255
        if flowers and kind in (2, 5):
            for x, h, tone, lean in blades[::4]:
                px = min(T - 1, max(0, x + lean)); c[T - 1 - h, px] = rgb(flowers)
        out.append(c)
    return np.concatenate(out, 1)

def hanging(colors, seed):
    """Roots and vines below."""
    out = []; r = rng(seed)
    for kind in range(6):
        c = canvas(T, T)
        for _ in range(3 if kind < 4 else 5):
            x = float(r.integers(1, 15)); n = int(r.integers(3, 8 if kind < 4 else 15)); tone = r.random() * .3
            for k in range(n):
                px = int(np.clip(x, 0, T - 1)); c[k, px, :3] = shade(np.array(min(.99, .5 + tone - k / 16 * .5)), colors); c[k, px, 3] = 255; x += (r.random() - .5) * .9
                if kind >= 2 and r.random() < .35 and 0 <= px + 1 < T: c[k, px + 1, :3] = shade(np.array(.75), colors); c[k, px + 1, 3] = 255
        out.append(c)
    return np.concatenate(out, 1)

def ledge():
    """Planks that one can jump through: left end, middle, right end and alone, and the same as a stone slab."""
    wood = ramp("1d1520 33222a 4e3431 6f4c3b 93694a b98c5e d8b07a"); out = []; norm = []
    for left, right in ((1, 0), (0, 0), (0, 1), (1, 1)):
        c = canvas(T, T); r = rng(5); h = np.zeros((T, T))
        for y in range(5):
            for x in range(T):
                if left and x < (1 if y < 4 else 2) or right and x > (14 if y < 4 else 13): continue
                t = [.95, .72, .60, .45, .12][y] + (noise(T, 8, 8, 3)[y, x] - .5) * .25 - (.35 if x % 8 == 7 and y > 0 else 0); c[y, x, :3] = shade(np.array(np.clip(t, 0, .99)), wood); c[y, x, 3] = 255; h[y, x] = [3, 3, 2.5, 2, 0][y] - (1.5 if x % 8 == 7 else 0)
        if left or right:                                                                   # a bracket below the ends
            for k in range(6):
                x = 2 + k if left else 13 - k
                for q in range(2): c[5 + q + (5 - k), x, :3] = shade(np.array(.42 - q * .2), wood); c[5 + q + (5 - k), x, 3] = 255; h[5 + q + 5 - k, x] = 2 - q
        n = relief(h, .6); n[c[..., 3] == 0] = (128, 128, 255, 255); out.append(c); norm.append(n)
    return np.concatenate(out, 1), np.concatenate(norm, 1)

def spikes():
    """Thorns of dark crystal."""
    out = []; c0 = ramp("1a1028 33184a 5a2470 8d3c94 c564b0 f0a4c8")
    for k in range(3):
        c = canvas(T, T); r = rng(40 + k); xs = [2, 6, 10, 14]
        for i, x in enumerate(xs):
            h = int(r.integers(7, 13)); lean = (r.random() - .5) * 4
            for q in range(h):
                w = (1 - q / h) * 2.3; mid = x + lean * q / h
                for px in range(int(np.floor(mid - w)), int(np.ceil(mid + w))):
                    if 0 <= px < T: c[T - 1 - q, px, :3] = shade(np.array(np.clip(.25 + (px - mid + w) / (2 * w + .01) * .3 + q / h * .42, 0, .99)), c0); c[T - 1 - q, px, 3] = 255
        out.append(c)
    return np.concatenate(out, 1)

def background_wall():
    """The wall behind: large worn blocks, darker, with little contrast, so that lamps can paint on it."""
    rock = Rock(71, 16, .8, BACK, contrast=.35, brick=True); rock.tone = .40 + (rock.tone - .46) * .62; return blob_set(rock, None, depth=1e9, dark=1, ragged=3.2)

def make():
    earth = Rock(11, 8.5, .8, EARTH, contrast=.55); stone = Rock(23, 11, .75, STONE, contrast=.5); hall = Rock(31, 16, .5, HALL, contrast=.4, brick=True); rows = []; norms = []; where = {}; count = 0
    def add(name, pair):
        nonlocal count
        c, n = pair if isinstance(pair, tuple) else (pair, None); w = 47 * T
        if c.shape[1] < w: pad = canvas(w - c.shape[1], c.shape[0]); base = n if n is not None else auto(c); npad = np.full(pad.shape, 255, np.uint8); npad[..., :2] = 128; c = np.concatenate([c, pad], 1); n = np.concatenate([base, npad], 1)
        where[name] = count; rows.append(c); norms.append(n); count += c.shape[0] // T * 47
    def auto(c):
        h = c[..., :3].astype(float).mean(2) / 60; n = relief(h, .6); n[c[..., 3] == 0] = (128, 128, 255, 255); return n
    add("earth", blob_set(earth, MOSS)); add("earth slopes", slopes(earth, MOSS)); add("stone", blob_set(stone, LICHEN, grow=-2.6)); add("stone slopes", slopes(stone, LICHEN, grow=-2.6)); add("hall", blob_set(hall)); add("back", background_wall())
    add("grass", tufts(MOSS, 3, "#ffe9a8")); add("lichen", tufts(LICHEN, 9, "#7df5e0")); add("roots", hanging(EARTH, 4)); add("vines", hanging(MOSS, 6)); add("ledge", ledge()); add("spikes", spikes())
    c, n = np.concatenate(rows, 0), np.concatenate(norms, 0); save("ground", c, n); return where

if __name__ == "__main__": print(make())
