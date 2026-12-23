"""The engine's changes to the renderer's C++. Changed files are compiled beside the pinned archive and win over its copies,
so the download stays untouched and an upgrade that moves something fails here with a clear message."""
import re
from pathlib import Path
from stage import replace


def light_rays(text):
    """Bounced light skips what casts no shadow. Grass and other clutter would cost most of the rays and change nothing."""
    text = replace(text, "uint8_t instanceInclusionMask = 0xFF;\n\t\tpush.instanceInclusionMask", "uint8_t instanceInclusionMask = raytracing_inclusion_mask_shadow;\n\t\tpush.instanceInclusionMask", "wiRenderer")
    return replace(text, "uint8_t instanceInclusionMask = 0xFF;\n\tpush.instanceInclusionMask", "uint8_t instanceInclusionMask = raytracing_inclusion_mask_shadow;\n\tpush.instanceInclusionMask", "wiRenderer")


def on_demand_pipelines(text):
    """The renderer builds every combination of pass, material, blending and sampling at startup, thousands of them.
    Build each one the first time something needs it instead, in the background, and give every surface function its own small shader."""
    where = "wiRenderer"
    text = replace(text, "\t\tuint32_t mesh_shader : 1;\t// bool\n\t} bits;\n\tuint32_t value;\n};\nstatic_assert(sizeof(ObjectRenderingVariant) == sizeof(uint32_t));",
                   "\t\tuint32_t mesh_shader : 1;\t// bool\n\t\tuint32_t unused : 7;\n\t\tuint32_t surface;\n\t} bits;\n\tuint64_t value;\n};\nstatic_assert(sizeof(ObjectRenderingVariant) == sizeof(uint64_t));", where)
    text = replace(text, "inline wi::unordered_map<uint32_t, PipelineState>& GetObjectPSOMap", "inline wi::unordered_map<uint64_t, PipelineState>& GetObjectPSOMap", where)
    text = replace(text, "\tstatic wi::unordered_map<uint32_t, PipelineState> PSO_object[", "\tstatic wi::unordered_map<uint64_t, PipelineState> PSO_object[", where)
    a = text.index("// Lookup only, returns nullptr if not compiled yet")
    b = text.index("// Main thread only, while nothing is rendering (EVENT_THREAD_SAFE_POINT)")
    text = text[:a]+"""// Asks for the pipeline when it does not exist yet. Render threads call this in parallel.
static void RequestObjectPSO(ObjectRenderingVariant variant);
inline const PipelineState* GetObjectPSO(ObjectRenderingVariant variant)
{
	const auto& map = GetObjectPSOMap(variant);
	const auto it = map.find(variant.value);
	if (it != map.end())
		return &it->second;
	RequestObjectPSO(variant);
	if (variant.bits.surface == 0)
		return nullptr;
	variant.bits.surface = 0; // the plain look stands in until its own shader is ready
	const auto plain = map.find(variant.value);
	return plain == map.end() ? nullptr : &plain->second;
}
"""+text[b:]
    # The startup loops become one function that builds one variant.
    start = text.index("\tobject_pso_job_ctx.priority = wi::jobsystem::Priority::Low;\n\tfor (uint32_t renderPass = 0;")
    end = text.index("int IsPipelineCreationActive()")
    loops = text[start:end]
    text = text[:start]+"\tobject_pso_job_ctx.priority = wi::jobsystem::Priority::Low;\n}\n@@CREATE@@"+text[end:]
    body = loops[loops.index("\t\t\t\t\t\t\t\t\tPipelineStateDesc desc;"):]
    body = body[:body.index("\t\t\t\t\t\t\t\t}\n\t\t\t\t\t\t\t}\n\t\t\t\t\t\t}\n\t\t\t\t\t}\n\t\t\t\t});")]
    body = replace(body, "constexpr uint32_t msaa_support[] = { 1,2,4,8 };", "const uint32_t msaa_support[] = { wanted.bits.sample_count };", where, 2)
    body = replace(body, "constexpr uint32_t msaa_support[] = { 1,EnvironmentProbeComponent::envmapMSAASampleCount };", "const uint32_t msaa_support[] = { wanted.bits.sample_count };", where)
    body = replace(body, "\t\t\t\t\t\t\t\t\tObjectRenderingVariant variant = {};\n", "\t\t\t\t\t\t\t\t\tObjectRenderingVariant variant = {};\n\t\t\t\t\t\t\t\t\tvariant.bits.surface = wanted.bits.surface;\n", where)
    body = body.replace("continue;", "return;")
    # A surface function replaces the pixel shader, and the vertex shader when it moves points.
    body = replace(body, "\t\t\t\t\t\t\t\t\tswitch (blendMode)\n", """									Shader* own = nullptr;
									if (surface > 0 && surface <= (int)surface_functions.size())
									{
										const auto& function = surface_functions[surface - 1];
										{
											static std::mutex lock;
											static std::deque<std::array<Shader, 2>> kept; // pipelines point at their shaders for as long as they live
											std::scoped_lock hold(lock);
											own = kept.emplace_back().data();
										}
										if (desc.vs != nullptr && function.moves)
											LoadSurfaceShader(ShaderStage::VS, renderPass, alphatest, transparency, shaderType, function, own[0]) ? void(desc.vs = &own[0]) : void();
										if (desc.ps != nullptr && (renderPass == RENDERPASS_MAIN || renderPass == RENDERPASS_ENVMAPCAPTURE || alphatest))
										{
											if (LoadSurfaceShader(ShaderStage::PS, renderPass, alphatest, transparency, shaderType, function, own[1]))
												desc.ps = &own[1];
											else if (renderPass == RENDERPASS_MAIN)
												return; // the plain look stays, and the message says why
										}
									}
									switch (blendMode)
""", where)
    body = body.replace("device->CreatePipelineState(&desc, &pso, &renderpass_info);", "if (!device->CreatePipelineState(&desc, &pso, &renderpass_info)) return;") # refused by the driver: the plain look stays
    create = """
struct SurfaceFunction { std::string name, file; bool moves = false, keeps = false, glows = false; };
static wi::vector<SurfaceFunction> surface_functions;
static std::mutex surface_lock;
static wi::unordered_map<std::string, std::shared_ptr<std::mutex>> surface_locks;

// Compile one of the object shaders with a single surface function in it, or load it when nothing it was made from has changed.
static bool LoadSurfaceShader(ShaderStage stage, uint32_t pass, bool alphatest, bool transparent, uint32_t type, const SurfaceFunction& function, Shader& shader)
{
	std::string file;
	wi::vector<std::string> defines;
	if (stage == ShaderStage::PS)
	{
		file = pass == RENDERPASS_ENVMAPCAPTURE ? "envMapPS" : pass == RENDERPASS_MAIN ? "objectPS" : pass == RENDERPASS_PREPASS ? "objectPS_prepass_alphatest" : pass == RENDERPASS_PREPASS_DEPTHONLY ? "objectPS_prepass_depthonly_alphatest" : "shadowPS_alphatest";
		if (pass == RENDERPASS_MAIN) { defines = MaterialComponent::shaderTypeDefines[type]; if (transparent) defines.push_back("TRANSPARENT"); }
		else if (pass == RENDERPASS_ENVMAPCAPTURE) defines = MaterialComponent::shaderTypeDefines[MaterialComponent::SHADERTYPE_UNLIT];
		else if (pass != RENDERPASS_PREPASS && pass != RENDERPASS_PREPASS_DEPTHONLY && pass != RENDERPASS_SHADOW) return false;
		if (pass == RENDERPASS_SHADOW && transparent) return false;
	}
	else if (stage == ShaderStage::CS) file = "araKeepCS";
	else
	{
		if (pass == RENDERPASS_MAIN) file = "objectVS_common";
		else if (pass == RENDERPASS_PREPASS || pass == RENDERPASS_PREPASS_DEPTHONLY) file = alphatest ? "objectVS_prepass_alphatest" : "objectVS_prepass";
		else if (pass == RENDERPASS_SHADOW) file = transparent ? "shadowVS_transparent" : alphatest ? "shadowVS_alphatest" : "shadowVS";
		else return false;
	}
	std::string binary = SHADERPATH + file;
	for (auto& d : defines) binary += "_" + d;
	binary += "-" + function.name + ".cso";
	std::shared_ptr<std::mutex> own;
	{
		std::scoped_lock hold(surface_lock);
		auto& m = surface_locks[binary];
		if (!m) m = std::make_shared<std::mutex>();
		own = m;
	}
	std::scoped_lock hold(*own); // several pipelines can want the same shader at once
	if (type > 0 && !wi::helper::FileExists(binary) && !wi::helper::FileExists(SHADERSOURCEPATH + file + ".hlsl"))
		return LoadSurfaceShader(stage, pass, alphatest, transparent, 0, function, shader); // a shipped game has no sources, use the closest shader it has
	wi::shadercompiler::RegisterShader(binary);
	if (wi::shadercompiler::IsShaderOutdated(binary))
	{
		wi::shadercompiler::CompilerInput input;
		input.format = device->GetShaderFormat();
		input.stage = stage;
		input.defines = defines;
		input.defines.push_back("ARA_SURFACE_FILE=\\"" + function.file + "\\"");
		std::string sources = SHADERSOURCEPATH;
		wi::helper::MakePathAbsolute(sources);
		input.include_directories.push_back(sources);
		input.shadersourcefilename = sources + file + ".hlsl";
		wi::shadercompiler::CompilerOutput output;
		wi::shadercompiler::Compile(input, output);
		if (!output.IsValid())
		{
			wi::backlog::post(output.error_message, wi::backlog::LogLevel::Error);
			return false;
		}
		wi::shadercompiler::SaveShaderAndMetadata(binary, output);
	}
	wi::vector<uint8_t> data;
	return wi::helper::FileRead(binary, data) && device->CreateShader(stage, data.data(), data.size(), &shader);
}

static void CreateObjectPSO(ObjectRenderingVariant wanted)
{
	const uint32_t renderPass = wanted.bits.renderpass, shaderType = wanted.bits.shadertype, blendMode = wanted.bits.blendmode, cullMode = wanted.bits.cullmode;
	const uint32_t tessellation = wanted.bits.tessellation, alphatest = wanted.bits.alphatest, mesh_shader = wanted.bits.mesh_shader;
	const int surface = (int)wanted.bits.surface;
	const bool transparency = blendMode != BLENDMODE_OPAQUE;
"""+body+"""}

static std::mutex request_lock;
static wi::unordered_set<uint64_t> requested;
static void RequestObjectPSO(ObjectRenderingVariant variant)
{
	{
		std::scoped_lock hold(request_lock);
		if (!requested.insert(variant.value).second)
			return;
	}
	wi::jobsystem::Execute(object_pso_job_ctx, [variant](wi::jobsystem::JobArgs args) { CreateObjectPSO(variant); });
}
// For the engine: which functions exist, and one that changed on disk
void SetSurfaceFunction(int id, const char* name, const char* file, bool moves, bool keeps, bool glows)
{
	if ((int)surface_functions.size() < id) surface_functions.resize(id);
	surface_functions[id - 1].name = name;
	surface_functions[id - 1].file = file;
	surface_functions[id - 1].moves = moves;
	surface_functions[id - 1].keeps = keeps;
	surface_functions[id - 1].glows = glows;
}
bool SurfaceKeeps(int id) { return id > 0 && id <= (int)surface_functions.size() && surface_functions[id - 1].keeps; }
bool LoadSurfaceKeeper(int id, Shader& shader) { return LoadSurfaceShader(ShaderStage::CS, RENDERPASS_MAIN, false, false, 0, surface_functions[id - 1], shader); }
// Compile what a shipped game may need of every function. Returns how many failed.
int CookSurfaceFunctions()
{
	wi::jobsystem::context ctx;
	std::atomic_int failed{ 0 };
	auto cook = [&](const SurfaceFunction& function, ShaderStage stage, uint32_t pass, bool alphatest, bool transparent, uint32_t type) {
		wi::jobsystem::Execute(ctx, [=, &function, &failed](wi::jobsystem::JobArgs args) { Shader shader; if (!LoadSurfaceShader(stage, pass, alphatest, transparent, type, function, shader)) failed++; });
	};
	for (auto& function : surface_functions)
	{
		cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, false, 0);
		cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, true, 0);
		cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, false, MaterialComponent::SHADERTYPE_PBR_CLEARCOAT);
		for (uint32_t pass : { RENDERPASS_PREPASS, RENDERPASS_PREPASS_DEPTHONLY, RENDERPASS_SHADOW })
			cook(function, ShaderStage::PS, pass, true, false, 0);
		if (function.glows)
			for (bool transparent : { false, true }) cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, transparent, MaterialComponent::SHADERTYPE_UNLIT);
		if (function.glows) cook(function, ShaderStage::PS, RENDERPASS_ENVMAPCAPTURE, false, false, 0);
		if (function.keeps) cook(function, ShaderStage::CS, RENDERPASS_MAIN, false, false, 0);
		if (!function.moves) continue;
		cook(function, ShaderStage::VS, RENDERPASS_MAIN, false, false, 0);
		for (bool alphatest : { false, true })
		{
			cook(function, ShaderStage::VS, RENDERPASS_PREPASS, alphatest, false, 0);
			cook(function, ShaderStage::VS, RENDERPASS_SHADOW, alphatest, false, 0);
		}
		cook(function, ShaderStage::VS, RENDERPASS_SHADOW, false, true, 0);
	}
	wi::jobsystem::Wait(ctx);
	return failed;
}
void ReloadSurfaceFunction(int id)
{
	std::scoped_lock hold(request_lock);
	for (uint64_t value : requested)
	{
		ObjectRenderingVariant variant;
		variant.value = value;
		if ((int)variant.bits.surface == id)
			wi::jobsystem::Execute(object_pso_job_ctx, [variant](wi::jobsystem::JobArgs args) { CreateObjectPSO(variant); });
	}
}
"""
    text = text.replace("@@CREATE@@", create)
    text = replace(text, "\t\t\t\t\tvariant.bits.mesh_shader = meshShaderRequested;\n", """					variant.bits.mesh_shader = meshShaderRequested;
					if (material.userdata.x > 0 && material.userdata.x <= surface_functions.size() && !tessellatorRequested && !meshShaderRequested)
					{
						// Passes that only need depth use the function when it moves points or cuts holes.
						const bool shapes = renderPass == RENDERPASS_PREPASS || renderPass == RENDERPASS_PREPASS_DEPTHONLY || renderPass == RENDERPASS_SHADOW;
						const bool sky = renderPass == RENDERPASS_ENVMAPCAPTURE && material.shaderType == MaterialComponent::SHADERTYPE_UNLIT; // the shader for every other surface is slow
						if (renderPass == RENDERPASS_MAIN || sky || (shapes && (alphatestRequested || surface_functions[material.userdata.x - 1].moves)))
							variant.bits.surface = material.userdata.x;
					}
""", where)
    # Shading from the visibility buffer is never switched on here. Do not compile its 28 variants.
    head, tail = text.split("CSTYPE_VISIBILITY_SHADE_UNIFORM_PERMUTATION_BEGIN + args.jobIndex", 1)
    k = head.rindex("wi::jobsystem::Dispatch(ctx, MaterialComponent::SHADERTYPE_COUNT, 1,")
    head = head[:k]+"wi::jobsystem::Dispatch(ctx, 0, 1,"+head[k+len("wi::jobsystem::Dispatch(ctx, MaterialComponent::SHADERTYPE_COUNT, 1,"):]
    return head+"CSTYPE_VISIBILITY_SHADE_UNIFORM_PERMUTATION_BEGIN + args.jobIndex"+tail


def lasting_shelter(text):
    """The map of dry places ignores whatever moves, or a dry patch would travel with every car."""
    return replace(text, "if (object.IsRenderable() && shcam.frustum.CheckBoxFast(aabb))\n				{\n					renderQueue.add(object.mesh_index, uint32_t(i), 0, object.sort_bits);",
        "constexpr uint32_t has_moved = 1u << 30;\n				if (std::memcmp(&vis.scene->matrix_objects[i], &vis.scene->matrix_objects_prev[i], sizeof(XMFLOAT4X4)) != 0) const_cast<ObjectComponent&>(object)._flags |= has_moved;\n				if (object.IsRenderable() && !(object._flags & has_moved) && shcam.frustum.CheckBoxFast(aabb))\n				{\n					renderQueue.add(object.mesh_index, uint32_t(i), 0, object.sort_bits);", "wiRenderer.cpp")


def no_rain_particles(text):
    """araRainCS draws the drops. The renderer would simulate a million of them on top."""
    return text.replace("constexpr uint32_t target_max_particle_count = 1000000;", "constexpr uint32_t target_max_particle_count = 1;").replace("rainEmitter.count = wi::math::Lerp(0, (float)target_max_particle_count, weather.rain_amount);", "rainEmitter.count = 0;")


def light_ray_scene(text):
    """Rays need less detail than the picture. Every mesh gets one structure, from its second lighter version, or the third for large ones, which all its painted and dented
    copies share. The renderer keeps one per level of detail and copy, which took gigabytes, and refits whatever may bend in every frame."""
    where = "wiScene.cpp"
    text = replace(text, "assert(uint32_t(mesh.BLASes.size()) == lod_count);\n				for (uint32_t lod = 0; lod < lod_count; ++lod)", "for (uint32_t lod = std::min(lod_count > 6 ? 3u : 2u, lod_count - 1), once = 0; once < 1; ++once)", where)
    text = replace(text, "auto& geometry = mesh.BLASes[lod].desc", "auto& geometry = mesh.BLASes[0].desc", where)
    # Hair with two sides must not give two sides to the whole figure: rays that start below its lighter version would end inside it and darken the coat.
    text = replace(text, "if (material.IsDoubleSided())\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\tmesh._flags |= MeshComponent::TLAS_FORCE_DOUBLE_SIDED;", "if (material.IsDoubleSided() && !mesh.IsSkinned())\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\tmesh._flags |= MeshComponent::TLAS_FORCE_DOUBLE_SIDED;", where)
    text = replace(text, "						if (flags != geometry.flags)\n", "						if (flags != geometry.flags && !(mesh._flags & (1u << 30))) // that bit marks a copy, see core/native/resources.cpp\n", where)
    text = replace(text, "						if (mesh.streamoutBuffer.IsValid())\n						{\n							if (mesh.BLAS_state", "						if (mesh.streamoutBuffer.IsValid() && mesh.so_pre.IsValid())\n						{\n							if (mesh.BLAS_state", where)
    # Particles would rebuild theirs in every frame, and no ray looks for them.
    text = replace(text, "				if (!emitter.BLAS.IsValid())\n				{\n					emitter.CreateRaytracingRenderData();\n				}\n",
        "				device->WriteTopLevelAccelerationStructureInstance(nullptr, (void*)((size_t)TLAS_instancesMapped + instanceIndex * device->GetTopLevelAccelerationStructureInstanceSize()));\n				return;\n", where)
    return replace(text, "instance.bottom_level = &mesh.BLASes[object.lod];", "instance.bottom_level = &mesh.BLASes[0];", where)


def no_ghosts(text):
    """The list of what rays can hit is only written while there is anything. In a world that was just emptied they would go on through the structures of its last things,
    whose memory is free by then, and the graphics card hangs. So an empty world gets an empty list."""
    return replace(text, "if (instanceArraySize > 0 && IsAccelerationStructureUpdateRequested()", "if ((instanceArraySize > 0 || TLAS.IsValid()) && IsAccelerationStructureUpdateRequested()", "wiScene.cpp")


def steady_rays(text):
    """Figures bend, so what rays see of each has to follow its pose. A crowd would pay for that in every frame and nobody could tell in bounced light:
    32 meshes a frame take turns, which is all of them in most games."""
    where = "wiRenderer.cpp"
    text = replace(text, """			for (size_t i = 0; i < scene.meshes.GetCount(); ++i)
			{
				const MeshComponent& mesh = scene.meshes[i];
				for (auto& BLAS : mesh.BLASes)""", """			static size_t ara_turn = 0;
			const size_t ara_count = scene.meshes.GetCount(), ara_first = ara_count ? ara_turn % ara_count : 0;
			int ara_left = 32;
			for (size_t n = 0; n < ara_count; ++n)
			{
				const size_t i = (ara_first + n) % ara_count;
				const MeshComponent& mesh = scene.meshes[i];
				if (mesh.BLAS_state == MeshComponent::BLAS_STATE_NEEDS_REFIT && !mesh.BLASes.empty())
				{
					if (ara_left <= 0) continue;
					if (--ara_left == 0) ara_turn = i + 1;
				}
				for (auto& BLAS : mesh.BLASes)""", where)
    return text


def light_ray_mesh(text):
    where = "wiScene_Components.cpp"
    text = replace(text, "		const uint32_t lod_count = GetLODCount();\n		BLASes.resize(lod_count);\n		for (uint32_t lod = 0; lod < lod_count; ++lod)\n", "		BLASes.resize(1);\n		for (uint32_t lod = std::min(GetLODCount() > 6 ? 3u : 2u, GetLODCount() - 1), once = 0; once < 1; ++once)\n", where)
    text = replace(text, "			if (streamoutBuffer.IsValid())\n			{\n				desc.flags |= RaytracingAcceleration", "			if (so_pre.IsValid())\n			{\n				desc.flags |= RaytracingAcceleration", where)
    text = replace(text, "				if (so_pos.IsValid())\n				{\n					geometry.triangles.vertex_format", "				if (so_pre.IsValid())\n				{\n					geometry.triangles.vertex_format", where)
    text = replace(text, "CreateRaytracingAccelerationStructure(&desc, &BLASes[lod]);", "CreateRaytracingAccelerationStructure(&desc, &BLASes[0]);", where)
    return replace(text, "device->SetName(&BLASes[lod],", "device->SetName(&BLASes[0],", where)


def sky_probe(text):
    """The reflection of the sky is always kept and also shows what counts as sky: domes and planets, see ara_object_set. The renderer drops it
    as soon as a probe is placed, and that first probe then lights the whole world, wherever it stands."""
    where = "wiRenderer.cpp"
    text = replace(text, "		const bool valid_probe = probe_aabb.layerMask & vis.layerMask;", """		constexpr uint32_t of_sky = 1u << 29;
		const bool only_sky = !(probe_aabb.layerMask & vis.layerMask);
		bool valid_probe = !only_sky;
		for (size_t i = 0; i < vis.scene->objects.GetCount() && !valid_probe; ++i) valid_probe = vis.scene->objects[i]._flags & of_sky;
		const XMFLOAT3 ara_at = only_sky && valid_probe ? vis.camera->Eye : probe.position;""", where)
    a, b = text.index("		const Sphere culler(probe.position, zFarP);"), text.index("shadercam.position = probe.position;")
    text = text[:a] + text[a:b + 40].replace("probe.position", "ara_at") + text[b + 40:]
    text = replace(text, "				if ((aabb.layerMask & vis.layerMask) && (aabb.layerMask & probe_aabb.layerMask) && culler.intersects(aabb))\n				{\n					const ObjectComponent& object = vis.scene->objects[i];",
        "				if (only_sky && !(vis.scene->objects[i]._flags & of_sky)) continue;\n				if ((aabb.layerMask & vis.layerMask) && (only_sky || (aabb.layerMask & probe_aabb.layerMask)) && culler.intersects(aabb))\n				{\n					const ObjectComponent& object = vis.scene->objects[i];", where)
    text = replace(text, "		if (valid_probe) // only draw these if this is a hand placed probe", "		if (!only_sky) // only draw these if this is a hand placed probe", where)
    text = replace(text, "		if (valid_probe && vis.scene->gaussian_scene.IsValid())", "		if (!only_sky && vis.scene->gaussian_scene.IsValid())", where)
    text = replace(text, "	if (vis.scene->probes.GetCount() == 0)\n	{\n		// In this case, there are no probes, so the sky will be rendered to first envmap:\n", "	{\n", where)
    # 16 bits of depth lose whatever is a few kilometres away, and a picture taken before its shaders exist is empty
    text = text.replace("format_depthbuffer_envprobe", "Format::D32_FLOAT")
    text = replace(text, "					render_probe(probe, probe_aabb);\n					rendered_anything = true;", "					render_probe(probe, probe_aabb);\n					probe.render_dirty = IsPipelineCreationActive() > 0;\n					rendered_anything = true;", where)
    return replace(text, "			render_probe(probe, probe_aabb);\n		}\n	}\n	else\n	{", "			render_probe(probe, probe_aabb);\n		}\n	}\n	{", where)


def sky_probe_store(text):
    where = "wiScene.cpp"
    text = replace(text, "		if (probes.GetCount() > 0 && probes[0].texture.IsValid())", "		if (false)", where)
    return replace(text, "		if (probes.GetCount() == 0)\n		{\n			global_dynamic_probe.SetRealTime(true);", "		{\n			global_dynamic_probe.SetRealTime(true);", where)


def fine_colour(text):
    """The picture is kept in 16 bits per channel. The renderer's 11 11 10 format cuts off so much that thin smoke, fog and skies turn yellow and show steps."""
    text = text.replace("format_rendertarget_main", "wi::graphics::Format::R16G16B16A16_FLOAT")
    return text.replace("""	desc.format = Format::R11G11B10_FLOAT;
	desc.width = resolution.x;
	desc.height = resolution.y;
	device->CreateTexture(&desc, nullptr, &res.texture_temporal[0]);""", """	desc.format = Format::R16G16B16A16_FLOAT;
	desc.width = resolution.x;
	desc.height = resolution.y;
	device->CreateTexture(&desc, nullptr, &res.texture_temporal[0]);""")


def sky_pace(text):
    """The reflected sky and the map of the clouds in it change slowly, so they take turns: each is drawn in one frame of four. The engine asks for both in every
    frame after a cut, at the start and while lightning strikes."""
    where = "wiRenderer.cpp"
    text = replace(text, "void LoadShaders()\n{\n", "static int ara_beat = -1;\nvoid SetSkyBeat(int beat) { ara_beat = beat; }\nvoid LoadShaders()\n{\n", where)
    text = replace(text, "	if (vis.scene->weather.IsVolumetricClouds())\n	{\n		VolumetricClouds_Capture(", "	if (vis.scene->weather.IsVolumetricClouds() && (ara_beat < 0 || ara_beat % 4 == 2 || vis.scene->cloudmap_frame < 64))\n	{\n		VolumetricClouds_Capture(", where)
    return replace(text, "		if (probe.texture.IsValid())\n		{\n			render_probe(probe, probe_aabb);\n", "		if (probe.texture.IsValid() && (ara_beat < 0 || ara_beat % 4 == 0))\n		{\n			render_probe(probe, probe_aabb);\n", where)


def dry_eyes(text):
    """The picture is only taken through the water when the camera is near or below it."""
    return replace(text, "			if (scene->weather.IsOceanEnabled())\n			{\n				wi::renderer::Postprocess_Underwater(", "			if (scene->weather.IsOceanEnabled() && camera->Eye.y < scene->weather.oceanParameters.waterHeight + 1 + 1.4f * scene->weather.oceanParameters.wave_amplitude)\n			{\n				wi::renderer::Postprocess_Underwater(", "wiRenderPath3D.cpp")


def solid_bounce(text):
    """Light that bounces within the picture comes from the last one. A flame in it has no place of its own: it lit the ground behind it in squares.
    So this light has a copy from before anything transparent is drawn. Reflections go on using the finished picture, with the flames."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "\tvoid RenderPath3D::DeleteGPUResources()\n\t{\n", "\tstatic std::mutex solid_lock;\n\tstatic std::unordered_map<const RenderPath3D*, Texture> solid; // of every view, without what is transparent\n\tvoid RenderPath3D::DeleteGPUResources()\n\t{\n\t\t{ std::scoped_lock hold(solid_lock); solid.erase(this); }\n", where)
    text = replace(text, "\t\t\t\tssgiResources,\n\t\t\t\trtSceneCopy,\n", "\t\t\t\tssgiResources,\n\t\t\t\t*source,\n", where)
    text = replace(text, "\t\tif (getSSGIEnabled())\n\t\t{\n\t\t\twi::renderer::Postprocess_SSGI(\n", """\t\tif (getSSGIEnabled())
\t\t{
\t\t\tconst Texture* source = &rtSceneCopy;
\t\t\t{
\t\t\t\tstd::scoped_lock hold(solid_lock);
\t\t\t\tif (auto own = solid.find(this); own != solid.end() && own->second.IsValid()) source = &own->second;
\t\t\t}
\t\t\twi::renderer::Postprocess_SSGI(
""", where)
    return replace(text, "\tvoid RenderPath3D::RenderTransparents(CommandList cmd) const\n\t{\n\t\tGraphicsDevice* device = wi::graphics::GetDevice();\n", """\tvoid RenderPath3D::RenderTransparents(CommandList cmd) const
\t{
\t\tGraphicsDevice* device = wi::graphics::GetDevice();
\t\tif (getSSGIEnabled())
\t\t{
\t\t\tTexture* own;
\t\t\t{ std::scoped_lock hold(solid_lock); own = &solid[this]; }
\t\t\tif (!own->IsValid() || own->desc.width != rtSceneCopy.desc.width || own->desc.height != rtSceneCopy.desc.height)
\t\t\t{
\t\t\t\tTextureDesc desc = rtSceneCopy.desc;
\t\t\t\tdesc.mip_levels = 1;
\t\t\t\t*own = {};
\t\t\t\tdevice->CreateTextureZeroed(&desc, own);
\t\t\t}
\t\t\twi::renderer::Postprocess_Downsample4x(rtMain, *own, cmd);
\t\t}
""", where)


def camera_images(text):
    """Cameras that draw into images also show the sea and particles, and the sky behind glass."""
    where = "wiRenderPath3D.cpp"
    # Taking far pictures uses the camera's slot, so it comes first.
    bind = "			wi::renderer::BindCameraCB(\n				*camera,\n				camera_previous,\n				camera_reflection,\n				cmd\n			);\n"
    refresh = "\n			wi::renderer::RefreshImpostors(*scene, cmd);\n"
    text = replace(text, bind + refresh, refresh + bind, where)
    text = replace(text, "				wi::renderer::UpdateVisibility(visibility);\n", "				visibility.flags |= wi::renderer::Visibility::ALLOW_EMITTERS;\n				wi::renderer::UpdateVisibility(visibility);\n", where)
    draw = "					wi::renderer::DrawScene(\n						visibility,\n						RENDERPASS_MAIN,\n						cmd,\n						wi::renderer::DRAWSCENE_TRANSPARENT\n					);\n"
    sky = "					wi::renderer::DrawSky(*scene, cmd);\n"
    return replace(text, draw + sky + "					wi::renderer::DrawLightVisualizers(visibility, cmd);\n", sky +
        draw.replace("DRAWSCENE_TRANSPARENT", "DRAWSCENE_TRANSPARENT | (scene->weather.IsOceanEnabled() && scene->ocean.IsValid() ? wi::renderer::DRAWSCENE_OCEAN : 0)") +
        "					wi::renderer::DrawLightVisualizers(visibility, cmd);\n					wi::renderer::DrawSoftParticles(visibility, false, cmd);\n", where)


def far_pictures(text):
    """Flat pictures of far objects are taken with each material's own surface, from 12 sides at 3 heights, and get smaller sizes too."""
    where = "wiRenderer.cpp"
    text = replace(text, "			push.center = sphere.center;\n			device->PushConstants(&push", "			push.center = sphere.center;\n			std::memcpy(&push.padding, &impostor.swapInDistance, 4);\n			device->PushConstants(&push", where)
    a, b = text.index("void RefreshImpostors("), text.index("void PaintDecals(")
    body = replace(text[a:b], "(float)scene.impostorTextureDim", "256", where)
    body = replace(body, "	BindCommonResources(cmd);\n", "	BindCommonResources(cmd);\n	struct Look { Shader shader; PipelineState pipeline; };\n\tstatic std::unordered_map<uint32_t, Look> own_look; // pipelines are built at the first draw, so the shader must stay where it is\n", where)
    body = replace(body, "XMVECTOR Q = XMQuaternionNormalize(XMQuaternionRotationAxis(XMVectorSet(0, 1, 0, 0), XM_2PI * (float)i / (float)impostorCaptureAngles));", "XMVECTOR Q = XMQuaternionRotationRollPitchYaw(float(i / 12) * 0.4363f, XM_2PI * float(i % 12) / 12.0f, 0);", where)
    body = replace(body, "-boundingsphere.radius, boundingsphere.radius);\n			XMStoreFloat4x4(&impostorcamera.Projection", "boundingsphere.radius, -boundingsphere.radius);\n			XMStoreFloat4x4(&impostorcamera.Projection", where) # near is 1 in the depth buffer
    body = replace(body, "			device->BindPipelineState(&PSO_captureimpostor, cmd);\n", "", where)
    body = replace(body, "				ObjectPushConstants push;\n", """				const MaterialComponent* material = scene.materials.GetComponent(subset.materialID);
				const uint32_t surface = material == nullptr || material->userdata.x > surface_functions.size() ? 0 : material->userdata.x;
				const PipelineState* pso = &PSO_captureimpostor;
				if (surface > 0)
				{
					auto& own = own_look[surface];
					if (!own.pipeline.IsValid())
					{
						const auto& function = surface_functions[surface - 1];
						PipelineStateDesc desc = PSO_captureimpostor.desc;
						if (LoadSurfaceShader(ShaderStage::PS, RENDERPASS_COUNT, false, false, 0, function, own.shader)) desc.ps = &own.shader;
						device->CreatePipelineState(&desc, &own.pipeline);
					}
					if (own.pipeline.IsValid()) pso = &own.pipeline;
				}
				device->BindPipelineState(pso, cmd);

				ObjectPushConstants push;
""", where)
    body = replace(body, "			BlockCompress(scene.impostorRenderTarget_Albedo,", """			for (const Texture* photo : { &scene.impostorRenderTarget_Albedo, &scene.impostorRenderTarget_Normal, &scene.impostorRenderTarget_Surface })
				GenerateMipChain(*photo, MIPGENFILTER_LINEAR, cmd);
			BindCommonResources(cmd);
			BlockCompress(scene.impostorRenderTarget_Albedo,""", where)
    text = text[:a]+body+text[b:]
    text = replace(text, "		if (pass == RENDERPASS_MAIN) { defines =", "		if (pass == RENDERPASS_COUNT) file = \"captureImpostorPS\";\n		else if (pass == RENDERPASS_MAIN) { defines =", where)
    return replace(text, "		cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, true, 0);\n", "		cook(function, ShaderStage::PS, RENDERPASS_MAIN, false, true, 0);\n		cook(function, ShaderStage::PS, RENDERPASS_COUNT, false, false, 0);\n", where)


def lamp_maps(text):
    """A lamp's shadow map has half the size of the sun's, and a narrow beam needs less for the same sharpness. At full size eight lamps cover
    four times the area of the sun, which costs more than the sun itself and makes the renderer shrink all maps, the sun's too, to fit them."""
    old = "\t\t\t\t\t\trect.w = int(max_shadow_resolution_2D * amount);\n\t\t\t\t\t\trect.h = int(max_shadow_resolution_2D * amount);\n"
    new = "\t\t\t\t\t\tconst float open = light.GetType() == LightComponent::SPOT ? std::clamp(light.outerConeAngle * 2 / XM_PIDIV2, 0.25f, 1.0f) : 1;\n\t\t\t\t\t\trect.w = rect.h = std::max(64, int(max_shadow_resolution_2D / 2 * amount * open));\n"
    return replace(text, old, new, "wiRenderer.cpp")


def far_lights(text):
    """Lamps are stored at 1/64 of their strength and with 1/range instead of 1/range², so that both fit into half floats. The shaders undo it, see far_lights in stage.py."""
    where = "wiRenderer.cpp"
    text = replace(text, "SetColor(float4(light.color.x * light.intensity, light.color.y * light.intensity, light.color.z * light.intensity, 1.0f / sqr(light.GetRange())));",
                   "SetColor(float4(light.color.x * light.intensity / 64, light.color.y * light.intensity / 64, light.color.z * light.intensity / 64, 1.0f / light.GetRange()));", where, 3)
    text = replace(text, "SetColor(XMFLOAT4(0, 0, 0, 1.0f / sqr(atten_range)));", "SetColor(XMFLOAT4(0, 0, 0, 1.0f / atten_range));", where)
    return replace(text, "SetColor(XMFLOAT4(0, 0, 0, 1.0f / sqr(force.GetRange())));", "SetColor(XMFLOAT4(0, 0, 0, 1.0f / force.GetRange()));", where)


def figures(text):
    """People and animals by the hundred: far away only the vertices of the level that shows follow the bones. See figure_level in model.cpp."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "namespace ara { uint32_t figure_vertices(wi::ecs::Entity mesh, uint32_t all, bool rays); }\nnamespace wi::renderer\n{\n", where)
    text = replace(text, "push.vertexCount = (uint)mesh.vertex_positions.size();", "push.vertexCount = ara::figure_vertices(entity, (uint)mesh.vertex_positions.size(), vis.scene->IsAccelerationStructureUpdateRequested());", where)
    text = replace(text, "device->Dispatch(((uint32_t)mesh.vertex_positions.size() + 63) / 64, 1, 1, cmd);\n\n				PushBarrier(GPUBarrier::Buffer(&mesh.streamoutBuffer", "device->Dispatch((push.vertexCount + 63) / 64, 1, 1, cmd);\n\n				PushBarrier(GPUBarrier::Buffer(&mesh.streamoutBuffer", where)
    for view in ("shcam.view_projection", "cameras[camera_index].view_projection"):
        text = replace(text, "= (uint8_t)vis.scene->ComputeObjectLODForView(object, aabb, vis.scene->meshes[object.mesh_index], "+view+");",
                       "= vis.scene->meshes[object.mesh_index].streamoutBuffer.IsValid() ? (uint8_t)object.lod : (uint8_t)vis.scene->ComputeObjectLODForView(object, aabb, vis.scene->meshes[object.mesh_index], "+view+");", where)
    return text


def figure_levels(text):
    where = "wiScene.cpp"
    text = replace(text, "namespace wi::scene\n{\n", "namespace ara { uint32_t figure_level(wi::ecs::Entity id, const wi::scene::MeshComponent& mesh, const wi::primitive::AABB& box, const wi::scene::CameraComponent& camera, float bias); extern std::vector<const wi::scene::CameraComponent*> other_eyes; }\nnamespace wi::scene\n{\n", where)
    return replace(text, "object.lod = ComputeObjectLODForView(object, aabb, mesh, camera.GetViewProjection());",
                   """auto level = [&](const CameraComponent& of) { return mesh.IsSkinned() ? (uint16_t)ara::figure_level(object.meshID, mesh, aabb, of, object.lod_bias) : (uint16_t)ComputeObjectLODForView(object, aabb, mesh, of.GetViewProjection()); };
					uint16_t finest = level(camera);
					for (auto* other : ara::other_eyes) finest = std::min(finest, level(*other));
					object.lod = finest;""", where)


def seats(text):
    """Several people at one window, see Seat in view.cpp: the arms of one are not in the picture of another, the body that is only a shadow for one stands there for the others,
    and particles move on once in a frame, not once for everybody who sees them."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "namespace ara { extern int viewer; }\nnamespace wi::renderer\n{\n", where)
    text = replace(text, "			if (maincamera && object.IsNotVisibleInMainCamera())\n				continue;\n", """			if (maincamera && object.IsNotVisibleInMainCamera() && int(object._flags >> 30) == ara::viewer)
				continue;
			if (foreground && int(object._flags >> 30) != ara::viewer)
				continue;
""", where)
    return replace(text, "			const wi::EmittedParticleSystem& emitter = vis.scene->emitters[emitterIndex];\n			Entity entity", """			static wi::vector<bool> moved;
			static uint64_t frame = ~0ull;
			if (frame != device->GetFrameCount()) { frame = device->GetFrameCount(); moved.clear(); }
			if (moved.size() <= emitterIndex) moved.resize(emitterIndex + 1);
			if (moved[emitterIndex]) continue;
			moved[emitterIndex] = true;
			const wi::EmittedParticleSystem& emitter = vis.scene->emitters[emitterIndex];
			Entity entity""", where)


def bent_levels(text):
    """The lighter levels of a mesh were made before it was dented, and a flat panel has two triangles left in them. A bent one stays whole until it is small, see ara_mesh_own.
    Its shadow is drawn with the level that is seen, like that of figures above, or the flat panel would shade its own dents."""
    return replace(text, "object.lod_bias, 0.0f, lod_max);\n\t\treturn uint32_t(lod);", "object.lod_bias, 0.0f, lod_max);\n\t\treturn lod < 3 && mesh.streamoutBuffer.IsValid() && !mesh.IsSkinned() ? 0 : uint32_t(lod);", "wiScene.cpp")


def triangle_groups(text):
    """The buffer of triangle groups had room for the objects whose boxes are on screen, but the shader that fills it goes by their spheres and knows nothing of what is hidden.
    Looking down at large tiles of land it ran over, and the normals that contact shadows and reflections start from came from other triangles."""
    where = "wiRenderer.cpp"
    text = replace(text, "			const AABB& aabb = vis.scene->aabb_objects[args.jobIndex];\n\n			if ((aabb.layerMask & vis.layerMask) && vis.frustum.CheckBoxFast(aabb))\n			{\n				const ObjectComponent& object = vis.scene->objects[args.jobIndex];\n				bool occluded = false;",
        "			const AABB& aabb = vis.scene->aabb_objects[args.jobIndex];\n			{\n				const ObjectComponent& ara_object = vis.scene->objects[args.jobIndex];\n				if (ara_object.meshletCount && wi::math::DistanceSquared(vis.camera->Eye, ara_object.center) <= sqr(ara_object.fadeDistance + ara_object.radius) * 1.01f && vis.frustum.CheckSphere(ara_object.center, ara_object.radius * 1.01f))\n					vis.meshlet_counter.fetch_add(ara_object.meshletCount, std::memory_order_relaxed);\n			}\n\n			if ((aabb.layerMask & vis.layerMask) && vis.frustum.CheckBoxFast(aabb))\n			{\n				const ObjectComponent& object = vis.scene->objects[args.jobIndex];\n				bool occluded = false;", where)
    return replace(text, "					if (filterMask & FILTER_OPAQUE)\n					{\n						vis.meshlet_counter.fetch_add(object.meshletCount, std::memory_order_relaxed);\n					}\n					if (filterMask & FILTER_TRANSPARENT)", "					if (filterMask & FILTER_TRANSPARENT)", where)


def far_picture_store(text):
    where = "wiScene.cpp"
    # Sharp enough to stand in for a tree 60 metres away, with room for the kinds there are, in steps of four and up to 16.
    text = replace(text, "		if (impostors.GetCount() > 0 && !impostorArray.IsValid())\n		{\n", """		const uint32_t pictures = std::min(16u, (uint32_t(impostors.GetCount()) + 3) / 4 * 4) * impostorCaptureAngles * 3;
		if (impostors.GetCount() > 0 && (!impostorArray.IsValid() || impostorArray.desc.array_size < pictures))
		{
			for (size_t i = 0; i < impostors.GetCount(); ++i) { impostors[i].textureIndex = -1; impostors[i].SetDirty(); }
""", where)
    text = replace(text, "desc.array_size = maxImpostorCount * impostorCaptureAngles * 3;", "desc.array_size = pictures;", where)
    text = text.replace("maxImpostorCount", "16u").replace("impostorTextureDim", "256u")
    text = replace(text, "					geometry.impostorSliceOffset = impostor->textureIndex", "					if (impostor->GetStaticImpostorCount() == 0) geometry.impostorSliceOffset = impostor->textureIndex", where) # those draw themselves
    a, b = text.index("			desc.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::RENDER_TARGET; // Note: RenderTarget required"), text.index("			desc.format = Format::BC3_UNORM;\n			desc.bind_flags = BindFlag::SHADER_RESOURCE;")
    text = text[:a]+"""			desc.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::RENDER_TARGET | BindFlag::UNORDERED_ACCESS;
			desc.mip_levels = 7;
			for (Texture* photo : { &impostorRenderTarget_Albedo, &impostorRenderTarget_Normal, &impostorRenderTarget_Surface })
			{
				desc.format = photo == &impostorRenderTarget_Normal ? Format::R11G11B10_FLOAT : Format::R8G8B8A8_UNORM;
				device->CreateTexture(&desc, nullptr, photo);
				for (uint32_t i = 0; i < desc.mip_levels; ++i)
				{
					device->CreateSubresource(photo, SubresourceType::SRV, 0, 1, i, 1);
					device->CreateSubresource(photo, SubresourceType::UAV, 0, 1, i, 1);
				}
			}

"""+text[b:]
    return text


def device(text):
    """A pipeline that a driver refuses is named in the log and skipped, not bound and crashed on. The hash is that of the .cso file: core/tools/shader.py HASH finds it.
    Compute shaders that take derivatives also get the feature they need switched on.
    The big ones, see large() below, are only made for the driver when something binds them. Until then their work is skipped, and the loading screen waits for them."""
    where = "wiGraphicsDevice_Vulkan"
    text = replace(text, "\t\tstd::string entrypoint;\n\n\t\t~Shader_Vulkan()", "\t\tstd::string entrypoint;\n\t\tuint64_t hash = 14695981039346656037ull;\n\n\t\t~Shader_Vulkan()", where)
    text = replace(text, "\t\tmoduleInfo.pCode = (const uint32_t*)shadercode;\n", """\t\tmoduleInfo.pCode = (const uint32_t*)shadercode;
\t\tfor (size_t i = 0; i < shadercode_size; ++i) internal_state->hash = (internal_state->hash ^ ((const uint8_t*)shadercode)[i]) * 1099511628211ull;
""", where)
    text = replace(text, "\t\tVkPipeline pipeline_cs = VK_NULL_HANDLE;\n", "\t\tVkPipeline pipeline_cs = VK_NULL_HANDLE;\n\t\tstd::atomic_int stage_of_making{ 0 }; // of the compute pipeline: 0 ready, 1 waits until it is needed, 2 being made\n\t\tbool traces_light = false;\n", where)
    text = replace(text, "namespace wi::graphics\n{\n\nnamespace vulkan_internal\n{\n", """namespace wi::graphics
{
\tthread_local int make_pipeline_later = 0; // LoadShader says so: 1 later, 2 later and it traces the rays of bounced light
\tstatic std::atomic_bool light_rays{ false };
\tstatic wi::jobsystem::context late_pipelines;
\tint LatePipelines() { return (int)late_pipelines.counter.load(); }
\tbool LightRaysArrived() { return light_rays.exchange(false); }

\tstd::string pipeline_file; // where the pipelines that the driver finished are kept, set before the device is made
\tstatic VkDevice kept_device = VK_NULL_HANDLE;
\tstatic VkPipelineCache* kept_pipelines = nullptr;
\tvoid KeepPipelines(bool wait)
\t{
\t\tstatic wi::jobsystem::context writing;
\t\twriting.priority = wi::jobsystem::Priority::Low;
\t\tif (kept_pipelines != nullptr && !wi::jobsystem::IsBusy(writing)) wi::jobsystem::Execute(writing, [](wi::jobsystem::JobArgs) {
\t\t\tstatic size_t before = 0;
\t\t\tsize_t size = 0;
\t\t\tif (vkGetPipelineCacheData(kept_device, *kept_pipelines, &size, nullptr) != VK_SUCCESS || size == before) return;
\t\t\twi::vector<uint8_t> data(size);
\t\t\tif (vkGetPipelineCacheData(kept_device, *kept_pipelines, &size, data.data()) != VK_SUCCESS) return;
\t\t\tbefore = size;
\t\t\tstatic const std::string part = pipeline_file + "." + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()) + ".new";
\t\t\tif (!wi::helper::FileWrite(part, data.data(), size)) return;
\t\t\tstd::error_code problem; // another game may be reading it right now, then this one tries again next time
\t\t\tstd::filesystem::rename(std::filesystem::u8path(part), std::filesystem::u8path(pipeline_file), problem);
\t\t\tif (problem) { std::filesystem::remove(std::filesystem::u8path(part), problem); before = 0; }
\t\t});
\t\tif (wait) wi::jobsystem::Wait(writing);
\t}

namespace vulkan_internal
{
""", where)
    text = replace(text, "\t\t\tres = vulkan_check(vkCreateComputePipelines(device, pipelineCache, 1, &pipelineInfo, nullptr, &internal_state->pipeline_cs));\n", """\t\t\tif (make_pipeline_later)
\t\t\t{
\t\t\t\tinternal_state->stage_of_making = 1;
\t\t\t\tinternal_state->traces_light = make_pipeline_later == 2;
\t\t\t}
\t\t\telse if ((res = vulkan_check(vkCreateComputePipelines(device, pipelineCache, 1, &pipelineInfo, nullptr, &internal_state->pipeline_cs))) != VK_SUCCESS)
\t\t\t\twilog_error("The driver refuses compute shader %016llx", (unsigned long long)internal_state->hash);
""", where)
    text = replace(text, "\t\t\tvkCmdBindPipeline(commandlist.GetCommandBuffer(), VK_PIPELINE_BIND_POINT_COMPUTE, internal_state->pipeline_cs);\n", """\t\t\tint waiting = 1;
\t\t\tif (internal_state->stage_of_making.compare_exchange_strong(waiting, 2))
\t\t\t{
\t\t\t\twi::jobsystem::Execute(late_pipelines, [this, keep = wi::allocator::shared_ptr<void>(cs->internal_state)](wi::jobsystem::JobArgs) {
\t\t\t\t\tauto shader = (Shader_Vulkan*)keep.get();
\t\t\t\t\tVkComputePipelineCreateInfo info = {};
\t\t\t\t\tinfo.sType = VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO;
\t\t\t\t\tinfo.layout = shader->layout.pipeline_layout;
\t\t\t\t\tinfo.stage = shader->stageInfo;
\t\t\t\t\tVkPipeline made = VK_NULL_HANDLE;
\t\t\t\t\tif (vulkan_check(vkCreateComputePipelines(device, pipelineCache, 1, &info, nullptr, &made)) != VK_SUCCESS)
\t\t\t\t\t{
\t\t\t\t\t\twilog_error("The driver refuses compute shader %016llx", (unsigned long long)shader->hash);
\t\t\t\t\t\treturn;
\t\t\t\t\t}
\t\t\t\t\tshader->pipeline_cs = made;
\t\t\t\t\tshader->stage_of_making = 0;
\t\t\t\t\tif (shader->traces_light) light_rays = true;
\t\t\t\t});
\t\t\t}
\t\t\tif (waiting != 0)
\t\t\t{
\t\t\t\tcommandlist.active_cs = nullptr;
\t\t\t\tif (commandlist.layout.pipeline_layout != internal_state->layout.pipeline_layout)
\t\t\t\t{
\t\t\t\t\tcommandlist.layout = internal_state->layout; // the constants of the skipped work still need one
\t\t\t\t\tcommandlist.binder.dirty |= DescriptorBinder::DIRTY_DESCRIPTOR;
\t\t\t\t}
\t\t\t\treturn;
\t\t\t}
\t\t\tvkCmdBindPipeline(commandlist.GetCommandBuffer(), VK_PIPELINE_BIND_POINT_COMPUTE, internal_state->pipeline_cs);
""", where)
    # The driver's finished pipelines in a file: some drivers keep them by themselves, others made every start wait for all of them again.
    text = replace(text, "#include \"wiGraphicsDevice_Vulkan.h\"\n", "#include \"wiGraphicsDevice_Vulkan.h\"\n#include <chrono>\n#include <filesystem>\n", where)
    text = replace(text, "#ifdef VULKAN_PIPELINE_CACHE_ENABLED", "#if 1", where)
    text = replace(text, "namespace vulkan_internal\n{\n", "namespace vulkan_internal\n{\n\tinline std::string get_shader_cache_path() { return pipeline_file; }\n", where)
    text = replace(text, "\tinline std::string get_shader_cache_path()\n\t{\n\t\treturn wi::helper::GetCurrentPath() + \"/pso_cache_vulkan\";\n\t}\n", "", where)
    text = replace(text, "\t\t\tif (!wi::helper::FileRead(get_shader_cache_path(), pipelineData))\n", "\t\t\tif (!wi::helper::FileExists(pipeline_file) || !wi::helper::FileRead(pipeline_file, pipelineData) || pipelineData.size() < 32 || pipelineData.size() > (400 << 20)) // a very large one is full of what nobody uses any more\n", where)
    text = replace(text, "\t\t\tvulkan_check(vkCreatePipelineCache(device, &createInfo, nullptr, &pipelineCache));\n\t\t}\n#endif\n", "\t\t\tvulkan_check(vkCreatePipelineCache(device, &createInfo, nullptr, &pipelineCache));\n\t\t\tkept_device = device;\n\t\t\tkept_pipelines = &pipelineCache;\n\t\t}\n#endif\n", where)
    text = replace(text, "\t\t\tx->pipelines_worker.clear();\n\t\t}\n\n\t\tif (pipelineCache != VK_NULL_HANDLE)\n", "\t\t\tx->pipelines_worker.clear();\n\t\t}\n\n\t\tif (false) // what is kept is found by its content and never wrong\n", where)
    for start in ("Dispatch(uint32_t threadGroupCountX, uint32_t threadGroupCountY, uint32_t threadGroupCountZ, CommandList cmd)", "DispatchIndirect(const GPUBuffer* args, uint64_t args_offset, CommandList cmd)"):
        text = replace(text, f"\tvoid GraphicsDevice_Vulkan::{start}\n\t{{\n", f"\tvoid GraphicsDevice_Vulkan::{start}\n\t{{\n\t\tif (GetCommandList(cmd).active_cs == nullptr) return;\n", where)
    text = replace(text, "&pipelineInfo, nullptr, &internal_state->pipeline));\n", """&pipelineInfo, nullptr, &internal_state->pipeline));
\t\t\tif (res != VK_SUCCESS)
\t\t\t{
\t\t\t\tauto name = [](const Shader* shader) { return shader == nullptr ? 0ull : (unsigned long long)to_internal(shader)->hash; };
\t\t\t\twilog_error("The driver refuses the pipeline of vertex shader %016llx, pixel shader %016llx, mesh shader %016llx (%u images, depth format %d, %u samples)",
\t\t\t\t\tname(desc->vs), name(desc->ps), name(desc->ms), renderpass_info->rt_count, (int)renderpass_info->ds_format, renderpass_info->sample_count);
\t\t\t}
""", where)
    text = replace(text, "\t\tassert(pipeline != VK_NULL_HANDLE);\n\n\t\tvkCmdBindPipeline(commandlist.GetCommandBuffer(), VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline);", "\t\tif (pipeline != VK_NULL_HANDLE) vkCmdBindPipeline(commandlist.GetCommandBuffer(), VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline);", where)
    return replace(text, "\t\t\t\tif (checkExtensionSupport(VK_EXT_CONDITIONAL_RENDERING_EXTENSION_NAME, available_deviceExtensions))\n", """\t\t\t\tstatic VkPhysicalDeviceComputeShaderDerivativesFeaturesKHR derivatives = {};
\t\t\t\tderivatives = {};
\t\t\t\tfor (const char* name : { "VK_KHR_compute_shader_derivatives", "VK_NV_compute_shader_derivatives" })
\t\t\t\t{
\t\t\t\t\tif (!checkExtensionSupport(name, available_deviceExtensions))
\t\t\t\t\t\tcontinue;
\t\t\t\t\tenabled_deviceExtensions.push_back(name);
\t\t\t\t\tderivatives.sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_SHADER_DERIVATIVES_FEATURES_KHR;
\t\t\t\t\t*features_chain = &derivatives;
\t\t\t\t\tfeatures_chain = &derivatives.pNext;
\t\t\t\t\tbreak;
\t\t\t\t}

\t\t\t\tif (checkExtensionSupport(VK_EXT_CONDITIONAL_RENDERING_EXTENSION_NAME, available_deviceExtensions))
""", where)


def lent_scratch(text):
    """The space a ray structure needs while it is built is as large as the structure. The renderer keeps it for good, but only those that follow a movement need it again:
    a land of 4 km held half a gigabyte for nothing. The others now borrow it from blocks that go when the frame is done."""
    where = "wiGraphicsDevice_Vulkan"
    text = replace(text, "scratch_alignment) + std::max(internal_state->sizeInfo.buildScratchSize, internal_state->sizeInfo.updateScratchSize);", """scratch_alignment);
		const bool ara_keeps = desc->type == RaytracingAccelerationStructureDesc::Type::TOPLEVEL || (desc->flags & RaytracingAccelerationStructureDesc::FLAG_ALLOW_UPDATE);
		if (ara_keeps) bufferInfo.size += std::max(internal_state->sizeInfo.buildScratchSize, internal_state->sizeInfo.updateScratchSize);""", where)
    text = replace(text, "		internal_state->scratch_address = buffer_address + align(internal_state->sizeInfo.accelerationStructureSize, scratch_alignment);",
        "		internal_state->scratch_address = ara_keeps ? buffer_address + align(internal_state->sizeInfo.accelerationStructureSize, scratch_alignment) : 0;", where)
    return replace(text, "		info.scratchData.deviceAddress = dst_internal->scratch_address;\n", """		info.scratchData.deviceAddress = dst_internal->scratch_address;
		if (dst_internal->scratch_address == 0)
		{
			static std::mutex ara_lock;
			static VkDeviceAddress ara_next = 0, ara_end = 0;
			static uint64_t ara_frame = ~0ull;
			const VkDeviceSize step = std::max((VkDeviceSize)acceleration_structure_properties.minAccelerationStructureScratchOffsetAlignment, (VkDeviceSize)256);
			const VkDeviceSize need = align(dst_internal->sizeInfo.buildScratchSize, step);
			std::scoped_lock hold(ara_lock);
			if (ara_frame != FRAMECOUNT || ara_next + need > ara_end)
			{
				VkBufferCreateInfo block = {};
				block.sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
				block.size = std::max(need, (VkDeviceSize)(8 << 20));
				block.usage = VK_BUFFER_USAGE_STORAGE_BUFFER_BIT | VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;
				block.sharingMode = VK_SHARING_MODE_EXCLUSIVE;
				VmaAllocationCreateInfo where = {};
				where.usage = VMA_MEMORY_USAGE_GPU_ONLY;
				VkBuffer buffer = VK_NULL_HANDLE;
				VmaAllocation allocation = VK_NULL_HANDLE;
				if (vulkan_check(vmaCreateBufferWithAlignment(allocationhandler->allocator, &block, &where, step, &buffer, &allocation, nullptr)) != VK_SUCCESS) return;
				VkBufferDeviceAddressInfo at = {};
				at.sType = VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_INFO;
				at.buffer = buffer;
				ara_next = vkGetBufferDeviceAddress(device, &at);
				ara_end = ara_next + block.size;
				ara_frame = FRAMECOUNT;
				std::scoped_lock destroy(allocationhandler->destroylocker);
				allocationhandler->destroyer_buffers.push_back(std::make_pair(std::make_pair(buffer, allocation), FRAMECOUNT));
			}
			info.scratchData.deviceAddress = ara_next;
			ara_next += need;
		}
""", where)


def own_pass_order(text):
    """A picture pass of our own (the rain) cleared its picture before the picture was ready to be written."""
    clear = "\tdevice->ClearUAV(&output, 0, cmd);\n\tdevice->Barrier(GPUBarrier::Memory(&output), cmd);\n\n"
    ready = "\tdevice->Barrier(GPUBarrier::Image(&output, output.desc.layout, ResourceState::UNORDERED_ACCESS), cmd);\n\n"
    return replace(text, clear + ready, ready + clear, "wiRenderer")


def clear_in_turn(text):
    """A resource that shaders may write may also be cleared, and the smooth picture of a pass with several samples is written as colour,
    but the renderer's barriers waited for neither."""
    where = "wiGraphicsDevice_Vulkan"
    for side in ("dst", "src"):
        line = f"\t\t\t\tbarrier.{side}AccessMask = _ParseResourceState(image.layout);\n"
        text = replace(text, line, line + f"""\t\t\t\tif (has_flag(image.layout, ResourceState::COPY_DST))
\t\t\t\t{{
\t\t\t\t\tbarrier.{side}StageMask |= VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT;
\t\t\t\t\tbarrier.{side}AccessMask |= VK_ACCESS_2_COLOR_ATTACHMENT_WRITE_BIT;
\t\t\t\t}}
""", where)
    return replace(text, "\t\t\tflags |= VK_ACCESS_2_SHADER_WRITE_BIT;\n", "\t\t\tflags |= VK_ACCESS_2_SHADER_WRITE_BIT | VK_ACCESS_2_TRANSFER_WRITE_BIT;\n", where)


def spoken_checks(text):
    """--validate prints what the driver's checking layer finds, on every system, and says so when that layer is missing. One complaint
    is about a mark that the shader compiler writes twice; it harms nothing and would hide the rest."""
    where = "wiGraphicsDevice_Vulkan"
    text = replace(text, "\t\t// Log debug message\n\t\tstd::string ss;\n", "\t\tif (strstr(callback_data->pMessage, \"decorated with RelaxedPrecision multiple times\") != nullptr) return VK_FALSE;\n\t\tstd::string ss;\n", where)
    for level in ("Warning", "Error"):
        text = replace(text, f"wi::helper::DebugOut(ss, wi::helper::DebugLevel::{level});\n\t\t}}", "fputs(ss.c_str(), stderr);\n\t\t}", where)
    return replace(text, "\t\t// Create instance:\n\t\t{\n", """\t\tif (validationMode != ValidationMode::Disabled && instanceLayers.empty())
\t\t\tfputs("--validate needs Vulkan's validation layer (the package vulkan-validationlayers, or the Vulkan SDK on Windows). Nothing is checked.\\n", stderr);

\t\t// Create instance:
\t\t{
""", where)


def large(text):
    """Ray tracing and the many kinds of materials take most of the time that a driver needs at the first start, and a game uses few of them."""
    text = replace(text, "namespace wi::renderer\n{\n", """namespace wi::graphics { extern thread_local int make_pipeline_later; int LatePipelines(); }
namespace wi::renderer
{
""", "wiRenderer")
    text = replace(text, "\tstd::string shaderbinaryfilename = SHADERPATH + filename;\n\n\tif (!permutation_defines.empty())", """\tauto starts = [&](const char* name) { return filename.rfind(name, 0) == 0; };
\tstruct Later { Later(int how) { wi::graphics::make_pipeline_later = how; } ~Later() { wi::graphics::make_pipeline_later = 0; } }
\t\tlater(starts("ddgi_raytraceCS") ? 2 : starts("visibility_surfaceCS") || starts("raytraceCS") || starts("rtreflectionCS") || starts("rtdiffuseCS") || starts("rtaoCS")
\t\t\t|| starts("rtshadowCS") || starts("surfel_raytraceCS"));
\t// Nothing here uses these: the path tracer, baked light and surfels, and materials seen through windows or with parallax
\tif (starts("raytraceCS") || starts("surfel_raytraceCS") || starts("renderlightmapPS")) return true;
\tstd::string shaderbinaryfilename = SHADERPATH + filename;

\tif (!permutation_defines.empty())""", "wiRenderer")
    text = replace(text, "		device->CreatePipelineState(&desc, &PSO_renderlightmap);\n", "", "wiRenderer")
    # Only clear coat, water and blended ground change the direction and roughness that this pass keeps. The other kinds share one shader.
    first = "		{\n			auto defines = MaterialComponent::shaderTypeDefines[args.jobIndex];\n			defines.push_back(\"PRIMITIVEID_UNIFORM\");\n			LoadShader(\n				ShaderStage::CS,\n				shaders[CSTYPE_VISIBILITY_SURFACE_UNIFORM"
    text = replace(text, first, "		if (ara_same_surface(args.jobIndex) != args.jobIndex) return;\n" + first, "wiRenderer")
    text = replace(text, "void LoadShaders()\n{\n", """static uint32_t ara_same_surface(uint32_t kind)
{
	return kind == MaterialComponent::SHADERTYPE_WATER || kind == MaterialComponent::SHADERTYPE_PBR_CLEARCOAT || kind == MaterialComponent::SHADERTYPE_PBR_TERRAINBLENDED ? kind
		: kind == MaterialComponent::SHADERTYPE_PBR_CLOTH_CLEARCOAT ? MaterialComponent::SHADERTYPE_PBR_CLEARCOAT : MaterialComponent::SHADERTYPE_PBR;
}
void LoadShaders()
{
""", "wiRenderer")
    at = text.index("	wi::jobsystem::Wait(ctx);\n", text.index("shaders[CSTYPE_VISIBILITY_SURFACE_UNIFORM"))
    text = text[:at] + "	wi::jobsystem::Wait(ctx);\n	for (uint32_t i = 0; i < MaterialComponent::SHADERTYPE_COUNT; ++i) for (uint32_t first : { CSTYPE_VISIBILITY_SURFACE_UNIFORM_PERMUTATION_BEGIN, CSTYPE_VISIBILITY_SURFACE_DIVERGENT_PERMUTATION_BEGIN })\n		shaders[first + i] = shaders[first + ara_same_surface(i)];\n" + text[at:]
    return replace(text, "\tret += object_pso_job_ctx.counter.load();\n", "\tret += object_pso_job_ctx.counter.load();\n\tret += wi::graphics::LatePipelines();\n", "wiRenderer")


def coarse_haze(text):
    """Haze and smoke are shaded once for four pixels, see ara_emitter_set. What is drawn after them must not inherit that."""
    end = text.index("	void EmittedParticleSystem::DrawForShadowmap")
    head = text[:end]
    at = head.rindex("\t\tdevice->EventEnd(cmd);")
    return head[:at] + "\t\tdevice->BindShadingRate(ShadingRate::RATE_1X1, cmd);\n" + text[at:]


def true_sea(text):
    """Waves in metres and seconds, the same sea on every computer. The renderer mixes metres with gravity in centimetres, so its
    waves run ten times too fast and their height follows no unit. Real short waves are as steep as they can be before they break,
    whatever the wind; a higher sea only has longer waves as well. So the spectrum made here is that limit (Phillips' .0081), and
    ara_sea finds where it has to end for the wanted height (four times the usual distance from the mean, as sailors count).
    oceanSimulatorCS applies that every frame, so the sea can rise without being made anew."""
    text = replace(text, "	float Gauss()\n	{\n		float u1 = rand() / (float)RAND_MAX;\n		float u2 = rand() / (float)RAND_MAX;\n", """	static uint32_t ara_dice;
	static float ara_roll()
	{
		ara_dice = ara_dice * 1664525u + 1013904223u;
		return float(ara_dice >> 8) / 16777216.0f;
	}
	static float ara_short;			// waves this short in metres, over 2 pi, are left out
	static double ara_energy[257];	// share of every ring of waves, by how many fit into the patch, in the square of the height
	struct AraSea { float peak = 0, gain = 0, steepness = 0; };
	static AraSea ara_sea(float height, float patch)
	{
		static float made_height = -1, made_patch = -1;
		static double made_of = -1;
		static AraSea sea;
		if (made_height == height && made_patch == patch && made_of == ara_energy[1])
			return sea;
		made_height = height; made_patch = patch; made_of = ara_energy[1];
		auto sum = [](float peak, int power) {
			double all = 0;
			for (int n = 1; n < 257; ++n)
				all += ara_energy[n] * std::exp(-1.25 * peak * peak / (double(n) * n)) * (power ? double(n) * n : 1);
			return all;
		};
		const double want = height * height / 16.0, most = sum(0, 0);
		sea = {};
		if (want <= 0 || most <= 0)
			return sea;
		if (want < most)
		{
			float low = 0, high = 2048;
			for (int i = 0; i < 40; ++i)
				(sum((low + high) * 0.5f, 0) > want ? low : high) = (low + high) * 0.5f;
			sea.peak = (low + high) * 0.5f;
		}
		sea.gain = float(std::sqrt(want / std::max(1e-30, sum(sea.peak, 0))));
		sea.steepness = float(std::sqrt(sum(sea.peak, 1)) * sea.gain * 2 * XM_PI / patch);
		return sea;
	}
	float Gauss()
	{
		float u1 = ara_roll();
		float u2 = ara_roll();
""", "wiOcean")
    text = replace(text, "		float w = l / 1000;\n", "		float w = ara_short;\n", "wiOcean")
    text = replace(text, "		float a = params.wave_amplitude * 1e-7f;	// It is too small. We must scale it for editing.\n", """		const float ara_step = 2 * XM_PI / params.patch_length;
		float a = 0.0081f / 4 / 1.681f * ara_step * ara_step; // 1.681: the wind's share of all directions, see Phillips
		ara_dice = 20;
		ara_short = params.patch_length / params.dmap_dim * 0.45f;
		for (double& e : ara_energy)
			e = 0;
""", "wiOcean")
    text = replace(text, "std::sqrt(GRAV_ACCEL * sqrtf(K.x * K.x + K.y * K.y));\n", """std::sqrt(9.81f * sqrtf(K.x * K.x + K.y * K.y));
				const int ara_ring = int(std::sqrt(K.x * K.x + K.y * K.y) / ara_step + 0.5f);
				const XMFLOAT2 ara_h = out_h0[i * (height_map_dim + 4) + j];
				if (ara_ring < 257)
					ara_energy[ara_ring] += 2 * (double(ara_h.x) * ara_h.x + double(ara_h.y) * ara_h.y); // every wave and its mirror image add up
""", "wiOcean")
    text = replace(text, "		cb.xOceanMapHalfTexel = 0.5f / params.dmap_dim;\n", "", "wiOcean")
    return replace(text, "		cb.xOceanWaveAmplitude = params.wave_amplitude;\n", """		// See araSea.hlsli.
		const AraSea ara = ara_sea(params.wave_amplitude, params.patch_length);
		cb.xOceanWaveAmplitude = ara.gain;
		cb.xOcean_padding1 = ara.peak;
		std::memcpy(&cb.xOcean_padding2, &ara.steepness, sizeof(float));
		cb.xOceanMapHalfTexel = params.wave_amplitude;
""", "wiOcean")


def quiet_end(text):
    """A program on Windows cannot start the thread that wakes the workers while it ends, and dies of trying. The workers are gone by then."""
    return replace(text, """		~InternalState()
		{
			ShutDown();
		}""", """		~InternalState()
		{
#ifdef _WIN32
			for (auto& x : resources) for (auto& thread : x.threads) if (thread.joinable()) thread.detach();
#else
			ShutDown();
#endif
		}""", "wiJobSystem")


patches = {"wiJobSystem.cpp": quiet_end, "wiOcean.cpp": true_sea, "wiEmittedParticle.cpp": coarse_haze, "wiGraphicsDevice_Vulkan.cpp": lambda text: spoken_checks(clear_in_turn(lent_scratch(device(text)))), "wiRenderPath3D.cpp": lambda text: solid_bounce(camera_images(dry_eyes(fine_colour(text)).replace("wi::renderer::wi::", "wi::"))), "wiScene_Components.cpp": light_ray_mesh, "wiRenderer.cpp": lambda text: seats(own_pass_order(triangle_groups(far_lights(large(steady_rays(sky_pace(sky_probe(figures(lamp_maps(far_pictures(lasting_shelter(light_rays(on_demand_pipelines(fine_colour(text))))))))))))))), "wiScene.cpp": lambda text: sky_probe_store(far_picture_store(bent_levels(figure_levels(light_ray_scene(no_ghosts(no_rain_particles(text)))))))}


def run(sdk, out):
    """Write the changed files and return them. Unchanged results keep their time, so nothing recompiles needlessly."""
    folder = out/"renderer"
    folder.mkdir(parents=True, exist_ok=True)
    files = []
    for name, patch in patches.items():
        text = patch((sdk/name).read_text())
        target = folder/name
        if not target.exists() or target.read_text() != text:
            target.write_text(text)
        files.append(target)
    return files
