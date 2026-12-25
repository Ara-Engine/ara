# One room, four renderers

The same room in Blender Cycles, Ara, Unreal and Unity: how close is each engine to the truth, and what does a picture cost? The truth is Cycles with 4096 paths a pixel. Every renderer gets the same `hall.glb` (5.69 million triangles, two scanned statues of over a million each), the same sun in lux, lamps in lumens and sky in cd/m², and gives back linear light. All pictures go through one tone curve before they are compared, so nobody's grading counts.

- **FLIP** is the difference an eye sees between two pictures, from 0 (none) to 1. It is the measure of [Andersson and others](https://github.com/NVlabs/flip).
- The three numbers behind it are the brightness of the engine divided by the truth, in the dark, middle and bright third of the picture. 1 is right.

## Run it

Work in a copy, `out/` is not in git. Blender comes as a Python module; nothing is installed on the system.

```sh
cp -r core/tools/compare out/compare && cd out/compare
uv venv blender --python 3.13 && uv pip install -p blender/bin/python bpy flip-evaluator pillow
./get.sh                                          # statues, props, surfaces and the sky: 200 MB, checked against files.sha256
blender/bin/python hall.py build                  # hall.blend, hall.glb, hall.json, sky.hdr
blender/bin/python hall.py render all 256         # truth/*.exr; CARD=OPTIX (or HIP, METAL) uses the graphics card, then 4096 is quick
mkdir -p out/ara; for l in day night; do ara shot Hall out/ara/high-$l.png --size 1280x720 --quality high --at 3,6,9,12,15 --buffer hdr -- $l all; done
blender/bin/python score.py ara-high              # one line for every view, and the pictures in out/look
```

`ultra`, `medium` and `low` work the same way. `norays` is High with `ARA_RAYS=0`: what a card without ray tracing shows.

For the other engines copy the folder to a Windows PC with Unity 6000.7 and Unreal 5.7. `sky.py` and `skyexr.py` write the sky as each of them wants it, `hall.glb` and `hall.json` go into `unity/Assets` as well. Then `powershell -File bench.ps1 STEP…` in the order named at its top; Ara packed with `ara pack Hall --for windows --to ara` is timed there too.

## Without another engine

`ara shot . out.png --truth` traces paths through any scene of your own game and prints the same FLIP and brightness beside Ara's normal picture. It agrees with Cycles in this room to FLIP 0.09.

## December 2026

FLIP at 1280×720 and milliseconds on an RTX 4070 SUPER at 2560×1440. Every pixel is drawn (`--set Most=0` for Ara, whose High setting otherwise stops at 2.4 million pixels and fills the rest in), except on Ara's Medium and Low, which are made to draw fewer. The means of the five views are in the [README](../../../README.md#next-to-unreal-and-unity).

FLIP by day:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 0.152 | 0.089 | 0.141 | 0.113 | 0.144 |
| Ara Ultra | 0.143 | 0.087 | 0.139 | 0.112 | 0.136 |
| Unreal 5.7 High | 0.216 | 0.211 | 0.215 | 0.102 | 0.259 |
| Unreal 5.7 Epic | 0.176 | 0.163 | 0.177 | 0.105 | 0.172 |
| Unity 6.7 HDRP, ray traced | 0.268 | 0.449 | 0.327 | 0.125 | 0.500 |
| Ara High, no ray hardware | 0.151 | 0.092 | 0.142 | 0.113 | 0.146 |
| Ara Medium | 0.241 | 0.231 | 0.244 | 0.127 | 0.290 |
| Ara Low | 0.241 | 0.230 | 0.252 | 0.128 | 0.290 |
| Unreal 5.7 High, no ray hardware | 0.486 | 0.526 | 0.449 | 0.115 | 0.655 |
| Unreal 5.7 Epic, no ray hardware | 0.466 | 0.495 | 0.422 | 0.106 | 0.517 |
| Unity 6.7 HDRP, screen space | 0.340 | 0.249 | 0.322 | 0.118 | 0.364 |
| Unity 6.7 HDRP, baked probes | 0.341 | 0.244 | 0.324 | 0.111 | 0.347 |

FLIP at night, by lamps:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 0.114 | 0.083 | 0.144 | 0.093 | 0.104 |
| Ara Ultra | 0.112 | 0.082 | 0.142 | 0.092 | 0.102 |
| Unreal 5.7 High | 0.229 | 0.238 | 0.273 | 0.082 | 0.219 |
| Unreal 5.7 Epic | 0.241 | 0.254 | 0.283 | 0.084 | 0.241 |
| Unity 6.7 HDRP, ray traced | 0.137 | 0.141 | 0.179 | 0.137 | 0.165 |
| Ara High, no ray hardware | 0.115 | 0.084 | 0.145 | 0.093 | 0.108 |
| Ara Medium | 0.118 | 0.135 | 0.168 | 0.093 | 0.151 |
| Ara Low | 0.123 | 0.138 | 0.175 | 0.095 | 0.157 |
| Unreal 5.7 High, no ray hardware | 0.227 | 0.214 | 0.266 | 0.096 | 0.207 |
| Unreal 5.7 Epic, no ray hardware | 0.230 | 0.223 | 0.267 | 0.081 | 0.207 |
| Unity 6.7 HDRP, screen space | 0.141 | 0.096 | 0.175 | 0.120 | 0.115 |
| Unity 6.7 HDRP, baked probes | 0.138 | 0.103 | 0.175 | 0.112 | 0.118 |

The times of Ara are those of 0.2.3. `quiet.py` waits before every run until nothing else uses the card, but it cannot keep others from starting meanwhile. So every view ran at least three times, those of Unreal four to seven times on two days, and the quickest run counts: for Ara the running mean, for Unreal the median of 750 pictures. In a run that nothing disturbed the slowest 5 % of Unreal's pictures take only 1 to 3 % longer than the median. Unity ran ten times 40 pictures in a row for each view, and the quickest row counts.

Milliseconds by day:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 4.8 | 4.4 | 5.0 | 3.3 | 4.7 |
| Ara Ultra | 5.9 | 5.4 | 6.2 | 3.7 | 5.8 |
| Unreal 5.7 High | 6.8 | 5.7 | 6.7 | 5.4 | 6.0 |
| Unreal 5.7 Epic | 9.0 | 8.1 | 8.9 | 7.1 | 8.4 |
| Unity 6.7 HDRP, ray traced | 29.5 | 24.7 | 27.9 | 22.1 | 24.4 |
| Ara High, no ray hardware | 6.2 | 5.8 | 7.3 | 4.0 | 5.8 |
| Ara Medium | 3.5 | 2.9 | 3.4 | 2.9 | 3.0 |
| Ara Low | 2.2 | 1.9 | 2.4 | 2.0 | 2.4 |
| Unreal 5.7 High, no ray hardware | 6.5 | 5.9 | 6.4 | 5.2 | 6.1 |
| Unreal 5.7 Epic, no ray hardware | 9.7 | 8.9 | 9.7 | 7.7 | 9.2 |
| Unity 6.7 HDRP, screen space | 25.2 | 21.4 | 24.2 | 19.2 | 21.7 |
| Unity 6.7 HDRP, baked probes | 15.8 | 10.9 | 14.2 | 14.0 | 10.1 |

Milliseconds at night:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 6.5 | 6.0 | 6.4 | 4.1 | 6.0 |
| Ara Ultra | 7.3 | 6.9 | 7.4 | 4.0 | 7.8 |
| Unreal 5.7 High | 8.6 | 8.6 | 9.4 | 6.8 | 9.2 |
| Unreal 5.7 Epic | 11.9 | 11.3 | 12.4 | 8.3 | 11.9 |
| Unity 6.7 HDRP, ray traced | 40.7 | 36.5 | 39.3 | 31.4 | 39.8 |
| Ara High, no ray hardware | 7.9 | 7.2 | 8.7 | 4.6 | 7.9 |
| Ara Medium | 3.9 | 3.5 | 4.2 | 3.0 | 3.6 |
| Ara Low | 2.5 | 2.1 | 2.4 | 1.8 | 2.5 |
| Unreal 5.7 High, no ray hardware | 9.4 | 8.8 | 9.6 | 7.0 | 9.5 |
| Unreal 5.7 Epic, no ray hardware | 12.0 | 11.1 | 12.2 | 8.7 | 12.7 |
| Unity 6.7 HDRP, screen space | 34.5 | 32.1 | 34.1 | 27.5 | 34.5 |
| Unity 6.7 HDRP, baked probes | 25.0 | 21.3 | 24.0 | 22.5 | 23.0 |

## What to know about the others

It took several tries to be fair to them. If you know a better setting, `unity/` and `unreal/` are here to change.

- **Unreal with software Lumen** let light through closed walls at first. Its distance fields took the walls for hollow, because every material was two-sided. `unreal/build.py` now makes only the leaves two-sided, and the light stays outside. By day the room is then less than half as bright as it should be.
- **Unreal at night.** The lamp inside the chandelier was hidden by the chandelier's own shadow. In `unreal/build.py` the chandelier now casts none, which brings the views inside the room from 0.40 to 0.50 down to 0.20 to 0.28; they are then about a fifth too bright.
- **Unity with ray tracing** takes everything outside its shadow cascades for sunlit where a ray lands, so the back of the room glowed. `HallRun.cs` sets `directionalShadowFallbackIntensity` to 0. By day the room is then too dark near the statue and the lion, but closer than before (0.334 instead of 0.360).
- **Unity has nothing like Nanite.** It draws all 5.69 million triangles, again for every shadow cascade. With simpler statues it would be faster.
- **Unreal** ran with `-game` from the editor's program, not packed. Ara and Unity were packed.
- Other programs were open on the PC during all runs, see above.
