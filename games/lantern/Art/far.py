"""What lies far away: mountains, woods and halls in the haze. Every picture repeats sideways and is painted with its light already in it."""
from pixel import *
import things

def ridge(w, cell, seed, octaves=4): return noise(w, 4, cell, seed, octaves)[0]
def mix(a, b, t): return np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t

def mountains(w, h, seed, top, low, snow):
    """Peaks with a lit side and mist at their feet, the far ones first."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w]; peaks = sorted(((h * (.95 - n * .075) * (.85 + r.random() * .3), (n * .382 + r.random() * .08) % 1 * w) for n in range(9)), reverse=True); peaks = [(ph * h * .94 / peaks[0][0], px) for ph, px in peaks]
    for n, (ph, px) in enumerate(peaks):
        near = n / 8; slope = .62 + r.random() * .25; dx = np.abs(np.arange(w) - px); dx = np.minimum(dx, w - dx); jag = (noise(w, 4, 32, seed + n, 4)[0] - .5) * 18; line_y = h - (ph - dx * slope + jag * np.clip(dx / 20, .15, 1)); line_y = np.maximum(line_y, 1 + dx * slope * .6); m = y >= line_y[None]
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

def moon(size=88):
    """Full, with seas and a few craters, and darker towards one edge."""
    c, g = canvas(size, size), canvas(size, size); y, x = np.mgrid[0:size, 0:size]; mid = size / 2 - .5; big = size * .44; u, v = (x - mid) / big, (y - mid) / big; d = np.hypot(u, v); m = d < 1; tones = ramp("8b93b8 a9b0cc c4cadb dfe3e6 f4f3ea fffbee")
    n = noise(size, size, 32, 5, 4); t = 1.02 - d ** 4 * .30 - np.clip(u * .5 + v * .6, 0, 1) * .34 - np.clip((n - .52) * 6, 0, 1) * .26; r = rng(12)
    for _ in range(11):
        a, q, s = r.random() * 6.28, r.random() ** .6 * .8, .05 + r.random() ** 2 * .14; e = np.hypot(u - np.cos(a) * q, v - np.sin(a) * q) / s; t -= (e < 1) * .13; t += ((e > .8) & (e < 1.15) & (u * .6 + v * .8 > np.cos(a) * q * .6 + np.sin(a) * q * .8)) * .16
    t = np.clip(t + (bayer(size, size) - .5) * .10, 0, .99); c[m, :3] = shade(t, tones)[m]; c[m, 3] = 255; g[m] = c[m]; save("moon", c, None, g)

def bayer(w, h):
    """The old pattern that makes two tones out of one step."""
    b = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16; return np.tile(b, (h // 4 + 1, w // 4 + 1))[:h, :w]

def cumulus(w, h, seed, colors, sea=True, piles=26):
    """Clouds that grow in heaps, lit from the upper left. As a sea they close the picture below, otherwise they float on a flat foot."""
    c = canvas(w, h); r = rng(seed); y, x = np.mgrid[0:h, 0:w].astype(float); tones = ramp(colors); foot = h * (.66 if sea else .80); ragged = (noise(w, h, 8, seed + 1, 2) - .5) * 5
    for n in range(piles):
        front = n / max(1, piles - 1); px = (n * .382 + r.random() * .05) % 1 * w; tall = h * (.56 - front * .34 + r.random() * .10 if sea else .26 + r.random() * .34); wide = tall * (1.5 + r.random()) if sea else tall * (1.5 + r.random() * .8); base = foot + (front * h * .14 if sea else 0); soft = 2.2; z = np.zeros((h, w))
        for _ in range(int(9 + wide * .28)):
            u = r.random() * 2 - 1; top = tall * (1 - abs(u) ** 1.7) * (.80 + .2 * np.sin(u * 7 + n)); br = min(top * .62 + 3, (5 + r.random() * 9) * (h / 110)); by = base - max(0, top - br) * (.35 + .65 * r.random()); dx = (x - px - u * wide + w / 2) % w - w / 2
            z += np.exp(np.sqrt(np.maximum(0, br * br - dx * dx - (y - by) ** 2)) / soft) - 1
        z = np.log1p(z) * soft; there = z + ragged * (z < 7) > 2.2; there &= y < base + 1.5 if not sea else True; gx, gy = (np.roll(z, -1, 1) - np.roll(z, 1, 1)) / 2, (np.roll(z, -1, 0) - np.roll(z, 1, 0)) / 2; size = np.sqrt(gx * gx + gy * gy + 1)
        light = (gx * .50 + gy * .74 + .40) / size; t = .34 + light * .40 + (base - y) / h * (.42 if sea else .5) - front * (.10 if sea else 0); 
        if sea: under = y > base - 1 + ragged; there |= under; t = np.where(under, .22 - front * .1, t); t = np.maximum(t, 0)
        t = np.clip(t + (bayer(w, h) - .5) * .055, 0, .99); c[there, :3] = shade(t, tones)[there]; c[there, 3] = 255
    return c

def stars(w=320, h=192):
    c = canvas(w, h); r = rng(2)
    for _ in range(170): x, y = int(r.integers(0, w)), int(r.random() ** 1.5 * h); v = int(90 + r.random() ** 3 * 165); c[y, x] = (int(v * .85), int(v * .93), v, 255)
    save("stars", c, None, c)

def make():
    moon(); stars(); save("mountains", mountains(640, 128, 4, "#2f4672", "#6c8fb8", "#b8cde4")); save("clouds", cumulus(640, 96, 3, "26406e 34548a 4a6da2 668aba 8aaad0", False, 6))
    save("sea1", cumulus(640, 144, 21, "54407c 6c5494 8a6cac a98ac2 c8acd6 e6cfe6", piles=30)); save("sea2", cumulus(640, 160, 34, "2c2a5e 3d3a76 544f92 6e6aae 8f8cc8 b6b4e0", piles=22)); save("sea3", cumulus(640, 176, 47, "0c1030 151a42 212858 303a72 465490 6474ae", piles=17))
    save("woodfar", forest(640, 128, 6, "#24406a", "#5f86ae", 46, 62)); save("woodmid", forest(640, 160, 13, "#172b4a", "#42668e", 26, 104, .16)); save("woodnear", trunks(640, 224, 5, "#0d1930", "#294870")); save("leaves", leaves(480, 64, 3))
    save("hallfar", halls(640, 224, 3, "#0f2138", "#2b5a72", 8)); save("hallmid", halls(640, 256, 8, "#0a1526", "#1b3b50", 5))

if __name__ == "__main__": make()
