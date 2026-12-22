# Ara

A game engine for people and AI agents to build big games with. You write C#, press save, and see it. The land, the sky, the light, physics, people, sound, effects, destruction and an editor are there from the first line.

![Wilds: a village in an open valley](docs/pictures/wilds.jpg)

| | |
|---|---|
| ![Breach](docs/pictures/breach.jpg) | ![Void](docs/pictures/void.jpg) |
| ![Coast](docs/pictures/coast.jpg) | ![Splash](docs/pictures/splash.jpg) |
| ![Bastion](docs/pictures/bastion.jpg) | ![The editor](docs/pictures/editor.jpg) |

These are pictures of the examples in [`games/`](games). Each is a complete small game, a test of the engine, and a template to start from:

| Example | What it shows |
|---|---|
| `start` | The least you need: a character, grass, things to push |
| `wilds` | An open world. A valley with a river, lakes, a village, day and night, riding, sailing, gliding, swimming, footprints in the snow |
| `breach` | First person shooter. Guards that take cover, walls that break where they are hit, buildings that fall |
| `coast` | A seafront road in sun, rain and storm: rivals, tyres, spray, standing water, dents |
| `void` | A fleet battle in space with pilots, capital ships that come apart, planets |
| `splash` | A party game for one to eight over the network: robots shove each other off a platform that sinks into the sea |
| `bastion` | Tower defence seen from above: a castle, three kinds of towers, a hundred and more attackers on the road at once |

## Start

```sh
./ara setup                       # once: gets and builds what is missing
./ara new MyGame --from wilds     # or start, breach, coast, void, splash, bastion, blank
cd MyGame
../ara edit                       # F5 plays, Esc comes back
../ara shot . out.png --at 2      # a picture without a window: this is how an AI looks at its work
../ara find doctor                # people, animals, scans and sounds that can be fetched by name
../ara pack                       # a folder and a zip that run on a PC with nothing installed
```

On Windows it is `ara.cmd`. **[core/GUIDE.md](core/GUIDE.md) explains everything in one read.** [core/API.md](core/API.md) lists every type and method, to search.

## How it is built

```
core/Ara/         the engine that games use, in C#: world, components, players, effects, interface, editor
core/native/      a thin C++ layer over the renderer, physics, sound and text. api.h is the whole border
core/shaders/     surfaces, sky, rain, interface. core/stage.py and core/renderer.py patch the renderer
core/models/      people and animals that move; core/sounds/, core/effects/, core/fonts/
core/tests/       68 checks of what games rely on:  ./ara test core/tests
games/            the examples
```

- **The game is a normal .NET 10 program.** The engine is a library it calls. There is no plugin, no special build and no engine loop to fight.
- **Fixed ticks.** Game logic runs 60 times a second, pictures are blended between ticks. The same input gives the same game, so tests can play it at once.
- **One way to look at everything.** `--shot`, `--film`, `--input`, `--at`, `--eye`, `--set`, `--stats`, `--buffer` work for every game, with no window and no display.
- **Everything looks right without tuning.** Bounced light, sky light, reflections, contact shadows, rain that wets surfaces and dust with the colour of the soil come from what things are made of.
- **Rendering** is [Wicked Engine](https://github.com/turanszkij/WickedEngine) 0.72 on Vulkan with fixes and additions in about seventy of its files, physics is Jolt. `core/GUIDE.md` says how to add your own surfaces.

After a change in `core/native`, `core/shaders`, `core/stage.py` or `core/renderer.py` run `python3 core/build.py`; it takes about half a minute. Changes in `core/Ara` build with the game, in about two seconds. `python3 core/build.py --windows` makes the Windows library on Linux.

## Speed

Milliseconds of the graphics card for one picture at 1920×1080, December 2026, taken from `--stats` at the moment named. The small chip is a Radeon 760M, the graphics inside a Ryzen 5 7640HS with no memory of its own: the middle of three runs, which differ by less than 10 %. The RTX 4070 SUPER numbers are one run each of the packed games, on a PC with other programs open.

| Example | Moment | 760M High | 760M Medium | 760M Low | RTX 4070 SUPER High |
|---|---|---|---|---|---|
| `start` | after 4 s | 46.6 | 30.2 | 18.2 | 7.3 |
| `wilds` | the valley, 6 s | 58.4 | 37.0 | 24.0 | 10.5 |
| `breach` | in the compound, 4 s | 47.5 | 30.1 | 19.0 | 8.3 |
| `coast` | on the grid when dry, 6 s | 41.8 | 29.0 | 20.2 | 6.7 |
| `coast` | on the grid in rain, 6 s | 57.0 | 41.4 | 27.7 | 9.6 |
| `coast` | the race in rain, 24 s | 58.8 | 42.5 | 29.9 | 9.7 |
| `void` | the last battle, 30 s | 26.0 | 18.4 | 10.4 | 3.9 |
| `splash` | the first round, 6 s | 41.8 | 26.8 | 17.4 | 6.5 |
| `bastion` | the last wave, 14 towers, 7 s | 57.0 | 34.5 | 21.3 | 12.3 |

A window picks a quality for the card by itself, and players can change it. Start to the first picture takes 1 to 4 seconds on Linux once shaders are ready. The very first start compiles them and takes up to a minute.

## What it does not do

- Network games need a host the others can reach: no relay server, no matchmaking, no protection against cheating.
- No split screen. Several gamepads on one machine are read apart.
- Windows and Linux on PCs only. No consoles, phones, browsers or macOS.
- No visual scripting. Logic is C#.

## The earlier Ara

Until December 2026 this repository held an engine written in Rust. It is on the branch [`old-main`](../../tree/old-main), with its pull requests. This engine shares no code with it.

## Licence

Ara is licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), whichever you prefer. Third party code and content keep their own licences: [licenses/](licenses). Scans, props and textures from Poly Haven are CC0. People and animals come from Microsoft Rocketbox under MIT. `ara pack` copies the notices along.
