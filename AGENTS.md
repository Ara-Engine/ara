# Ara

A game engine in C# with a thin C++ layer over Wicked Engine and Jolt. Read [README.md](README.md) for the map and [core/GUIDE.md](core/GUIDE.md) before you write a game or change the engine. Search [core/API.md](core/API.md) instead of reading it.

The commands below are those of Linux. On Windows write `ara.cmd` for `./ara` and `python` for `python3`; a fresh clone needs `ara.cmd setup` once.

## Making a game

- Start from the example closest to the idea: `./ara new NAME --from wilds`. Copy from the examples freely.
- Look at the game after every visual change: `./ara shot . out.png --at 2`. Open the picture. "It builds" says nothing about how it looks. Use `--input` to play, `--look Robot` to see one thing, `--at 1..3` for a movement on one picture, `--do Class.Method` to begin at a moment, `--stats` for times. `ara show` shows a model with its size before you place it. As an MCP server (`ara mcp`) all this comes as tools, with a running game one can step through.
- Write `[Test]` methods for rules that matter and run `./ara test`. They play the real game at full speed.
- Missing something in the engine? Add it to `core/Ara` where every game gets it. Do not work around it in the game.

## Changing the engine

- `core/Ara/*.cs` builds with any game. After a change in `core/native`, `core/shaders`, `core/stage.py`, `core/renderer.py`, `core/models` or `core/sounds` run `python3 core/build.py`. C++ has to please three compilers: clang on Linux, clang for Windows (`python3 core/build.py --windows` on Linux tells within a minute; names such as `far` and `near` are taken there) and Visual C++ on Windows. Only Linux can build the Linux library, so releases are made there.
- `core/native/api.h` is the only border between C# and C++. `core/bind.py` writes `Native.g.cs` from it. Never edit that file.
- Everything on this machine that is being built with the engine reads `core/Ara` directly. Try larger changes on a copy of the folder and bring them back when they build.
- The figures in `core/models` are made, not drawn: `core/tools/cast.py` from Rocketbox avatars, `core/tools/forge.py` (knight, raider, ogre, goblin) from the same bodies, and `core/tools/moves.py` gives them all their movements. `core/tools/figures.txt` lists what `ara get` can make. Change those, not the .glb.
- The renderer in `out/wicked/upstream` stays as downloaded. Changes to it are text patches in `core/stage.py` (shaders) and `core/renderer.py` (C++), and each fails loudly when its place is gone. Struct layouts in its headers must not change.
- Run `./ara test core/tests` and the tests of the games you touched. After a change to light or materials capture `wilds`, `breach`, `coast`, `void`, `splash` and `bastion` by day and at night, and compare with before. Some of them once more with `ARA_RAYS=0`, which is what a card without ray tracing draws. `ara shot --truth` compares a picture with a path tracer: a change that is meant to look better should also bring its FLIP down. Large cards work on two queues at once: with `ARA_ONE_QUEUE=0` and `ARA_ONE_QUEUE=1` a picture has to look the same, in the rain too. Where it does not, something is read while it is still being drawn, see `roofs_first` in `core/renderer.py`. After a change to a compute shader `python3 core/tools/cost.py FILE` says how long it became and how many registers it takes, once a program ran with `ARA_COST=FILE`; only a run on the card itself says how fast it is. [core/tools/compare](core/tools/compare/README.md) repeats the comparison with Blender and Unreal.
- Adding a public type or method: write its `///` sentence, then `dotnet run --project core/tools/api` writes API.md again. Mention it in GUIDE.md if a game maker should know it.
- Keep names plain and short. Comments say what the code cannot.

## Rules

- `out/` holds everything generated, `.tools/` local SDKs. Both are ignored by Git.
- Pin what you download, keep its licence in `licenses/`, and use only content that may be shipped.
- Keep measurement inputs identical, verify the output and record device, settings, sample count and spread. Never run two measurements at once: use an exclusive flock on `out/measure.lock`, as `core/build.py` does itself. At most two compilation jobs.
- New work has no compatibility requirement.
- Questions are read-only. Do not start a server, publish anything or schedule more work without an explicit request.
- The transcript in `.local/` stays private.
