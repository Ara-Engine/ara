#!/usr/bin/env python3
"""Names the shaders in the log's "The driver refuses ..." lines: python3 core/tools/shader.py HASH [FOLDER]

FOLDER is the engine folder of the package that ran, or nothing for the one built here. No hash lists them all."""
from pathlib import Path
import sys

wanted = {a.lower() for a in sys.argv[1:] if len(a) == 16}
folder = next((Path(a) for a in sys.argv[1:] if len(a) != 16), Path(__file__).resolve().parents[2]/"out/core/engine")
for p in sorted(folder.rglob("*.cso")):
    h = 14695981039346656037
    for b in p.read_bytes():
        h = (h ^ b)*1099511628211 & 0xffffffffffffffff
    if not wanted or f"{h:016x}" in wanted:
        print(f"{h:016x}  {p.relative_to(folder)}")
