#!/usr/bin/env python3
"""Ara

  ara new NAME [--from EXAMPLE]     start a game in a new folder
  ara edit [GAME]                   open it in the editor
  ara run  [GAME]                   play it
  ara shot [GAME] OUT.png           save a picture    --at 2 or --at 1,2.5,4   --size 1920x1080
  ara film [GAME] OUT.mp4           save a film with sound    --seconds 10   --fps 60   --size 1920x1080
  ara test [GAME] [FILTER]          run its [Test] methods
  ara pack [GAME]                   make a folder and a zip that run on any PC    --for linux|windows   --to FOLDER
  ara find [WORDS]                  search free models: props, plants, rocks, furniture, people of every trade, animals
  ara get [GAME] MODEL...           add some of them to a game    --detail 1k|2k|4k   (textures, 1k unless told otherwise)
  ara show [GAME] MODEL             list the bones and parts, materials and movements of a .glb, or of an engine figure such as knight
  ara games                         list the examples
  ara setup                         get and build what is missing

GAME is a folder with a .csproj, the name of an example, or nothing for the current folder. Anything after it goes to the game.
  --input "W@0-3,Space@1.2,Mouse=4:0@1-2"   scripted input: keys, buttons and mouse with the seconds they are held
  --input "Click=Play@1"            the button with that name
  --input "At=960:540@1-1.5,Mouse1@1.6,Wheel=-1@2,Type=Ada@3"   the pointer, on a screen 1080 units high
  --eye 0,+20,-40,25,0,60           look from x,y,z with pitch,yaw,fov instead of the game's camera; +20 is above the ground there
  --set Weather.Rain=1 --set Picture.Exposure=1.4   --scene Assets/Level.scene
  --quality low|medium|high|ultra   (a window chooses by itself, pictures and films use high)
  --stats                           times per pass      --flaws   pixels that are not a number, and black holes
  --buffer ao|gi|shadow|reflections|velocity|depth|hdr   one part of the picture alone
  --saves                           pictures and tests start without saved progress and settings; this uses the player's own
  --fullscreen  --no-vsync  --no-audio  --validate
An option nobody knows is an error. Words for the game itself have no dashes, or come after a lone --.
"""
import os
from pathlib import Path
import re
import shutil
import subprocess as sp
import sys
import time
import zipfile

here = Path(__file__).resolve().parent
root = here.parent
engine = root/"out/core/engine"
WINDOWS = os.name == "nt"
LIBRARY = {"linux": "libara.so", "windows": "ara.dll"}


def stop(message):
    raise SystemExit(message)


def dotnet():
    """The .NET 10 SDK: from .tools, the home folder or the system."""
    program = "dotnet.exe" if WINDOWS else "dotnet"
    for folder in (root/".tools/dotnet", Path.home()/".dotnet", Path(shutil.which("dotnet") or "-").resolve().parent):
        if (folder/program).exists() and any((folder/"sdk").glob("10.*")):
            env = dict(os.environ, DOTNET_ROOT=str(folder), DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
            env["PATH"] = f"{folder}{os.pathsep}{env['PATH']}"
            return str(folder/program), env
    stop("The .NET 10 SDK is missing. Run: ara setup")


def examples():
    return sorted(p.parent for p in (root/"games").glob("*/Game.cs"))


def about(folder):
    """An example says what it is in the first comment of its Game.cs."""
    first = (folder/"Game.cs").read_text(encoding="utf-8").lstrip().splitlines()[0]
    return first[2:].strip() if first.startswith("//") else ""


def is_game(p):
    return p.is_dir() and any(p.glob("*.csproj"))


def find(args):
    """Take the game off the front of the arguments."""
    if args and not args[0].startswith("-"):
        for p in (Path(args[0]), root/"games"/args[0]):
            if is_game(p):
                return p.resolve(), args[1:]
    here_now = Path.cwd()
    for p in (here_now, *here_now.parents):
        if is_game(p):
            return p, args
    names = ", ".join(p.name for p in examples())
    stop(f"{'No game called '+args[0] if args else 'No game in this folder'}. Give a folder, or one of the examples: {names}")


def build(game):
    """Compile the game. Errors are printed the short way: file, line, message."""
    if not (engine/LIBRARY["windows" if WINDOWS else "linux"]).exists():
        stop("The engine is not built yet. Run: ara setup")
    program, env = dotnet()
    r = sp.run([program, "build", "-v", "q", "-nologo", str(game)], env=env, capture_output=True, text=True)
    if r.returncode:
        lines = [re.sub(r" \[[^\]]*\]$", "", l.strip()) for l in r.stdout.splitlines() if "error" in l]
        stop("\n".join(dict.fromkeys(l.replace(str(game)+os.sep, "") for l in lines)) or r.stdout+r.stderr)
    name = next(game.glob("*.csproj")).stem
    return game/".ara/bin"/(name+(".exe" if WINDOWS else "")), env


def play(args, *extra):
    game, rest = find(args)
    program, env = build(game)
    if not WINDOWS:
        cache = Path(env.get("XDG_CACHE_HOME") or Path.home()/".cache")/"ara"
        cache.mkdir(parents=True, exist_ok=True)
        env.setdefault("MESA_SHADER_CACHE_DIR", str(cache))
    sys.exit(sp.run([str(program), *extra, *rest], env=env).returncode)


def picture(args, option, ends):
    """shot and film take the output file by its ending, wherever it stands."""
    file = next((a for a in args if a.lower().endswith(ends)), None)
    if file is None:
        stop(f"Say where to save it, for example out{ends[0]}")
    args.remove(file)
    play(args, option, str(Path(file).resolve()))


def new(args):
    source = root/"games/start"
    if "--from" in args:
        i = args.index("--from")
        source = root/"games"/args[i+1]
        del args[i:i+2]
        if not is_game(source):
            stop(f"No example called {source.name}. There are: {', '.join(p.name for p in examples())}")
    if len(args) != 1:
        stop("Give the new game a name: ara new MyGame")
    target = Path(args[0]).resolve()
    if target.exists() and any(target.iterdir()):
        stop(f"{target} is not empty")
    name = re.sub(r"\W", "", target.name) or "Game"
    shutil.copytree(source, target, dirs_exist_ok=True, ignore=shutil.ignore_patterns(".ara", "*.csproj", "log.txt"))
    try:
        props = os.path.relpath(here/"Game.props", target)
        if props.count("..") > 3:
            props = str(here/"Game.props")
    except ValueError: # another drive on Windows
        props = str(here/"Game.props")
    (target/f"{name}.csproj").write_text(f'<Project><Import Project="{props.replace(os.sep, "/")}" /></Project>\n')
    (target/".gitignore").write_text(".ara/\n")
    guide = here/"GUIDE.md"
    (target/"AGENTS.md").write_text(f"""# {target.name}

A game on Ara, written in C#. Read {guide} before changing anything: it is short and holds every part of the engine.

- `{root/'ara'} shot . out.png --at 2` shows what the game looks like. Look at the picture after every visual change.
- `{root/'ara'} shot . out.png --at 3 --input "W@0-3,Space@1"` plays it with scripted input first.
- `{root/'ara'} test .` runs the methods marked `[Test]`.
- Game code is in `*.cs`, files in `Assets/`, surface shaders in `Shaders/`. `.ara/` is generated.
""")
    code = target/"Game.cs"
    code.write_text(re.sub(r'App\.Run\(args, "[^"]*"', f'App.Run(args, "{target.name}"', code.read_text(encoding="utf-8"), count=1), encoding="utf-8")
    print(f"{target.name} is ready.\n  cd {args[0]}\n  ara edit     or  ara run")


def pack(args):
    where = "windows" if WINDOWS else "linux"
    to = None
    if "--for" in args:
        i = args.index("--for"); where = args[i+1]; del args[i:i+2]
    if "--to" in args:
        i = args.index("--to"); to = Path(args[i+1]).resolve(); del args[i:i+2]
    if where not in LIBRARY:
        stop("--for takes linux or windows")
    game, _ = find(args)
    library = engine/LIBRARY[where]
    if not library.exists():
        stop(f"{library} is missing. Build the engine once on {where.title()} and copy that file here")
    program, env = build(game)
    name = program.stem
    to = to or game/".ara"/"pack"/f"{name}-{where}"
    if to.exists():
        if any(to.iterdir()) and not (to/"engine/surfaces.txt").exists():
            stop(f"{to} holds other files. Choose an empty folder")
        shutil.rmtree(to)
    to.mkdir(parents=True)
    print("Compiling shaders")
    r = sp.run([str(program), "--cook", str(to/"engine")], env=env, capture_output=True, text=True)
    if r.returncode:
        stop(r.stdout+r.stderr)
    print("Publishing")
    options = [f"-p:AraPack={where}", f"-p:AraOutput={game}/.ara/pack-build/"]
    if where == "windows" and (game/"icon.png").exists():
        options.append(f"-p:AraIcon={ico(game/'icon.png', game/'.ara/icon.ico')}")
    r = sp.run([dotnet()[0], "publish", str(game), "-v", "q", "-nologo", "-r", {"linux": "linux-x64", "windows": "win-x64"}[where], *options, "-o", str(to)], env=env, capture_output=True, text=True)
    if r.returncode:
        stop("\n".join(l for l in r.stdout.splitlines() if "error" in l) or r.stdout)
    for extra in (*to.glob("*.pdb"), *to.glob("*.xml")):
        extra.unlink()
    shutil.copy2(library, to/"engine")
    if where == "windows":
        shutil.copy2(engine/"SDL2.dll", to/"engine")
    else:
        found = re.search(r"libSDL2-2\.0\.so\.0 => (\S+)", sp.run(["ldd", str(library)], capture_output=True, text=True).stdout)
        shutil.copy2(Path(found[1]).resolve(), to/"engine/libSDL2-2.0.so.0")
    shutil.copytree(engine/"fonts", to/"engine/fonts")
    for folder in ("leaves", "assets/sounds", "assets/effects"):
        shutil.copytree(engine/folder, to/"engine"/folder)
    print("Collecting what starts make")
    began = time.time()-1 # a start touches the files it uses
    r = sp.run([str(program), "--shot", str(game/".ara/pack.png"), "--at", "0.1", "--size", "640x360"], env=env, capture_output=True, text=True)
    if r.returncode:
        print("The game did not start here, so the first start on another computer takes longer:\n"+(r.stdout+r.stderr)[-600:])
    seen = game/".ara/cache/scans.txt" # every scan that was ever on screen here
    names = named(game) | set(seen.read_text(encoding="utf-8").split() if seen.exists() else [])
    for folder, kind in (("scans", "*.scan"), ("assets/models", "*.glb")):
        (to/"engine"/folder).mkdir(parents=True)
        for p in (engine/folder).glob(kind):
            if p.stem in names:
                shutil.copy2(p, to/"engine"/folder)
    (to/"engine/ready").mkdir()
    for p in (game/".ara/cache").glob("*"):
        if p.stat().st_mtime >= began or p.name == "levels.bin":
            shutil.copy2(p, to/"engine/ready")
    shutil.copytree(root/"licenses", to/"engine/licenses")
    for p in ("LICENSE.txt", "ThirdPartyNotices.txt"):
        if (Path(env["DOTNET_ROOT"])/p).exists():
            shutil.copy2(Path(env["DOTNET_ROOT"])/p, to/f"engine/licenses/dotnet-{p}")
    for part in ("Assets", "icon.png"):
        if (game/part).is_dir():
            shutil.copytree(game/part, to/part)
        elif (game/part).exists():
            shutil.copy2(game/part, to/part)
    archive = to.with_name(to.name+".zip")
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for p in sorted(to.rglob("*")):
            if p.is_file():
                z.write(p, Path(to.name)/p.relative_to(to))
    size = sum(p.stat().st_size for p in to.rglob("*") if p.is_file())
    print(f"{to}  {size/1e6:.0f} MB\n{archive}  {archive.stat().st_size/1e6:.0f} MB")


# What parts of the engine load by themselves, by the name a game or a scene uses for them
BRINGS = {"Terrain": ["grass", "soil", "gravel", "cliff", "sand", "snow"], "River": ["mossrock"], "Lake": ["mossrock"], "Forest": ["bark", "pine"], "Oak": ["bark"], "Birch": ["bark"], "Dead": ["bark"], "Palm": ["pine"], "Pine": ["pine"],
          "OakBark": ["bark"], "BirchBark": ["bark"], "PineBark": ["pine"], "Fx": ["boulder"], "Explosive": ["boulder"], "Breakable": ["boulder"]}


def named(game):
    """What a game names: the words in its strings, scenes and materials, and the engine's scans and surfaces in its code."""
    names, code = set(), set()
    for p in game.rglob("*"):
        if ".ara" in p.parts or p.suffix not in (".cs", ".mat", ".scene", ".land"):
            continue
        text = p.read_text(encoding="utf-8", errors="ignore")
        code |= set(re.findall(r"\b[A-Z]\w+", text))
        for part in re.findall(r'"((?:[^"\\]|\\.)*)"', text):
            names |= set(re.findall(r"\w+", part.lower()))
            code |= {n.capitalize() for n in re.findall(r"^(\w+) \d", part)} # a plant in a scene: "oak 1 9"
        names |= {n.lower() for n in re.findall(r"\bScan\.(\w+)", text)}
    usual = {k: re.findall(r"\w+", v) for k, v in re.findall(r'\["(\w+)"\] = \[([^\]]+)\]', (here/"Ara/Surfaces.cs").read_text(encoding="utf-8"))}
    for brings in (usual, BRINGS):
        names |= {n for k in code & set(brings) for n in brings[k]}
    return names


def ico(png, target):
    """A Windows icon that holds the PNG as it is."""
    import struct
    data = png.read_bytes()
    w, h = struct.unpack(">II", data[16:24])
    if max(w, h) > 256:
        stop("icon.png can be at most 256 x 256 for Windows")
    target.write_bytes(struct.pack("<HHHBBBBHHII", 0, 1, 1, w % 256, h % 256, 0, 0, 1, 32, len(data), 22)+data)
    return target


def fetch(args):
    import library
    detail = "1k"
    if "--detail" in args:
        i = args.index("--detail")
        detail = args[i+1]
        args = args[:i] + args[i+2:]
    game, rest = find(args)
    if not rest:
        stop("Which model? Look for one with: ara find WORDS")
    library.get(game, rest, detail)


def search(args):
    import library
    library.find(args)


def show(args):
    """What is inside a model, from the JSON at the head of the file."""
    import json
    import struct
    game, rest = (None, args) if args and args[0].endswith(".glb") else find(args) if len(args) != 1 or is_game(Path.cwd()) and not (here/f"models/{args[0]}.glb").exists() else (None, args)
    if not rest:
        stop("Which model? For example: ara show knight, or ara show . Models/car.glb")
    places = [Path(rest[0]), here/f"models/{rest[0]}.glb", *([game/"Assets"/rest[0], game/f"Assets/Models/{rest[0]}.glb"] if game else [])]
    file = next((p for p in places if p.is_file()), None)
    if file is None or file.suffix != ".glb":
        stop(f"No .glb named {rest[0]}")
    data = file.read_bytes()
    j = json.loads(data[20:20+struct.unpack("<I", data[12:16])[0]])
    bones = {n for s in j.get("skins", []) for n in s["joints"]}
    names = [(n.get("name", "?"), i in bones) for i, n in enumerate(j.get("nodes", []))]
    length = lambda a: max(j["accessors"][s["input"]].get("max", [0])[0] for s in a["samplers"])
    print(f"{file}\n  Materials: {', '.join(m.get('name', '?') for m in j.get('materials', []))}")
    for title, listed in ("Bones", [n for n, b in names if b]), ("Parts", [n for n, b in names if not b]), ("Movements", [f"{a.get('name', '?')} {length(a):.1f} s" for a in j.get("animations", [])]):
        if listed:
            print(f"  {title}: {', '.join(listed)}")


def games(args):
    for p in examples():
        print(f"  {p.name:<12}{about(p)}")


def setup(args):
    """Download the .NET SDK into .tools when the PC has none, and build the engine library."""
    try:
        dotnet()
    except SystemExit:
        import tempfile
        import urllib.request
        print("Getting the .NET 10 SDK from Microsoft")
        script = "dotnet-install.ps1" if WINDOWS else "dotnet-install.sh"
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder)/script
            urllib.request.urlretrieve(f"https://dot.net/v1/{script}", file)
            shell = ["powershell", "-ExecutionPolicy", "Bypass", "-File"] if WINDOWS else ["bash"]
            option = "-" if WINDOWS else "--"
            sp.run([*shell, str(file), option+("Channel" if WINDOWS else "channel"), "10.0", option+("InstallDir" if WINDOWS else "install-dir"), str(root/".tools/dotnet")], check=True)
    built = (root/("out/core/wicked-windows" if WINDOWS else "out/core/wicked")/"WickedEngine").exists()
    sys.exit(sp.run([sys.executable, str(here/"build.py"), *([] if built else ["--setup"])]).returncode)


def main(args):
    if not args or args[0] in ("help", "-h", "--help"):
        print(__doc__)
        return
    command, rest = args[0], args[1:]
    commands = {"new": new, "find": search, "get": fetch, "show": show, "edit": lambda a: play(a, "--edit"), "run": play, "shot": lambda a: picture(a, "--shot", (".png", ".jpg")), "film": lambda a: picture(a, "--film", (".mp4", ".webm")),
                "test": lambda a: play(a, "--test"), "pack": pack, "games": games, "setup": setup}
    if command not in commands:
        stop(f"No command {command}. See: ara help")
    commands[command](rest)


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except KeyboardInterrupt:
        sys.exit(130)
