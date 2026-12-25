"""Graphics card time of every view: python times.py OUT WIDTH HEIGHT [way ...]. Runs the maps with -game, each three times on a card that nobody else uses, and keeps the quickest median; one line each in OUT/unreal-times.csv. The first half of the frames does not count"""
import csv, glob, os, shutil, statistics as st, subprocess, sys
here = os.path.dirname(os.path.abspath(__file__)); sys.path[:0] = [here, f"{here}/.."]; from ways import cvars, WAYS; import quiet
out, w, h = sys.argv[1], sys.argv[2], sys.argv[3]; ways = sys.argv[4:] or list(WAYS); ue = r"C:\Program Files\Epic Games\UE_5.7\Engine\Binaries\Win64\UnrealEditor-Cmd.exe"; rows = [] if not os.path.exists(f"{out}/unreal-times.csv") else open(f"{out}/unreal-times.csv").read().splitlines()[1:]
def run(way, light, view):
    folder = f"{here}/Saved/Profiling/CSV"; shutil.rmtree(folder, ignore_errors=True)
    words = ",".join([f"{k} {v}" for k, v in cvars(way).items()] + ["r.GPUStatsEnabled 1", "r.GPUCsvStatsEnabled 1", "csvprofile frames=1500"])
    try: subprocess.run([ue, f"{here}/Hall.uproject", f"/Game/Maps/{light}_{view}", "-game", "-RenderOffscreen", "-windowed", f"-ResX={w}", f"-ResY={h}", "-ForceRes", "-unattended", "-NoSplash", "-NoSound", "-NoCrashDialog", "-csvCompression=0", "-ExitAfterCsvProfiling", f"-ExecCmds={words}", f"-abslog={out}/unreal-{way}-{light}-{view}.log"] + ([] if way.endswith("rt") else ["-noraytracing"]), timeout=240, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    except subprocess.TimeoutExpired: print("TOO LONG", way, light, view, flush=True); return
    files = glob.glob(f"{folder}/*.csv")
    if not files: print("NO NUMBERS", way, light, view, flush=True); return
    shutil.copy(files[0], f"{out}/unreal-{way}-{light}-{view}.csv"); g = []
    for r in csv.DictReader(open(files[0], errors="replace")):
        try: g.append(float(r["GPUTime"]))
        except (ValueError, KeyError, TypeError): pass
    g = sorted(g[len(g) // 2:]); return st.median(g), st.mean(g), g[len(g) * 95 // 100], len(g)
for way in ways:
    for light in ("day", "night"):
        for view in ("hall", "statue", "table", "court", "lion"):
            if any(r.startswith(f"{light},{way},{view},{w},") for r in rows): continue
            all = []
            for _ in range(3): quiet.wait(); all += [r] if (r := run(way, light, view)) else []
            if not all: continue
            m, mean, slow, n = min(all); rows.append(f"{light},{way},{view},{w},{h},{m:.3f},{mean:.3f},{slow:.3f},{n}"); print(rows[-1], "medians", *(f"{r[0]:.3f}" for r in sorted(all)), flush=True)
            open(f"{out}/unreal-times.csv", "w").write("\n".join(["light,way,view,width,height,gpu_ms,gpu_ms_mean,gpu_ms_95,frames"] + rows) + "\n")
