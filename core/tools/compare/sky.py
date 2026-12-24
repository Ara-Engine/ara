"""sky.hdr as the six faces of a cube in Unity's axes, half floats, one face after the other: unity/sky.bin
   blender/bin/python sky.py"""
import bpy, os, numpy as np
here = os.path.dirname(os.path.abspath(__file__)); i = bpy.data.images.load(f"{here}/sky.hdr"); w, h = i.size
p = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(p); p = p.reshape(h, w, 4)[..., :3]  # rows from the bottom up
n = 512; a = (np.arange(n) + .5) / n * 2 - 1; s, t = np.meshgrid(a, a); o = np.ones_like(s); out = []
for x, y, z in ((o, -t, -s), (-o, -t, s), (s, o, t), (s, -o, -t), (s, -t, o), (-s, -t, -o)):
    bx, by, bz = -x, -z, y  # Unity to Blender
    u = -np.arctan2(by, bx) / (2 * np.pi) + .5; v = np.arctan2(bz, np.hypot(bx, by)) / np.pi + .5
    fx, fy = u * w - .5, np.clip(v * h - .5, 0, h - 1.001); x0, y0 = np.floor(fx).astype(int), np.floor(fy).astype(int); kx, ky = (fx - x0)[..., None], (fy - y0)[..., None]
    g = lambda X, Y: p[np.minimum(Y, h - 1), X % w]
    c = (g(x0, y0) * (1 - kx) + g(x0 + 1, y0) * kx) * (1 - ky) + (g(x0, y0 + 1) * (1 - kx) + g(x0 + 1, y0 + 1) * kx) * ky
    out.append(np.concatenate([c, np.ones((n, n, 1), np.float32)], -1).astype(np.float16))
np.stack(out).tofile(f"{here}/unity/sky.bin"); print("sky.bin", np.stack(out).shape, float(np.stack(out)[..., :3].max()))
