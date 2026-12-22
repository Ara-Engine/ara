#!/usr/bin/env python3
"""Build the native runtime into out/core/engine. Games never run this, only engine changes do.

  core/build.py            compile what changed, link, stage shaders, regenerate the C# bindings
  core/build.py --setup    also build the pinned renderer first (about ten minutes, once)
  core/build.py --windows  on Linux: make the Windows library too, for ara pack --for windows
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess as sp
import sys
import time

here = Path(__file__).resolve().parent
root = here.parent
out = root/"out/core"
engine = out/"engine"
WICKED = "42f03d3b89adf2afe6087555b8d96e6399a24dd2"
WINDOWS = os.name == "nt"
if WINDOWS and not sys.flags.utf8_mode:
    raise SystemExit(sp.call([sys.executable, "-X", "utf8", *sys.argv]))
OPTIONS = ["-DCMAKE_BUILD_TYPE=Release", "-DWICKED_EDITOR=OFF", "-DWICKED_TESTS=OFF", "-DWICKED_IMGUI_EXAMPLE=OFF",
           "-DWICKED_WINDOWS_TEMPLATE=OFF", "-DCMAKE_EXPORT_COMPILE_COMMANDS=ON"]


def upstream(repo):
    """The pinned revision of the renderer, without its editor and samples."""
    if (repo/"WickedEngine").is_dir():
        return
    repo.mkdir(parents=True, exist_ok=True)
    for command in (["init", "-q"], ["remote", "add", "origin", "https://github.com/turanszkij/WickedEngine.git"], ["config", "core.autocrlf", "false"],
                    ["sparse-checkout", "set", "WickedEngine"], ["fetch", "--depth=1", "--filter=blob:none", "origin", WICKED], ["checkout", "--detach", WICKED]):
        sp.run(["git", "-C", str(repo), *command], check=True)


def pinned(data, digest, name):
    if hashlib.sha256(data).hexdigest() != digest:
        raise SystemExit(f"{name} is not the pinned file")


class Linux:
    """GCC, for games that run here."""
    library = "libara.so"
    sdk = root/"out/wicked/upstream/WickedEngine"
    wicked, objects = out/"wicked", out/"obj"
    deps = root/"out/wicked/deps/usr"
    c = ["cc", "-O2", "-DNDEBUG", "-fPIC", "-fvisibility=hidden"]
    cpp = ["-fPIC", "-Wextra", "-Wno-unused-parameter", "-Wno-missing-field-initializers", "-Wno-deprecated-copy", "-Wno-class-memaccess"]

    def __init__(self):
        base = self.deps/"include/x86_64-linux-gnu"
        self.env = dict(os.environ, CPATH=f"{base}:{base}/SDL2")

    def fetch(self):
        """The renderer, and beside it the build tools and the headers of the SDL that Ubuntu has. Nothing is installed."""
        base = self.sdk.parent.parent
        upstream(self.sdk.parent)
        if not (base/"tools").is_dir():
            sp.run([sys.executable, "-m", "pip", "install", "--no-cache-dir", "--target", str(base/"tools"), "cmake==3.31.10", "ninja==1.13.0"], check=True)
        if not self.deps.is_dir():
            package = base/"libsdl2-dev_2.32.10+dfsg-6_amd64.deb"
            if not package.exists():
                sp.run(["apt-get", "download", "libsdl2-dev=2.32.10+dfsg-6"], cwd=base, check=True)
            pinned(package.read_bytes(), "b8e94803098e9299afc031fb898d0908387d88308eb62ea239918f455c69e985", package.name)
            sp.run(["dpkg-deb", "-x", str(package), str(base/"deps")], check=True)
            (self.deps/"lib/x86_64-linux-gnu/libSDL2-2.0.so.0.3200.10").symlink_to("/usr/lib/x86_64-linux-gnu/libSDL2-2.0.so.0.3200.10")

    def setup(self):
        """Position-independent renderer archives, so they can live in a shared library."""
        self.fetch()
        env = dict(self.env, PATH=cmake_path())
        sp.run(["cmake", "-S", self.sdk.parent, "-B", self.wicked, "-G", "Ninja", *OPTIONS,
                "-DCMAKE_CXX_FLAGS_RELEASE=-O2 -DNDEBUG -fvisibility=hidden", "-DWICKED_PIC=ON"], env=env, check=True)
        sp.run(["cmake", "--build", self.wicked, "-j2"], env=env, check=True)

    def compile(self, source, target, dep, base):
        first = self.c if source.suffix == ".c" else ["c++", *base, *(f"-I{d}" for d in (self.sdk, here/"native", here/"extern")), *self.cpp]
        return [*first, "-MMD", "-MF", str(dep), "-c", str(source), "-o", str(target)]

    def archives(self):
        return [self.wicked/"WickedEngine"/n for n in ("libWickedEngine.a", "libJolt.a", "LUA/libLUA.a", "Utility/libUtility.a", "Utility/FAudio/libFAudio.a")]

    def link(self, target, objects):
        sp.run(["c++", "-shared", "-o", str(target), *map(str, objects), "-Wl,--start-group", *map(str, self.archives()), "-Wl,--end-group",
                f"-L{self.deps}/lib/x86_64-linux-gnu", "-ldl", "-l:libSDL2-2.0.so.0", "-pthread", "-Wl,--gc-sections", "-Wl,--no-undefined",
                "-Wl,--exclude-libs,ALL", "-Wl,-Bsymbolic", "-Wl,-rpath,$ORIGIN"], check=True)


class Windows:
    """Visual C++ on Windows. On Linux, clang-cl with a copy of its headers and libraries, so one machine can make games for both."""
    library = "ara.dll"
    sdk = root/("out/windows/wicked/WickedEngine" if WINDOWS else "out/wicked/upstream/WickedEngine")
    wicked, objects = out/"wicked-windows", out/"obj-windows"
    sdl = root/"out/windows/SDL2-2.32.10"
    system = root/"out/windows-sdk"      # laid out like the installed ones: "VC/Tools/MSVC/VERSION" and "Windows Kits/10"
    llvm = root/".tools/llvm/usr/lib/llvm-21/bin"

    def __init__(self):
        self.env = dict(os.environ)
        if WINDOWS:
            self.env.update(developer_shell())
            self.cl, self.linker, self.extra = "cl", "link", []
        else:
            self.cl, self.linker = str(self.llvm/"clang-cl"), str(self.llvm/"lld-link")
            self.extra = [f"/winsysroot{self.system}", "-Xclang", "-ivfsoverlay", "-Xclang", str(self.any_case()), "-Wno-unused-command-line-argument", "-Wno-unknown-argument"]

    def any_case(self):
        """Windows headers include each other with any capitals. Show them to the compiler as files whose names ignore case."""
        target = self.system/"any-case.yaml"
        if target.exists():
            return target
        if not (self.system/"Windows Kits").is_dir():
            raise SystemExit(f"Copy VC/Tools/MSVC and Windows Kits/10 (Include and Lib) from a Windows PC to {self.system} first")
        tops = [*self.system.glob("VC/Tools/MSVC/*/include"), *self.system.glob("Windows Kits/10/Include/*/*")]
        folders = [d for top in tops for d in (top, *(p for p in top.rglob("*") if p.is_dir()))]
        roots = [{"name": str(d), "type": "directory", "contents": [
            {"name": f.name, "type": "file", "external-contents": str(f)} for f in sorted(d.iterdir()) if f.is_file()]} for d in folders]
        target.write_text(json.dumps({"version": 0, "case-sensitive": "false", "roots": roots}))
        for lib in self.system.rglob("*.[lL]ib"):
            for name in (lib.name.lower(), lib.name.capitalize()):
                if not lib.with_name(name).exists():
                    lib.with_name(name).symlink_to(lib.name)
        return target

    def fetch(self):
        """The same renderer revision and SDL the Linux build uses."""
        upstream(self.sdk.parent)
        if not self.sdl.is_dir():
            import io
            import urllib.request
            import zipfile
            data = urllib.request.urlopen("https://github.com/libsdl-org/SDL/releases/download/release-2.32.10/SDL2-devel-2.32.10-VC.zip").read()
            pinned(data, "af347939395a58b365846aaea27391e69f9ec9d4dd650d6ac40802159b418a6e", "SDL2-devel-2.32.10-VC.zip")
            zipfile.ZipFile(io.BytesIO(data)).extractall(self.sdl.parent)

    def setup(self):
        self.fetch()
        toolchain = []
        env = self.env
        if not WINDOWS:
            env = dict(env, PATH=cmake_path())
            self.wicked.mkdir(parents=True, exist_ok=True)
            rc, lib = self.wicked/"rc", self.wicked/"lib"
            for tool, does in (rc, "exit 0"), (lib, f'exec "{self.linker}" /lib "$@"'):
                tool.write_text(f"#!/bin/sh\n{does}\n")
                tool.chmod(0o755)
            flags = " ".join(f"'{f}'" if " " in f else f for f in self.extra)
            toolchain = ["-DCMAKE_SYSTEM_NAME=Windows", "-DCMAKE_SYSTEM_PROCESSOR=AMD64", f"-DCMAKE_C_COMPILER={self.cl}", f"-DCMAKE_CXX_COMPILER={self.cl}",
                         f"-DCMAKE_LINKER={self.linker}", f"-DCMAKE_AR={lib}", f"-DCMAKE_RC_COMPILER={rc}", "-DCMAKE_MT=true",
                         "-DCMAKE_TRY_COMPILE_TARGET_TYPE=STATIC_LIBRARY", f"-DCMAKE_C_FLAGS={flags}", f"-DCMAKE_CXX_FLAGS={flags}"]
        sp.run(["cmake", "-S", self.sdk.parent, "-B", self.wicked, "-G", "Ninja", *OPTIONS, *toolchain, "-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded"], env=env, check=True)
        sp.run(["cmake", "--build", self.wicked, "--target", "WickedEngine_ext_shaders", "-j2"], env=env, check=True)

    def compile(self, source, target, dep, base):
        first = [self.cl, "/nologo", "/O2", "/DNDEBUG", "/MT", *self.extra] if source.suffix == ".c" else [
            self.cl, *base, *(f"/I{d}" for d in (self.sdk, self.sdl/"include", here/"native", here/"extern"))]
        listing = ["/sourceDependencies", str(dep)] if WINDOWS else ["/clang:-MMD", f"/clang:-MF{dep}"]
        return [*first, *listing, "/c", str(source), f"/Fo{target}"]

    def archives(self):
        return [self.wicked/"WickedEngine"/n for n in ("WickedEngine.lib", "Jolt.lib", "LUA/LUA.lib", "Utility/Utility.lib")]

    def link(self, target, objects):
        listing = target.with_suffix(".rsp")
        listing.write_text("\n".join(f'"{p}"' for p in [*objects, *self.archives(), self.sdl/"lib/x64/SDL2.lib"]))
        sp.run([self.linker, "/nologo", "/dll", "/machine:x64", "/opt:ref", f"/out:{target}", f"/implib:{self.objects/'ara.lib'}", f"@{listing}",
                "user32.lib", "gdi32.lib", "shell32.lib", "comdlg32.lib", "ole32.lib", "advapi32.lib",
                *([] if WINDOWS else [f"/winsysroot:{self.system}"])], env=self.env, check=True)
        listing.unlink()
        shutil.copy2(self.sdl/"lib/x64/SDL2.dll", engine)


def cmake_path():
    tools = root/"out/wicked/tools"
    return f"{tools}/cmake/data/bin:{tools}/bin:{os.environ['PATH']}"


def developer_shell():
    """What Visual Studio's own command prompt would set."""
    where = Path(os.environ["ProgramFiles(x86)"])/"Microsoft Visual Studio/Installer/vswhere.exe"
    studio = sp.check_output([where, "-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
                              "-property", "installationPath", "-utf8"], encoding="utf-8").strip()
    if not studio:
        raise SystemExit("Install Visual Studio Build Tools with the C++ workload first")
    lines = sp.check_output(f'call "{studio}\\VC\\Auxiliary\\Build\\vcvars64.bat" >nul && set', shell=True, encoding="mbcs").splitlines()
    env = dict(line.split("=", 1) for line in lines if "=" in line[1:])
    tools = f"{studio}\\Common7\\IDE\\CommonExtensions\\Microsoft\\CMake"
    path = next(k for k in env if k.upper() == "PATH")
    env[path] = f"{tools}\\CMake\\bin;{tools}\\Ninja;{env[path]}"
    return env


def flags(kit):
    """The renderer's own flags. Struct layouts depend on every define."""
    database = kit.wicked/"compile_commands.json"
    for entry in json.loads(database.read_text()) if database.exists() else []:
        if Path(entry["file"]).name == "wiScene.cpp":
            words = [w.replace('"', "").replace("'", "") for w in re.findall(r"""(?:[^\s"']|"[^"]*"|'[^']*')+""", entry["command"])[1:]]
            words = [w for i, w in enumerate(words) if w != "-o" and words[i-1] != "-o"]
            return [w for w in words if w not in ("-c", "--", "-Winvalid-pch") and not w.endswith("wiScene.cpp") and not re.match(r"/F[od]|/FS", w)]
    raise SystemExit("Run core/build.py --setup first")


def command_file(target):
    return target.with_suffix(".cmd")


def inputs(depfile):
    text = depfile.read_text()
    if text.startswith("{"):
        return json.loads(text)["Data"]["Includes"]
    return [n.replace("\\ ", " ") for n in re.findall(r"(?:\\ |\S)+", re.sub(r"\\\n", " ", text).split(": ", 1)[1])]


def outdated(target, depfile, source, command):
    if not target.exists() or not depfile.exists():
        return True
    if not command_file(target).exists() or command_file(target).read_text() != " ".join(command):
        return True
    built = target.stat().st_mtime
    return any(not os.path.exists(n) or os.stat(n).st_mtime > built for n in [*inputs(depfile), str(source)])


def compile_all(kit):
    base = flags(kit)
    kit.objects.mkdir(parents=True, exist_ok=True)
    jobs = []
    sys.path.insert(0, str(here))
    import renderer
    sources = [*sorted((here/"native").glob("*.cpp")), *sorted((here/"extern").glob("*.c")), *renderer.run(kit.sdk, out)]
    for source in sources:
        target, dep = kit.objects/f"{source.stem}.o", kit.objects/f"{source.stem}.d"
        command = kit.compile(source, target, dep, base)
        if outdated(target, dep, source, command):
            command_file(target).unlink(missing_ok=True)
            jobs.append((source, command, target))

    def run(job):
        started = time.time()
        r = sp.run(job[1], env=kit.env, capture_output=True, text=True)
        if not r.returncode:
            command_file(job[2]).write_text(" ".join(job[1]))
        return job[0], r, time.time()-started
    failed = False
    with ThreadPoolExecutor(2) as pool:
        for source, r, seconds in pool.map(run, jobs):
            print(f"  {source.name:<16}{seconds:5.1f} s", flush=True)
            text = r.stderr+(r.stdout if "warning" in r.stdout or "error" in r.stdout else "")
            if r.returncode:
                failed = True
                print("\n".join(l for l in text.splitlines() if "error" in l)[:6000] or text[:3000])
            elif f"{here}" in text:
                print(text[:3000])
    if failed:
        raise SystemExit(1)
    return [kit.objects/f"{s.stem}.o" for s in sources], bool(jobs)


def link(kit, objects, changed):
    engine.mkdir(parents=True, exist_ok=True)
    target = engine/kit.library
    newest = max(p.stat().st_mtime for p in [*objects, *kit.archives()])
    if changed or not target.exists() or target.stat().st_mtime < newest:
        # A loaded library must not be overwritten in place, so link beside it and rename.
        part = target.with_suffix(".part")
        kit.link(part, objects)
        part.replace(target)
        print(f"  linked {target.name}, {target.stat().st_size//2**20} MB")


def lock(file):
    """One build or measurement at a time."""
    if WINDOWS:
        import msvcrt
        while True:
            try:
                file.seek(0)
                return msvcrt.locking(file.fileno(), msvcrt.LK_LOCK, 1)
            except OSError:
                print("Waiting for another build", flush=True)
    import fcntl
    fcntl.flock(file, fcntl.LOCK_EX)


def main():
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--setup", action="store_true")
    args.add_argument("--windows", action="store_true")
    a = args.parse_args()
    out.mkdir(parents=True, exist_ok=True)
    kit = Windows() if WINDOWS or a.windows else Linux()
    with (root/"out/measure.lock").open("a") as file:
        lock(file)
        if a.setup:
            kit.setup()
        started = time.time()
        link(kit, *compile_all(kit))
        import bind, stage
        stage.run(kit.sdk, engine)
        import scans
        scans.run(engine)
        bind.run(here/"native/api.h", here/"Ara/Native.g.cs")
        print(f"Runtime ready in {time.time()-started:.1f} s: {engine.relative_to(root)}")


if __name__ == "__main__":
    main()
