#!/bin/bash
# The things in the hall: statues from threedscans.com (free of copyright), everything else from polyhaven.com (CC0). Run it in a copy of this folder below out/.
set -e
get() { mkdir -p "$(dirname "$1")"; [ -s "$1" ] || curl -fsS -m 300 -A asset-fetch/1.0 -o "$1" "$2"; }
scans=https://threedscans.com/wp-content/uploads haven=https://dl.polyhaven.org/file/ph-assets
get raw/lion/a.zip $scans/2016/10/Bayon-Lion.OBJ.zip; get raw/zenobia/a.zip $scans/2019/03/Hosmer.OBJ.zip; get raw/theodoric/a.zip $scans/2020/02/FullBody_Decimated.OBJ.zip
for t in marble_01 beige_wall_001 dark_wood cobblestone_floor_04 white_plaster_02 herringbone_parquet; do for m in diff nor_gl arm; do get tex/raw/${t}_$m.jpg $haven/Textures/jpg/2k/$t/${t}_${m}_2k.jpg; done; done
get tex/raw/sky.hdr $haven/HDRIs/hdr/2k/kloofendal_48d_partly_cloudy_puresky_2k.hdr
sha256sum -c --quiet files.sha256
for s in lion zenobia theodoric; do unzip -p raw/$s/a.zip '*.[oO][bB][jJ]' -x '__MACOSX/*' > raw/$s/s.obj; done
ara get Hall --detail 2k ArmChair_01 modern_arm_chair_01 ClassicConsole_01 round_wooden_table_01 Chandelier_03 antique_ceramic_vase_01 brass_vase_02 brass_candleholders book_encyclopedia_set_01 potted_plant_01 potted_plant_02 GothicCabinet_01 Lantern_01 planter_box_03 brass_pot_01 ceramic_vase_01
