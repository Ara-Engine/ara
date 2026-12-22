"""Tools for making pixel art with code: canvases, colour ramps, noise that repeats, relief, and a writer for .aseprite files."""
import os, struct, zlib
import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets")

def rgb(c):
    c = c.lstrip("#"); return tuple(int(c[i:i + 2], 16) for i in range(0, len(c), 2)) + ((255,) if len(c) == 6 else ())
def ramp(text): return np.array([rgb(c)[:3] for c in text.split()], float)
def canvas(w, h): return np.zeros((h, w, 4), np.uint8)
def rng(seed): return np.random.default_rng(seed)

def noise(w, h, cell, seed, octaves=1, wrap=True):
    """Smooth noise from 0 to 1 that repeats at the edges when the size is a multiple of cell."""
    out = np.zeros((h, w)); total = 0; amp = 1.0
    for o in range(octaves):
        c = max(1, cell >> o); gw, gh = max(1, w // c), max(1, h // c); g = rng(seed + o * 101).random((gh + (0 if wrap else 2), gw + (0 if wrap else 2)))
        y, x = np.mgrid[0:h, 0:w]; fx, fy = (x + .5) / c, (y + .5) / c; ix, iy = fx.astype(int), fy.astype(int); tx, ty = fx - ix, fy - iy; tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty)
        at = lambda a, b: g[(iy + b) % g.shape[0], (ix + a) % g.shape[1]]
        out += amp * ((at(0, 0) * (1 - tx) + at(1, 0) * tx) * (1 - ty) + (at(0, 1) * (1 - tx) + at(1, 1) * tx) * ty); total += amp; amp *= .5
    return out / total

def cells(w, h, size, seed, squash=1.0, jitter=.8):
    """Stones: for every pixel which stone it is in and how far it is from the crack, repeating at the edges."""
    r = rng(seed); nx, ny = round(w / size), round(h / (size * squash)); sx, sy = w / nx, h / ny; pts = []
    for j in range(ny):
        for i in range(nx): pts.append(((i + .5 + (j % 2) * .5 + (r.random() - .5) * jitter) * sx, (j + .5 + (r.random() - .5) * jitter) * sy))
    pts = np.array(pts); y, x = np.mgrid[0:h, 0:w]; d = []
    for px, py in pts:
        dx = np.abs(x + .5 - px % w); dx = np.minimum(dx, w - dx); dy = np.abs(y + .5 - py % h); dy = np.minimum(dy, h - dy); d.append(np.hypot(dx, dy / squash))
    d = np.array(d); order = np.argsort(d, 0); first = np.take_along_axis(d, order[:1], 0)[0]; second = np.take_along_axis(d, order[1:2], 0)[0]
    return order[0], (second - first)

def shade(value, colors):
    """0 to 1 into the colours of a ramp, in clear steps."""
    i = np.clip((np.asarray(value) * len(colors)).astype(int), 0, len(colors) - 1); return colors[i]

def relief(height, strength=1.0):
    """Normals from a height in pixels. Green points up."""
    p = np.pad(height, 1, mode="edge"); dx = (p[1:-1, 2:] - p[1:-1, :-2]) / 2 * strength; dy = (p[2:, 1:-1] - p[:-2, 1:-1]) / 2 * strength
    n = np.dstack([-dx, dy, np.ones_like(dx)]); n /= np.linalg.norm(n, axis=2, keepdims=True); out = np.full(height.shape + (4,), 255, np.uint8); out[..., :3] = np.round((n * .5 + .5) * 255); return out

def paste(dst, src, x, y, flip=False, over=True):
    """Lay one canvas on another where it has colour."""
    if flip: src = src[:, ::-1]
    h, w = src.shape[:2]; x0, y0, x1, y1 = max(0, x), max(0, y), min(dst.shape[1], x + w), min(dst.shape[0], y + h)
    if x1 <= x0 or y1 <= y0: return dst
    s = src[y0 - y:y1 - y, x0 - x:x1 - x]; d = dst[y0:y1, x0:x1]; m = s[..., 3] > 0; m = m if over else m & (d[..., 3] == 0); d[m] = s[m]; return dst

def draw(text, colors):
    """A picture from signs: every sign is a pixel, a point or a space is empty."""
    rows = [r for r in text.strip("\n").split("\n")]; w = max(len(r) for r in rows); c = canvas(w, len(rows))
    for y, r in enumerate(rows):
        for x, s in enumerate(r):
            if s in colors: v = rgb(colors[s]); c[y, x] = v
    return c

def outline(c, color, diagonal=False):
    """A line of one pixel around everything."""
    a = np.pad(c[..., 3] > 0, 1); n = a[:-2, 1:-1] | a[2:, 1:-1] | a[1:-1, :-2] | a[1:-1, 2:]
    if diagonal: n |= a[:-2, :-2] | a[2:, 2:] | a[2:, :-2] | a[:-2, 2:]
    o = c.copy(); o[n & ~a[1:-1, 1:-1]] = rgb(color); return o

def line(c, x0, y0, x1, y1, color, width=1):
    n = int(max(abs(x1 - x0), abs(y1 - y0)) * 2) + 1
    for i in range(n + 1):
        x, y = x0 + (x1 - x0) * i / n, y0 + (y1 - y0) * i / n
        for j in range(int(np.ceil(width))):
            for k in range(int(np.ceil(width))):
                px, py = int(np.floor(x - width / 2 + .5 + k)), int(np.floor(y - width / 2 + .5 + j))
                if 0 <= px < c.shape[1] and 0 <= py < c.shape[0]: c[py, px] = rgb(color)

def save(name, c, normal=None, glow=None):
    os.makedirs(OUT, exist_ok=True); path = os.path.join(OUT, name + ".png"); Image.fromarray(np.asarray(c, np.uint8)).save(path, optimize=True)
    if normal is not None: Image.fromarray(normal).save(os.path.join(OUT, name + "_n.png"), optimize=True)
    if glow is not None: Image.fromarray(glow).save(os.path.join(OUT, name + "_e.png"), optimize=True)

def strip(frames):
    """Frames side by side."""
    return np.concatenate(frames, axis=1)

def aseprite(name, layers, seconds, tags, notes=None, pivot=None, spots=None):
    """Write an .aseprite file. layers: {name: [canvas per frame or None]}, tags: [(name, first, last, loops)], notes: {frame: event}, spots: {slice: [(x, y) per frame]}."""
    names = list(layers); count = len(layers[names[0]]); h, w = next(c for l in layers.values() for c in l if c is not None).shape[:2]; notes = notes or {}
    text = lambda s: struct.pack("<H", len(s.encode())) + s.encode(); chunk = lambda kind, data: struct.pack("<IH", len(data) + 6, kind) + data; frames = []
    for f in range(count):
        chunks = []
        if f == 0:
            for n in names: chunks.append(chunk(0x2004, struct.pack("<HHHHHHB3x", 1, 0, 0, 0, 0, 0, 255) + text(n)))
            t = struct.pack("<H8x", len(tags))
            for n, a, b, loops in tags: t += struct.pack("<HHBH6x3xx", a, b, 0, 0 if loops else 1) + text(n)
            chunks.append(chunk(0x2018, t))
            if pivot: chunks.append(chunk(0x2022, struct.pack("<III", 1, 2, 0) + text("pivot") + struct.pack("<IiiIIii", 0, 0, 0, w, h, pivot[0], pivot[1])))
            for n, all in (spots or {}).items(): chunks.append(chunk(0x2022, struct.pack("<III", count, 0, 0) + text(n) + b"".join(struct.pack("<Iiiii", k, x, y, 1, 1) for k, (x, y) in enumerate(all))))
        for i, n in enumerate(names):
            c = layers[n][f]
            if c is None or not c[..., 3].any(): continue
            ys, xs = np.where(c[..., 3] > 0); x0, y0, x1, y1 = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1; part = c[y0:y1, x0:x1]
            chunks.append(chunk(0x2005, struct.pack("<HhhBHh5x", i, x0, y0, 255, 2, 0) + struct.pack("<HH", x1 - x0, y1 - y0) + zlib.compress(part.tobytes())))
            if i == 0 and f in notes: chunks.append(chunk(0x2020, struct.pack("<I", 1) + text(notes[f])))
        body = b"".join(chunks); frames.append(struct.pack("<IHHH2xI", len(body) + 16, 0xF1FA, min(len(chunks), 0xFFFF), int(seconds[f] * 1000), len(chunks)) + body)
    body = b"".join(frames); head = struct.pack("<IHHHHHIHIIB3xHBBhhHH84x", len(body) + 128, 0xA5E0, count, w, h, 32, 1, 100, 0, 0, 0, 0, 1, 1, 0, 0, 16, 16)
    os.makedirs(OUT, exist_ok=True); open(os.path.join(OUT, name + ".aseprite"), "wb").write(head + body)
