"""One scene for every renderer: builds it in Blender, writes hall.glb + hall.json, and renders the truth with Cycles.
   blender/bin/python hall.py build            hall.blend, hall.glb, hall.json, sky.hdr
   blender/bin/python hall.py render day hall 128   truth/day-hall.exr   (light, camera, samples)
Coordinates here: x to the east, y to the north, z up, metres. In the glb y is up: (x, z, -y)."""
import bpy, json, math, os, sys
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); os.chdir(HERE)
os.makedirs("truth", exist_ok=True)

VIEWS = {  # eye, target, vertical field of view
    "hall":   ((0.7, 0.8, 1.75), (9.0, 6.2, 1.55), 58),
    "statue": ((7.3, 3.2, 1.6), (10.1, 6.2, 1.65), 42),
    "table":  ((4.1, 2.35, 1.45), (6.0, 3.75, 0.98), 40),
    "court":  ((21.5, -4.5, 1.8), (13.0, 3.6, 2.0), 55),
    "lion":   ((4.3, 4.2, 1.35), (2.1, 6.4, 1.15), 40),
}
SUN = dict(azimuth=205, elevation=38, lux=90000.0, colour=(1.0, .93, .84), angle=.53)   # azimuth from north, clockwise
LAMPS = [dict(at=(6.0, 3.7, 3.15), lumen=5200.0, colour=(1.0, .72, .42), radius=.12), dict(at=(3.2, 7.3, 1.32), lumen=900.0, colour=(1.0, .62, .3), radius=.05),
         dict(at=(10.9, 1.2, 1.9), lumen=1800.0, colour=(1.0, .75, .5), radius=.1), dict(at=(12.75, 4.0, 3.0), lumen=2600.0, colour=(1.0, .7, .4), radius=.1)]
SKY = 9000.0  # what 1.0 in the sky image means, in cd/m2, by day; at night a five-thousandth of it

def material(name, tex=None, colour=(1, 1, 1), rough=None, metal=0.0, flat=None):
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; b = t.nodes["Principled BSDF"]
    if flat: b.inputs["Base Color"].default_value = (*flat, 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal; return m
    def image(kind, data):
        n = t.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"{HERE}/tex/raw/{tex}_{kind}.jpg", check_existing=True); n.image.colorspace_settings.name = "Non-Color" if data else "sRGB"; return n
    d = image("diff", False)
    if colour != (1, 1, 1):
        mix = t.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"; mix.inputs[0].default_value = 1; t.links.new(d.outputs[0], mix.inputs[6]); mix.inputs[7].default_value = (*colour, 1); t.links.new(mix.outputs[2], b.inputs["Base Color"])
    else: t.links.new(d.outputs[0], b.inputs["Base Color"])
    a = image("arm", True); s = t.nodes.new("ShaderNodeSeparateColor"); t.links.new(a.outputs[0], s.inputs[0]); t.links.new(s.outputs[1], b.inputs["Roughness"]); t.links.new(s.outputs[2], b.inputs["Metallic"])
    n = image("nor_gl", True); nm = t.nodes.new("ShaderNodeNormalMap"); t.links.new(n.outputs[0], nm.inputs["Color"]); t.links.new(nm.outputs[0], b.inputs["Normal"])
    return m

def box(name, lo, hi, mat, tile=2.0, bevel=.012):
    lo, hi = Vector(lo), Vector(hi); me = bpy.data.meshes.new(name); import bmesh; bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1); bmesh.ops.scale(bm, vec=hi - lo, verts=bm.verts); bmesh.ops.translate(bm, vec=(lo + hi) / 2, verts=bm.verts)
    if bevel: bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=2, profile=.5, affect="EDGES")
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal; k = max(range(3), key=lambda i: abs(n[i])); f.smooth = False
        for l in f.loops:
            c = l.vert.co; l[uv].uv = ((c.y, c.z) if k == 0 else (c.x, c.z) if k == 1 else (c.x, c.y)); l[uv].uv /= tile
    bm.to_mesh(me); bm.free(); me.materials.append(mat); o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o); return o

def ball(name, at, r, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=96, ring_count=48, radius=r, location=at); o = bpy.context.object; o.name = name; o.data.materials.append(mat); bpy.ops.object.shade_smooth(); return o

def prop(name, at, turn=0, scale=1.0):
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=f"{HERE}/Hall/Assets/Models/{name}/{name}.gltf"); new = [o for o in bpy.data.objects if o not in before]
    root = bpy.data.objects.new(name + "-at", None); bpy.context.collection.objects.link(root)
    for o in new:
        if o.parent is None: o.parent = root
    root.location = at; root.rotation_euler = (0, 0, math.radians(turn)); root.scale = (scale,) * 3; return root

def statue(name, at, height, turn, mat, up="Z"):
    bpy.ops.wm.obj_import(filepath=f"{HERE}/raw/{name}/s.obj", forward_axis="Y" if up == "Z" else "NEGATIVE_Z", up_axis=up); o = bpy.context.selected_objects[0]; o.name = name
    bpy.context.view_layer.objects.active = o; bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    import numpy as np
    v = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get("co", v); v = v.reshape(-1, 3); lo, hi = v.min(0), v.max(0); s = height / (hi[2] - lo[2]); v = (v - np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]])) * s
    o.data.vertices.foreach_set("co", v.astype(np.float32).ravel()); o.data.materials.clear(); o.data.materials.append(mat); o.data.update(); bpy.ops.object.shade_smooth()
    o.location = at; o.rotation_euler = (0, 0, math.radians(turn)); return o

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    plaster = material("plaster", "white_plaster_02"); red = material("red plaster", "beige_wall_001", (.62, .06, .045)); wall = material("wall", "beige_wall_001"); beam = material("beam", "dark_wood"); floor = material("marble floor", "marble_01"); stones = material("cobbles", "cobblestone_floor_04")
    marble = material("statue marble", flat=(.78, .75, .70), rough=.42); bronze = material("statue bronze", flat=(.50, .30, .14), rough=.34, metal=1); stone = material("statue stone", flat=(.42, .38, .32), rough=.7)
    chrome = material("chrome", flat=(.75, .75, .76), rough=.03, metal=1); gold = material("gold", flat=(1.0, .71, .29), rough=.22, metal=1); copper = material("copper", flat=(.93, .56, .46), rough=.45, metal=1); black = material("lacquer", flat=(.012, .012, .014), rough=.08); blue = material("glaze", flat=(.02, .07, .35), rough=.12)
    # floor, garden, roof
    box("floor", (0, 0, -.2), (12, 8, 0), floor, 2.4, 0); box("ground", (-16, -26, -.4), (46, 34, -.12), stones, 3, 0); box("step", (12, 2.6, -.2), (13.2, 5.4, -.02), floor, 2.4, .02)
    box("roof", (-.4, -.4, 4.6), (12.4, 8.4, 4.9), plaster, 3, .02)
    for i in range(6): box(f"beam {i}", (1.0 + i * 2 - .12, .002, 4.3), (1.0 + i * 2 + .12, 7.998, 4.599), beam, 2, .01)
    # walls: the south one has three windows, the east one a door
    south = [2.3, 5.3, 8.3]; w = 1.5; x = -.4
    for i, s in enumerate(south): box(f"south {i}", (x, -.4, -.2), (s, 0, 4.6), wall, 3); box(f"sill {i}", (s - .001, -.4, -.2), (s + w + .001, 0, .6), wall, 3); box(f"lintel {i}", (s - .001, -.4, 3.8), (s + w + .001, 0, 4.6), wall, 3); x = s + w
    box("south 3", (x, -.4, -.2), (12.4, 0, 4.6), wall, 3)
    for i, s in enumerate(south):
        for k in range(1, 3): box(f"bar {i} {k}", (s + w * k / 3 - .025, -.24, .6), (s + w * k / 3 + .025, -.18, 3.8), beam, 1, .004)
        for k in range(1, 4): box(f"rail {i} {k}", (s, -.235, .6 + 3.2 * k / 4 - .025), (s + w, -.185, .6 + 3.2 * k / 4 + .025), beam, 1, .004)
    box("north", (-.4, 8, -.2), (12.4, 8.4, 4.6), plaster, 3); box("north red", (3.6, 7.94, .0), (8.4, 8.01, 3.9), red, 3, .01); box("west", (-.4, 0, -.2), (0, 8, 4.6), plaster, 3)
    box("east a", (12, 0, -.2), (12.4, 3.0, 4.6), wall, 3); box("east b", (12, 5.0, -.2), (12.4, 8, 4.6), wall, 3); box("east c", (12, 2.999, 3.2), (12.4, 5.001, 4.6), wall, 3)
    box("skirting n", (0, 7.9, 0), (12, 7.95, .16), beam, 2, .008); box("skirting w", (.0, .0, 0), (.05, 8, .16), beam, 2, .008)
    # a wall and pillars in the garden
    box("garden wall e", (27, -12, -.2), (27.5, 20, 2.6), wall, 3, .03); box("garden wall n", (12.4, 13, -.2), (27, 13.5, 2.6), wall, 3, .03)
    for i in range(4): box(f"pillar {i}", (15.5 + i * 2.6, 9.0, -.2), (15.9 + i * 2.6, 9.4, 3.0), plaster, 2, .03)
    box("pergola", (15.2, 8.9, 3.0), (24.0, 9.5, 3.25), beam, 2, .02)
    # statues on plinths
    box("plinth z", (9.6, 5.8, 0), (10.6, 6.8, .55), floor, 1.2, .02); statue("zenobia", (10.1, 6.3, .55), 2.1, 215, marble)
    box("plinth l", (1.35, 5.85, 0), (2.85, 7.0, .6), plaster, 1.2, .02); statue("lion", (2.1, 6.4, .6), .98, 60, bronze)
    box("plinth t", (17.2, 2.9, -.2), (18.8, 4.5, .7), wall, 1.5, .03); statue("theodoric", (18.0, 3.7, .7), 2.5, 90, stone, "Y")
    # furniture
    prop("round_wooden_table_01", (6.0, 3.7, 0)); prop("ArmChair_01", (4.55, 4.75, 0), 230); prop("ArmChair_01", (7.6, 4.5, 0), 120); prop("modern_arm_chair_01", (6.3, 5.6, 0), 185); prop("ClassicConsole_01", (6.0, 7.55, 0), 0)
    prop("GothicCabinet_01", (.95, 3.4, 0), 90); prop("potted_plant_01", (11.3, 7.2, 0)); prop("potted_plant_01", (11.4, .7, 0), 90); prop("potted_plant_02", (13.0, 6.2, -.12)); prop("planter_box_03", (13.1, 1.4, -.12), 90); prop("Chandelier_03", (6.0, 3.7, 3.2 - .02))
    top = 1.0
    prop("antique_ceramic_vase_01", (6.32, 3.98, top)); prop("brass_candleholders", (5.75, 4.0, top), 20, .55); prop("book_encyclopedia_set_01", (5.62, 3.42, top), 30, .8); prop("brass_pot_01", (6.33, 3.42, top), 0, .7)
    prop("ceramic_vase_01", (5.5, 7.6, .88)); prop("brass_vase_02", (6.5, 7.6, .88)); prop("Lantern_01", (6.05, 7.55, .88))
    for i, (m, r) in enumerate(((chrome, .11), (gold, .09), (copper, .1), (black, .09), (blue, .08))): ball(f"ball {i}", (6.02 + math.cos(i * 1.1 + 3.6) * .30, 3.68 + math.sin(i * 1.1 + 3.6) * .30, top + r), r, m)
    box("shelf", (2.9, 7.2, 1.0), (3.5, 7.98, 1.06), beam, 1); prop("Lantern_01", (3.2, 7.45, 1.06))
    sky()
    bpy.ops.wm.save_as_mainfile(filepath=f"{HERE}/hall.blend", compress=False)
    bpy.ops.export_scene.gltf(filepath=f"{HERE}/hall.glb", export_format="GLB", export_yup=True, export_apply=True, export_lights=False, export_cameras=False, export_animations=False, export_tangents=False)
    g = lambda p: [p[0], p[2], -p[1]]
    a, e = math.radians(SUN["azimuth"]), math.radians(SUN["elevation"]); to = (math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))
    tris = sum(len(o.data.loop_triangles) for o in bpy.data.objects if o.type == "MESH" and (o.data.calc_loop_triangles() or True))
    json.dump(dict(about="glTF axes: x right, y up, z towards the viewer. Metres, lux, lumens, cd/m2.", triangles=tris, views={k: dict(eye=g(v[0]), target=g(v[1]), fov=v[2]) for k, v in VIEWS.items()}, sun=dict(towards=g(to), lux=SUN["lux"], colour=SUN["colour"], angle=SUN["angle"]), lamps=[l | dict(at=g(l["at"])) for l in LAMPS], sky=dict(image="sky.hdr", nits=SKY, night=SKY / 5000)), open("hall.json", "w"), indent=1)
    print("TRIANGLES", tris)

def sky():
    """The panorama without its own sun, which every engine adds as a light of its own."""
    import numpy as np
    i = bpy.data.images.load(f"{HERE}/tex/raw/sky.hdr"); w, h = i.size; p = np.empty(w * h * 4, np.float32); i.pixels.foreach_get(p); p = p.reshape(h, w, 4); lum = p[..., :3].max(-1, keepdims=True); limit = 2.2
    p[..., :3] *= np.minimum(1, limit / np.maximum(lum, 1e-6)); p[: h // 2, :, :3] = p[h // 2 + 2, :, :3].mean(0) * .35  # below the horizon: plain ground
    o = bpy.data.images.new("sky-out", w, h, float_buffer=True, alpha=False); o.pixels.foreach_set(p.ravel()); o.filepath_raw = f"{HERE}/sky.hdr"; o.file_format = "HDR"; o.save()

def render(light, view, samples):
    bpy.ops.wm.open_mainfile(filepath=f"{HERE}/hall.blend"); s = bpy.context.scene; eye, target, fov = VIEWS[view]
    cam = bpy.data.cameras.new("cam"); c = bpy.data.objects.new("cam", cam); s.collection.objects.link(c); c.location = eye; c.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y").to_euler(); cam.sensor_fit = "VERTICAL"; cam.angle_y = math.radians(fov); cam.clip_start = .02; cam.clip_end = 500; s.camera = c
    w = bpy.data.worlds.new("w"); s.world = w; w.use_nodes = True; t = w.node_tree; e = t.nodes.new("ShaderNodeTexEnvironment"); e.image = bpy.data.images.load(f"{HERE}/sky.hdr"); bg = t.nodes["Background"]; t.links.new(e.outputs[0], bg.inputs[0])
    day = light == "day"; unit = 1 / 1000  # one in the picture is 1000 cd/m2
    only = os.environ.get("ONLY", "")  # sun or sky
    bg.inputs[1].default_value = 0 if only == "sun" else (SKY if day else SKY / 5000) * unit
    if day and only == "sky": pass
    elif day:
        l = bpy.data.lights.new("sun", "SUN"); l.energy = SUN["lux"] * unit; l.color = SUN["colour"]; l.angle = math.radians(SUN["angle"]); o = bpy.data.objects.new("sun", l); s.collection.objects.link(o)
        a, el = math.radians(SUN["azimuth"]), math.radians(SUN["elevation"]); o.rotation_euler = Vector((math.sin(a) * math.cos(el), math.cos(a) * math.cos(el), math.sin(el))).to_track_quat("Z", "Y").to_euler()
    else:
        for k in LAMPS:
            l = bpy.data.lights.new("lamp", "POINT"); l.shadow_soft_size = k["radius"]; l.color = k["colour"]; l.energy = k["lumen"] * unit; o = bpy.data.objects.new("lamp", l); o.location = k["at"]; s.collection.objects.link(o)  # Blender: a point of W watts has radiant intensity W/(4 pi) per colour; so W = lumen gives candela = lumen/(4 pi)
    s.render.engine = "CYCLES"; s.cycles.samples = samples; s.cycles.use_denoising = True; s.cycles.denoiser = "OPENIMAGEDENOISE"; s.cycles.use_adaptive_sampling = True; s.cycles.adaptive_threshold = .02
    s.cycles.max_bounces = 12; s.cycles.diffuse_bounces = 8; s.cycles.glossy_bounces = 6; s.cycles.sample_clamp_indirect = 0; s.cycles.caustics_reflective = True; s.cycles.caustics_refractive = False; s.cycles.blur_glossy = 1  # without the first, light that a polished floor throws at a wall is missing, a fifth of what a room gets
    if "DULL" in os.environ:
        for m in bpy.data.materials:
            if m.use_nodes and "Principled BSDF" in m.node_tree.nodes: m.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0; only += "-dull" if "dull" not in only else ""
    if "CARD" in os.environ:
        p = bpy.context.preferences.addons["cycles"].preferences; p.compute_device_type = os.environ["CARD"]; p.get_devices(); s.cycles.device = "GPU"; s.cycles.adaptive_threshold = .005
        for d in p.devices: d.use = d.type == os.environ["CARD"]
    if "ONCE" in os.environ: s.cycles.max_bounces = s.cycles.diffuse_bounces = int(os.environ["ONCE"]); s.cycles.glossy_bounces = 0; only += "-" + os.environ["ONCE"]
    s.render.threads_mode = "FIXED"; s.render.threads = int(os.environ.get("THREADS", "10")); s.render.resolution_x, s.render.resolution_y = 1280, 720; s.render.resolution_percentage = int(os.environ.get("PERCENT", "100")); s.view_settings.view_transform = "Raw"
    if "PARTS" in os.environ:  # every kind of light on its own, read by parts.py
        v = s.view_layers[0]
        for k in ("diffuse", "glossy"):
            for q in ("direct", "indirect", "color"): setattr(v, f"use_pass_{k}_{q}", True)
        s.render.image_settings.media_type = "MULTI_LAYER_IMAGE"; s.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"; s.render.image_settings.color_depth = "32"; s.render.image_settings.exr_codec = "NONE"
        s.render.filepath = f"{HERE}/truth/{light}-{view}-parts.exr"; bpy.ops.render.render(write_still=True); return
    s.render.image_settings.file_format = "OPEN_EXR"; s.render.image_settings.color_depth = "16"; s.render.filepath = f"{HERE}/truth/{light}-{view}{only and '-'+only}.exr"; bpy.ops.render.render(write_still=True)

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
if args[0] == "build": build()
elif args[1] == "all":
    for light in ("day", "night"):
        for view in VIEWS: render(light, view, int(args[2]))
else: render(args[1], args[2], int(args[3]))
