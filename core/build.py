#!/usr/bin/env python3
"""Build the native runtime into out/core/engine. Games never run this, only engine changes do.

  core/build.py            compile what changed, link, stage shaders, regenerate the C# bindings
  core/build.py --setup    also build the pinned renderer first (about ten minutes, once; ARA_JOBS=8 compiles eight files at a time instead of two)
  core/build.py --windows  on Linux: make the Windows library too, for ara pack --for windows
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess as sp
import sys
import time
import urllib.request
import zipfile

here = Path(__file__).resolve().parent
root = here.parent
out = root/"out/core"
engine = out/"engine"
WICKED = "42f03d3b89adf2afe6087555b8d96e6399a24dd2"
WINDOWS = os.name == "nt"
JOBS = int(os.environ.get("ARA_JOBS", 2))  # files compiled at once, each with up to 1.5 GB
if WINDOWS and not sys.flags.utf8_mode:
    raise SystemExit(sp.call([sys.executable, "-X", "utf8", *sys.argv]))
LLVM = root/".tools/llvm/usr/lib/llvm-21/bin"
PACKAGES = {"main/g/glibc/libc6_2.35-0ubuntu3_amd64.deb": "ea9a27e0ebdd0cfc9c750d94f8074f3a35d1f97dcc77ae04c370fb498a6b6db2",
            "main/g/glibc/libc6-dev_2.35-0ubuntu3_amd64.deb": "cc37cab5c60bcfe4bbf289a8002f369949a41ed46e8b51a0503a001099370c56",
            "main/libx/libxcrypt/libcrypt-dev_4.4.27-1_amd64.deb": "a79be2f6e45823dcc09e04d5e98c88ec88d07d5b8895d05b875a8ade8b345efa",
            "main/g/gcc-12/libgcc-12-dev_12-20220319-1ubuntu1_amd64.deb": "a83374135068a144b49e9a3e518c6efc3a8f566b67a63610086318a17b299ccc",
            "universe/g/gcc-12/libstdc++-12-dev_12-20220319-1ubuntu1_amd64.deb": "27767620a793cd97f58580e795592aa8f49122116f74b45fa8a5fc9ad62eb07e",
            "main/l/linux/linux-libc-dev_5.15.0-25.25_amd64.deb": "1b2a93020593c9e94a25f750ce442da5a6e8ff48a20f52cec92dfc3fa35336d8",
            "universe/libs/libsdl2/libsdl2-dev_2.32.10+dfsg-6_amd64.deb": "b8e94803098e9299afc031fb898d0908387d88308eb62ea239918f455c69e985"}
OPTIONS = ["-DCMAKE_BUILD_TYPE=Release", "-DWICKED_EDITOR=OFF", "-DWICKED_TESTS=OFF", "-DWICKED_IMGUI_EXAMPLE=OFF",
           "-DWICKED_WINDOWS_TEMPLATE=OFF", "-DWICKED_LINUX_TEMPLATE=OFF", "-DCMAKE_EXPORT_COMPILE_COMMANDS=ON"]


def upstream(repo):
    """The pinned revision of the renderer, without its editor and samples."""
    if (repo/"WickedEngine").is_dir():
        return
    repo.mkdir(parents=True, exist_ok=True)
    for command in (["init", "-q"], ["remote", "add", "origin", "https://github.com/turanszkij/WickedEngine.git"], ["config", "core.autocrlf", "false"], ["config", "core.eol", "lf"],
                    ["sparse-checkout", "set", "WickedEngine"], ["fetch", "--depth=1", "--filter=blob:none", "origin", WICKED], ["checkout", "--detach", WICKED]):
        sp.run(["git", "-C", str(repo), *command], check=True)


def stop(message):
    raise SystemExit(message)


def download(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "asset-fetch/1.0"})).read()


def pinned(data, digest, name):
    if hashlib.sha256(data).hexdigest() != digest:
        raise SystemExit(f"{name} is not the pinned file")


class Linux:
    """Clang with the C and C++ libraries of Ubuntu 22.04, so that games start on every Linux from 2022 on and not only on systems as new as this one."""
    library = "libara.so"
    sdk = root/"out/wicked/upstream/WickedEngine"
    wicked, objects = out/"wicked-linux", out/"obj-linux"
    deps = root/"out/wicked/deps/usr"    # the headers of SDL
    system = root/"out/linux-sdk/root"
    sdl = root/"out/linux-sdk/libSDL2-2.0.so.0"

    def __init__(self):
        self.env = dict(os.environ)
        base = self.deps/"include/x86_64-linux-gnu"
        self.old = [f"--sysroot={self.system}", f"--gcc-install-dir={self.system}/usr/lib/gcc/x86_64-linux-gnu/12"]
        self.usual = ["-fPIC", "-fvisibility=hidden", f"-isystem{base}", f"-isystem{base}/SDL2"]

    def compiler(self, name):
        local = LLVM/name
        found = str(local) if local.exists() else shutil.which(name) or shutil.which(f"{name}-21")
        return found or stop(f"Install clang and lld first, version 16 or later: {name} is missing")

    def fetch(self):
        """The renderer, and beside it the build tools, SDL and the older system libraries to link with. Nothing is installed."""
        base = self.sdk.parent.parent
        upstream(self.sdk.parent)
        if not (base/"tools").is_dir():
            sp.run([sys.executable, "-m", "pip", "install", "--no-cache-dir", "--target", str(base/"tools"), "cmake==3.31.10", "ninja==1.13.0"], check=True)
        for name, digest in PACKAGES.items():
            sdl = "sdl2" in name
            target = self.deps.parent if sdl else self.system
            stamp = target/f".{name.split('/')[-1]}"
            if stamp.exists():
                continue
            target.mkdir(parents=True, exist_ok=True)
            package = target.parent/name.split("/")[-1]
            package.write_bytes(download(f"http://archive.ubuntu.com/ubuntu/pool/{name}"))
            pinned(package.read_bytes(), digest, package.name)
            sp.run(["dpkg-deb", "-x", str(package), str(target)], check=True)
            package.unlink()
            stamp.touch()
        if not self.sdl.exists():
            # Loads X11, Wayland, PulseAudio and PipeWire when it finds them. The one of a distribution needs all of them.
            data = download("https://files.pythonhosted.org/packages/2b/1c/91fb667c3968b420de5dd76e840259b44b876b6fc84c5889151633fcc06e/pysdl2_dll-2.32.10-py2.py3-none-manylinux_2_28_x86_64.whl")
            pinned(data, "1e6139e3ce832d95d8376b77f4c9288bef34d6b131f844f2a5fcc8873ce8e6da", "SDL 2.32.10 for Linux")
            self.sdl.write_bytes(zipfile.ZipFile(io.BytesIO(data)).read("sdl2dll/dll/libSDL2-2.0.so"))
            self.sdl.chmod(0o755)
        link = self.deps/"lib/x86_64-linux-gnu/libSDL2-2.0.so.0.3200.10"
        link.unlink(missing_ok=True)
        link.symlink_to(self.sdl)

    def setup(self):
        """Position-independent renderer archives, so they can live in a shared library."""
        for name in ("clang", "clang++", "ld.lld"):
            self.compiler(name)
        self.fetch()
        env = dict(self.env, PATH=cmake_path())
        flags = " ".join([*self.old, *self.usual])
        sp.run(["cmake", "-S", self.sdk.parent, "-B", self.wicked, "-G", "Ninja", *OPTIONS, f"-DCMAKE_C_COMPILER={self.compiler('clang')}", f"-DCMAKE_CXX_COMPILER={self.compiler('clang++')}",
                f"-DSDL2_DIR={self.deps}/lib/x86_64-linux-gnu/cmake/SDL2", f"-DCMAKE_C_FLAGS={flags}", f"-DCMAKE_CXX_FLAGS={flags}", "-DCMAKE_EXE_LINKER_FLAGS=-fuse-ld=lld -static-libgcc -static-libstdc++ -Wl,--allow-shlib-undefined",
                "-DCMAKE_CXX_FLAGS_RELEASE=-O2 -DNDEBUG", "-DCMAKE_C_FLAGS_RELEASE=-O2 -DNDEBUG", "-DWICKED_PIC=ON"], env=env, check=True)
        sp.run(["cmake", "--build", self.wicked, "--target", "WickedEngine_ext_shaders", f"-j{JOBS}"], env=env, check=True)

    def compile(self, source, target, dep, base):
        first = [self.compiler("clang"), "-O2", "-DNDEBUG", *self.old, *self.usual] if source.suffix == ".c" else [
            *base, *(f"-I{d}" for d in (self.sdk, here/"native", here/"extern")), "-Wextra", *(f"-Wno-{w}" for w in ("unused-parameter", "missing-field-initializers", "deprecated-copy", "nontrivial-memcall"))]
        if source.suffix != ".c":
            first.insert(0, self.compiler("clang++"))
        return [*first, "-MMD", "-MF", str(dep), "-c", str(source), "-o", str(target)]

    def archives(self):
        return [self.wicked/"WickedEngine"/n for n in ("libWickedEngine.a", "libJolt.a", "LUA/libLUA.a", "Utility/libUtility.a", "Utility/FAudio/libFAudio.a")]

    def link(self, target, objects):
        sp.run([self.compiler("clang++"), *self.old, "-fuse-ld=lld", "-shared", "-o", str(target), *map(str, objects), "-Wl,--start-group", *map(str, self.archives()), "-Wl,--end-group",
                str(self.sdl), "-static-libstdc++", "-static-libgcc", "-pthread", "-Wl,--gc-sections", "-Wl,--no-undefined",
                "-Wl,--exclude-libs,ALL", "-Wl,-Bsymbolic", "-Wl,-rpath,$ORIGIN"], check=True)
        shutil.copy2(self.sdl, engine)


class Windows:
    """Visual C++ on Windows. On Linux, clang-cl with a copy of its headers and libraries, so one machine can make games for both."""
    library = "ara.dll"
    sdk = root/("out/windows/wicked/WickedEngine" if WINDOWS else "out/wicked/upstream/WickedEngine")
    wicked, objects = out/"wicked-windows", out/"obj-windows"
    sdl = root/"out/windows/SDL2-2.32.10"
    system = root/"out/windows-sdk"      # laid out like the installed ones: "VC/Tools/MSVC/VERSION" and "Windows Kits/10"

    def __init__(self):
        if WINDOWS:
            os.environ.update(developer_shell())  # not only for the child: Windows looks for a program on the path of the one that starts it
        self.env = dict(os.environ)
        if WINDOWS:
            self.cl, self.linker, self.extra = "cl", "link", []
        else:
            self.cl, self.linker = str(LLVM/"clang-cl"), str(LLVM/"lld-link")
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
            data = download("https://github.com/libsdl-org/SDL/releases/download/release-2.32.10/SDL2-devel-2.32.10-VC.zip")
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
        sp.run(["cmake", "--build", self.wicked, "--target", "WickedEngine_ext_shaders", f"-j{JOBS}"], env=env, check=True)

    def compile(self, source, target, dep, base):
        first = [self.cl, "/nologo", "/O2", "/DNDEBUG", "/D_CRT_SECURE_NO_WARNINGS", "/MT", *self.extra] if source.suffix == ".c" else [
            self.cl, *base, *(["/D_CRT_SECURE_NO_WARNINGS", "/wd4244", "/wd4267"] if WINDOWS else []), *(f"/I{d}" for d in (self.sdk, self.sdl/"include", here/"native", here/"extern"))]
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
    with ThreadPoolExecutor(JOBS) as pool:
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
