"""Places of light, signs of the interface and letters."""
from pixel import *
import things
from things import RUST, STONE, box_of, normal_of, put

def flame(w, h, f, count=6, seed=3):
    """A flame of a few pixels that licks upwards and comes around after count frames."""
    y, x = np.mgrid[0:h, 0:w]; k = f / count; n = noise(w * 2, h * 4, 4, seed, 2); roll = n[(y + int(k * h * 4)) % (h * 4), x % (w * 2)]; up = 1 - y / h; half = w * .46 * np.sqrt(np.clip(1 - up, 0, 1)) * (1 - up * .25) * np.clip((1 - up) * 1.6 + .35, 0, 1) * 1.15
    d = np.abs(x + .5 - w / 2 + np.sin(up * 5 + k * 2 * np.pi) * up * w * .10) / np.maximum(half, .3) + (roll - .5) * (.4 + up * 1.1) + np.clip(up - .75, 0, 1) * 2; c = canvas(w, h)
    for limit, color in ((1.0, "#c8401c"), (.78, "#f07a24"), (.55, "#ffb83f"), (.32, "#fff0b0")): put(c, d < limit, rgb(color)[:3])
    return c

def brazier():
    """An iron bowl on three legs: cold, then six frames of fire."""
    out, glow, norm = [], [], []
    for f in range(7):
        w, h = 32, 48; c, g, d = canvas(w, h), canvas(w, h), np.zeros((h, w))
        for a, b in ((9, 3), (22, 28), (15.5, 15.5)): line(c, a, 34, b, 47, "#3a2630", 2); line(c, a, 34, b, 47, "#5c3a3a", 1)
        for y in range(27, 36):
            half = 12 - (y - 27) ** 1.5 * .32
            for x in range(int(16 - half), int(16 + half)): u = (x + .5 - 16) / half; t = .62 - abs(u + .3) * .4 + (y == 27) * .25; c[y, x, :3] = shade(np.array(np.clip(t, 0, .99)), RUST); c[y, x, 3] = 255; d[y, x] = np.sqrt(max(0, 1 - u * u)) * 6
        for x in range(6, 26, 3): c[26, x:x + 2] = rgb("#26222f" if f == 0 else "#7a2b1e")
        if f: fl = flame(20, 27, f - 1); paste(c, fl, 6, 0); paste(g, fl, 6, 0)
        out.append(c); glow.append(g); norm.append(normal_of(d, c))
    save("brazier", strip(out), strip(norm), strip(glow))

def great_lamp():
    """The lamp of the tower: a cage of brass as high as three keepers. Dark and burning."""
    out, glow, norm = [], [], []
    for f in range(7):
        w, h = 80, 112; c, g, d = canvas(w, h), canvas(w, h), np.zeros((h, w)); box_of(c, d, 8, 100, 72, 112, STONE, .45, 3, 2); box_of(c, d, 14, 92, 66, 100, STONE, .55, 3, 6); box_of(c, d, 18, 84, 62, 92, RUST, .42, 4, 3); box_of(c, d, 14, 80, 66, 84, RUST, .6, 5, 4)
        y, x = np.mgrid[0:h, 0:w]; glass = (np.abs(x + .5 - 40) < 21 + np.sin((y - 22) / 58 * np.pi) * 5) & (y >= 22) & (y < 80)
        if f: k = np.clip(1.3 - np.hypot((x - 40) / 26, (y - 54) / 34), 0, 1)[..., None]; col = np.array([232, 110, 40]) * (1 - k) + np.array([255, 226, 150]) * k; col = np.floor(col / 18) * 18; put(c, glass, np.clip(col, 0, 255)[glass]); g[glass] = c[glass]; g[glass, :3] = (g[glass, :3] * .75).astype(np.uint8); fl = flame(34, 50, f - 1, 6, 9); paste(c, fl, 23, 29); paste(g, fl, 23, 29)
        else: t = .30 + (x - y * .4) % 23 / 60; put(c, glass, shade(np.clip(t, 0, .5), ramp("141826 1d2334 2a3148 3a4566"))[glass])
        for u in (-1, -.52, 0, .52, 1):                                             # brass ribs
            for yy in range(20, 82): xx = int(40 + u * (21 + np.sin((yy - 22) / 58 * np.pi) * 5)); c[yy, xx - 1:xx + 1] = [rgb("#5c3a3a"), rgb("#b07a4a")]; g[yy, xx - 1:xx + 1] = 0
        box_of(c, d, 14, 47, 66, 50, RUST, .5, 6, 8); g[47:50, 14:66] = 0; box_of(c, d, 14, 18, 66, 22, RUST, .6, 5, 4)
        for yy in range(4, 18):
            half = 8 + (yy - 4) * 1.4
            for xx in range(int(40 - half), int(40 + half)): u = (xx + .5 - 40) / half; c[yy, xx, :3] = shade(np.array(np.clip(.6 - abs(u + .3) * .45 + (yy == 4) * .2, 0, .99)), RUST); c[yy, xx, 3] = 255; d[yy, xx] = np.sqrt(max(0, 1 - u * u)) * 8
        box_of(c, d, 37, 0, 43, 4, RUST, .7, 6, 1); out.append(c); glow.append(g); norm.append(normal_of(d, c, .5))
    save("greatlamp", strip(out), strip(norm), strip(glow))

def shrine():
    """A stone with a sign that holds a gift: closed, then open."""
    out, glow, norm = [], [], []
    for f in range(2):
        w, h = 40, 56; c, g, d = canvas(w, h), canvas(w, h), np.zeros((h, w)); box_of(c, d, 4, 50, 36, 56, STONE, .45, 2, 2); box_of(c, d, 8, 45, 32, 50, STONE, .55, 3, 4)
        y, x = np.mgrid[0:h, 0:w]; arch = (np.abs(x + .5 - 20) < 11) & (y > 14) & (y < 45) | (np.hypot(x + .5 - 20, y + .5 - 15) < 11); n = noise(w, h, 4, 8, 2, False); put(c, arch, shade(np.clip(.52 + (n - .5) * .4 - (x - 20) * .012, 0, .99), STONE)[arch]); d[arch] = (3 + n * 1.5)[arch]
        hole = np.hypot(x + .5 - 20, (y + .5 - 24) * .9) < 7.5; put(c, hole, rgb("#141826")[:3]); d[hole] = 0; ring = hole & (np.hypot(x + .5 - 20, (y + .5 - 24) * .9) > 6.3); put(c, ring, rgb("#d8a860")[:3])
        color = "#7df5e0" if f == 0 else "#33505c"
        for a in range(6): q = a * np.pi / 3; line(c, 20 + np.cos(q) * 2, 24 + np.sin(q) * 2, 20 + np.cos(q) * 5, 24 + np.sin(q) * 5, color); f == 0 and line(g, 20 + np.cos(q) * 2, 24 + np.sin(q) * 2, 20 + np.cos(q) * 5, 24 + np.sin(q) * 5, color)
        for k in range(3): c[36 + k * 2, 14 + k:26 - k] = rgb(color if f == 0 else "#343b4d"); g[36 + k * 2, 14 + k:26 - k] = rgb(color) if f == 0 else 0
        out.append(c); glow.append(g); norm.append(normal_of(d, c, .5))
    save("shrine", strip(out), strip(norm), strip(glow))

def crystals():
    r = rng(12); w, h = 32, 32; c, g = canvas(w, h), canvas(w, h); col = ramp("123048 1c5a78 2f94a8 5fd0d0 b8fff0")
    for x, tall, lean, half in ((9, 17, -.35, 3), (22, 20, .30, 3.4), (15, 28, .02, 4.2), (27, 10, .55, 2.2), (4, 9, -.6, 2)):
        for q in range(tall):
            wide = half * min(1, (tall - q) / 6); mid = x + lean * q
            for px in range(int(np.floor(mid - wide)), int(np.ceil(mid + wide))):
                if 0 <= px < w: u = (px + .5 - mid) / max(wide, .5); t = .35 + (u < -.1) * .25 + q / tall * .30; c[h - 1 - q, px] = (*shade(np.array(min(t, .99)), col).astype(int), 255); g[h - 1 - q, px] = (*(shade(np.array(min(t, .99)), col) * (.25 + .5 * q / tall)).astype(int), 255)
    save("crystal", c, None, g)

def small():
    """Spring caps, planks that break, a sign, a gate and an arch."""
    out, gl = [], []
    for f in range(3):
        c, g = canvas(32, 24), canvas(32, 24); low = [0, 5, -3][f]; top = 7 + low; cap = ramp("5a1f5e 8d3c94 c558d8 f090e8 ffd6f6")
        for y in range(top + 6, 24): half = 4 + (y - top) * .1; c[y, int(16 - half):int(16 + half)] = rgb("#b8a8c8" if y % 3 else "#9484a8")
        for y in range(top, top + 8 - low // 2):
            v = (y - top + .5) / (8 - low // 2); half = 14.5 * np.sqrt(1 - (1 - v) ** 2)
            for x in range(int(16 - half), int(16 + half)): u = (x - 16) / 15; c[y, x, :3] = shade(np.array(np.clip(.85 - v * .5 - abs(u + .2) * .3, 0, .99)), cap); c[y, x, 3] = 255; g[y, x] = (*(shade(np.array(np.clip(.8 - v * .5, 0, .99)), cap) * .35).astype(int), 255)
        for x, y in ((9, 3), (18, 2), (24, 4), (14, 5)): c[top + y, x:x + 3] = g[top + y, x:x + 3] = rgb("#ffe6ff")
        out.append(c); gl.append(g)
    save("spring", strip(out), None, strip(gl))
    wood = ramp("1d1520 33222a 4e3431 6f4c3b 93694a b98c5e"); out = []
    for f in range(3):
        c, d = canvas(32, 12), np.zeros((12, 32)); box_of(c, d, 0, 0, 32, 6, wood, .5 - f * .06, 2, 3)
        for x in (7, 15, 23): c[1:5, x] = rgb("#1d1520")
        for k in range(f * 9): r = rng(k + 5); x, y = int(r.integers(0, 32)), int(r.integers(0, 6)); c[y, x] = 0
        out.append(c)
    save("oldplank", strip(out))
    c, d = canvas(24, 28), np.zeros((28, 24)); box_of(c, d, 10, 12, 14, 28, wood, .4, 2, 2); box_of(c, d, 1, 2, 23, 14, wood, .6, 3, 5)
    for y in (5, 8, 11): c[y, 4:20 - y % 3 * 3] = rgb("#33222a")
    save("sign", c, normal_of(d, c)); c, d = canvas(16, 64), np.zeros((64, 16))
    for x in (1, 6, 11): box_of(c, d, x, 2, x + 3, 64, RUST[:5], .5, 3, x + 1)
    for y in (0, 20, 42, 60): box_of(c, d, 0, y, 16, y + 4, RUST[:6], .55, 4, y + 2)
    save("gate", c, normal_of(d, c)); w, h = 96, 96; c, d = canvas(w, h), np.zeros((h, w)); y, x = np.mgrid[0:h, 0:w]; r = np.where(y < 48, np.hypot(x + .5 - 48, y + .5 - 48), np.abs(x + .5 - 48)); n = noise(w, h, 4, 9, 2, False); m = (r < 47) & (r > 34); a = np.arctan2(48 - y, x - 48); joint = np.where(y < 48, np.abs(np.sin(a * 7)) < .10, y % 12 == 0); chip = (n > .80) & (r > 44)
    m &= ~chip; t = .50 + (n - .5) * .4 - joint * .25 + (r > 44.5) * .12 - (r < 35.5) * .15; put(c, m, shade(np.clip(t, 0, .99), STONE)[m]); d[m] = (3 - joint * 2 + n)[m]; save("arch", c, normal_of(d, c, .5))

def hud():
    """Flames for life, burning and out, a seed and the two gifts."""
    out = []
    for f in range(4): c = canvas(12, 14); paste(c, flame(12, 14, f, 4, 5), 0, 0); out.append(c)
    c = canvas(12, 14); y, x = np.mgrid[0:14, 0:12]; put(c, np.hypot(x - 5.5, (y - 9) * .9) < 3.6, rgb("#2a2436")[:3]); put(c, np.hypot(x - 5.5, (y - 9) * .9) < 2.3, rgb("#3d3450")[:3]); out.append(c); s = things.spark()[:, :12]; c = canvas(12, 14); paste(c, s, 0, 1); out.append(c); save("signs", strip(out))

GLYPHS = {
"A": "01110 10001 10001 11111 10001 10001 10001", "B": "11110 10001 10001 11110 10001 10001 11110", "C": "01110 10001 10000 10000 10000 10001 01110", "D": "11110 10001 10001 10001 10001 10001 11110", "E": "11111 10000 10000 11110 10000 10000 11111", "F": "11111 10000 10000 11110 10000 10000 10000",
"G": "01110 10001 10000 10111 10001 10001 01110", "H": "10001 10001 10001 11111 10001 10001 10001", "I": "111 010 010 010 010 010 111", "J": "00111 00010 00010 00010 00010 10010 01100", "K": "10001 10010 10100 11000 10100 10010 10001", "L": "10000 10000 10000 10000 10000 10000 11111",
"M": "10001 11011 10101 10101 10001 10001 10001", "N": "10001 11001 10101 10011 10001 10001 10001", "O": "01110 10001 10001 10001 10001 10001 01110", "P": "11110 10001 10001 11110 10000 10000 10000", "Q": "01110 10001 10001 10001 10101 10010 01101", "R": "11110 10001 10001 11110 10100 10010 10001",
"S": "01111 10000 10000 01110 00001 00001 11110", "T": "11111 00100 00100 00100 00100 00100 00100", "U": "10001 10001 10001 10001 10001 10001 01110", "V": "10001 10001 10001 10001 10001 01010 00100", "W": "10001 10001 10001 10101 10101 11011 10001", "X": "10001 10001 01010 00100 01010 10001 10001",
"Y": "10001 10001 01010 00100 00100 00100 00100", "Z": "11111 00001 00010 00100 01000 10000 11111", "0": "01110 10001 10011 10101 11001 10001 01110", "1": "010 110 010 010 010 010 111", "2": "01110 10001 00001 00110 01000 10000 11111", "3": "11110 00001 00001 01110 00001 00001 11110",
"4": "00010 00110 01010 10010 11111 00010 00010", "5": "11111 10000 11110 00001 00001 10001 01110", "6": "01110 10000 10000 11110 10001 10001 01110", "7": "11111 00001 00010 00100 01000 01000 01000", "8": "01110 10001 10001 01110 10001 10001 01110", "9": "01110 10001 10001 01111 00001 00001 01110",
".": "0 0 0 0 0 0 1", ",": "00 00 00 00 00 01 10", "!": "1 1 1 1 1 0 1", "?": "01110 10001 00001 00110 00100 00000 00100", "'": "1 1 0 0 0 0 0", "-": "000 000 000 111 000 000 000", ":": "0 0 1 0 0 1 0", "/": "00001 00001 00010 00100 01000 10000 10000", "+": "000 000 010 111 010 000 000"}

def letters():
    """The letters in one row, each five wide, and how wide they really are as a .txt beside it."""
    c = canvas(len(GLYPHS) * 6, 8); wide = ""
    for i, (k, rows) in enumerate(GLYPHS.items()):
        rows = rows.split(); wide += k + str(len(rows[0]))
        for y, r in enumerate(rows):
            for x, v in enumerate(r):
                if v == "1": c[y, i * 6 + x] = (255, 255, 255, 255)
    save("letters", c); open(os.path.join(OUT, "letters.txt"), "w").write(wide)

LOGO = {"L": "1110000 0110000 0110000 0110000 0110000 0110000 0110000 0110001 0110011 1111111", "A": "0001000 0011000 0011100 0010100 0110110 0100110 0111110 1100011 1000011 1100111", "N": "1100011 0110010 0111010 0111010 0101110 0101110 0100110 0100110 0100010 1110001",
        "T": "1111111 1011101 1001100 0001100 0001100 0001100 0001100 0001100 0001100 0011110", "E": "1111111 0110001 0110000 0110100 0111100 0110100 0110000 0110001 0110011 1111111", "R": "1111100 0110110 0110011 0110011 0110110 0111100 0110110 0110110 0110011 1110011"}
def logo():
    """The title in large letters of brass that are lit from the middle, where a small lantern hangs."""
    k = 3; word = "LANTERN"; w = len(word) * 8 * k + 8; h = 10 * k + 26; m = np.zeros((h, w), bool); x0 = 4
    for ch in word:
        for y, r in enumerate(LOGO[ch].split()):
            for x, v in enumerate(r):
                if v == "1": m[14 + y * k:14 + y * k + k, x0 + x * k:x0 + x * k + k] = True
        x0 += 8 * k
    # Round the corners so that three pixels wide does not look like blocks
    p = np.pad(m, 1); near = sum(np.roll(np.roll(p, a, 0), b, 1).astype(int) for a in (-1, 0, 1) for b in (-1, 0, 1))[1:-1, 1:-1]; m = (m & (near > 4)) | (~m & (near > 5)); c, g = canvas(w, h), canvas(w, h); y, x = np.mgrid[0:h, 0:w]; brass = ramp("5c2a24 8c4426 c4702c eda23e ffd27a fff2c4"); n = noise(w, h, 4, 3, 2, False)
    far = np.hypot((x - w / 2) / (w * .5), (y - h / 2) / (h * .9)); above = np.roll(m, 1, 0); t = np.clip(1.02 - far * .72 - (y - 14) / (10 * k) * .22 + (n - .5) * .22 + (m & ~above) * .2, 0, .99); put(c, m, shade(t, brass)[m]); shadow = np.roll(np.roll(m, 1, 0), 1, 1) & ~m; c2 = outline(c, "#1a0d1c", True); paste(c, c2, 0, 0); s = np.roll(c[..., 3] > 0, 2, 0) & (c[..., 3] == 0); c[s] = rgb("#1a0d1ccc"); g[m] = (np.concatenate([shade(np.clip(t - .1, 0, .99), brass) * .55, np.full((h, w, 1), 255)], 2).astype(np.uint8))[m]; save("logo", c, None, g)

def make(): brazier(); great_lamp(); shrine(); crystals(); small(); hud(); letters(); logo()
if __name__ == "__main__": make()
