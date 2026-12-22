"""The Gloom: a moth as large as a house that eats light. Four frames of wings, one of screaming and one lying burnt."""
from pixel import *

W, H = 168, 128
DARK = ramp("06040d 0d0919 170f2b 251a45 3a2968 573f95 7f62c4 b093e6")
FUR = ramp("0a0712 171022 271b38 3d2b50 5a4270 80629a")

def wing(c, g, cx, cy, side, turn, reach, wide, seed, eye, light=0.0):
    """One wing. turn lifts it, reach is how far it goes, wide how many radians it spans."""
    y, x = np.mgrid[0:H, 0:W]; dx, dy = (x + .5 - cx) * side, cy - (y + .5); r = np.hypot(dx, dy); a = np.arctan2(dy, dx) - turn; u = a / wide; n = noise(W, H, 4, seed, 2, False); inside = np.abs(u) < 1
    edge = reach * (1 - .42 * np.clip(-u, 0, 1) ** 1.5 - .16 * np.clip(u, 0, 1) ** 3) * (.90 + .10 * np.abs(np.cos(a * 9.5))); m = inside & (r < edge + (n - .5) * 5) & (r > 3)
    rib = np.abs(np.sin(a * 9.5)) < .10 + 1.2 / np.maximum(r, 1); band = (np.sin(r * .42 - np.abs(u) * 2.2) > .72); t = .34 + light + (r / reach) * .10 + (n - .5) * .22 - rib * .16 + band * .13 - (r > edge - 3) * .16 + u * .10; c[m, :3] = shade(np.clip(t, 0, .99), DARK)[m]; c[m, 3] = 255
    if eye:
        ex, ey = cx + side * np.cos(turn + wide * .18) * reach * .62, cy - np.sin(turn + wide * .18) * reach * .62; d = np.hypot(x + .5 - ex, (y + .5 - ey) * 1.1)
        for far, color, glow in ((9, "#0d0919", None), (7.4, "#7a2b1e", None), (5.8, "#e8622e", "#e8622e"), (3.6, "#ffc45e", "#ffc45e"), (1.7, "#12060c", None)):
            k = m & (d < far); c[k] = rgb(color)
            if glow: g[k] = rgb(glow)
            elif far < 2: g[k] = 0

def body(c, g, cx, cy, wide=1.0, scream=False, shut=False):
    y, x = np.mgrid[0:H, 0:W]; n = noise(W, H, 4, 5, 2, False); dx, dy = (x + .5 - cx) / wide, y + .5 - cy
    tail = (np.abs(dx) < (10 - np.clip(dy, 0, 40) * .24) + (n - .5) * 4) & (dy > 0) & (dy < 36); t = .52 - np.abs(dx) / 22 + (n - .5) * .3 - ((dy % 6) < 1.6) * .20; c[tail, :3] = shade(np.clip(t, 0, .99), FUR)[tail]; c[tail, 3] = 255
    d = np.hypot(dx / 13, (dy + 2) / 11) + (n - .5) * .35; ruff = d < 1; t = .72 - d * .42 + (n - .5) * .5 - dy * .012; c[ruff, :3] = shade(np.clip(t, 0, .99), FUR)[ruff]; c[ruff, 3] = 255
    d = np.hypot(dx / 9.5, (dy + 15) / 8.5) + (n - .5) * .12; head = d < 1; t = .55 - d * .35 + (n - .5) * .3 - dx * .01; c[head, :3] = shade(np.clip(t, 0, .99), DARK[:6])[head]; c[head, 3] = 255
    for s in (-1, 1):
        px, py = cx + s * 4 * wide, cy - 22
        for k in range(17):                                                       # feathered feelers
            px += s * (1.5 - k * .05); py -= 1.0 - k * .07; xi, yi = int(px), int(py)
            for q in range(-1 - (k > 3) * 2, 2 + (k > 3) * 2):
                if 0 <= yi + q < H and 0 <= xi < W and (q == 0 or k % 3): c[yi + q, xi] = rgb("#573f95" if q == 0 else "#3a2968")
        for (ex, ey, r) in ((4.2, -15.5, 2.6), (7.2, -19.5, 1.2), (2.0, -20.5, 1.1)):
            e = np.hypot(x + .5 - cx - s * ex * wide, y + .5 - cy - ey) < (r if not shut else r * .55); col = rgb("#ffb04a" if not shut else "#5a3324"); c[e] = col
            if not shut: g[e] = col; core = np.hypot(x + .5 - cx - s * ex * wide, y + .5 - cy - ey) < r * .5; c[core] = g[core] = rgb("#fff3c8")
    if scream:
        m = (np.abs(dx) < 6 - np.abs(dy + 8) * .7) & (np.abs(dy + 8) < 5.5); teeth = m & ((np.abs(dy + 8) > 2.6) & (x % 3 != 0)); c[m] = rgb("#ff7a35"); g[m] = rgb("#ff7a35"); c[teeth] = rgb("#0d0919"); g[teeth] = 0
    else:
        for q in range(-3, 4): c[int(cy - 9 + abs(q) % 2), int(cx + q)] = rgb("#06040d")

def make():
    out, glows = [], []
    for f in range(6):
        c, g = canvas(W, H), canvas(W, H); cx, cy = W // 2, 72
        if f < 5:
            up = [.95, .45, -.10, .40, .70][f]; low = [-.10, -.50, -.95, -.55, -.35][f]
            for s in (-1, 1): wing(c, g, cx + s * 5, cy + 4, s, low - .28, 46, .48, 20 + s, False, -.06)
            for s in (-1, 1): wing(c, g, cx + s * 6, cy - 6, s, up * .72, 76, .52, 30 + s, True)
            body(c, g, cx, cy, 1, f == 4)
        else:
            for s in (-1, 1): wing(c, g, cx + s * 5, H - 14, s, -.02, 58, .20, 40 + s, False, -.08); wing(c, g, cx + s * 6, H - 20, s, .10, 72, .22, 50 + s, True, -.04)
            body(c, g, cx, H - 34, 1.1, False, True)
        out.append(c); glows.append(g)
    c, g = np.concatenate(out, 1), np.concatenate(glows, 1); save("gloom", c, None, g)

if __name__ == "__main__": make()
