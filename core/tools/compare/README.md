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

FLIP at 1280×720 and milliseconds on an RTX 4070 SUPER at 2560×1440, all engines in one night. Every pixel is drawn (`--set Most=0` for Ara, whose High setting otherwise stops at 2.4 million pixels and fills the rest in), except on Ara's Medium and Low, which are made to draw fewer. The means of the five views are in the [README](../../../README.md#next-to-unreal-and-unity).

FLIP by day:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 0.155 | 0.090 | 0.140 | 0.113 | 0.145 |
| Ara Ultra | 0.146 | 0.088 | 0.138 | 0.113 | 0.143 |
| Unreal 5.7 High | 0.216 | 0.211 | 0.215 | 0.102 | 0.259 |
| Unreal 5.7 Epic | 0.176 | 0.163 | 0.177 | 0.105 | 0.172 |
| Unity 6.7 HDRP, ray traced | 0.268 | 0.449 | 0.327 | 0.125 | 0.500 |
| Ara High, no ray hardware | 0.154 | 0.091 | 0.141 | 0.113 | 0.147 |
| Ara Medium | 0.236 | 0.225 | 0.240 | 0.128 | 0.291 |
| Ara Low | 0.237 | 0.224 | 0.248 | 0.129 | 0.291 |
| Unreal 5.7 High, no ray hardware | 0.486 | 0.526 | 0.449 | 0.115 | 0.655 |
| Unreal 5.7 Epic, no ray hardware | 0.466 | 0.495 | 0.422 | 0.106 | 0.517 |
| Unity 6.7 HDRP, screen space | 0.340 | 0.249 | 0.322 | 0.118 | 0.364 |
| Unity 6.7 HDRP, baked probes | 0.341 | 0.244 | 0.324 | 0.111 | 0.347 |

FLIP at night, by lamps:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 0.110 | 0.100 | 0.150 | 0.093 | 0.127 |
| Ara Ultra | 0.108 | 0.098 | 0.147 | 0.092 | 0.125 |
| Unreal 5.7 High | 0.229 | 0.238 | 0.273 | 0.082 | 0.219 |
| Unreal 5.7 Epic | 0.241 | 0.254 | 0.283 | 0.084 | 0.241 |
| Unity 6.7 HDRP, ray traced | 0.137 | 0.141 | 0.179 | 0.137 | 0.165 |
| Ara High, no ray hardware | 0.110 | 0.100 | 0.150 | 0.093 | 0.130 |
| Ara Medium | 0.128 | 0.161 | 0.178 | 0.094 | 0.178 |
| Ara Low | 0.131 | 0.164 | 0.185 | 0.096 | 0.184 |
| Unreal 5.7 High, no ray hardware | 0.227 | 0.214 | 0.266 | 0.096 | 0.207 |
| Unreal 5.7 Epic, no ray hardware | 0.230 | 0.223 | 0.267 | 0.081 | 0.207 |
| Unity 6.7 HDRP, screen space | 0.141 | 0.096 | 0.175 | 0.120 | 0.115 |
| Unity 6.7 HDRP, baked probes | 0.138 | 0.103 | 0.175 | 0.112 | 0.118 |

Milliseconds by day:

| | hall | statue | table | court | lion |
|---|---|---|---|---|---|
| Ara High | 9.2 | 7.6 | 9.8 | 5.9 | 7.7 |
| Unreal 5.7 High | 6.8 | 6.1 | 6.7 | 5.4 | 6.4 |
| Unreal 5.7 Epic | 9.0 | 8.1 | 8.8 | 7.1 | 8.3 |
| Unity 6.7 HDRP, ray traced | 29.5 | 24.7 | 27.9 | 22.1 | 24.4 |
| Ara High, no ray hardware | 11.9 | 9.8 | 13.2 | 6.8 | 9.9 |
| Ara Medium | 4.3 | 3.8 | 4.4 | 3.4 | 3.9 |
| Unreal 5.7 High, no ray hardware | 6.8 | 6.3 | 6.8 | 5.6 | 6.5 |
| Unreal 5.7 Epic, no ray hardware | 9.7 | 8.9 | 9.7 | 7.7 | 9.2 |
| Unity 6.7 HDRP, screen space | 25.2 | 21.4 | 24.2 | 19.2 | 21.7 |
| Unity 6.7 HDRP, baked probes | 15.8 | 10.9 | 14.2 | 14.0 | 10.1 |

At night Ara High takes 5.9 to 10.5 ms, Unreal Epic with ray hardware 11.3 on average, Unity 23 to 38.

## What to know about the others

It took several tries to be fair to them. If you know a better setting, `unity/` and `unreal/` are here to change.

- **Unreal with software Lumen** let light through closed walls at first. Its distance fields took the walls for hollow, because every material was two-sided. `unreal/build.py` now makes only the leaves two-sided, and the light stays outside. By day the room is then less than half as bright as it should be.
- **Unreal at night.** The lamp inside the chandelier was hidden by the chandelier's own shadow. In `unreal/build.py` the chandelier now casts none, which brings the views inside the room from 0.40 to 0.50 down to 0.20 to 0.28; they are then about a fifth too bright.
- **Unity with ray tracing** takes everything outside its shadow cascades for sunlit where a ray lands, so the back of the room glowed. `HallRun.cs` sets `directionalShadowFallbackIntensity` to 0. By day the room is then too dark near the statue and the lion, but closer than before (0.334 instead of 0.360).
- **Unity has nothing like Nanite.** It draws all 5.69 million triangles, again for every shadow cascade. With simpler statues it would be faster.
- **Unreal** ran with `-game` from the editor's program, not packed. Ara and Unity were packed.
- Other programs were open on the PC during all runs.
