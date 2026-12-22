#!/usr/bin/env python3
"""Photograph every engine surface on a ball, for the material picker of the editor.

Run it after adding or changing a surface: python3 core/tools/previews.py
The pictures are written to core/shaders/surfaces/previews."""
import pathlib
import re
import subprocess
import tempfile

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
names = sorted(set(re.findall(r"public static Material (\w+)", (root/"core/Ara/Surfaces.cs").read_text())))
out = root/"core/shaders/surfaces/previews"
subprocess.run(["dotnet", "build", "-v", "q", "-nologo", here/"previews"], check=True)
with tempfile.TemporaryDirectory() as folder:
    times = ",".join(f"{i*.6+.5:.2f}" for i in range(len(names)))
    subprocess.run([here/"previews/.ara/bin/previews", "--shot", f"{folder}/p.png", "--size", "512x512", "--at", times], check=True, stdout=subprocess.DEVNULL)
    out.mkdir(exist_ok=True)
    for i, name in enumerate(names):
        # The ball fills the picture; everything outside it becomes transparent.
        subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", f"{folder}/p-{i+1:02}.png", "-vf",
                        "format=rgba,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='255*clip(BALL-hypot(X-255.5,Y-CENTRE)+0.5,0,1)',crop=EDGE:EDGE:256-EDGE/2:CENTRE-EDGE/2,scale=128:128:flags=area"
                        .replace("BALL", "240").replace("CENTRE", "256").replace("EDGE", "482"), out/f"{name}.png"], check=True)
print(f"{len(names)} previews in {out.relative_to(root)}")
