#!/usr/bin/env python3
"""Makes figures from the Microsoft Rocketbox library (MIT), one GLB each: the ones in core/models, and any other for `ara get`.

Every file holds the figure, its textures and all its movements. What the library lacks is computed here: the gaits of
the animals, jumps, riding and aiming for the people, and what forge.py makes of them, such as knights. Needs numpy and
Pillow and a built engine. Run it only to change the cast: python3 core/tools/cast.py [names]
"""
import ctypes
import io
import json
import os
import struct
import sys
import urllib.parse, urllib.request
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image

import forge
import moves

root = Path(__file__).resolve().parents[2]
source, target = root/"out/cast", root/"core/models"
SITE = "https://raw.githubusercontent.com/microsoft/Microsoft-Rocketbox/0943055/Assets/"

PEOPLE = {
    "scout": ("Adults/Female_Adult_04", "f"), "hunter": ("Adults/Male_Adult_05", "m"), "woman": ("Adults/Female_Adult_09", "f"), "man": ("Adults/Male_Adult_18", "m"),
    "elder": ("Adults/Male_Adult_03", "m"), "worker": ("Professions/Construction_Male_01", "m"), "soldier": ("Professions/Military_Male_01", "m"), "guard": ("Professions/Police_Male_02", "m"),
}
# Made by forge.py from a bare body
FORGED = {"knight": "Professions/Sports_Male_01", "raider": "Professions/Sports_Male_01", "ogre": "Professions/Sports_Male_01", "goblin": "Professions/Sports_Male_01"}
ANIMALS = {"horse": "Horse_Brown_Saddle_01", "deer": "Deer_Roe_Tabby_01", "dog": "Dog_GermanShepard_01", "sheep": "Sheep_White_01", "goat": "Goat_Brown_01"}
# our name: (file, seconds to keep; 0 is all of it)
CLIPS = {
    "idle": ("static/{}_idle_neutral_01", 0), "look": ("static/{}_idle_look_around_01", 0), "walk": ("xy/{}_walk_neutral_01", 0), "run": ("xy/{}_run_neutral_01", 0),
    "crouch": ("static/{}_crouch_idle", 0), "talk": ("static/{}_gestic_talk_neutral_01", 0), "listen": ("static/{}_gestic_listen_neutral_01", 0), "wave": ("static/{}_wave_01", 0),
    "cheer": ("static/{}_cheer_01", 0), "clap": ("static/{}_claphands_01", 0), "sit": ("static/{}_sit_chair_idle_neutral_01", 0), "work": ("static/{}_work_table", 0),
}


def fetch(path):
    file = source/path
    if not file.exists():
        file.parent.mkdir(parents=True, exist_ok=True)
        request = urllib.request.Request(SITE+urllib.parse.quote(path), headers={"User-Agent": "asset-fetch/1.0"})
        data = urllib.request.urlopen(request, timeout=120).read()
        file.write_bytes(data)
    return file


def listing():
    file = source/"tree.json"
    if not file.exists():
        source.mkdir(parents=True, exist_ok=True)
        request = urllib.request.Request("https://api.github.com/repos/microsoft/Microsoft-Rocketbox/git/trees/0943055?recursive=1", headers={"User-Agent": "asset-fetch/1.0"})
        file.write_bytes(urllib.request.urlopen(request, timeout=120).read())
    return [x["path"].removeprefix("Assets/") for x in json.loads(file.read_text())["tree"] if x["path"].startswith("Assets/")]


def engine():
    folder = root/"out/core/engine"
    if os.name == "nt":
        os.add_dll_directory(str(folder))
    lib = ctypes.CDLL(str(folder/("ara.dll" if os.name == "nt" else "libara.so")))
    lib.ara_model_parse.argtypes = [ctypes.c_char_p, ctypes.c_float, ctypes.c_uint32]
    return lib


def export(lib, fbx, clips, out):
    m = lib.ara_model_parse(str(fbx).encode(), 1.0, 8 | 16)
    for c in clips:
        if not lib.ara_model_append(m, str(c).encode()):
            raise SystemExit(f"No matching bones in {c}")
    if m < 0 or not lib.ara_model_export(m, str(out).encode()):
        raise SystemExit(f"Cannot export {fbx}")


def picture(image, quality=88):
    b = io.BytesIO()
    if image.mode == "RGBA":
        image.save(b, "PNG", optimize=True)
        return b.getvalue(), "image/png"
    image.save(b, "JPEG", quality=quality, subsampling=0)
    return b.getvalue(), "image/jpeg"


def dress(glb, folder, animal):
    """Textures by the names the library uses: PREFIX_part_color, _normal or _bump, _specular."""
    files = {p.stem.lower().removesuffix("_acu"): p for p in folder.glob("*.tga")}
    images, textures = [], []

    def add(image, quality=88):
        data, kind = picture(image, quality)
        images.append({"bufferView": glb.view(data), "mimeType": kind})
        textures.append({"source": len(images)-1})
        return {"index": len(textures)-1}

    # A few have a remark behind the name of the part: f110_head_color_a, f154_body_color_blue
    for name in [k for k in files if k.rsplit("_", 1)[0].endswith(("_color", "_normal", "_specular"))]:
        files.setdefault(name.rsplit("_", 1)[0], files[name])
        files.setdefault(name.rsplit("_", 1)[0].replace("_head_", "_a_head_"), files[name])
    saddled = next((k.removesuffix("_color") for k in files if k.endswith("saddle_color")), "")
    for m in glb.json["materials"]:
        name = m["name"].lower()
        key = {"main": saddled, saddled+" slot #2": "horse_reins", "reins": "horse_reins", "donkey_grey": "donkey_gray"}.get(name, name).replace("equpiment", "equipment")
        seen = next((k for k in (key, f"{key}_opacity") if f"{k}_color" in files), None)  # the colours of glasses come with holes
        if seen is None:
            continue
        hair = "opacity" in seen or "reins" in key
        color = Image.open(files[seen+"_color"])
        side = 1024 if hair or "head" in key and not animal else 2048
        color = color.convert("RGBA" if hair and color.mode == "RGBA" else "RGB")
        color.thumbnail((min(side, color.width), min(side, color.height)), Image.LANCZOS)
        pbr = {"baseColorTexture": add(color), "metallicFactor": 0}
        if key+"_normal" in files:
            normal = Image.open(files[key+"_normal"]).convert("RGB")
            normal.thumbnail((1024, 1024), Image.LANCZOS)
            m["normalTexture"] = add(normal, 90)
        elif key+"_bump" in files:
            h = np.asarray(Image.open(files[key+"_bump"]).convert("L").resize((1024, 1024), Image.LANCZOS), np.float32)/255
            dx, dy = (np.roll(h, 1, 1)-np.roll(h, -1, 1))*4, (np.roll(h, 1, 0)-np.roll(h, -1, 0))*4
            n = np.stack([dx, -dy, np.ones_like(h)], 2)
            n /= np.linalg.norm(n, axis=2, keepdims=True)
            m["normalTexture"] = add(Image.fromarray(np.uint8(n*127.5+127.5)), 90)
        if key+"_specular" in files:
            shine = np.asarray(Image.open(files[key+"_specular"]).convert("L").resize((512, 512), Image.LANCZOS), np.float32)/255
            rough = np.clip((.95 if animal else .9)-shine*(.5 if animal else .75), .25, 1)
            pbr["metallicRoughnessTexture"] = add(Image.fromarray(np.uint8(np.stack([np.ones_like(rough), rough, np.zeros_like(rough)], 2)*255)), 85)
        else:
            pbr["roughnessFactor"] = .8
        m["pbrMetallicRoughness"] = pbr
        if hair:
            m |= {"alphaMode": "MASK", "alphaCutoff": .35, "doubleSided": True}
        m["name"] = key.rsplit("_", 1)[-1] if animal else key.partition("_")[2] or key
    glb.json["images"], glb.json["textures"] = images, textures


def person(lib, paths, name, place, sex):
    folder = f"Avatars/{place}/"
    mine = [p for p in paths if p.startswith(folder) and (p.endswith(".tga") or p.endswith(".fbx") and "facial" not in p)]
    clips = [f"Animations/all_animations_max_motextr_{c.format(sex)}.max.fbx" for c, _ in CLIPS.values()]
    with ThreadPoolExecutor(8) as pool:
        files = list(pool.map(fetch, mine+clips))
    raw = source/f"{name}.glb"
    export(lib, next(f for f in files if f.parent.name == "Export"), files[len(mine):], raw)
    glb = moves.Glb(raw)
    names = {Path(c).stem: ours for c, ours in zip(clips, CLIPS)}
    if "animations" not in glb.json: # a child, whose bones have other names than those in the recordings
        grown = source/f"grown-{sex}.glb"
        if not grown.exists():
            parent = f"Avatars/{PEOPLE['man' if sex == 'm' else 'woman'][0]}/"
            export(lib, fetch(next(p for p in paths if p.startswith(parent) and p.endswith(".fbx") and "facial" not in p)), files[len(mine):], grown)
        glb.borrow(moves.Glb(grown))
    for a in glb.json["animations"]:
        a["name"] = names[a["name"]]
    moves.people(glb)
    dress(glb, source/folder/"Textures", False)
    return glb


def animal(lib, paths, name, place):
    folder = f"Animals/{place}/"
    files = [fetch(p) for p in paths if p.startswith(folder) and p.endswith((".tga", ".fbx"))]
    raw = source/f"{name}.glb"
    export(lib, next(f for f in files if f.suffix == ".fbx"), [], raw)
    glb = moves.Glb(raw)
    moves.animal(glb, place.split("_")[0].lower())
    dress(glb, source/folder/"Textures", True)
    return glb


def known():
    """The rest of the library, for `ara find`: a name and words about it for each."""
    lines = (Path(__file__).parent/"figures.txt").read_text(encoding="utf-8").splitlines()
    return {n: words for n, _, words in (line.partition(" ") for line in lines)}


def make(names, folder, say=print):
    """Figures by our names, or by those of the library in small letters."""
    lib, paths = engine(), listing()
    places = {p.split("/")[-2].lower(): "/".join(p.split("/")[:-1]) for p in paths if p.endswith(".png")}
    folder.mkdir(parents=True, exist_ok=True)
    for name in names:
        if name in PEOPLE:
            glb = person(lib, paths, name, *PEOPLE[name])
        elif name in FORGED:
            glb = getattr(forge, name)(person(lib, paths, name, FORGED[name], "m"))
        elif name in ANIMALS or places[name].startswith("Animals"):
            glb = animal(lib, paths, name, ANIMALS.get(name) or places[name].split("/")[1])
        else:
            place = places[name].removeprefix("Avatars/")
            glb = person(lib, paths, name, place, "f" if "Female" in place else "m")
        out = folder/f"{name}.glb"
        glb.save(out)
        say(f"{name:8} {out.stat().st_size/1e6:.1f} MB  {', '.join(a['name'] for a in glb.json['animations'])}")


if __name__ == "__main__":
    if "--to" in sys.argv:
        target = Path(sys.argv[-1])
        del sys.argv[-2:]
    make(sys.argv[1:] or [*PEOPLE, *FORGED, *ANIMALS], target)
