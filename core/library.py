"""Free models for `ara find` and `ara get`.

Things come from Poly Haven (CC0, no credit needed) and land in Assets/Models/NAME/NAME.gltf of the game with their textures.
People and animals come from Microsoft Rocketbox (MIT, keep the notice), get all movements of the engine's own figures and
land in Assets/Models/NAME.glb. Assets/sources.json remembers where every one came from."""
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import re
import sys
import time

from scans import fetch

sys.path.insert(0, str(Path(__file__).resolve().parent/"tools"))

root = Path(__file__).resolve().parent.parent
listing = root/"out/library/models.json"


def catalog():
    if not listing.exists() or time.time() - listing.stat().st_mtime > 7*86400:
        fetch("https://api.polyhaven.com/assets?type=models", listing)
    return json.loads(listing.read_text(encoding="utf-8"))


def figures():
    """People and animals by name, with a few words about each."""
    lines = (Path(__file__).resolve().parent/"tools/figures.txt").read_text(encoding="utf-8").splitlines()
    return {n: words for n, _, words in (line.partition(" ") for line in lines)}


def find(words):
    """Models whose name, tags or categories have all the words. With none, the categories."""
    all_ = catalog()
    if not words:
        groups = {}
        for m in all_.values():
            for c in m["categories"]:
                groups[c] = groups.get(c, 0) + 1
        for name, count in sorted(groups.items(), key=lambda g: -g[1]):
            print(f"  {name:<22} {count}")
        print(f"  {'person':<22} {sum('animal' not in w for w in figures().values())}\n  {'animal':<22} {sum('animal' in w for w in figures().values())}")
        return
    hits = [(k, m) for k, m in sorted(all_.items()) if all(w.lower() in " ".join([k, m["name"], *m["tags"], *m["categories"]]).lower() for w in words)]
    for k, m in hits:
        size = " x ".join(f"{d/1000:.1f}" for d in m.get("dimensions") or [])
        print(f"  {k:<34} {m.get('polycount', 0):>8} triangles   {size + ' m' if size else '':<20} {', '.join(m['categories'][:3])}")
    alive = [(k, w) for k, w in figures().items() if all(re.search(rf"\b{re.escape(x.lower())}", f"{k} {k.replace('_', ' ')} {w}" + ("" if "animal" in w else " person people human character")) for x in words)]
    for k, w in alive:
        print(f"  {k:<34} {'animal' if 'animal' in w else 'person':<20} moves   {w}")
    hits += alive
    print(f"{len(hits)} models" if hits else "Nothing found. Try one word, or none for the categories.")


def get(game, names, detail):
    alive = [n for n in names if n in figures()]
    names = [n for n in names if n not in alive]
    known = catalog() if names else {}
    for n in names:
        if n not in known:
            close = [k for k in [*known, *figures()] if any(w in k.lower() for w in re.split(r"\W|_", n.lower()) if len(w) > 2)][:6]
            raise SystemExit(f"There is no model {n}." + (f" Close: {', '.join(close)}" if close else ""))
    book = game/"Assets/sources.json"
    sources = json.loads(book.read_text(encoding="utf-8")) if book.exists() else {}

    def one(name):
        files = json.loads(fetch(f"https://api.polyhaven.com/files/{name}"))["gltf"]
        level = detail if detail in files else sorted(files)[0]
        main = files[level]["gltf"]
        folder = game/"Assets/Models"/name
        jobs = [(main, folder/f"{name}.gltf")] + [(v, folder/k) for k, v in main["include"].items()]
        for item, path in jobs:
            if folder.resolve() not in path.resolve().parents:
                raise SystemExit(f"{name} wants to write outside its folder")
            if path.exists() and hashlib.md5(path.read_bytes()).hexdigest() == item["md5"]:
                continue
            fetch(item["url"], path)
            if hashlib.md5(path.read_bytes()).hexdigest() != item["md5"]:
                path.unlink()
                raise SystemExit(f"{name}: {path.name} arrived damaged, try again")
        return name, {"from": f"https://polyhaven.com/a/{name}", "by": sorted(known[name]["authors"]), "licence": "CC0"}, sum(p.stat().st_size for _, p in jobs)

    if alive:
        try:
            import cast
        except ImportError:
            raise SystemExit("People and animals are put together here, which needs two Python packages: pip install numpy pillow")
        for name in alive:
            print(f"  Making {name}. An animal takes half a minute")
            cast.make([name], game/"Assets/Models", lambda line: print(f"  Models/{name}.glb   {line.split(None, 1)[1]}"))
            sources[f"Models/{name}.glb"] = {"from": "https://github.com/microsoft/Microsoft-Rocketbox", "by": ["Microsoft"], "licence": "MIT"}
    with ThreadPoolExecutor(6) as pool:
        for name, entry, size in pool.map(one, names):
            sources["Models/" + name] = entry
            print(f"  Models/{name}/{name}.gltf   {size/1e6:.1f} MB")
    book.parent.mkdir(parents=True, exist_ok=True)
    book.write_text(json.dumps(dict(sorted(sources.items())), indent=2) + "\n", encoding="utf-8")
