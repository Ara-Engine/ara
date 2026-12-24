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

FLIP at 1280×720 with every pixel drawn, by day, and milliseconds on an RTX 4070 SUPER at 2560×1440 with every pixel drawn (`--set Most=0` for Ara, whose High setting otherwise stops at 2.4 million pixels and fills the rest in).

| View | Ara High | Ara Ultra | Ara High, no rays | Unreal 5.7 Epic, hardware rays | Ara High | Unreal |
|---|---|---|---|---|---|---|
| hall | 0.149 | 0.141 | 0.245 | 0.173 | 7.9 ms | 10.6 ms |
| statue | 0.100 | 0.096 | 0.230 | 0.157 | 6.6 ms | 9.4 ms |
| table | 0.138 | 0.136 | 0.251 | 0.170 | 8.5 ms | 10.7 ms |
| court | 0.113 | 0.112 | 0.124 | 0.106 | 5.1 ms | 8.5 ms |
| lion | 0.150 | 0.149 | 0.248 | 0.168 | 7.0 ms | 9.8 ms |

Ara at night, by lamps: 0.109, 0.097, 0.149, 0.092 and 0.125 on High. Ultra takes 8.5 ms on average by day.

What is not in the table, and why:

- **Unreal at night.** The lamp in the chandelier gives almost no light there, most likely because Unreal lets the chandelier around it block it. In the garden, where that lamp does not matter, it comes to 0.090. The pictures take 10.4 to 14.1 ms.
- **Unreal with Lumen's software rays** (High and Epic). Light came through closed walls and the room was far too bright. This may be a mistake in `unreal/build.py`: the distance fields of the meshes may not have been ready. The times are 6.7 to 8.2 ms on High and 9.4 to 11.8 ms on Epic.
- **Unity's HDRP.** By day the sky lights the inside of the room as if there were no walls, and with rays it is far too dark. The baked probes do not seem to arrive in the player, so this is a mistake in `unity/`, not a verdict on Unity. At night, where the sky hardly counts, screen space light comes to 0.11 to 0.26.
- Unreal ran with `-game` from the editor's program, not packed. Other programs were open on the PC during all runs, and Ara's times were taken on another hour of the same day.
