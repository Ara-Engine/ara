#!/usr/bin/env python3
"""The scanned materials that come with the engine: photographed grounds, rocks, walls and barks from Poly Haven, all CC0.

  core/scans.py                 fetch what is missing and cook it for the graphics card
  core/scans.py --add NAME ID   pin another Poly Haven texture under a name of ours

scans.json pins every file by hash. Sources land in out/scans, cooked files in out/core/engine/scans.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import ctypes
import hashlib
import json
import os
from pathlib import Path
import subprocess as sp

here = Path(__file__).resolve().parent
root = here.parent
listing = here/"scans.json"
sources = root/"out/scans"
cooked = root/"out/core/engine/scans"
MAPS = {"color": ["Diffuse"], "height": ["Displacement"], "normal": ["nor_gl"], "rough": ["Rough"], "occlusion": ["AO"]}


def fetch(url, target=None):
    command = ["curl", "-fsSL", "--retry", "2", "--connect-timeout", "12", "--max-time", "180", "-A", "asset-fetch/1.0", url]
    if target is None:
        return sp.run(command, check=True, capture_output=True).stdout
    target.parent.mkdir(parents=True, exist_ok=True)
    part = target.with_suffix(".part")
    sp.run([*command, "-o", str(part)], check=True)
    part.replace(target)


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def add(name, asset, size=None):
    info = json.loads(fetch(f"https://api.polyhaven.com/info/{asset}"))
    files = json.loads(fetch(f"https://api.polyhaven.com/files/{asset}"))
    entry = {"source": f"https://polyhaven.com/a/{asset}", "by": sorted(info["authors"]), "size": size or round(info["dimensions"][0]/1000, 2), "files": {}}
    for key, names in MAPS.items():
        for n in names:
            if n in files:
                url = files[n]["2k"]["jpg"]["url"]
                path = sources/name/f"{key}.jpg"
                fetch(url, path)
                entry["files"][key] = {"url": url, "sha256": digest(path)}
                break
        else:
            print(f"  {name}: no {key}")
    return name, entry


def get(name, entry):
    for key, item in entry.get("files", {}).items():
        path = sources/name/f"{key}.jpg"
        if not path.exists():
            if not item["url"].startswith("https://dl.polyhaven.org/"):
                raise SystemExit(f"Unexpected source for {name}")
            fetch(item["url"], path)
        if digest(path) != item["sha256"]:
            raise SystemExit(f"{path} is not the pinned file. Delete it to fetch it again.")


def run(engine):
    table = json.loads(listing.read_text())
    lib = ctypes.CDLL(str(engine/("ara.dll" if os.name == "nt" else "libara.so")))
    lib.ara_scan_cook.argtypes = [*[ctypes.c_char_p]*5, ctypes.c_float, ctypes.c_int, ctypes.c_char_p]
    # Twig pictures, composed once by tools/leaves.py
    twigs = engine/"leaves"
    twigs.mkdir(parents=True, exist_ok=True)
    for color in sorted((here/"leaves").glob("*_color.jpg")):
        name = color.name.removesuffix("_color.jpg")
        target, maps = twigs/f"{name}.scan", [color, color.with_name(f"{name}_alpha.png"), color.with_name(f"{name}_normal.jpg")]
        if not target.exists() or target.stat().st_mtime < max(m.stat().st_mtime for m in maps):
            if not lib.ara_scan_cook(*[str(m).encode() for m in maps], None, None, 1, 1, str(target).encode()):
                raise SystemExit(f"Cannot cook {name}")
            print(f"  cooked {name} leaves")
    todo = [n for n in table if not (cooked/f"{n}.scan").exists()]
    cooked.mkdir(parents=True, exist_ok=True)
    for old in cooked.glob("*.scan"):
        if old.stem not in table:
            old.unlink()
    if not todo:
        return
    print(f"  fetching {len(todo)} scans")
    with ThreadPoolExecutor(6) as pool:
        list(pool.map(lambda n: get(n, table[n]), todo))
    for n in todo:
        # Those without files were made from a scan by a tool and lie in core/scans
        paths = [str(sources/n/f"{k}.jpg").encode() if k in table[n]["files"] else None for k in MAPS] if "files" in table[n] else [str(here/"scans"/n/f"{k}.jpg").encode() for k in MAPS]
        if not lib.ara_scan_cook(*paths, table[n]["size"], 0, str(cooked/f"{n}.scan").encode()):
            raise SystemExit(f"Cannot cook {n}")
        print(f"  cooked {n}")


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--add", nargs="+", metavar="NAME=ID")
    a = args.parse_args()
    if a.add:
        table = json.loads(listing.read_text()) if listing.exists() else {}
        with ThreadPoolExecutor(6) as pool:
            for name, entry in pool.map(lambda p: add(*p.split("=")), a.add):
                table[name] = entry
        listing.write_text(json.dumps(dict(sorted(table.items())), indent=1)+"\n")
    else:
        run(root/"out/core/engine")
