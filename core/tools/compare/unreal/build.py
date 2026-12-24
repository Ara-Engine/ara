"""Builds the hall in Unreal: imports hall.glb with Nanite, adds the sky, the lights and the five cameras, and saves one map per light and view.
   UnrealEditor-Cmd.exe Hall.uproject -ExecutePythonScript=build.py"""
import unreal as u, json, math, os, traceback
here = os.path.dirname(os.path.abspath(__file__)); hall = json.load(open(f"{here}/../hall.json")); done = f"{here}/build.txt"
def at(p): return u.Vector(p[0] * 100, p[2] * 100, p[1] * 100)   # glTF to Unreal: centimetres, y and z change places
EV = math.log2(1000 / 1.2)   # 1 in the picture is 1000 cd/m2 by day, 9 stops less by night
def one_sided(m):   # Blender writes every material as two-sided, and for those Lumen's distance fields leave the inside of a wall open: the light falls through it. Leaves stay as they are
    if m is None or m.get_base_material().get_editor_property("blend_mode") != u.BlendMode.BLEND_OPAQUE: return
    if isinstance(m, u.Material): m.set_editor_property("two_sided", False); u.MaterialEditingLibrary.recompile_material(m); return
    o = m.get_editor_property("base_property_overrides"); o.set_editor_property("override_two_sided", True); o.set_editor_property("two_sided", False); m.set_editor_property("base_property_overrides", o); u.MaterialEditingLibrary.update_material_instance(m)
def build():
    levels = u.get_editor_subsystem(u.LevelEditorSubsystem); actors = u.get_editor_subsystem(u.EditorActorSubsystem); tools = u.AssetToolsHelpers.get_asset_tools(); meshes = u.get_editor_subsystem(u.StaticMeshEditorSubsystem); make = u.MaterialEditingLibrary
    levels.new_level("/Game/Maps/work")
    source = u.InterchangeManager.create_source_data(os.path.abspath(f"{here}/../hall.glb")); how = u.ImportAssetParameters(); how.is_automated = True; how.replace_existing = True
    assert u.InterchangeManager.get_interchange_manager_scripted().import_scene("/Game/Hall", source, how), "hall.glb was not imported"
    seen, nanite, triangles = set(), 0, 0
    for a in actors.get_all_level_actors():
        if not isinstance(a, u.StaticMeshActor): continue
        c = a.static_mesh_component; m = c.static_mesh
        if "Chandelier" in a.get_actor_label(): c.set_cast_shadow(False)  # a lamp hangs in the middle of it, and seen from there its stem is all around
        c.set_mobility(u.ComponentMobility.STATIC); triangles += m.get_num_triangles(0)
        if m.get_name() in seen: continue
        seen.add(m.get_name()); solid = all(c.get_material(i) is None or c.get_material(i).get_base_material().get_editor_property("blend_mode") in (u.BlendMode.BLEND_OPAQUE, u.BlendMode.BLEND_MASKED) for i in range(c.get_num_materials()))
        for i in range(c.get_num_materials() if solid else 0): one_sided(c.get_material(i))
        n = m.get_editor_property("nanite_settings")
        if solid and not n.enabled: n.enabled = True; meshes.set_nanite_settings(m, n, True)
        nanite += solid
    print("HALL meshes", len(seen), "with Nanite", nanite, "triangles", triangles)
    # The sky: an unlit sphere that looks the picture up the way Blender does
    t = u.AssetImportTask(); t.filename = os.path.abspath(f"{here}/sky.exr"); t.destination_path = "/Game/Sky"; t.destination_name = "Sky"; t.automated = t.save = t.replace_existing = True; tools.import_asset_tasks([t]); image = u.load_asset("/Game/Sky/Sky")
    assert isinstance(image, u.Texture2D), type(image); image.set_editor_property("srgb", False); image.set_editor_property("compression_settings", u.TextureCompressionSettings.TC_HDR); image.set_editor_property("mip_gen_settings", u.TextureMipGenSettings.TMGS_NO_MIPMAPS)
    skies = {}
    for light, nits in (("day", hall["sky"]["nits"]), ("night", hall["sky"]["night"])):
        m = tools.create_asset(f"Sky_{light}", "/Game/Sky", u.Material, u.MaterialFactoryNew()); m.set_editor_property("two_sided", True); m.set_editor_property("shading_model", u.MaterialShadingModel.MSM_UNLIT); m.set_editor_property("is_sky", True)
        way = make.create_material_expression(m, u.MaterialExpressionCameraVectorWS, -600, 0); tex = make.create_material_expression(m, u.MaterialExpressionTextureObject, -600, 200); tex.set_editor_property("texture", image); tex.set_editor_property("sampler_type", u.MaterialSamplerType.SAMPLERTYPE_LINEAR_COLOR)
        code = make.create_material_expression(m, u.MaterialExpressionCustom, -300, 0); code.set_editor_property("output_type", u.CustomMaterialOutputType.CMOT_FLOAT3)
        code.set_editor_property("code", f"float3 d=-normalize(Way); float2 uv=float2(atan2(d.y,d.x)/6.2831853+.5,.5-asin(clamp(d.z,-1,1))/3.14159265); return Texture2DSampleLevel(Sky,SkySampler,uv,0).rgb*{nits};")
        inputs = []
        for name in ("Way", "Sky"): i = u.CustomInput(); i.set_editor_property("input_name", name); inputs.append(i)
        code.set_editor_property("inputs", inputs); assert make.connect_material_expressions(way, "", code, "Way"); assert make.connect_material_expressions(tex, "", code, "Sky")
        assert make.connect_material_property(code, "", u.MaterialProperty.MP_EMISSIVE_COLOR); make.recompile_material(m); u.EditorAssetLibrary.save_loaded_asset(m); skies[light] = m
    dome = actors.spawn_actor_from_class(u.StaticMeshActor, u.Vector()); dome.set_actor_label("sky"); d = dome.static_mesh_component; d.set_static_mesh(u.load_asset("/Engine/BasicShapes/Sphere.Sphere")); dome.set_actor_scale3d(u.Vector(800, 800, 800)); d.set_mobility(u.ComponentMobility.MOVABLE)
    for k in ("cast_shadow", "affect_distance_field_lighting", "affect_dynamic_indirect_lighting", "visible_in_ray_tracing"): d.set_editor_property(k, False)
    glow = actors.spawn_actor_from_class(u.SkyLight, u.Vector(0, 0, 200)).get_component_by_class(u.SkyLightComponent); glow.set_mobility(u.ComponentMobility.MOVABLE); glow.set_editor_property("source_type", u.SkyLightSourceType.SLS_CAPTURED_SCENE); glow.set_editor_property("real_time_capture", False); glow.set_editor_property("cubemap_resolution", 512); glow.set_editor_property("sky_distance_threshold", 10000); glow.set_editor_property("lower_hemisphere_is_black", False); glow.set_editor_property("intensity", 1.0)
    pp = actors.spawn_actor_from_class(u.PostProcessVolume, u.Vector()); pp.set_editor_property("unbound", True)
    lights = {"day": [], "night": []}
    s = hall["sun"]; sun = actors.spawn_actor_from_class(u.DirectionalLight, u.Vector(0, 0, 500)); to = s["towards"]; sun.set_actor_rotation(u.MathLibrary.find_look_at_rotation(u.Vector(), u.Vector(-to[0], -to[2], -to[1])), False); c = sun.get_component_by_class(u.DirectionalLightComponent); c.set_mobility(u.ComponentMobility.MOVABLE); c.set_light_color(u.LinearColor(*s["colour"], 1)); c.set_intensity(s["lux"]); c.set_editor_property("light_source_angle", s["angle"]); lights["day"].append(c)
    for k in hall["lamps"]:
        c = actors.spawn_actor_from_class(u.PointLight, at(k["at"])).get_component_by_class(u.PointLightComponent); c.set_mobility(u.ComponentMobility.MOVABLE); c.set_editor_property("intensity_units", u.LightUnits.CANDELAS); c.set_intensity(k["lumen"] / (4 * math.pi)); c.set_light_color(u.LinearColor(*k["colour"], 1)); c.set_editor_property("attenuation_radius", 4000); c.set_editor_property("source_radius", k["radius"] * 100); lights["night"].append(c)
    cameras = {}
    for name, v in hall["views"].items():
        a = actors.spawn_actor_from_class(u.CameraActor, at(v["eye"]), u.MathLibrary.find_look_at_rotation(at(v["eye"]), at(v["target"]))); a.set_actor_label(f"view_{name}"); a.camera_component.set_editor_property("constrain_aspect_ratio", False); a.camera_component.set_editor_property("aspect_ratio", 16 / 9)
        a.camera_component.set_editor_property("field_of_view", math.degrees(2 * math.atan(math.tan(math.radians(v["fov"]) / 2) * 16 / 9))); cameras[name] = a
    world = u.get_editor_subsystem(u.UnrealEditorSubsystem).get_editor_world()
    for light in ("day", "night"):
        d.set_material(0, skies[light]); p = pp.get_editor_property("settings")
        for k, v in dict(auto_exposure_method=u.AutoExposureMethod.AEM_MANUAL, auto_exposure_apply_physical_camera_exposure=False, auto_exposure_bias=-(EV if light == "day" else EV - 9), bloom_intensity=0.0, vignette_intensity=0.0, motion_blur_amount=0.0, film_grain_intensity=0.0, lens_flare_intensity=0.0, local_exposure_highlight_contrast_scale=1.0, local_exposure_shadow_contrast_scale=1.0, blue_correction=0.0, expand_gamut=0.0,
                         dynamic_global_illumination_method=u.DynamicGlobalIlluminationMethod.LUMEN, reflection_method=u.ReflectionMethod.LUMEN).items(): p.set_editor_property("override_" + k, True); p.set_editor_property(k, v)
        pp.set_editor_property("settings", p)
        for l, cs in lights.items():
            for c in cs: c.set_editor_property("affects_world", l == light); c.set_visibility(l == light)
        glow.recapture_sky()
        for name in cameras:
            for n, a in cameras.items(): a.set_editor_property("auto_activate_for_player", u.AutoReceiveInput.PLAYER0 if n == name else u.AutoReceiveInput.DISABLED)
            assert u.EditorLoadingAndSavingUtils.save_map(world, f"/Game/Maps/{light}_{name}"), name; world = u.get_editor_subsystem(u.UnrealEditorSubsystem).get_editor_world()
    u.EditorAssetLibrary.save_directory("/Game", False, True); open(done, "w").write(f"ok meshes {len(seen)} nanite {nanite} triangles {triangles}\n")
try: build()
except Exception: open(done, "w").write(traceback.format_exc()); print(traceback.format_exc())
