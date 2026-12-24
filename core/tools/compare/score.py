"""Every picture of the comparison against the truth: blender/bin/python score.py -> one line each, and out/score.csv. Run in the copy of this folder, after the pictures (README.md)."""
import sys, os, numpy as np
sys.path.insert(0, "."); from compare import load, curve, small; import flip_evaluator as flip
O = "out/"; views = ("hall", "statue", "table", "court", "lion"); rows = ["light,view,way,flip,dark,middle,bright"]
ways = {**{f"ara-{q}": (lambda q: lambda l, v: f"{O}ara/{q}-{l}-0{views.index(v)+1}-hdr.dds")(q) for q in ("ultra", "high", "norays", "medium", "low")},
        **{f"hdrp-{w}": (lambda w: lambda l, v: f"{O}unity/{l}-{v}-hdrp-{w}.npy")(w) for w in ("pv", "ss", "rt")}, **{f"unreal-{w}": (lambda w: lambda l, v: f"{O}unreal/{l}-{v}-unreal-{w}.exr")(w) for w in ("high", "highrt", "epic", "epicrt")}}
only = sys.argv[1:] or list(ways)
for l in ("day", "night"):
    for v in views:
        truth = load(f"truth/{l}-{v}.exr"); lum = truth @ [.2126, .7152, .0722]; k = .16 / np.exp(np.log(lum + 1e-4).mean()); t = curve(truth, k).astype(np.float32); lt = small(lum, 16)[..., 0]; q = np.quantile(lt, [1 / 3, 2 / 3])
        for w in only:
            p = ways[w](l, v)
            if not os.path.exists(p): continue
            a = np.nan_to_num(load(p)[..., :3].astype(np.float32)); a = a[::-1].copy() if w.startswith("hdrp") else a / 512 if w.startswith("unreal") and l == "night" else a  # Unity writes its rows from the bottom up; Unreal takes the night nine stops brighter
            m, e, _ = flip.evaluate(t, curve(a, k).astype(np.float32), "LDR"); r = small(a @ [.2126, .7152, .0722], 16)[..., 0] / np.maximum(lt, 1e-5)
            parts = [np.exp(np.log(np.maximum(r[c], 1e-3)).mean()) for c in (lt <= q[0], (lt > q[0]) & (lt <= q[1]), lt > q[1])]
            print(f"{l:6}{v:7}{w:14} FLIP {e:.4f}  " + "  ".join(f"{x:.2f}" for x in parts), flush=True); rows.append(f"{l},{v},{w},{e:.4f}," + ",".join(f"{x:.3f}" for x in parts))
            from PIL import Image; os.makedirs(O + "look", exist_ok=True); Image.fromarray((curve(a, k) * 255).astype(np.uint8)).save(f"{O}look/{l}-{v}-{w}.png")
        Image.fromarray((t * 255).astype(np.uint8)).save(f"{O}look/{l}-{v}-truth.png")
open(O + "score.csv", "w").write("\n".join(rows) + "\n")
