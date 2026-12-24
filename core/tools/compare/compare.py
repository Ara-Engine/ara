"""Truth against engines, all as linear light, through the same tone curve.
   blender/bin/python compare.py day-hall Hall/t-hdr.dds [more pictures] -> compare/day-hall.jpg and a line of numbers each
FLIP: the difference an eye sees, 0 none to 1. Ratio: brightness of the engine to the truth, in the dark, middle and bright thirds of the picture."""
import sys, struct, os, numpy as np
from PIL import Image, ImageDraw
import flip_evaluator as flip
def exr(p):
    import bpy
    i = bpy.data.images.load(os.path.abspath(p)); w, h = i.size; a = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(a); return a.reshape(h, w, 4)[::-1, :, :3].copy()
def dds(p):
    b = open(p, "rb").read(); h, w = struct.unpack_from("<II", b, 12); four = b[84:88]; off = 148 if four == b"DX10" else 128; f = struct.unpack_from("<I", b, 128)[0] if four == b"DX10" else struct.unpack_from("<I", b, 84)[0]
    if f in (10, 113): return np.frombuffer(b, np.float16, w * h * 4, off).reshape(h, w, 4)[..., :3].astype(np.float32)
    if f == 26: v = np.frombuffer(b, np.uint32, w * h, off).reshape(h, w); g = lambda x, m: np.where(x >> m, 2.0 ** ((x >> m).astype(np.float32) - 15) * (1 + (x & ((1 << m) - 1)) / 2.0 ** m), (x & ((1 << m) - 1)) / 2.0 ** m * 2.0 ** -14); return np.stack([g(v & 2047, 6), g(v >> 11 & 2047, 6), g(v >> 22, 5)], -1).astype(np.float32)
    raise SystemExit(f"{p}: format {f}")
def load(p): return exr(p) if p.endswith(".exr") else dds(p) if p.endswith(".dds") else np.load(p)
def curve(x, k): x = np.maximum(x, 0) * k; x = x * (2.51 * x + .03) / (x * (2.43 * x + .59) + .14); return np.clip(x, 0, 1) ** (1 / 2.2)
def small(a, n): h, w = a.shape[:2]; return a[: h // n * n, : w // n * n].reshape(h // n, n, w // n, n, -1).mean((1, 3))
def one(name, files):
    truth = load(f"truth/{name}.exr"); lum = truth @ [.2126, .7152, .0722]; k = .16 / np.exp(np.log(lum + 1e-4).mean()); t = curve(truth, k); rows = [("truth", t, None, None)]
    for f in files:
        a = load(f)
        if a.shape != truth.shape: a = np.asarray(Image.fromarray((a * 0).astype(np.uint8)).size) if False else a
        s = curve(a, k); m, e, _ = flip.evaluate(t.astype(np.float32), s.astype(np.float32), "LDR"); la, lt = small(a @ [.2126, .7152, .0722], 16)[..., 0], small(lum, 16)[..., 0]; r = la / np.maximum(lt, 1e-5); q = np.quantile(lt, [1 / 3, 2 / 3])
        parts = [np.exp(np.log(np.maximum(r[c], 1e-3)).mean()) for c in (lt <= q[0], (lt > q[0]) & (lt <= q[1]), lt > q[1])]; label = os.path.basename(os.path.dirname(os.path.abspath(f)))
        print(f"{name:13} {label:10} FLIP {e:.4f}   brightness dark {parts[0]:.2f}  middle {parts[1]:.2f}  bright {parts[2]:.2f}", flush=True); rows.append((f"{label}  FLIP {e:.3f}", s, m, np.repeat(np.repeat(r, 16, 0), 16, 1)))
    h, w = t.shape[:2]; W = 960; H = W * h // w; sheet = Image.new("RGB", (W * 2, H * (1 + len(files)))); d = ImageDraw.Draw(sheet)
    def put(x, y, a, text): sheet.paste(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).resize((W, H), Image.LANCZOS), (x, y)); d.text((x + 8, y + 6), text, fill=(255, 255, 255), stroke_width=2, stroke_fill=(0, 0, 0))
    put(0, 0, rows[0][1], "truth (path traced)")
    for i, (l, s, m, r) in enumerate(rows[1:]):
        g = np.log2(np.clip(r, 1 / 4, 4)) / 2; c = np.stack([1 - np.maximum(-g, 0), 1 - np.abs(g), 1 - np.maximum(g, 0)], -1)
        put(W * ((i + 1) % 2 if i == 0 else 0), H * (0 if i == 0 else i + 1), s, l); put(0 if i == 0 else W, H * (i + 1), c, l + ": blue too dark, red too bright (full at 4x)")
        if i == 0: put(W, H, m if m.ndim == 3 else np.repeat(m[..., None], 3, -1), l + ": difference")
    os.makedirs("compare", exist_ok=True); sheet.save(f"compare/{name}.jpg", quality=90)
if __name__ == "__main__": one(sys.argv[1], sys.argv[2:])
