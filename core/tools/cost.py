"""What the driver says of compute shaders: python3 core/tools/cost.py FILE [NAME...] after a program ran with ARA_COST=FILE. Registers are what counts most on NVIDIA's cards: the fewer, the more pixels are in work at a time."""
import pathlib, sys

spirv = pathlib.Path(sys.argv[2] if len(sys.argv) > 2 and pathlib.Path(sys.argv[2]).is_dir() else pathlib.Path(__file__).resolve().parents[2]/"out/core/engine/spirv")
names = {}
for file in spirv.glob("*CS*.cso"): names.setdefault(str(file.stat().st_size), []).append(file.stem)
for line in open(sys.argv[1]):
    size, *rest = line.rstrip("\n").split("\t")
    name = " or ".join(names.get(size, ["?"]))
    if len(sys.argv) < 3 or any(part in name for part in sys.argv[2:]): print(f"{name:32}", *rest, sep="  ")
