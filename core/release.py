#!/usr/bin/env python3
"""Makes what people download, in out/release/VERSION: engines and Hubs for Windows and Linux, and one installer for Windows.

  python3 core/release.py                 everything (a few minutes)
  python3 core/release.py windows         only for one system
  python3 core/release.py --draft         afterwards put it on GitHub as a draft, which nobody sees until somebody presses Publish there

The version stands in core/version.txt. Whatever changed in the engine libraries is built first, for both systems.
An engine is a folder laid out like this repository, without what only its makers need. ara (ara.exe) lies at its top.
The one for the system at hand is unpacked and has to pass every test in core/tests.
"""
import hashlib, os, shutil, struct, subprocess, sys, tempfile, time, zipfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
VERSION = (ROOT / "core/version.txt").read_text().strip()
OUT = ROOT / "out/release" / VERSION
COMPILER = {"windows": "dxcompiler.dll", "linux": "libdxcompiler.so"}  # only where games are made
LIBRARIES = ["ara.dll", "SDL2.dll", "libara.so", "libSDL2-2.0.so.0"]    # both in every engine: "ara pack" makes games for both systems
# Folders and files of the repository that an engine takes along
TAKES = ("core/Ara/", "core/brand/", "core/Game.props", "core/Directory.Build.props", "core/version.txt", "core/GUIDE.md", "core/API.md", "core/languages/", "core/shaders/araSurface.hlsli", "core/shaders/surfaces/", "core/tests/Sound.cs", "core/tools/figures", "core/tools/cast.py", "core/tools/forge.py", "core/tools/moves.py",
         "games/", "docs/pictures/", "licenses/", "LICENSE", "README.md")
PACKED = {".png", ".jpg", ".jpeg", ".ogg", ".mp3", ".webp", ".mp4", ".zip"}  # these do not get smaller


def dotnet():
    for folder in (ROOT / ".tools/dotnet", Path.home() / ".dotnet", Path("/usr/lib/dotnet")):
        if list(folder.glob("sdk/10.*")):
            return str(folder / "dotnet")
    return "dotnet"


def run(*args, **more):
    done = subprocess.run([str(a) for a in args], cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, **more)
    if done.returncode:
        sys.exit(f"{' '.join(str(a) for a in args[:6])} ...\n{done.stdout[-3000:]}")
    return done.stdout


def publish(project, system, to):
    """One program in one file, .NET inside."""
    shutil.rmtree(to, ignore_errors=True)
    shutil.rmtree(ROOT / "out/core/dotnet/obj" / next((ROOT / project).glob("*.csproj")).stem / "Release", ignore_errors=True)  # trimmed parts of .NET for one system would end up in the program for the other
    run(dotnet(), "publish", ROOT / project, "-v", "q", "-nologo", "-r", "win-x64" if system == "windows" else "linux-x64", "-p:OutputPath=" + str(to) + "-build/", "-o", to)
    shutil.rmtree(str(to) + "-build", ignore_errors=True)
    program = next(f for f in to.iterdir() if f.suffix in (".exe", "") and f.is_file())
    if system == sys.platform:
        run(program, "help", timeout=30)
    return program


def pack(target, files):
    """files: pairs of a path on disk and its name in the archive"""
    part = target.with_suffix(".part")
    with zipfile.ZipFile(part, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for source, name in sorted(files, key=lambda f: f[1]):
            info = zipfile.ZipInfo.from_file(source, name)
            info.compress_type = zipfile.ZIP_STORED if source.suffix.lower() in PACKED else zipfile.ZIP_DEFLATED
            with open(source, "rb") as f, z.open(info, "w") as into:
                shutil.copyfileobj(f, into, 1 << 20)
    part.replace(target)
    return target


def engine(system, tool):
    built = ROOT / "out/core/engine"
    for name in LIBRARIES + [COMPILER[system]]:
        if not (built / name).exists():
            sys.exit(f"out/core/engine/{name} is missing. Run core/build.py, and core/build.py --windows")
    top = f"ara-engine-{VERSION}"
    listed = run("git", "ls-files", "-z", "--cached", "--others", "--exclude-standard").split("\0")
    files = [(ROOT / f, f"{top}/{f}") for f in listed if f.startswith(TAKES) and (ROOT / f).is_file()]
    files += [(f, f"{top}/out/core/engine/{f.relative_to(built)}") for f in built.rglob("*") if f.is_file() and f.name not in set(COMPILER.values()) - {COMPILER[system]}]
    files.append((tool, f"{top}/{tool.name}"))
    return pack(OUT / f"ara-engine-{VERSION}-{system}.zip", files)


def hub(system):
    folder = ROOT / f"out/core/publish/hub-{system}/Ara Hub"
    shutil.rmtree(folder.parent, ignore_errors=True)
    folder.parent.mkdir(parents=True)
    run(ROOT / "ara", "pack", "core/hub", "--for", system, "--to", folder)
    os.remove(str(folder) + ".zip")
    for part in ("scans", "leaves", "assets/effects", "assets/sounds"):  # a window with text and pictures needs none of it
        shutil.rmtree(folder / "engine" / part)
    pictures = folder / "Assets/Pictures"  # what the Hub shows before there is an engine
    pictures.mkdir(parents=True)
    for f in (ROOT / "docs/pictures").glob("*.jpg"):
        if ".strip" not in f.name and f.name not in ("blank.jpg", "editor.jpg"):
            shutil.copy(f, pictures)
    return pack(OUT / f"ara-hub-{VERSION}-{system}.zip", [(f, f"{folder.name}/{f.relative_to(folder)}") for f in folder.rglob("*") if f.is_file()])


def prove(engine_file):
    """The engine as somebody gets it passes every test: a file missing from TAKES shows here."""
    with tempfile.TemporaryDirectory(dir=ROOT / "out") as place:
        with zipfile.ZipFile(engine_file) as z:
            z.extractall(place)
        top = next(Path(place).iterdir())
        shutil.copytree(ROOT / "core/tests", top / "core/tests", dirs_exist_ok=True, ignore=shutil.ignore_patterns(".ara"))
        tool = top / ("ara.exe" if sys.platform == "win32" else "ara")
        tool.chmod(0o755)
        about = {"cwd": place, "stdout": subprocess.PIPE, "stderr": subprocess.STDOUT, "text": True, "env": os.environ | {"PATH": f"{Path(dotnet()).parent}{os.pathsep}{os.environ['PATH']}"}}
        # Its own examples are its own work: it once handed them over to "another" engine, itself, without end
        said = subprocess.run([str(tool), "build", "start"], timeout=180, **about)
        if said.returncode:
            sys.exit(f"{engine_file.name} does not build its own examples:\n{said.stdout[-4000:]}")
        said = subprocess.run([str(tool), "test", str(top / "core/tests")], **about)
        if said.returncode:
            sys.exit(f"{engine_file.name} does not pass the tests:\n" + "\n".join(l for l in said.stdout.splitlines() if not l.startswith("  ok "))[-4000:])
        print(f"{engine_file.name}: {said.stdout.splitlines()[-1]}")
        with tempfile.TemporaryDirectory() as alone:  # the installer puts a copy of the tool where no engine is, so that "ara" works everywhere
            said = subprocess.run([shutil.copy(tool, alone), "engine"], timeout=60, **about)
            if said.returncode:
                sys.exit(f"{tool.name} without an engine around it does not list the engines:\n{said.stdout[-2000:]}")


def renews(hub_file):
    """A Hub that finds a newer one beside it takes that in and starts it, though its own file is another one by then. Here the newer one is a script that says it was started."""
    with tempfile.TemporaryDirectory(dir=ROOT / "out") as place:
        with zipfile.ZipFile(hub_file) as z:
            z.extractall(place)
        here = next(Path(place).iterdir())
        waits = here.with_name(here.name + ".next")
        waits.mkdir()
        (waits / "AraHub").write_text('#!/bin/sh\necho "$ARA_RENEWED $1" > started\n')
        for f in (here, waits):
            (f / "AraHub").chmod(0o755)
        said = subprocess.run([here / "AraHub", "hello"], cwd=place, timeout=60, capture_output=True, text=True)
        time.sleep(1)
        started = here / "started"
        if said.returncode or not started.exists() or started.read_text() != "1 hello\n":
            sys.exit(f"{hub_file.name} does not start the Hub that follows it:\n{said.stderr[-2000:]}")


def setup(hub_file, engine_file):
    """The installer carries both archives behind its own program: see core/setup/Program.cs."""
    program = publish("core/setup", "windows", ROOT / "out/core/publish/setup")
    target = OUT / f"ara-setup-{VERSION}.exe"
    with open(target, "wb") as f:
        f.write(program.read_bytes())
        for part in (hub_file, engine_file):
            with open(part, "rb") as p:
                shutil.copyfileobj(p, f, 1 << 20)
        f.write(struct.pack("<qq", hub_file.stat().st_size, engine_file.stat().st_size) + b"ARASETUP")
    return target


def main():
    args = sys.argv[1:]
    draft = "--draft" in args
    systems = [a for a in args if a in COMPILER] or list(COMPILER)
    if set(args) - set(COMPILER) - {"--draft"}:
        sys.exit(__doc__)
    OUT.mkdir(parents=True, exist_ok=True)
    for system in ([], ["--windows"]):  # every engine holds both, and an old one would not be noticed here
        run(sys.executable, "core/build.py", *system)
    made = []
    hubs = {s: hub(s) for s in systems}  # one after the other: each starts the Hub once to collect what it makes
    tools = [publish("core/cli", s, ROOT / f"out/core/publish/cli-{s}") for s in systems]
    with ThreadPoolExecutor(2) as pool:
        engines = dict(zip(systems, pool.map(engine, systems, tools)))
    for s in systems:
        made += [hubs[s], engines[s]]
    here = {"win32": "windows", "linux": "linux"}.get(sys.platform)
    if here in systems:
        prove(engines[here])
        if here == "linux":
            renews(hubs[here])
    if "windows" in systems:
        made.append(setup(hubs["windows"], engines["windows"]))
    lines = []
    for f in made:
        digest = hashlib.file_digest(open(f, "rb"), "sha256").hexdigest()
        lines.append(f"{digest}  {f.name}")
        print(f"{f}  {f.stat().st_size / 1e6:.0f} MB")
    (OUT / "SHA256SUMS").write_text("\n".join(sorted(lines, key=lambda l: l[66:])) + "\n")
    if draft:
        print(run("gh", "release", "create", f"v{VERSION}", "--draft", "--repo", "Ara-Engine/ara", "--title", f"Ara {VERSION}", "--notes-file", ROOT / "docs/release.md", *made, OUT / "SHA256SUMS"))


if __name__ == "__main__":
    main()
