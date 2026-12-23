#!/usr/bin/env python3
"""Photograph the people and animals of core/tools/figures.txt for "ara find", the editor and agents.

  python3 core/tools/portraits.py FOLDER     FOLDER holds NAME.glb of each, made by: python3 core/tools/cast.py NAME... --to FOLDER

The pictures are written to core/tools/figures."""
import pathlib
import subprocess
import sys
import tempfile

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
out, game, each = here/"figures", here/"portraits", .5
made = pathlib.Path(sys.argv[1]).resolve()
own = root/"out/core/engine/assets/models"
files = [f for f in sorted(made.glob("*.glb"))+sorted(own.glob("*.glb"))]
if len(sys.argv) > 2:
    files = [f for f in files if f.stem in sys.argv[2:]]
subprocess.run(["dotnet", "build", "-v", "q", "-nologo", game], check=True)
out.mkdir(exist_ok=True)
for start in range(0, len(files), 12):  # a dozen at a time fits every graphics card
    some = files[start:start+12]
    (game/".ara/list.txt").write_text("\n".join(map(str, some)))
    with tempfile.TemporaryDirectory() as folder:
        times = ",".join(f"{i*each+each*.9:.2f}" for i in range(len(some)))
        subprocess.run([game/".ara/bin/portraits", "--shot", f"{folder}/p.png", "--size", "512x512", "--at", times], check=True, stdout=subprocess.DEVNULL)
        shots = sorted(pathlib.Path(folder).glob("p*.png"))
        for f, shot in zip(some, shots, strict=True):
            subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", shot, "-vf", "scale=256:256:flags=lanczos", "-q:v", "4", out/f"{f.stem}.jpg"], check=True)
    print(f"{start+len(some)} of {len(files)}", flush=True)
