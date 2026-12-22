#!/usr/bin/env python3
"""Bakes the effect sheets in core/effects from a gas simulation. Only needed after changing core/tools/fluid.cpp.

    python3 core/tools/effects.py [explosion smoke dust fire] [--draft]
"""
from pathlib import Path
import subprocess, sys
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parents[2]
work, target = root/"out/core/effects", root/"core/effects"


def off_the_floor(sheet):
    """Dust rises from a floor in the simulation, which cuts every puff off along a level line. Round it off, or explosions stand on a shelf."""
    y, x = np.mgrid[0:256, 0:256]
    keep = np.clip((244-y-0.0035*(x-128)**2)/52, 0, 1)
    a = np.array(sheet)
    a[..., 3] = a[..., 3]*np.tile(keep*keep*(3-2*keep), (8, 8))
    return Image.fromarray(a, "RGBA")


def convert(name):
    for side in "AB":
        head, pixels = (work/f"{name}{side}.pam").read_bytes().split(b"ENDHDR\n", 1)
        size = int(head.split(b"WIDTH ")[1].split()[0])
        sheet = Image.frombytes("RGBA", (size, size), pixels)
        (off_the_floor(sheet) if name+side == "dustA" else sheet).save(target/f"{name}{side}.png", optimize=True)


names = [a for a in sys.argv[1:] if not a.startswith("-")] or ["explosion", "smoke", "dust", "fire"]
work.mkdir(parents=True, exist_ok=True)
target.mkdir(exist_ok=True)
subprocess.run(["g++", "-O3", "-march=native", "-ffast-math", "-fopenmp", "-std=c++20", str(root/"core/tools/fluid.cpp"), "-o", str(work/"fluid")], check=True)
for n in names:
    subprocess.run([str(work/"fluid"), n, str(work), "3" if "--draft" in sys.argv else "6", "128" if "--draft" in sys.argv else "256"], check=True)
    convert(n)
