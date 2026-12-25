<p align="center"><img alt="Ara" src="core/brand/ara-engine.svg" width="112"></p>

<h1 align="center">Ara</h1>

A game engine for people and AI agents to build big games with. You write C#, press save, and see it. The land, the sky, the light, physics, people, sound, effects, destruction, networking and an editor are there from the first line. An agent works on it as well as a person does: every change is seen as a picture seconds later, without a window.

![Wilds: a village in an open valley](docs/pictures/wilds.jpg)

| | |
|---|---|
| ![Breach](docs/pictures/breach.jpg) | ![Void](docs/pictures/void.jpg) |
| ![Coast](docs/pictures/coast.jpg) | ![Splash](docs/pictures/splash.jpg) |
| ![Ember](docs/pictures/ember.jpg) | ![Burrow](docs/pictures/burrow.jpg) |
| ![Museum](docs/pictures/museum.jpg) | ![Works](docs/pictures/works.jpg) |
| ![Bastion](docs/pictures/bastion.jpg) | ![Foundry](docs/pictures/foundry.jpg) |
| ![Lantern](docs/pictures/lantern.jpg) | ![Editor](docs/pictures/editor.jpg) |

These are pictures of the examples in [`games/`](games). Each is a complete small game, a test of the engine, and a template to start from:

| Example | What it shows |
|---|---|
| `start` | The least you need: a character, grass, things to push |
| `wilds` | An open world. A valley with a river, lakes, a village, day and night, riding, sailing, gliding, swimming, footprints in the snow |
| `breach` | First person shooter. Guards that take cover, walls that break where they are hit, buildings that fall |
| `coast` | A seafront road in sun, rain and storm, for up to four at one screen: rivals, tyres, spray, standing water, dents |
| `void` | A fleet battle in space with pilots, capital ships that come apart, planets |
| `splash` | A party game for one to eight, at one screen, over the network or both: robots shove each other off a platform that sinks into the sea |
| `bastion` | Tower defence seen from above: a castle, three kinds of towers, a hundred and more attackers on the road at once |
| `ember` | Sword and shield against enemies with minds of their own, a companion, a ruined abbey at dusk, and a last fight in two halves |
| `burrow` | First person, under ground: dig anywhere for coal, ore and five embers, set lamps, keep warm, and mind the worm |
| `museum` | First person horror. Five clocks to wind in a museum at night, and a suit of armour that walks whenever nobody looks at it |
| `foundry` | Liquids, fire and steam that move by themselves. A shift at a casting line: molten iron runs down a channel, through gates and into moulds, spills if you are careless, and hisses in the water |
| `works` | A factory on a red planet: belts that carry every single item, smelters, assemblers, power, dust storms, undo, saving, and a rocket at the end. An AI agent that had never seen the engine built it in 25 minutes |
| `lantern` | 2D. A platformer in a dark wood with pixel art, soft light and shadows, water, enemies and a last fight |

## Start

**With the Hub**, a program that gets the engine, makes games from the examples or from an idea, opens them and hands them to your coding agent: download it from [Releases](../../releases) (tags that start with `v`; the others belong to the earlier Ara), or run `dotnet run --project core/hub` here. From then on it fetches new versions of itself and of the engine by itself. A game stays with the engine it was made with until you move it.

![The Hub](docs/pictures/hub.jpg)

**With the command line**, from this repository:

```sh
./ara setup                       # once: gets .NET if it is missing and builds the native part. ARA_JOBS=8 uses eight cores for it
./ara new MyGame --from wilds     # or start, breach, coast, void, splash, bastion, works, ember, burrow, museum, foundry, lantern, blank
cd MyGame
../ara edit                       # F5 plays, Esc comes back
../ara shot . out.png --at 2      # a picture without a window: this is how an AI looks at its work
../ara find old chair chairs.png  # 670 free models, people and animals, and 870 surfaces, with pictures
../ara surface photo.jpg OldWall  # a surface without seams from one photo, with its relief
../ara pack                       # a folder and a zip that run on a PC with nothing installed
```

`./ara setup` builds the native part with clang and lld on Linux (version 16 or later, `sudo apt install clang lld python3-pip`) and with Visual C++ and Python on Windows. The Hub needs none of them.

On Windows it is `ara.cmd`. **[core/GUIDE.md](core/GUIDE.md) explains everything**, and `./ara guide sea` prints what it says about one topic. [core/API.md](core/API.md) lists every type and method, `./ara api Vehicle` searches it.

## With an AI agent

Every new game holds what an agent needs: an `AGENTS.md`, and a `.mcp.json` with the tools of `ara mcp`. The loop is short. A change in code is on a picture 4 to 11 seconds later, build included, and values tried in a running game show at once. In one test an agent made a complete small game from one sentence in 16 minutes.

| It wants to | It uses |
|---|---|
| see | `shot` from any place at any second with any input, nine moments on one picture, one thing from its best side |
| play | `play` and `step`: a game that stands still between its moves, with every value to read and change |
| hear | `hear`: a picture of the sound, how loud each group is, what was played when and how far away |
| find mistakes | `check`: things in the air, in the ground or twice in one place, surfaces that flicker, missing files, texts that are cut or lie on each other, with a picture of each |
| know what the player saw | `--replay last`: every game keeps what the player did and plays it again to the tick. "It broke just now" is enough of a report |
| find out why | `frame`: one picture pass by pass with times and pictures, or one pixel: what is there, which lamps reach it, and what each pass did to it |
| find models and surfaces | `models`: 670 free models and 870 scanned surfaces by words, with their pictures, and people and animals that already move. `surface` grows a new one from a single photo |

![ara check shows each mistake it found](docs/pictures/check.jpg)

## What is in it

- **Places.** Lands with erosion, rivers, lakes, an ocean, planets, roads, forests and meadows up to the horizon, weather that wets and snows things in, day and night, and thirty materials that need no textures. Mountains look like rock from any distance and never like a repeated photo.
- **Surfaces.** 870 scanned ones to search, and any photo becomes one without seams, with its relief.
- **Buildings.** Houses from a floor plan in a few lines: rooms, doors that open for players and walkers, windows, lamps, signs, and light that comes in through the glass and stays out of closed rooms.
- **Light.** Bounced light without baking, worked out for every pixel, that follows a switch within half a second. Reflections of what is off the screen too, shadows that soften with distance, volumetric fog and clouds, a look for each place. The rays run on ray tracing hardware where the card has it and in compute shaders where it has not, with the same picture.
- **Detail.** Scans with millions of triangles go in as they are. Every part of them is drawn just as fine as can be seen, so a thousand such statues in one picture are no problem.
- **Liquids, fire and steam.** They move by themselves on the graphics card: water that fills a tank and leaks through the hole you shot in it, molten iron that runs down a channel, cools and glows on what it touches, smoke that finds its way out through a door. Moving things push them and are carried by them, and code can ask how many litres are where.
- **Digging.** Any land can be dug and filled, by a player or by a shell, down to caves with ore. Asteroids and small planets too, and worlds of blocks.
- **People and animals.** Figures of many trades with a shared set of movements, movement graphs, feet on the ground, hands on things, faces that speak, capes and tails that swing, ragdolls that get up again.
- **Minds.** Enemies and companions that see, hear, remember, take turns and flank, described in a few lines, and sword fights with parries and weight.
- **Play.** First and third person, cars, boats, planes, gliders, riding, guns and explosions, walls that break where they are hit and buildings that fall, dents, cloth, water that carries.
- **Sound.** Steps, knocks, engines, rain and wind come from what things are made of. Walls muffle, rooms echo, groups duck each other, music has layers.
- **Stories.** Conversations with conditions and choices in plain text files, films with a timeline, videos, subtitles, interface texts in 21 languages, with their own scripts and from right to left.
- **2D.** Pixel art from Aseprite and Tiled, tile maps with rules, soft light with shadows, water, particles, platform movement that forgives.
- **Together.** Up to four people at one screen and eight over a network, with code written for one. Each machine moves what is its own, the others see it smoothly, and the same game plays alone. Vehicles, health, shots and broken walls are shared already.
- **For players.** Settings, moved keys, gamepads, a pause menu, saves, a console, mods.

## The editor

![The film panel of the editor](docs/pictures/editor.jpg)

Everything built in code can be looked at, moved and changed, everything built here can be saved as a scene. There are panels for assets, a library of free models, materials, terrain and tile map painting, films with a timeline, movements as a graph, weather, the look of the picture, a profiler, a frame debugger, a console and a list of what looks wrong. A scene can stand in another as often as you like, and each copy keeps only what differs. New C# code comes in while it stays open.

## How it is built

```
core/Ara/         the engine that games use, in C#: world, components, players, effects, interface, editor
core/native/      a thin C++ layer over the renderer, physics, sound and text. api.h is the whole border
core/shaders/     surfaces, sky, rain, interface. core/stage.py and core/renderer.py patch the renderer
core/models/      people and animals that move; core/sounds/, core/effects/, core/fonts/
core/tests/       more than 220 checks of what games rely on:  ./ara test core/tests
core/cli/         the ara command and the tools for agents; core/hub/ is the Hub, itself made with Ara
games/            the examples
```

- **The game is a normal .NET 10 program.** The engine is a library it calls. There is no plugin, no special build and no engine loop to fight.
- **Fixed ticks.** Game logic runs 60 times a second, pictures are blended between ticks. The same input gives the same game, so tests can play it at once.
- **One way to look at everything.** `--shot`, `--film`, `--input`, `--at`, `--eye`, `--set`, `--stats`, `--replay` work for every game, with no window and no display.
- **Everything looks right without tuning.** Bounced light, sky light, reflections, contact shadows, rain that wets surfaces and dust with the colour of the soil come from what things are made of.
- **Rendering** is [Wicked Engine](https://github.com/turanszkij/WickedEngine) 0.72 on Vulkan with fixes and additions in about seventy of its files, physics is Jolt. `core/GUIDE.md` says how to add your own surfaces.

After a change in `core/native`, `core/shaders`, `core/stage.py` or `core/renderer.py` run `python3 core/build.py`; it takes about half a minute. Changes in `core/Ara` build with the game, in about two seconds. `python3 core/build.py --windows` makes the Windows library on Linux.

## Speed

Milliseconds of the graphics card for one picture at 1920×1080 with 0.2.3, December 2026, taken from `--stats` at the moment named. The small chip is a Radeon 760M, the graphics inside a Ryzen 5 7640HS with no memory of its own; it had one or two runs each, and the next one differs by up to 10 %. The RTX 4070 SUPER ran on Windows, three or more times each, and the quickest counts.

| Example | Moment | 760M High | 760M Medium | 760M Low | RTX 4070 SUPER High |
|---|---|---|---|---|---|
| `start` | after 4 s | 40.3 | 27.5 | 19.8 | 4.2 |
| `wilds` | the valley, 6 s | 54.2 | 33.2 | 24.0 | 6.2 |
| `breach` | in the compound, 4 s | 45.0 | 29.7 | 19.1 | 5.2 |
| `coast` | on the grid when dry, 6 s | 42.0 | 30.7 | 21.3 | 5.2 |
| `coast` | on the grid in rain, 6 s | 64.0 | 47.7 | 32.9 | 7.8 |
| `coast` | the race in rain, 24 s | 77.3 | 58.5 | 41.9 | 8.3 |
| `void` | the last battle, 30 s | 29.8 | 22.1 | 15.1 | 3.7 |
| `splash` | the first round, 6 s | 55.3 | 41.2 | 32.0 | 6.1 |
| `bastion` | the last wave, 14 towers, 7 s | 48.1 | 31.6 | 22.7 | 7.0 |
| `ember` | a fight in the court, 6 s | 53.3 | 32.7 | 21.2 | 5.9 |
| `burrow` | in the snow, 9 s | 49.1 | 34.0 | 23.3 | 6.0 |
| `burrow` | in a cave by lamplight, 8 s | 44.5 | 28.0 | 17.9 | 5.4 |
| `museum` | in the hall by flashlight, 5 s | 50.4 | 31.3 | 19.4 | 6.7 |
| `foundry` | iron runs into the moulds, 21 s | 43.8 | 28.8 | 17.9 | 6.5 |
| `works` | a factory at noon, 3 s | 27.4 | 19.9 | 11.8 | 4.0 |

A window picks a quality for the card by itself, and players can change it. Start to the first picture takes 1 to 6 seconds on both systems. The very first start on a computer compiles the shaders it needs, which took 13 seconds here and 23 on the PC with Windows; the rest follows in the background while the game runs, and all games share them.

## Next to Unreal and Unity

One room with 5.69 million triangles, sun, sky and lamps, from one file and with the same light in lux and lumens, drawn by Ara, Unreal Engine 5.7 and Unity 6.7, and by Blender Cycles with 4096 paths of light a pixel, which is what it should look like.

![The room path traced, in Ara, in Unreal and in Unity](docs/pictures/compare.jpg)

FLIP says how different a picture looks to the eye from the path traced one: 0 is the same, 1 is another picture. Each number is the mean of five views. The times are an RTX 4070 SUPER at 2560×1440. Other programs used the card now and then, so every view ran several times on two days, and the quickest run counts, for Ara and Unreal alike; of Unity's 400 pictures the quickest 40.

With ray tracing hardware:

| | FLIP by day | FLIP at night | By day | At night |
|---|---|---|---|---|
| Ara High | 0.128 | 0.108 | 4.4 ms | 5.8 ms |
| Ara Ultra | **0.123** | **0.106** | 5.4 ms | 6.7 ms |
| Unreal 5.7 High | 0.201 | 0.208 | 6.1 ms | 8.5 ms |
| Unreal 5.7 Epic | 0.159 | 0.221 | 8.3 ms | 11.2 ms |
| Unity 6.7 HDRP, ray traced | 0.334 | 0.152 | 25.7 ms | 37.5 ms |

Without it, as on an older card. Ara High follows the same rays through the same triangles in compute shaders, so the picture stays the same and only the time changes. Unreal's software Lumen follows rays through simplified distance fields.

| | FLIP by day | FLIP at night | By day | At night |
|---|---|---|---|---|
| Ara High | **0.129** | **0.109** | 5.8 ms | 7.3 ms |
| Ara Medium | 0.227 | 0.133 | 3.1 ms | 3.6 ms |
| Ara Low | 0.228 | 0.138 | 2.2 ms | 2.3 ms |
| Unreal 5.7 High | 0.446 | 0.202 | 6.0 ms | 8.9 ms |
| Unreal 5.7 Epic | 0.401 | 0.202 | 9.1 ms | 11.4 ms |
| Unity 6.7 HDRP, screen space | 0.279 | 0.130 | 22.3 ms | 32.5 ms |
| Unity 6.7 HDRP, baked probes | 0.273 | 0.129 | 13.0 ms | 23.2 ms |

High, Ultra and both other engines draw every pixel here. Medium and Low draw fewer and work out the rest from the pictures before. In a game High does so too above 2.4 million pixels, which makes it faster than in this table.

So Ara comes nearest to the path tracer in both tables, and with ray tracing hardware Ara High is also the quickest: about a quarter less time than Unreal High by day and a third less at night, and little more than half the time of Unreal Epic, which comes closer to the truth by day than Unreal High. Without that hardware it takes about as long as Unreal High by day and less at night. One room is not every game: Unreal draws finer shade in the folds of the statue and is a little closer in the garden, it ran from its editor's program instead of a packed game, and Unity has nothing like Nanite, so it draws every triangle of the two scanned statues. Each view by itself, everything needed to repeat this and what went wrong on the way is in [core/tools/compare](core/tools/compare).

In your own game `ara shot . out.png --truth` puts a path traced picture of the same moment beside Ara's, and says how far apart the two are.

## What it does not do

- Network games need a host the others can reach: no relay server, no matchmaking, no protection against cheating.
- Windows and Linux on PCs only. No consoles, phones, browsers or macOS.
- No visual scripting. Logic is C#.

## The earlier Ara

Until December 2026 this repository held an engine written in Rust. It is on the branch [`old-main`](../../tree/old-main), with its pull requests. This engine shares no code with it.

## Licence

Ara is licensed under [MIT](LICENSE-MIT) or [Apache-2.0](LICENSE-APACHE), whichever you prefer. Third party code and content keep their own licences: [licenses/](licenses). Scans, props and textures from Poly Haven are CC0. People and animals come from Microsoft Rocketbox under MIT. `ara pack` copies the notices along.
