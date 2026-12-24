Better light, liquids and smoke that move, scans with millions of triangles as they are, and tools that show why a picture looks as it does. The code, the guide and the pictures are on the [front page](https://github.com/Ara-Engine/ara).

## 0.2.2

- **The same light on cards without ray tracing.** There the rays now run in compute shaders, through the real triangles of the scene, moving things and characters included. Bounced light, reflections and the shade in corners look as they do on a card with ray hardware: in a room compared with a path tracer both come equally close, day and night. On a small Radeon 760M it takes about as long as its own ray hardware does.
- **No more grid of dots.** On High and Ultra sharpening turned the fine dots that hide bands in a sky into a pattern over the whole picture, and gave thin dark edges a bright rim. The new filter leaves strong edges alone and comes before the dots. Clouds no longer show a grid while the camera moves.
- **Less noise while things move.** Leaves, fences and other fine edges stay calm when you run and turn, without trails. Bright window frames no longer leave glowing dots on the wall beside them, and the wall behind a turning fan or a passing figure stays clean instead of starting from grain. In the examples `ara shot --noise` finds 11 to 73 % less of it than before, at the same speed.
- **Trees in the evening.** Far trees near the camera turned black at dusk on cards with ray hardware. Near, middle and far ones now match, on every quality.
- A step of the picture that a graphics driver refuses to compile is left out with an error, and no longer closes the game.
- `ara` says so when a game runs with an older engine than the one you called, and how to move it.

If you still have 0.1 or 0.2.0 and the Hub is gone after an update, start it again: it is the new one by then. Since 0.2.1 it comes back by itself.

## What is new since 0.1

- **Light.** Bounced light is worked out for every pixel, with rays through the real triangles of the scene. In a room compared with a path tracer Ara on High comes nearer to it, by day and at night, than Unreal 5.7 on Epic with hardware rays and than Unity 6.7 with rays, in 8 ms where Unreal takes 8 and Unity 26 on an RTX 4070 SUPER. Without ray tracing hardware the picture is the same and takes 10 ms. The [figures and how to repeat them](https://github.com/Ara-Engine/ara/tree/main/core/tools/compare).
- **A calm picture while things move.** Grain, spots and pixelated reflections are gone from moving chrome, corners and ceilings, and so are the dark patches in which car bodies mirrored their own inside. The edges of shadows lie closer to what casts them. Puddles on rough ground mirror the sky, and snow is smooth. A new level no longer starts in the light of the one before. **`ara shot --noise`** measures it for any moment of your game.
- **Reflections** show what is off the screen and behind you, on every quality.
- **Dense models.** Scans with millions of triangles go in as they are.
- **Liquids, smoke, fire and steam** move by themselves, push things and are pushed.
- **A surface without seams from one photo** (`ara surface`), and 870 scanned ones to search.
- **`ara shot --truth`** puts a path traced picture beside yours and says how far apart they are. **`ara frame`** and a panel in the editor take a picture apart, pass by pass or pixel by pixel.
- **Better land:** trees with real crowns, mountains that look like rock from any distance, clouds of its own.
- **Ara keeps itself up to date.** The Hub gets new versions of itself and of the engine by itself and is new the next time it starts. A game stays with the engine it was made with until you move it. There is a switch for it under Engines. Whoever has 0.1 presses *Update* once and starts the Hub again.
- **Foundry**, a new example about molten iron.
- **Faster:** shadows cost a third less, light shafts half, and games that build many meshes no longer keep them in memory from level to level.

## Get it

| | |
|---|---|
| **Windows** | `ara-setup-0.2.2.exe` installs the Hub, the engine and the command `ara` for your account. It is not signed, so Windows may ask: choose *More info*, then *Run anyway* |
| **Linux** | Unpack `ara-hub-0.2.2-linux.zip` and start `AraHub`. It gets the engine for you |
| **Only the engine** | `ara-engine-0.2.2-windows.zip` or `-linux.zip`: unpack it and call `ara help` |

You need a 64-bit PC with a graphics card that speaks Vulkan 1.3, and the .NET 10 SDK, which `ara setup` or the Hub gets when it is missing. Games you pack need nothing installed.

## First steps

Press **New game** in the Hub, choose one of the examples or describe your game, and open the editor or hand it to your coding agent. On the command line: `ara new MyGame --from wilds`, `cd MyGame`, `ara edit`.

## What it does not do

- It makes games for Windows and Linux. Not for phones, consoles, Macs or the web.
- Network games need a host the others can reach: there is no relay server, no matchmaking and no protection against cheating.
- Ara is young: classes may still change their names before 1.0.

`SHA256SUMS` holds the checksums of all files.
