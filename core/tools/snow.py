#!/usr/bin/env python3
"""Makes the snow in core/scans/snow from the scan "snow_02" by Rob Tuytel (Poly Haven, CC0).

The scan has straight ridges in it that show as a grid when it repeats. This lays small patches of its clean parts over each other,
the same ones for every map, and evens out slow changes; drifts come from the Snow surface itself.

  core/tools/snow.py DOWNLOADS      a folder with color, height, normal, rough and occlusion.jpg of that scan
"""
from pathlib import Path
import sys

import numpy as np
from PIL import Image, ImageFilter

size, patch, hop = 2048, 512, 256
left, top, right, bottom = 307, 410, 1085, 1597 # without ridges
rng = np.random.default_rng(7)
spots = []
for y in range(0, size, hop):
    for x in range(0, size, hop):
        spots.append((x, y, int(rng.integers(left, right - patch)), int(rng.integers(top, bottom - patch))))
ramp = np.sin((np.arange(patch) + .5) / patch * np.pi)**2
window = np.outer(ramp, ramp)[..., None]

source, target = Path(sys.argv[1]), Path(__file__).resolve().parents[1]/"scans/snow"
for name in ("color", "height", "normal", "rough", "occlusion"):
    picture = Image.open(source/f"{name}.jpg").convert("RGB" if name in ("color", "normal") else "L")
    data = np.asarray(picture, np.float32)
    data = data.reshape(size, size, -1)
    slow = np.asarray(picture.filter(ImageFilter.GaussianBlur(90)), np.float32).reshape(data.shape)
    detail, mean = data - slow, data[top:bottom, left:right].mean((0, 1))
    if name == "normal":
        mean[:2] = 127.5 # level
    if name == "color":
        detail = np.clip(detail, *np.quantile(detail[top:bottom, left:right], (.004, 1))) # no dark specks
    total, weight = np.zeros_like(data), np.zeros((size, size, 1), np.float32)
    for x, y, from_x, from_y in spots:
        rows, columns = (np.arange(patch) + y) % size, (np.arange(patch) + x) % size
        at = np.ix_(rows, columns)
        total[at] += detail[from_y:from_y + patch, from_x:from_x + patch] * window
        weight[at] += window**2
    made = mean + total / np.sqrt(weight) # overlapping patches keep the contrast of one
    out = np.clip(made + .5, 0, 255).astype(np.uint8)
    Image.fromarray(out.squeeze()).save(target/f"{name}.jpg", quality=85, subsampling=0)
    print(name, mean.round(1), (target/f"{name}.jpg").stat().st_size // 1024, "kB")
