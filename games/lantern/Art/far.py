"""What lies far away: mountains, woods and halls in the haze. Every picture repeats sideways and is painted with its light already in it."""
from pixel import *
import things

def ridge(w, cell, seed, octaves=4): return noise(w, 4, cell, seed, octaves)[0]
def mix(a, b, t): return np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t

def mountains(w, h, seed, top, low, snow):
    """Peaks with a lit side and mist at their feet, the far ones first."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w]; peaks = sorted(((h * (.95 - n * .075) * (.85 + r.random() * .3), (n * .382 + r.random() * .08) % 1 * w) for n in range(9)), reverse=True)
    for n, (ph, px) in enumerate(peaks):
        near = n / 8; slope = .62 + r.random() * .25; dx = np.abs(np.arange(w) - px); dx = np.minimum(dx, w - dx); jag = (noise(w, 4, 32, seed + n, 4)[0] - .5) * 18; line_y = h - (ph - dx * slope + jag * np.clip(dx / 20, .15, 1)); m = y >= line_y[None]
        rel = (np.arange(w) - px + w / 2) % w - w / 2; folds = (noise(w, h, 16, seed + 40 + n, 3) - .5) * 30; lit = rel[None] + folds + (y - (h - ph)) * .10 < 0; gully = np.abs(noise(w, h, 32, seed + 60 + n, 3) - .5) < .035
        t = np.clip((y - line_y[None]) / h * 1.1 + (1 - near) * .25 + np.clip(y / h - .5, 0, 1) * .9, 0, 1); t = np.floor(t * 8 + (noise(w, h, 4, seed + 9) - .5) * .8) / 8; col = mix(np.array(rgb(top)[:3])[None, None], np.array(rgb(low)[:3])[None, None], np.clip(t, 0, 1)[..., None]) * np.where(lit[..., None], 1.12, .90); col[gully] *= .93
        cap = lit & (y - line_y[None] < 4 + noise(w, h, 16, seed + 3 + n, 3) * 26 - (line_y[None] - h * .12) * .30); col[cap] = mix(col[cap], rgb(snow)[:3], .5); c[m, :3] = np.clip(col, 0, 255)[m]; c[m, 3] = 255
    return c

def forest(w, h, seed, dark, low, count, tall, ground=.18, lift=0):
    """A row of trees as a silhouette, lighter towards its foot where the mist lies."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w]; shape = np.zeros((h, w), bool); hill = h * (1 - ground) - ridge(w, 64, seed, 3) * h * .10; shape |= y >= hill[None]
    for n in range(count):
        px = int((n + r.random() * .8) / count * w); size = tall * (.65 + r.random() * .5); base = hill[px % w] + 3
        if r.random() < .72:
            for k in range(int(size)):
                u = k / size; row = int(base - size + k); half = (u ** .9) * size * .19 * (.72 + .28 * ((k * 7 // 9) % 4) / 1.6); a, b = int(px - half - r.random()), int(px + half + 1 + r.random())
                if 0 <= row < h: shape[row, np.arange(a, b) % w] = True
        else:
            trunk = max(1, size * .035)
            for k in range(int(size * .7)): row = int(base - k); 0 <= row < h and shape.__setitem__((row, np.arange(int(px - trunk), int(px + trunk) + 1) % w), True)
            for _ in range(9):
                bx, by, br = px + (r.random() - .5) * size * .42, base - size * (.62 + r.random() * .32), size * (.09 + r.random() * .08); dx = np.abs(x - bx % w); dx = np.minimum(dx, w - dx); shape |= np.hypot(dx, (y - by) * 1.2) + (noise(w, h, 4, seed + 5) - .5) * 6 < br
    t = np.clip((y - h * .30) / (h * .7), 0, 1) ** 1.3; t = np.floor(t * 8 + (noise(w, h, 8, seed + 2, 2) - .5) * 1.2) / 8; col = mix(np.array(rgb(dark)[:3])[None, None], np.array(rgb(low)[:3])[None, None], np.clip(t, 0, 1)[..., None]); above = np.roll(shape, 1, 0); above[0] = False; rim = shape & ~above; col[rim] *= 1.18; c[shape, :3] = np.clip(col, 0, 255)[shape]; c[shape, 3] = 255; return c

def trunks(w, h, seed, dark, low):
    """Big trunks close by whose tops leave the picture, with branches and hanging leaves."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w]; shape = np.zeros((h, w), bool)
    for n in range(6):
        px = (n + .2 + r.random() * .6) / 6 * w; half = 4 + r.random() * 5; lean = (r.random() - .5) * .10; wob = (noise(h, 4, 32, seed + n, 2)[0] - .5) * 5
        for row in range(h):
            w2 = half * (1 + .9 * max(0, (row - h * .82) / (h * .18)) ** 2 + .25 * max(0, .2 - row / h)); mid = px + lean * (h - row) + wob[row]; shape[row, np.arange(int(mid - w2), int(mid + w2) + 1) % w] = True
        for _ in range(3):
            by = h * (.1 + r.random() * .5); s = r.choice([-1, 1]); bx = px + lean * (h - by); l = 18 + r.random() * 30; a = .35 + r.random() * .4
            for k in range(int(l)): qx, qy = bx + s * k, by - k * a + (k / l) ** 2 * 7; t = max(1, 3.4 * (1 - k / l)); shape[np.clip(np.arange(int(qy), int(qy + t) + 1), 0, h - 1), int(qx) % w] = True
    canopy = (y < 16 + ridge(w, 32, seed + 8, 3) * 34 + (noise(w, h, 4, seed + 4) - .5) * 9); shape |= canopy; floor_ = y > h - 10 - ridge(w, 32, seed + 9, 3) * 16 - (noise(w, 4, 4, seed + 11)[0] > .6)[None] * 4; shape |= floor_
    t = np.clip((y - h * .2) / (h * .8), 0, 1) ** 1.6; t = np.floor(t * 7 + (noise(w, h, 8, seed + 2, 2) - .5) * 1.3) / 7; col = mix(np.array(rgb(dark)[:3])[None, None], np.array(rgb(low)[:3])[None, None], np.clip(t, 0, 1)[..., None]); left = np.roll(shape, 1, 1); rim = shape & ~left; col[rim] *= 1.25; c[shape, :3] = np.clip(col, 0, 255)[shape]; c[shape, 3] = 255; return c

def halls(w, h, seed, dark, low, count=5):
    """Vaults that go on into the dark: pillars, round arches and stalactites."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w]; bay = w / count; u = (x + .5) % bay; half = bay * .13; arch = np.hypot((u - bay / 2) / (bay / 2 - half), np.minimum(0, y - h * .42) / (h * .30)); wall = (u < half) | (u > bay - half) | ((y < h * .42) & (arch > 1)) | (y > h * .93)
    cap = ((np.abs(y - h * .42) < 3) & ((u < half + 3) | (u > bay - half - 3))); wall |= cap; joints = ((y % 12 == 0) | ((x + (y // 12 % 2) * 9) % 18 == 0)); n = noise(w, h, 16, seed, 3); t = np.clip((y - h * .1) / (h * .9), 0, 1) ** 1.4 + (n - .5) * .22; t = np.floor(np.clip(t, 0, 1) * 7) / 7
    col = mix(np.array(rgb(dark)[:3])[None, None], np.array(rgb(low)[:3])[None, None], t[..., None]); col = np.where((joints & (n > .42))[..., None], col * .86, col); edge = wall & ~np.roll(wall, 1, 1); col[edge] *= 1.2; c[wall, :3] = np.clip(col, 0, 255)[wall]; c[wall, 3] = 255; return c

def leaves(w, h, seed, color="#0a0f1c"):
    """Dark leaves right before the eye, from above."""
    c = canvas(w, h); r = rng(seed)
    for n in range(26):
        x, y0 = r.random() * w, -4; l = 14 + r.random() * h * .75; a = (r.random() - .5) * .5
        for k in range(int(l)):
            x += np.sin(a); a += (r.random() - .5) * .12; q = int(x) % w; yy = int(y0 + k)
            if 0 <= yy < h: c[yy, q] = rgb(color)
            if k % 4 == 0 and k > 5:
                for s in (-1, 1):
                    for m in range(int(6 * (1 - k / l) + 3)):
                        for t in range(1 + (m < 4)): py, px = yy + m // 2 + t, int(x + s * m) % w; 0 <= py < h and c.__setitem__((py, px), rgb(color))
    return c

def moon():
    c, g = canvas(48, 48), canvas(48, 48); y, x = np.mgrid[0:48, 0:48]; d = np.hypot(x - 23.5, y - 23.5); m = d < 21; n = noise(48, 48, 16, 5, 3); t = .86 - np.clip((x - y) / 90 + .1, 0, 1) * .5 - (n > .58) * .14 - (n > .66) * .08; col = shade(np.clip(t, 0, .99), ramp("8ea3c8 a9bcd8 c4d3e6 dfe8f2 f6f8f4")); c[m, :3] = col[m]; c[m, 3] = 255; g[m] = c[m]; save("moon", c, None, g)

def stars(w=320, h=192):
    c = canvas(w, h); r = rng(2)
    for _ in range(170): x, y = int(r.integers(0, w)), int(r.random() ** 1.5 * h); v = int(90 + r.random() ** 3 * 165); c[y, x] = (int(v * .85), int(v * .93), v, 255)
    save("stars", c, None, c)

def clouds(w, h, seed, color, low):
    c = canvas(w, h); y, x = np.mgrid[0:h, 0:w]; n = noise(w, h, 64, seed, 5); d = n - .47 - np.abs(y / h - .55) * .55; m = d > 0; t = np.clip(d * 7 + (1 - y / h) * .4, 0, 1); t = np.floor(t * 5) / 5; col = mix(np.array(rgb(low)[:3])[None, None], np.array(rgb(color)[:3])[None, None], t[..., None]); c[m, :3] = col[m]; c[m, 3] = 255; return c

def make():
    moon(); stars(); save("mountains", mountains(640, 128, 4, "#2f4672", "#6c8fb8", "#b8cde4")); save("clouds", clouds(640, 96, 3, "#5a78a8", "#3d5688"))
    save("woodfar", forest(640, 128, 6, "#24406a", "#5f86ae", 46, 62)); save("woodmid", forest(640, 160, 13, "#172b4a", "#42668e", 26, 104, .16)); save("woodnear", trunks(640, 224, 5, "#0d1930", "#294870")); save("leaves", leaves(480, 64, 3))
    save("hallfar", halls(640, 224, 3, "#0f2138", "#2b5a72", 8)); save("hallmid", halls(640, 256, 8, "#0a1526", "#1b3b50", 5))

if __name__ == "__main__": make()
