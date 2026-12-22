"""Creatures and things that stand around: shades, moths, trees, bushes, posts, pillars, mushrooms, crates."""
from pixel import *

BARK = ramp("140f1c 221a2a 352a38 4c3d46 685450 87705f")
LEAF = ramp("10212c 16343a 1f4c47 2f6852 4a8659 74a562 a8c671")
PINE = ramp("0e1c2b 132c38 1b4146 28594f 3f7558 639164")
RUST = ramp("20161f 3a2630 5c3a3a 85543f b07a4a d8a860 f4d58c")
STONE = ramp("171a28 232838 343b4d 4a5366 646e80 838c98 a7adb0")
GLOOM = ramp("07050f 100b1e 1c1233 2d1c50 472b78 6b44a4 9a72d0")

def normal_of(h, c, strength=.6):
    n = relief(h, strength); n[c[..., 3] == 0] = (128, 128, 255, 255); return n
def put(c, m, color): c[m, :3] = color; c[m, 3] = 255

# ---- creatures
def shade_frames():
    """A crawling blot with two eyes. Six frames of walking, then two of falling apart."""
    out, eyes = [], []; r = rng(8); W, H = 24, 20
    for f in range(8):
        c, g = canvas(W, H), canvas(W, H); y, x = np.mgrid[0:H, 0:W]; k = f / 6 * 2 * np.pi; wide, high = 8 + np.sin(k) * 1.1, 6.5 - np.sin(k) * 1.1; gone = max(0, f - 5) / 3
        a = np.arctan2(H - 2 - y, x - 11.5); d = np.hypot((x - 11.5) / wide, (H - 1.5 - y) / high); edge = 1 + .13 * np.sin(a * 9 + k) + .10 * np.sin(a * 5 - k * 2); m = (d < edge) & (y < H - 1); m &= ~((noise(W, H, 4, f + 3) < gone * .9))
        light = np.clip((edge - d) * 1.1 + .02 + (noise(W, H, 4, 5, 2) - .5) * .2, 0, .99); put(c, m, shade(.75 - np.clip(light, 0, .72), GLOOM)[m])
        for i in range(5):                                                                                       # quills
            q = .5 + i * .52; hx, hy = 11.5 + np.cos(q) * wide * .95, H - 1.5 - np.sin(q) * high * .95; l = 3.2 + np.sin(k + i * 1.7) * 1.2 - gone * 3
            if l > 0: line(c, hx, hy, hx + np.cos(q) * l, hy - np.sin(q) * l, "#2d1c50"); line(c, hx + np.cos(q) * l * .6, hy - np.sin(q) * l * .6, hx + np.cos(q) * l, hy - np.sin(q) * l, "#6b44a4")
        for foot in range(4):
            fx = int(5 + foot * 4 + np.sin(k + foot * 1.6) * 1.4); c[H - 2:H, fx:fx + 2] = rgb("#100b1e")
        if f < 6:
            ey = int(round(H - 7 - np.sin(k) * .8))
            for ex in (13, 17):
                for p in (c, g): p[ey:ey + (3 if f != 3 else 1), ex:ex + 2] = rgb("#f4ecff")
        out.append(c); eyes.append(g)
    return strip(out), strip(eyes)

def moth_frames():
    """A night moth that flaps towards the light."""
    out, eyes = [], []; W, H = 28, 24
    for f in range(4):
        c, g = canvas(W, H), canvas(W, H); up = [1.0, .35, -.55, .2][f]
        for side in (-1, 1):
            for wing, (reach, broad, tilt) in enumerate(((11, 5.2, 0), (7.5, 4.2, -.75))):
                y, x = np.mgrid[0:H, 0:W]; a = up * .9 + tilt; cx, cy = 14, 12; dx, dy = (x + .5 - cx) * side, -(y + .5 - cy); u = dx * np.cos(a) + dy * np.sin(a); v = -dx * np.sin(a) + dy * np.cos(a); w = broad * np.sin(np.clip(u / reach, 0, 1) * np.pi * .82 + .15); m = (u > 0) & (u < reach) & (np.abs(v) < w)
                t = .42 + v / broad * .22 + (np.sin(u * 1.5) > .55) * .16 - (np.abs(v) > w - 1.1) * .25; put(c, m, shade(np.clip(t, 0, .99), GLOOM if wing == 0 else GLOOM[:6])[m]); eye = (np.hypot(u - reach * .62, v) < 1.5) & m
                if wing == 0: put(c, eye, rgb("#e87a4e")[:3]); g[eye] = rgb("#e87a4e")
        for y in range(8, 18): w = [1, 2, 2, 2, 2, 2, 1, 1, 1, 1][y - 8]; c[y, 14 - w:14 + w] = rgb("#1c1233" if y % 2 else "#2d1c50")
        for ex in (12, 15): c[8:10, ex] = rgb("#fff0c0"); g[8:10, ex] = rgb("#fff0c0")
        line(c, 13, 7, 10, 3, "#472b78"); line(c, 14, 7, 17, 3, "#472b78"); out.append(c); eyes.append(g)
    return strip(out), strip(eyes)

# ---- things that grow
def fit(c, high):
    """Cut away what is empty, evenly on both sides, so the trunk stays in the middle."""
    xs = np.where(c[..., 3].any(0))[0]; ys = np.where(c[..., 3].any(1))[0]; w = c.shape[1]; side = min(xs.min(), w - 1 - xs.max()); return c[ys.min():, side:w - side], high[ys.min():, side:w - side]

def tree(w, h, seed, leaf=LEAF, bare=False):
    """Limbs that fork, and crowns of leaves at their tips."""
    full = w; r = rng(seed); w = int(w * 1.8); h += 24; c, high = grow(w, h, full, r, seed, leaf, bare); return fit(c, high)

def grow(w, h, full, r, seed, leaf, bare):
    c = canvas(w, h); high = np.zeros((h, w)); tips = []
    def limb(x, y, a, length, thick, level):
        for i in range(int(length)):
            a += (r.random() - .5) * .16; x += np.sin(a); y -= np.cos(a); t = max(1, thick * (1 - i / length * .55))
            for k in range(int(np.ceil(t))):
                px, py = int(x - t / 2 + k), int(y)
                if 0 <= px < w and 0 <= py < h:
                    v = .30 + (1 - abs((k + .5) / t - .35) * 1.5) * .42 + (r.random() - .5) * .18 - (((py + px * 3) % 7) == 0) * .14; c[py, px, :3] = shade(np.array(np.clip(v, 0, .99)), BARK); c[py, px, 3] = 255; high[py, px] = t * .5 * max(0, 1 - ((k + .5) / t * 2 - 1) ** 2) ** .5
            if level < 3 and i > length * .45 and r.random() < .13: limb(x, y, a + r.choice([-1, 1]) * (.6 + r.random() * .5), length * .45, t * .6, level + 1)
        tips.append((x, y, level))
        if level < 3:
            for s in (-1, 1): limb(x, y, a + s * (.35 + r.random() * .45), length * .5, thick * .5, level + 1)
    limb(w / 2, h - 1, (r.random() - .5) * .1, h * .42, full * .10, 0)
    for s in (-1, 1): line(c, w / 2 + s * full * .04, h - 5, w / 2 + s * full * .11, h - 1, "#221a2a", 2)
    if bare: return c, high
    blobs = []
    for x, y, level in tips:
        for _ in range(3): blobs.append((x + (r.random() - .5) * full * .2, y + (r.random() - .6) * h * .1, full * (.07 + r.random() * .075)))
    blobs.sort(key=lambda b: -b[1] + r.random() * 6); y, x = np.mgrid[0:h, 0:w]; ruffle = noise(w, h, 4, seed + 1, 2, False); which = canvas(w, h)[..., 0].astype(float)
    for n, (bx, by, br) in enumerate(blobs):
        dx, dy = (x + .5 - bx) / br, (y + .5 - by) / (br * .82); d = np.hypot(dx, dy) + (ruffle - .5) * .75; m = d < 1; nz = np.sqrt(np.clip(1 - d * d, 0, 1)); t = .36 - dy * .30 - dx * .10 + nz * .12 + (ruffle - .5) * .55 - (by / h - .3) * .25; t -= (d > .84) * .16
        put(c, m, shade(np.clip(t, 0, .99), leaf)[m]); high[m] = (nz * br * .5 + ruffle * 2 + 2)[m]
    return c, high

def pine(w, h, seed, colors=PINE):
    r = rng(seed); c = canvas(w, h); high = np.zeros((h, w)); mid = w / 2
    for y in range(int(h * .5), h):
        for k in range(3): c[y, int(mid) - 1 + k] = (*BARK[1 + k].astype(int), 255)
    rows = int(h / 9)
    for i in range(rows - 1, -1, -1):
        top = h * .02 + i * (h * .84 / rows); half = 2 + (i + 1) / rows * w * .46; deep = 13 + i * .6
        for px in range(w):
            u = (px + .5 - mid) / half
            if abs(u) > 1: continue
            a = top + abs(u) * deep * .62; b = top + deep * (.62 + .5 * abs(u)) + ((px * 5 + i * 3) % 4) - 1.5 + r.random() * 1.5
            for py in range(int(a), int(b)):
                if 0 <= py < h: t = .62 - (py - a) / max(1, b - a) * .5 - u * .12 + ((px + py * 2) % 5 == 0) * .14; c[py, px, :3] = shade(np.array(np.clip(t, 0, .99)), colors); c[py, px, 3] = 255; high[py, px] = 4 - abs(u) * 3 + (py - a) * .2
    return c, high

def bush(w, h, seed, leaf=LEAF, berries=None):
    r = rng(seed); c = canvas(w, h); high = np.zeros((h, w)); y, x = np.mgrid[0:h, 0:w]; ruffle = noise(w, h, 4, seed, 2, False); glow = canvas(w, h)
    for n in range(9):
        br = h * (.28 + r.random() * .2); bx = w * (.18 + r.random() * .64); by = h - br * .7 - (1 - abs(bx / w - .5) * 2) * h * .28 * r.random(); dx, dy = (x + .5 - bx) / br, (y + .5 - by) / br; d = np.hypot(dx, dy) + (ruffle - .5) * .8; m = d < 1; nz = np.sqrt(np.clip(1 - d * d, 0, 1)); t = .34 - dy * .34 - dx * .08 + (ruffle - .5) * .6 - (d > .82) * .18
        put(c, m, shade(np.clip(t, 0, .99), leaf)[m]); high[m] = (nz * br * .5 + ruffle * 2)[m]
    if berries:
        for _ in range(7):
            px, py = int(r.integers(4, w - 4)), int(r.integers(h // 3, h - 2))
            if c[py, px, 3]: c[py, px] = glow[py, px] = rgb(berries)
    return c, high, glow

def fern(w, h, seed, colors=LEAF):
    r = rng(seed); c = canvas(w, h)
    for n in range(9):
        a = -1.15 + 2.3 * n / 8 + (r.random() - .5) * .2; x, y = w / 2, h - 1.0; l = h * (.75 + r.random() * .35)
        for i in range(int(l)):
            x += np.sin(a); y -= np.cos(a); a += .045 * np.sign(a); px, py = int(x), int(y)
            for k in range(-1, 2):
                if 0 <= px < w and 0 <= py + k < h and (k == 0 or i % 2): c[py + k, px, :3] = shade(np.array(np.clip(.3 + i / l * .55 - (k > 0) * .2, 0, .99)), colors); c[py + k, px, 3] = 255
    return c

def mushrooms(seed, cap="#38c8c0", w=24, h=24):
    """Caps that shine from below."""
    r = rng(seed); c, g = canvas(w, h), canvas(w, h); base = np.array(rgb(cap)[:3], float); xs = sorted(r.choice(np.arange(3, w - 3), 4, False), key=lambda v: r.random())
    for i, x in enumerate(xs):
        tall = [16, 11, 7, 4][i] - int(r.integers(0, 2)); half = [6, 4.5, 3, 2][i]; y = h - 1 - tall
        for q in range(tall): c[h - 1 - q, x] = (*((np.array([150, 176, 190]) * (.5 + .4 * q / tall)).astype(int)), 255)
        for px in range(int(x - half), int(x + half + 1)):
            u = (px - x) / half; top = int(round(half * .9 * np.sqrt(max(0, 1 - u * u))))
            for q in range(-1, top):
                if 0 <= px < w and 0 <= y - q < h: k = .35 + .65 * (q + 1) / (half * .9 + 1) if q >= 0 else 1.25; v = np.clip(base * k + (30 if q == top - 1 else 0), 0, 255); c[y - q, px] = (*v.astype(int), 255); g[y - q, px] = (*np.clip(base * (1.0 if q < 0 else .4), 0, 255).astype(int), 255)
    return c, g

# ---- what people left behind
def box_of(c, h, x0, y0, x1, y1, colors, tone=.5, deep=2, seed=1):
    """A block with worn, lit edges."""
    n = noise(c.shape[1], c.shape[0], 4, seed, 2, False)
    for y in range(y0, y1):
        for x in range(x0, x1):
            e = min(x - x0, x1 - 1 - x, y - y0, y1 - 1 - y); t = tone + (n[y, x] - .5) * .4 + (.22 if y == y0 else 0) + (.08 if x == x0 else 0) - (.24 if y == y1 - 1 else 0) - (.12 if x == x1 - 1 else 0); c[y, x, :3] = shade(np.array(np.clip(t, 0, .99)), colors); c[y, x, 3] = 255; h[y, x] = deep + min(e, 2) * .7 + n[y, x]

def post(lit):
    """A lamp post, the place where one comes back to."""
    w, h = 24, 48; c, g, d = canvas(w, h), canvas(w, h), np.zeros((h, w)); box_of(c, d, 7, 43, 17, 48, STONE, .5); box_of(c, d, 9, 40, 15, 43, STONE, .58); box_of(c, d, 11, 16, 13, 40, RUST[:5], .45)
    for x, y in ((10, 38), (13, 38), (10, 22), (13, 22)): c[y:y + 2, x] = rgb("#5c3a3a")
    box_of(c, d, 7, 14, 17, 16, RUST, .45); box_of(c, d, 6, 3, 18, 5, RUST, .5); box_of(c, d, 8, 1, 16, 3, RUST, .4); c[0, 11:13] = rgb("#85543f")
    for x in (7, 16): c[5:14, x] = rgb("#5c3a3a")
    glass = (slice(5, 14), slice(8, 16)); y, x = np.mgrid[5:14, 8:16]
    if lit:
        k = np.clip(1.25 - np.hypot((x - 11.5) / 5, (y - 10) / 6), 0, 1)[..., None]; v = (np.array([255, 150, 60]) * (1 - k) + np.array([255, 240, 190]) * k).astype(np.uint8); c[glass] = np.dstack([v, np.full(k.shape[:2], 255, np.uint8)]); g[glass] = c[glass]
    else: c[glass] = rgb("#26222f"); c[6:9, 9:10] = rgb("#4a4a60"); c[12:14, 11:13] = rgb("#3a2630")
    c[5:14, 11:13][~(np.ones((9, 2), bool) & lit)] = rgb("#4c3b45") if not lit else 0
    if lit: c[5:14, 11:13] = g[5:14, 11:13] = rgb("#fff4d0")
    return c, normal_of(d, c), g

def pillar(h, seed, broken=False):
    w = 24; c, d = canvas(w, h), np.zeros((h, w)); r = rng(seed); top = 0
    for y in range(0, h):
        half = 11 if y < 4 and not broken or y > h - 5 else 9 if y < 7 and not broken or y > h - 8 else 7; cut = (3 + 5 * noise(w, 8, 8, seed)[0]) if broken else np.zeros(w)
        for x in range(12 - half, 12 + half):
            if y < cut[x]: continue
            u = (x + .5 - 12) / half; groove = half == 7 and (x - 5) % 4 == 3; t = .62 - abs(u + .25) * .42 + (r.random() - .5) * .10 - groove * .16 - (y % 16 == 15) * .2 + (y in (0, h - 5)) * .15; c[y, x, :3] = shade(np.array(np.clip(t, 0, .99)), STONE); c[y, x, 3] = 255; d[y, x] = np.sqrt(max(0, 1 - u * u)) * 7 - groove * 1.2 - (y % 16 == 15)
    return c, d

def crate():
    c, d = canvas(16, 16), np.zeros((16, 16)); wood = ramp("1d1520 33222a 4e3431 6f4c3b 93694a b98c5e"); box_of(c, d, 0, 0, 16, 16, wood, .5, 2, 4); box_of(c, d, 2, 2, 14, 14, wood, .34, 1, 5)
    for k in range(2, 14): c[k, k] = c[k, min(13, k + 1)] = rgb("#93694a"); d[k, k] = 3
    for x, y in ((1, 1), (14, 1), (1, 14), (14, 14)): c[y, x] = rgb("#d8b07a")
    return c, d

def platform():
    """A lift of wood and iron on a chain, three metres."""
    w, h = 48, 16; c, d = canvas(w, h), np.zeros((h, w)); wood = ramp("1d1520 33222a 4e3431 6f4c3b 93694a b98c5e"); box_of(c, d, 0, 0, w, 7, wood, .55, 2, 7); 
    for x in range(7, w, 8): c[1:6, x] = rgb("#33222a"); d[1:6, x] = 0
    for x in (0, 20, 44): box_of(c, d, x, 0, x + 4 if x else 4, 8, RUST[:6], .45, 3, 2)
    for k in range(20): x = 2 + k * 43 // 19; c[7 + min(k, 19 - k) // 2 % 3, x] = rgb("#3a2630")
    return c, d

def chain():
    c = canvas(8, 16)
    for y in range(0, 16, 8):
        for q in range(5): c[y + q, 2] = c[y + q, 5] = rgb("#4a4458")
        c[y, 3:5] = c[y + 4, 3:5] = rgb("#5f5a70"); c[y + 5:y + 8, 3:5] = rgb("#38344a")
    return c

def spark():
    """A light seed that one collects: eight frames of turning."""
    out = []
    for f in range(6):
        c = canvas(12, 12); r = 3.2 + np.sin(f / 6 * 2 * np.pi) * .5; y, x = np.mgrid[0:12, 0:12]; dx, dy = np.abs(x - 5.5), np.abs(y - 5.5); m = dx + dy < r + 1; put(c, m, rgb("#f3a23c")[:3]); put(c, dx + dy < r - .2, rgb("#ffd978")[:3]); put(c, dx + dy < 1.6, rgb("#fffbe0")[:3]); l = [5, 4, 3, 4, 5, 6][f] if f % 2 == 0 else 4
        for k in range(l):
            if k > 2: c[5 - k + 0, 5:7] = c[6 + k - 1, 5:7] = rgb("#ffd978")
        out.append(c)
    return strip(out)

def statue(seed=5):
    """A keeper of stone who holds up an empty bowl."""
    w, h = 40, 72; c, d = canvas(w, h), np.zeros((h, w)); y, x = np.mgrid[0:h, 0:w]; n = noise(w, h, 4, seed, 2, False); box_of(c, d, 6, 62, 34, 72, STONE, .45, 3, 3); box_of(c, d, 9, 58, 31, 62, STONE, .55, 3, 4)
    def solid(m, z, tone=0): gy, gx = np.gradient(z); t = .50 + tone + (n - .5) * .22 + np.clip(-gy * .16 - gx * .10, -.3, .32); put(c, m, shade(np.clip(t, 0, .99), STONE)[m]); d[m] = z[m]
    half = 6 + (y - 24) * .16 + np.sin(x * 1.3) * .5; m = (y > 24) & (y < 58) & (np.abs(x - 19.5) < half); solid(m, np.sqrt(np.clip(1 - ((x - 19.5) / np.maximum(half, 1)) ** 2, 0, 1)) * 7 + (np.sin(x * 1.1) > .5) * 1.0)
    z = 1 - ((x - 19.5) / 6.5) ** 2 - ((y - 19) / 8) ** 2; solid(z > 0, np.sqrt(np.clip(z, 0, 1)) * 7, .04); face = ((x - 20) / 3.6) ** 2 + ((y - 21) / 4.6) ** 2 < 1; put(c, face, STONE[0]); d[face] = 1
    for s in (-1, 1): line(c, 19.5 + s * 6, 30, 19.5 + s * 11, 18, "#4a5366", 4); line(c, 19.5 + s * 6, 29, 19.5 + s * 11, 17, "#646e80", 2); line(c, 19.5 + s * 11, 18, 19.5 + s * 8, 7, "#4a5366", 3); line(c, 19.5 + s * 11, 17, 19.5 + s * 8, 6, "#838c98", 1)
    box_of(c, d, 8, 2, 32, 6, STONE, .55, 5, 9); box_of(c, d, 11, 6, 29, 8, STONE, .35, 4, 9); return c, d

def window(w=40, h=72):
    """A tall window with bars, light comes through it."""
    c, g = canvas(w, h), canvas(w, h); y, x = np.mgrid[0:h, 0:w]; top = np.hypot(x - w / 2 + .5, np.minimum(0, y - w / 2)) ; inside = np.where(y < w / 2, top < w / 2 - 4, np.abs(x - w / 2 + .5) < w / 2 - 4) & (y < h - 4); frame = np.where(y < w / 2, top < w / 2, np.abs(x - w / 2 + .5) < w / 2) & ~inside
    n = noise(w, h, 4, 3, 2, False); put(c, frame, shade(np.clip(.38 + (n - .5) * .4, 0, .99), STONE)[frame]); sky = np.array([96, 132, 190]) * (1.15 - y / h * .5)[..., None]; bars = (np.abs((x - w / 2 + .5) % 9 - 4.5) > 3.9) | ((y - 4) % 14 < 1); pane = inside & ~bars; put(c, inside & bars, rgb("#171a28")[:3]); c[pane, :3] = np.clip(sky, 0, 255)[pane]; c[pane, 3] = 255; g[pane] = c[pane]; return c, g

def make():
    c, g = shade_frames(); save("shade", c, None, g); c, g = moth_frames(); save("moth", c, None, g)
    for i, (w, h, s) in enumerate(((112, 144, 3), (96, 120, 12), (128, 160, 21))): c, d = tree(w, h, s); save(f"tree{i + 1}", c, normal_of(d, c, .5))
    c, d = tree(80, 112, 33, bare=True); save("deadtree", c, normal_of(d, c, .5))
    for i, (w, h, s) in enumerate(((48, 112, 2), (40, 88, 5))): c, d = pine(w, h, s); save(f"pine{i + 1}", c, normal_of(d, c, .5))
    for i, s in enumerate((4, 15, 27)): c, d, g = bush(40 - i * 6, 22 - i * 2, s, LEAF, "#ff9a6a" if i == 1 else None); save(f"bush{i + 1}", c, normal_of(d, c, .5), g)
    save("fern1", fern(28, 18, 3)); save("fern2", fern(22, 14, 8)); c, g = mushrooms(6); save("mushroom1", c, None, g); c, g = mushrooms(9, "#c558d8"); save("mushroom2", c, None, g)
    a, an, ag = post(False); b, bn, bg = post(True); save("post", strip([a, b]), strip([an, bn]), strip([ag, bg]))
    c, d = pillar(80, 3); save("pillar", c, normal_of(d, c, .5)); c, d = pillar(44, 7, True); save("stump", c, normal_of(d, c, .5)); c, d = crate(); save("crate", c, normal_of(d, c)); c, d = platform(); save("lift", c, normal_of(d, c)); save("chain", chain())
    c = spark(); save("seed", c, None, c); c, d = statue(); save("statue", c, normal_of(d, c, .5)); c, g = window(); save("window", c, None, g)

if __name__ == "__main__": make()
