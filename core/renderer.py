"""The engine's changes to the renderer's C++. Changed files are compiled beside the pinned archive and win over its copies,
so the download stays untouched and an upgrade that moves something fails here with a clear message."""
import re
from pathlib import Path
from stage import here, replace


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
	else if (stage == ShaderStage::CS && pass == RENDERPASS_PREPASS) { file = "araMatterCS"; defines = MaterialComponent::shaderTypeDefines[type]; if (alphatest) defines.push_back("ARA_LEAN"); } // it knows no holes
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
bool LoadSurfaceMatter(int id, bool coat, bool lean, Shader& shader) { return LoadSurfaceShader(ShaderStage::CS, RENDERPASS_PREPASS, lean, false, coat ? MaterialComponent::SHADERTYPE_PBR_CLEARCOAT : 0, surface_functions[id - 1], shader); }
int SurfaceFunctionCount() { return (int)surface_functions.size(); }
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
		for (uint32_t type : { MaterialComponent::SHADERTYPE_PBR, MaterialComponent::SHADERTYPE_PBR_CLEARCOAT })
			for (bool lean : { false, true }) cook(function, ShaderStage::CS, RENDERPASS_PREPASS, lean, false, type);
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
    # The renderer's own shading from the visibility buffer is never used, see once.cpp. Do not compile its 28 variants.
    head, tail = text.split("CSTYPE_VISIBILITY_SHADE_UNIFORM_PERMUTATION_BEGIN + args.jobIndex", 1)
    k = head.rindex("wi::jobsystem::Dispatch(ctx, MaterialComponent::SHADERTYPE_COUNT, 1,")
    head = head[:k]+"wi::jobsystem::Dispatch(ctx, 0, 1,"+head[k+len("wi::jobsystem::Dispatch(ctx, MaterialComponent::SHADERTYPE_COUNT, 1,"):]
    return head+"CSTYPE_VISIBILITY_SHADE_UNIFORM_PERMUTATION_BEGIN + args.jobIndex"+tail


def bright_histogram(text):
    """The eye sees how bright lamps really are, see adaptation in stage.py."""
    return replace(text, "	luminance_log_max = 2.0f;", "	luminance_log_max = 7.0f;", "wiRenderer.cpp")


def lasting_shelter(text):
    """The map of dry places leaves out what is on the move, or a dry patch would travel with every car. What stands still for a second keeps the rain off again, and what is new does so at once."""
    text = replace(text, "			device->EventBegin(\"Rain Blocker\", cmd);\n", "			if (ara::still.size() > 2 * vis.scene->objects.GetCount() + 64)\n				ara::still.clear();\n			device->EventBegin(\"Rain Blocker\", cmd);\n", "wiRenderer.cpp")
    return replace(text, "if (object.IsRenderable() && shcam.frustum.CheckBoxFast(aabb))\n				{\n					renderQueue.add(object.mesh_index, uint32_t(i), 0, object.sort_bits);", """if (object.IsRenderable() && shcam.frustum.CheckBoxFast(aabb) && ara::stands_still(vis.scene->objects.GetEntity(i), vis.scene->matrix_objects[i], device->GetFrameCount()))
				{
					renderQueue.add(object.mesh_index, uint32_t(i), 0, object.sort_bits);""", "wiRenderer.cpp")


def no_rain_particles(text):
    """araRainCS draws the drops. The renderer would simulate a million of them on top."""
    return text.replace("constexpr uint32_t target_max_particle_count = 1000000;", "constexpr uint32_t target_max_particle_count = 1;").replace("rainEmitter.count = wi::math::Lerp(0, (float)target_max_particle_count, weather.rain_amount);", "rainEmitter.count = 0;")


def light_ray_scene(text):
    """Rays need less detail than the picture. Every mesh gets one structure, from its second lighter version, or the third for large ones, which all its painted and dented
    copies share. The renderer keeps one per level of detail and copy, which took gigabytes, and refits whatever may bend in every frame."""
    where = "wiScene.cpp"
    text = replace(text, "namespace wi::scene\n{\n", "namespace wi::scene\n{\n	extern bool ara_rays_finest;\n", where)
    text = replace(text, "assert(uint32_t(mesh.BLASes.size()) == lod_count);\n				for (uint32_t lod = 0; lod < lod_count; ++lod)", "for (uint32_t lod = ara_rays_finest ? 0 : std::min(lod_count > 6 ? 3u : 2u, lod_count - 1), once = 0; once < 1; ++once)", where)
    text = replace(text, "auto& geometry = mesh.BLASes[lod].desc", "auto& geometry = mesh.BLASes[0].desc", where)
    # Hair with two sides must not give two sides to the whole figure: rays that start below its lighter version would end inside it and darken the coat.
    text = replace(text, "if (material.IsDoubleSided())\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\tmesh._flags |= MeshComponent::TLAS_FORCE_DOUBLE_SIDED;", "if (material.IsDoubleSided() && !mesh.IsSkinned())\n\t\t\t\t\t\t{\n\t\t\t\t\t\t\tmesh._flags |= MeshComponent::TLAS_FORCE_DOUBLE_SIDED;", where)
    text = replace(text, "						if (flags != geometry.flags)\n", "						if (flags != geometry.flags && !(mesh._flags & (1u << 30))) // that bit marks a copy, see core/native/resources.cpp\n", where)
    text = replace(text, "						if (mesh.streamoutBuffer.IsValid())\n						{\n							if (mesh.BLAS_state", "						if (mesh.streamoutBuffer.IsValid() && mesh.so_pre.IsValid())\n						{\n							if (mesh.BLAS_state", where)
    # Particles would rebuild theirs in every frame, and no ray looks for them.
    text = replace(text, "				if (!emitter.BLAS.IsValid())\n				{\n					emitter.CreateRaytracingRenderData();\n				}\n",
        "				device->WriteTopLevelAccelerationStructureInstance(nullptr, (void*)((size_t)TLAS_instancesMapped + instanceIndex * device->GetTopLevelAccelerationStructureInstanceSize()));\n				return;\n", where)
    # A painted copy may be glass or a fence while the original, whose structure it shares, is solid.
    text = replace(text, "					if (mesh.IsDoubleSided() || mesh._flags & MeshComponent::TLAS_FORCE_DOUBLE_SIDED)\n", """					if (mesh._flags & (1u << 30)) for (auto& subset : mesh.subsets)
					{
						const MaterialComponent* material = materials.GetComponent(subset.materialID);
						if (material != nullptr && (material->IsAlphaTestEnabled() || (material->GetFilterMask() & FILTER_TRANSPARENT) || !material->IsCastingShadow()))
						{
							instance.flags |= RaytracingAccelerationStructureDesc::TopLevel::Instance::FLAG_FORCE_NON_OPAQUE;
							break;
						}
					}

					if (mesh.IsDoubleSided() || mesh._flags & MeshComponent::TLAS_FORCE_DOUBLE_SIDED)
""", where)
    return replace(text, "instance.bottom_level = &mesh.BLASes[object.lod];", "instance.bottom_level = &mesh.BLASes[0];", where)


def no_ghosts(text):
    """The list of what rays can hit is only written while there is anything. In a world that was just emptied they would go on through the structures of its last things,
    whose memory is free by then, and the graphics card hangs. So an empty world gets an empty list."""
    return replace(text, "if (instanceArraySize > 0 && IsAccelerationStructureUpdateRequested()", "if ((instanceArraySize > 0 || TLAS.IsValid()) && IsAccelerationStructureUpdateRequested()", "wiScene.cpp")


def steady_rays(text):
    """Figures bend, so what rays see of each has to follow its pose. A crowd would pay for that in every frame and nobody could tell in bounced light:
    32 meshes a frame take turns, which is all of them in most games. New ones take turns too, see trees_in_turn."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "namespace wi::scene { extern bool loading, ara_rays_finest; extern uint32_t new_turns; extern wi::graphics::Texture probe_light; extern wi::graphics::GPUBuffer probe_turns; int TreesWaiting(); bool TreeWaits(const wi::graphics::RaytracingAccelerationStructure& tree); }\nnamespace wi::renderer\n{\n", where)
    text = replace(text, "	if (!scene.ddgi.ray_buffer.IsValid())\n		return;\n", "	if (!scene.ddgi.ray_buffer.IsValid() || wi::scene::loading)\n		return;\n", where)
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
				if (!mesh.BLASes.empty() && wi::scene::TreeWaits(mesh.BLASes[0]))
					continue;
				if (mesh.BLAS_state == MeshComponent::BLAS_STATE_NEEDS_REFIT && !mesh.BLASes.empty())
				{
					if (ara_left <= 0) continue;
					if (--ara_left == 0) ara_turn = i + 1;
				}
				for (auto& BLAS : mesh.BLASes)""", where)
    return text


def trees_in_turn(text):
    """What rays see of a mesh is built once, with all others that are new in the same frame. At the start of a level that kept a small card busy for half a second, and a large
    level for longer than the system allows: it then takes the card away from the game. So a frame builds a share of them, and no ray meets the others before they have had their turn."""
    where = "wiScene.cpp"
    text = replace(text, "namespace wi::scene\n{\n", """namespace wi::scene
{
	static wi::unordered_set<const void*> trees_waiting;
	bool loading = false; // nobody watches yet, see little_by_little
	uint32_t new_turns = 1; // see probes_in_turn
	wi::graphics::Texture probe_light; // see probe_shells
	wi::graphics::GPUBuffer probe_turns; // see araTurnsCS.hlsl
	int TreesWaiting() { return (int)trees_waiting.size(); }
	bool TreeWaits(const RaytracingAccelerationStructure& tree) { return !trees_waiting.empty() && trees_waiting.count(tree.internal_state.get()) > 0; }

""", where)
    text = replace(text, "		wi::jobsystem::Wait(ctx); // dependencies\n\n		WaitBuildTopDownHierarchy();\n", """		wi::jobsystem::Wait(ctx); // dependencies

		trees_waiting.clear();
		if (TLAS_instancesMapped != nullptr)
		{
			int64_t left = 600000; // triangles, and a mesh costs as much as a thousand on top
			for (size_t i = 0; i < meshes.GetCount(); ++i)
			{
				const MeshComponent& mesh = meshes[i];
				if (mesh.BLAS_state != MeshComponent::BLAS_STATE_NEEDS_REBUILD || mesh.BLASes.empty() || !mesh.BLASes[0].IsValid())
					continue;
				if (left <= 0)
				{
					trees_waiting.insert(mesh.BLASes[0].internal_state.get());
					continue;
				}
				left -= 1000;
				for (auto& geometry : mesh.BLASes[0].desc.bottom_level.geometries)
					left -= geometry.triangles.index_count / 3;
			}
		}

		WaitBuildTopDownHierarchy();
""", where)
    here = "					void* dest = (void*)((size_t)TLAS_instancesMapped + (size_t)args.jobIndex * device->GetTopLevelAccelerationStructureInstanceSize());\n					device->WriteTopLevelAccelerationStructureInstance("
    return replace(text, here+"&instance, dest);\n", here+"TreeWaits(mesh.BLASes[0]) ? nullptr : &instance, dest);\n", where)


def little_by_little(text):
    """The first picture of a level needs all of its textures in all sizes, and flat pictures of its trees. While it loads they are made over several frames, for the same reason as in trees_in_turn.
    Once somebody watches, everything new is there at once."""
    where = "wiRenderer.cpp"
    text = replace(text, "	deferredMIPGenLock.lock();\n	for (auto& it : deferredMIPGens)\n	{\n", """	deferredMIPGenLock.lock();
	int64_t left = wi::scene::loading ? 32 << 20 : INT64_MAX; // pixels
	auto room = [&](const Texture& texture) { const bool fits = left > 0; left -= fits ? int64_t(texture.desc.width) * texture.desc.height * texture.desc.array_size : 0; return fits; };
	size_t mips_made = 0, blocks_made = 0;
	for (auto& it : deferredMIPGens)
	{
		if (!room(it.first)) break;
		++mips_made;
""", where)
    text = replace(text, "	deferredMIPGens.clear();\n	for (auto& it : deferredBCQueue)\n	{\n", """	deferredMIPGens.erase(deferredMIPGens.begin(), deferredMIPGens.begin() + mips_made);
	if (deferredMIPGens.empty()) for (auto& it : deferredBCQueue)
	{
		if (!room(it.first)) break;
		++blocks_made;
""", where)
    text = replace(text, "	deferredBCQueue.clear();\n	deferredMIPGenLock.unlock();\n", "	deferredBCQueue.erase(deferredBCQueue.begin(), deferredBCQueue.begin() + blocks_made);\n	textures_waiting = int(deferredMIPGens.size() + deferredBCQueue.size());\n	deferredMIPGenLock.unlock();\n", where)
    text = replace(text, "void ProcessDeferredTextureRequests(CommandList cmd)\n", """static int textures_waiting = 0, photos_waiting = 0;
// What the frames of a level that loads still have to make
int WorkWaiting() { return textures_waiting + photos_waiting + wi::scene::TreesWaiting(); }
void ProcessDeferredTextureRequests(CommandList cmd)
""", where)
    text = replace(text, "		if (!impostor.render_dirty || impostor.textureIndex < 0)\n			continue;\n", "		if (!impostor.render_dirty || impostor.textureIndex < 0)\n			continue;\n		if (wi::scene::loading && photos++ > 0)\n		{\n			++photos_waiting;\n			continue;\n		}\n", where)
    return replace(text, "	for (uint32_t impostorIndex = 0; impostorIndex < scene.impostors.GetCount(); ++impostorIndex)\n	{\n		const ImpostorComponent& impostor = scene.impostors[impostorIndex];\n		if (!impostor.render_dirty", "	int photos = photos_waiting = 0;\n	for (uint32_t impostorIndex = 0; impostorIndex < scene.impostors.GetCount(); ++impostorIndex)\n	{\n		const ImpostorComponent& impostor = scene.impostors[impostorIndex];\n		if (!impostor.render_dirty", where)


def probes_in_turn(text):
    """New probes look around with all rays there are, and take turns when there are many: after a jump of the camera, or while it races along. How many turns says probe_turns in view.cpp, see also probe_pace in stage.py."""
    where = "wiRenderer.cpp"
    text = replace(text, "	DDGIPushConstants push;\n", """	struct : DDGIPushConstants { uint32_t newTurns; } push;
	push.newTurns = wi::scene::new_turns;
""", where)
    text = replace(text, "			GPUBarrier::Image(&scene.ddgi.depth_texture, ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::UNORDERED_ACCESS),\n", """			GPUBarrier::Image(&scene.ddgi.depth_texture, ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::UNORDERED_ACCESS),
			GPUBarrier::Image(&wi::scene::probe_light, ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::UNORDERED_ACCESS),
""", where)
    text = replace(text, "			GPUBarrier::Image(&scene.ddgi.depth_texture, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE_COMPUTE),\n", """			GPUBarrier::Image(&scene.ddgi.depth_texture, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE_COMPUTE),
			GPUBarrier::Image(&wi::scene::probe_light, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE_COMPUTE),
""", where)
    # Only the probes that have their turn are worked on, see araTurnsCS.hlsl
    a = text.index("	// Ray allocation:\n	{\n"); b = text.index("	device->EventBegin(\"Update Depth\", cmd);", a); b = text.index("	wi::profiler::EndRange(prof_range);\n", b)
    own = text[a:b]
    own = replace(own, "	// Ray allocation:\n	{\n", """	{
		const GPUBuffer* starts[] = { &wi::scene::probe_turns, &scene.ddgi.rayallocation_buffer };
		const uint32_t none[] = { 0, 1, 1, 0 };
		for (const GPUBuffer* b : starts)
		{
			device->Barrier(GPUBarrier::Buffer(b, ResourceState::INDIRECT_ARGUMENT | ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::COPY_DST), cmd);
			device->UpdateBuffer(b, none, cmd, sizeof(none));
			device->Barrier(GPUBarrier::Buffer(b, ResourceState::COPY_DST, ResourceState::UNORDERED_ACCESS), cmd);
		}
		device->EventBegin("Whose turn", cmd);
		device->BindComputeShader(&probe_turns_shader, cmd);
		device->PushConstants(&push, sizeof(push), cmd);
		device->BindUAV(&wi::scene::probe_turns, 0, cmd);
		device->Dispatch((scene.shaderscene.ddgi.probe_count + 63) / 64, 1, 1, cmd);
		device->Barrier(GPUBarrier::Buffer(&wi::scene::probe_turns, ResourceState::UNORDERED_ACCESS, ResourceState::INDIRECT_ARGUMENT | ResourceState::SHADER_RESOURCE_COMPUTE), cmd);
		device->EventEnd(cmd);
	}

	// Ray allocation:
	{
""", where)
    own = replace(own, "			&scene.ddgi.variance_buffer,\n		};\n		device->BindResources(res,", "			&scene.ddgi.variance_buffer,\n			&wi::scene::probe_turns,\n		};\n		device->BindResources(res,", where)
    own = replace(own, "		device->ClearUAV(&scene.ddgi.rayallocation_buffer, 0, cmd);\n		device->Barrier(GPUBarrier::Memory(&scene.ddgi.rayallocation_buffer), cmd);\n\n", "", where)
    own = replace(own, "			&scene.ddgi.ray_buffer,\n			&scene.ddgi.raycount_buffer,\n", "			&scene.ddgi.ray_buffer,\n			&scene.ddgi.raycount_buffer,\n			&wi::scene::probe_turns,\n", where, 2)
    own = replace(own, "device->Dispatch(scene.shaderscene.ddgi.probe_count, 1, 1, cmd);", "device->DispatchIndirect(&wi::scene::probe_turns, 0, cmd);", where, 3)
    text = text[:a] + own + text[b:]
    allocation = '	wi::jobsystem::Execute(ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::CS, shaders[CSTYPE_DDGI_RAYALLOCATION], "ddgi_rayallocationCS.cso"); });\n'
    text = replace(text, allocation, allocation + allocation.replace("shaders[CSTYPE_DDGI_RAYALLOCATION]", "probe_turns_shader").replace("ddgi_rayallocationCS", "araTurnsCS"), where)
    text = replace(text, "namespace wi::renderer\n{\n", "namespace wi::renderer\n{\nstatic Shader probe_turns_shader;\n", where)
    return replace(text, "			&scene.ddgi.variance_buffer,\n			&scene.ddgi.probe_buffer,\n", "			&scene.ddgi.variance_buffer,\n			&scene.ddgi.probe_buffer,\n			&wi::scene::probe_light,\n", where)


def gather(text):
    """Bounced light for each pixel from few rays, in place of the renderer's own version, whose filter throws away up to half of the light. See araGather.hlsli."""
    probes = """		wi::jobsystem::Execute(raytracing_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::CS, shaders[CSTYPE_DDGI_RAYTRACE], "ddgi_raytraceCS.cso"); });\n"""
    rays = '''		wi::jobsystem::Execute(raytracing_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::CS, shaders[CSTYPE_POSTPROCESS_RTDIFFUSE], "rtdiffuseCS.cso", ShaderModel::SM_6_5); });\n'''
    text = replace(text, rays, rays + rays.replace("shaders[CSTYPE_POSTPROCESS_RTDIFFUSE]", "gather_hits").replace("rtdiffuseCS", "araGatherHitsCS"), "wiRenderer.cpp")
    mirror = '		wi::jobsystem::Execute(raytracing_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::CS, shaders[CSTYPE_POSTPROCESS_RTREFLECTION], "rtreflectionCS.cso", ShaderModel::SM_6_5); });\n'
    text = replace(text, mirror, mirror.replace("rtreflectionCS", "araMirrorCS") + mirror.replace("shaders[CSTYPE_POSTPROCESS_RTREFLECTION]", "mirror_hits").replace("rtreflectionCS", "araMirrorHitsCS"), "wiRenderer.cpp")
    text = replace(text, probes, probes + probes.replace("CSTYPE_DDGI_RAYTRACE", "CSTYPE_POSTPROCESS_RTDIFFUSE").replace("ddgi_raytraceCS", "araGatherTreeCS")
        + probes.replace("shaders[CSTYPE_DDGI_RAYTRACE]", "gather_hits").replace("ddgi_raytraceCS", "araGatherTreeHitsCS")
        + probes.replace("CSTYPE_DDGI_RAYTRACE", "CSTYPE_POSTPROCESS_RTREFLECTION").replace("ddgi_raytraceCS", "araMirrorTreeCS")
        + probes.replace("shaders[CSTYPE_DDGI_RAYTRACE]", "mirror_hits").replace("ddgi_raytraceCS", "araMirrorTreeHitsCS"), "wiRenderer.cpp") # on a card without rays of its own
    text = replace(text, "namespace wi::renderer\n{\n", """namespace wi::renderer
{
static Shader gather_faces, gather_notice, gather_shift, gather_shiftfar, gather_hits, mirror_hits; // see araGather.hlsli, and mirror_steps in stage.py
// What araLens.hlsli wants to know. BindCameraCB works it out for the steps that follow on the same thread
struct LensStep { float4 params0, params1, lens[6]; };
static thread_local LensStep lens_step;
static void LensOf(const CameraComponent& seen, const XMFLOAT3& from, float4* to)
{
	const XMMATRIX back = seen.GetInvViewProjection();
	XMFLOAT3 near_[3], way[3];
	for (int i = 0; i < 3; ++i)
	{
		const float x = i == 1 ? 1.f : -1.f, y = i == 2 ? -1.f : 1.f;
		const XMVECTOR a = XMVector3TransformCoord(XMVectorSet(x, y, 1, 1), back), b = XMVector3TransformCoord(XMVectorSet(x, y, 0, 1), back);
		XMStoreFloat3(&near_[i], a - XMLoadFloat3(&from));
		XMStoreFloat3(&way[i], (b - a) / (seen.zFarP - seen.zNearP)); // so far for each metre ahead
	}
	const bool level = seen.IsOrtho(); const XMFLOAT3* at = level ? near_ : way;
	const float x = 1 / std::max(1.f, seen.width), y = 1 / std::max(1.f, seen.height);
	const float3 right((at[1].x - at[0].x) * x, (at[1].y - at[0].y) * x, (at[1].z - at[0].z) * x), down((at[2].x - at[0].x) * y, (at[2].y - at[0].y) * y, (at[2].z - at[0].z) * y);
	const float back_by = level ? seen.zNearP : 0; const float3 more = level ? float3(way[0].x, way[0].y, way[0].z) : float3(seen.Eye.x - from.x, seen.Eye.y - from.y, seen.Eye.z - from.z);
	to[0] = float4(at[0].x + 0.5f * (right.x + down.x) - more.x * back_by, at[0].y + 0.5f * (right.y + down.y) - more.y * back_by, at[0].z + 0.5f * (right.z + down.z) - more.z * back_by, more.x);
	to[1] = float4(right.x, right.y, right.z, more.y);
	to[2] = float4(down.x, down.y, down.z, more.z);
}
""", "wiRenderer.cpp")
    text = replace(text, "	CameraCB cb = camera_cb_null;\n	ShaderCamera& shadercam = cb.cameras[0];\n\n	shadercam.options = camera.shadercamera_options;\n", "	LensOf(camera, camera.Eye, lens_step.lens); LensOf(camera_previous, camera.Eye, lens_step.lens + 3);\n	CameraCB cb = camera_cb_null;\n	ShaderCamera& shadercam = cb.cameras[0];\n\n	shadercam.options = camera.shadercamera_options;\n", "wiRenderer.cpp")
    widen = '''	wi::jobsystem::Execute(ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::CS, shaders[CSTYPE_POSTPROCESS_RTDIFFUSE_UPSAMPLE], "rtdiffuse_upsampleCS.cso"); });\n'''
    text = replace(text, widen, widen + "".join(widen.replace("shaders[CSTYPE_POSTPROCESS_RTDIFFUSE_UPSAMPLE]", "gather_"+name.lower()).replace("rtdiffuse_upsampleCS", f"ara{name}CS") for name in ("Faces", "Notice", "Shift", "ShiftFar")), "wiRenderer.cpp")
    start = text.index("void Postprocess_RTReflection("); text = text[:start] + replace(text[start:start+600], "	if (!device->CheckCapability(GraphicsDeviceCapability::RAYTRACING))\n		return;\n\n", "", "wiRenderer.cpp") + text[start+600:]
    text = replace(text, "GraphicsDevice*& device = GetDevice();\n", """GraphicsDevice*& device = GetDevice();
// The places that rays met. A first step writes them down, and a second one works out the light there
struct Places
{
	wi::allocator::weak_ptr<void> of; // kept as long as this
	GPUBuffer met, many;
	void Create(uint64_t most)
	{
		GPUBufferDesc list;
		list.usage = Usage::DEFAULT;
		list.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::UNORDERED_ACCESS;
		list.misc_flags = ResourceMiscFlag::BUFFER_STRUCTURED;
		list.stride = 32;
		list.size = std::min<uint64_t>(most, 65535 * 32) * list.stride; // more groups cannot be asked for at once
		device->CreateBuffer(&list, nullptr, &met);
		device->SetName(&met, "ara_met");
		list.misc_flags = ResourceMiscFlag::BUFFER_RAW | ResourceMiscFlag::INDIRECT_ARGS;
		list.stride = 0;
		list.size = 16;
		device->CreateBuffer(&list, nullptr, &many);
		device->SetName(&many, "ara_many");
	}
	void Open(CommandList cmd) const
	{
		const uint32_t none[] = { 0, 1, 1, 0 };
		device->UpdateBuffer(&many, none, cmd, sizeof(none));
		const GPUBarrier ready[] = { GPUBarrier::Buffer(&many, ResourceState::COPY_DST, ResourceState::UNORDERED_ACCESS), GPUBarrier::Buffer(&met, ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::UNORDERED_ACCESS) };
		device->Barrier(ready, arraysize(ready), cmd);
	}
	void Close(CommandList cmd) const
	{
		const GPUBarrier done[] = { GPUBarrier::Buffer(&many, ResourceState::UNORDERED_ACCESS, ResourceState::INDIRECT_ARGUMENT | ResourceState::SHADER_RESOURCE_COMPUTE), GPUBarrier::Buffer(&met, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE_COMPUTE), GPUBarrier::Memory() };
		device->Barrier(done, arraysize(done), cmd);
	}
	template<typename T> static void Keep(wi::vector<T>& all, T&& more)
	{
		wi::vector<T> kept;
		for (T& other : all)
			if (other.of.lock().IsValid()) kept.push_back(std::move(other));
		kept.push_back(std::move(more));
		all = std::move(kept);
	}
};
""", "wiRenderer.cpp")
    a = text.index("void CreateRTDiffuseResources("); b = text.index("\n}\n", text.index("void Postprocess_RTDiffuse(", a)) + 3
    return text[:a]+"""// What the gathered light needs beside the renderer's own textures, kept as long as those are
struct GatherMore : Places
{
	Texture sent, faces[2], quick[2], slow[2], off, shift, changed;
};
static wi::vector<GatherMore> gather_more;
void CreateRTDiffuseResources(RTDiffuseResources& res, XMUINT2 resolution, PostProcessQuality quality)
{
	res.frame = 0;
	res.quality = quality;
	const uint32_t every = quality == PostProcessQuality::High ? 1 : 2; // a ray for each pixel of half the size, or for one in four of them
	TextureDesc desc;
	desc.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::UNORDERED_ACCESS;
	desc.layout = ResourceState::SHADER_RESOURCE_COMPUTE;
	desc.format = Format::R16G16B16A16_FLOAT;
	desc.width = ((resolution.x + 1) / 2 + every - 1) / every;
	desc.height = ((resolution.y + 1) / 2 + every - 1) / every;
	device->CreateTexture(&desc, nullptr, &res.texture_rayIndirectDiffuse);
	device->SetName(&res.texture_rayIndirectDiffuse, "gather.rays");
	GatherMore more;
	device->CreateTexture(&desc, nullptr, &more.sent);
	device->SetName(&more.sent, "gather.sent");
	more.Create(uint64_t(desc.width) * desc.height);
	for (int i = 0; i < 2; ++i)
	{
		device->CreateTexture(&desc, nullptr, &more.quick[i]);
		device->SetName(&more.quick[i], "gather.quick");
		device->CreateTexture(&desc, nullptr, &more.slow[i]);
		device->SetName(&more.slow[i], "gather.slow");
	}
	device->CreateTexture(&desc, nullptr, &more.off);
	device->SetName(&more.off, "gather.off");
	desc.width = (desc.width + 1) / 2;
	desc.height = (desc.height + 1) / 2;
	device->CreateTexture(&desc, nullptr, &more.shift);
	device->SetName(&more.shift, "gather.shift");
	desc.format = Format::R8_UNORM;
	device->CreateTexture(&desc, nullptr, &more.changed);
	device->SetName(&more.changed, "gather.changed");
	desc.width = (resolution.x + 1) / 2;
	desc.height = (resolution.y + 1) / 2;
	desc.format = Format::R32G32_UINT;
	for (Texture& faces : more.faces)
	{
		device->CreateTexture(&desc, nullptr, &faces);
		device->SetName(&faces, "gather.faces");
	}
	desc.format = Format::R16G16B16A16_FLOAT;
	device->CreateTexture(&desc, nullptr, &res.texture_spatial);
	device->SetName(&res.texture_spatial, "gather.mixed");
	device->CreateTexture(&desc, nullptr, &res.texture_spatial_variance);
	device->SetName(&res.texture_spatial_variance, "gather.mixed_way");
	for (int i = 0; i < 2; ++i)
	{
		device->CreateTexture(&desc, nullptr, &res.texture_temporal[i]);
		device->SetName(&res.texture_temporal[i], "gather.light");
		device->CreateTexture(&desc, nullptr, &res.texture_temporal_variance[i]);
		device->SetName(&res.texture_temporal_variance[i], "gather.way");
	}
	more.of = wi::allocator::weak_ptr<void>(res.texture_spatial.internal_state);
	Places::Keep(gather_more, std::move(more));
}
// longest: so many pictures go into a mean. left: the light that went out of every second pixel of the last picture and the glint of the sun there, or nothing.
// half: if not nothing, it gets what the last step reads, and whoever asks for it does that step. See araWiden.hlsli
void Postprocess_RTDiffuse(const RTDiffuseResources& res, const Scene& scene, const Texture& output, CommandList cmd, float longest, const Texture* left, const Texture** half)
{
	if ((!scene.TLAS.IsValid() && !scene.BVH.IsValid()) || wi::jobsystem::IsBusy(raytracing_ctx))
		return;
	device->EventBegin("Gather", cmd);
	auto range = wi::profiler::BeginRangeGPU("Gather", cmd);
	BindCommonResources(cmd);

	LensStep push = lens_step;
	const uint8_t mask = raytracing_inclusion_mask_diffuse;
	push.params1 = {};
	std::memcpy(&push.params1.x, &mask, sizeof(mask));
	push.params0 = float4(res.quality == PostProcessQuality::High ? 1.f : 2.f, GetDDGIBlendSpeed(), longest, float(res.frame % 65536 + (res.frame >= 65536 ? 4 : 0)));
	const int now = res.frame % 2, before = 1 - now;
	const auto more = std::find_if(gather_more.begin(), gather_more.end(), [&](const GatherMore& m) { return m.of.handle == res.texture_spatial.internal_state.handle; });

	const auto turn = [&](const GPUResource& t, ResourceState from, ResourceState to)
	{
		GPUBarrier b = t.IsTexture() ? GPUBarrier::Image((const Texture*)&t, from, to) : GPUBarrier::Buffer((const GPUBuffer*)&t, from, to);
		device->Barrier(&b, 1, cmd);
	};
	// Steps that do not read what the others write run side by side
	struct Step { const char* name; const Shader& shader; wi::vector<const Texture*> read, written; };
	const auto together = [&](const wi::vector<Step>& steps)
	{
		wi::vector<GPUBarrier> ready, done;
		for (const Step& s : steps)
			for (const Texture* t : s.written)
			{
				ready.push_back(GPUBarrier::Image(t, t->desc.layout, ResourceState::UNORDERED_ACCESS));
				done.push_back(GPUBarrier::Image(t, ResourceState::UNORDERED_ACCESS, t->desc.layout));
			}
		device->Barrier(ready.data(), (uint32_t)ready.size(), cmd);
		for (const Step& s : steps)
		{
			device->EventBegin(s.name, cmd);
			device->BindComputeShader(&s.shader, cmd);
			device->PushConstants(&push, sizeof(push), cmd);
			const wi::vector<const GPUResource*> in(s.read.begin(), s.read.end()), out(s.written.begin(), s.written.end());
			if (!in.empty())
				device->BindResources(in.data(), 0, (uint32_t)in.size(), cmd);
			device->BindUAVs(out.data(), 0, (uint32_t)out.size(), cmd);
			const TextureDesc& size = s.written[0]->desc;
			device->Dispatch(((s.written[0] == &output ? size.width / 2 : size.width) + 7) / 8, (size.height + 7) / 8, 1, cmd); // the output has two pictures side by side
			device->EventEnd(cmd);
		}
		device->Barrier(done.data(), (uint32_t)done.size(), cmd);
	};
	const Texture *faces = &more->faces[now], *faces_before = &more->faces[before];
	together({ { "Faces", gather_faces, {}, { faces } }, { "Shift, far", gather_shiftfar, { &more->shift, faces_before }, { &more->changed } } }); // the second of what the last picture saw
	{
		const Texture& rays = res.texture_rayIndirectDiffuse;
		constexpr ResourceState made = ResourceState::UNORDERED_ACCESS;
		device->EventBegin("Rays", cmd);
		more->Open(cmd);
		turn(rays, rays.desc.layout, made); turn(more->sent, more->sent.desc.layout, made);
		device->BindComputeShader(&shaders[CSTYPE_POSTPROCESS_RTDIFFUSE], cmd);
		device->PushConstants(&push, sizeof(push), cmd);
		const GPUResource nothing;
		const GPUResource* read[] = { &res.texture_temporal[before], &res.texture_temporal_variance[before], faces, faces_before, left ? &left[0] : &nothing, left ? &left[1] : &nothing };
		device->BindResources(read, 0, arraysize(read), cmd);
		const GPUResource* write[] = { &rays, &more->sent, &more->met, &more->many };
		device->BindUAVs(write, 0, arraysize(write), cmd);
		device->Dispatch((rays.desc.width + 7) / 8, (rays.desc.height + 3) / 4, 1, cmd);
		device->EventEnd(cmd);
		device->EventBegin("Places met", cmd);
		more->Close(cmd);
		device->BindComputeShader(&gather_hits, cmd);
		device->PushConstants(&push, sizeof(push), cmd);
		read[4] = &more->met;
		read[5] = &more->many;
		device->BindResources(read, 0, arraysize(read), cmd);
		device->BindUAVs(write, 0, 2, cmd);
		device->DispatchIndirect(&more->many, 0, cmd);
		turn(rays, made, rays.desc.layout); turn(more->sent, made, more->sent.desc.layout);
		device->EventEnd(cmd);
	}
	together({ { "Notice", gather_notice, { &res.texture_rayIndirectDiffuse, &more->quick[before], &more->slow[before], faces, &more->sent, faces_before }, { &more->quick[now], &more->slow[now], &more->off } } });
	together({ { "Mix", shaders[CSTYPE_POSTPROCESS_RTDIFFUSE_TEMPORAL], { &res.texture_rayIndirectDiffuse, &res.texture_temporal[before], &res.texture_temporal_variance[before], faces, &more->sent, faces_before, &more->changed, &more->quick[now] }, { &res.texture_spatial, &res.texture_spatial_variance } },
		{ "Shift", gather_shift, { &more->off, faces }, { &more->shift } } });
	together({ { "Blur", shaders[CSTYPE_POSTPROCESS_RTDIFFUSE_SPATIAL], { &res.texture_spatial, &res.texture_spatial_variance, faces }, { &res.texture_temporal[now], &res.texture_temporal_variance[now] } } });
	if (half)
	{
		half[0] = &res.texture_temporal[now];
		half[1] = &res.texture_temporal_variance[now];
		half[2] = faces;
	}
	else
		together({ { "Widen", shaders[CSTYPE_POSTPROCESS_RTDIFFUSE_UPSAMPLE], { &res.texture_temporal[now], &res.texture_temporal_variance[now], faces }, { &output } } });

	res.frame++;
	wi::profiler::EndRange(range);
	device->EventEnd(cmd);
}
"""+text[b:]


def light_ray_mesh(text):
    where = "wiScene_Components.cpp"
    text = replace(text, "namespace wi::scene\n{\n", "namespace wi::scene\n{\n	bool ara_rays_finest = false; // see ara_truth\n", where)
    text = replace(text, "		const uint32_t lod_count = GetLODCount();\n		BLASes.resize(lod_count);\n		for (uint32_t lod = 0; lod < lod_count; ++lod)\n", "		BLASes.resize(1);\n		for (uint32_t lod = ara_rays_finest ? 0 : std::min(GetLODCount() > 6 ? 3u : 2u, GetLODCount() - 1), once = 0; once < 1; ++once)\n", where)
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


def probe_shells(text):
    """Bounced light comes from three grids of probes that travel with the camera (ddgi.grid_min, see view.cpp), not from one over the whole world. See araProbes.hlsli."""
    where = "wiScene.cpp"
    text = replace(text, "				const uint32_t probe_count = ddgi.grid_dimensions.x * ddgi.grid_dimensions.y * ddgi.grid_dimensions.z;\n", "				const uint32_t probe_count = ddgi.grid_dimensions.x * ddgi.grid_dimensions.y * ddgi.grid_dimensions.z * 3;\n", where)
    text = replace(text, "DDGI_MAX_RAYCOUNT", "128", where, 2)
    text = replace(text, "				tex.height = DDGI_DEPTH_TEXELS * ddgi.grid_dimensions.z;\n", "				tex.height = DDGI_DEPTH_TEXELS * ddgi.grid_dimensions.z * 3;\n", where)
    # What each probe sees, as a surface facing any way would: 8 x 8 directions and a border, for ddgi_sample_irradiance
    text = replace(text, "				device->SetName(&ddgi.depth_texture, \"ddgi.depth_texture\");\n", """				device->SetName(&ddgi.depth_texture, "ddgi.depth_texture");
				tex.width = (DDGI_COLOR_RESOLUTION + 2) * ddgi.grid_dimensions.x * ddgi.grid_dimensions.y;
				tex.height = (DDGI_COLOR_RESOLUTION + 2) * ddgi.grid_dimensions.z * 3;
				tex.format = Format::R11G11B10_FLOAT;
				device->CreateTexture(&tex, nullptr, &probe_light);
				device->SetName(&probe_light, "probe_light");
				buf.stride = sizeof(uint32_t);
				buf.size = buf.stride * (probe_count + 4);
				buf.misc_flags = ResourceMiscFlag::BUFFER_STRUCTURED | ResourceMiscFlag::INDIRECT_ARGS;
				buf.bind_flags = BindFlag::UNORDERED_ACCESS | BindFlag::SHADER_RESOURCE;
				buf.format = Format::UNKNOWN;
				device->CreateBufferZeroed(&buf, &probe_turns);
				device->SetName(&probe_turns, "probe_turns");
""", where)
    text = replace(text, "		shaderscene.ddgi.depth_texture = device->GetDescriptorIndex(&ddgi.depth_texture, SubresourceType::SRV);\n", """		shaderscene.ddgi.depth_texture = device->GetDescriptorIndex(&ddgi.depth_texture, SubresourceType::SRV);
		const int light = device->GetDescriptorIndex(&probe_light, SubresourceType::SRV);
		std::memcpy(&shaderscene.ddgi.padding, &light, sizeof(light));
""", where)
    a, b = text.index("			float3 grid_min = bounds.getMin();\n			grid_min.x -= 1;"), text.index("		else if (ddgi.ray_buffer.IsValid()) // if ray_buffer is valid, it means DDGI was not from serialization")
    text = text[:a]+"		}\n"+text[b:]
    text = replace(text, "		shaderscene.ddgi.probe_count = ddgi.grid_dimensions.x * ddgi.grid_dimensions.y * ddgi.grid_dimensions.z;\n", "		shaderscene.ddgi.probe_count = ddgi.grid_dimensions.x * ddgi.grid_dimensions.y * ddgi.grid_dimensions.z * 3;\n", where)
    for axis, metres in zip("xyz", ("1.25f", "1.0f", "1.25f")):
        text = replace(text, f"		shaderscene.ddgi.cell_size.{axis} = shaderscene.ddgi.grid_extents.{axis} / (ddgi.grid_dimensions.{axis} - 1);\n", f"		shaderscene.ddgi.cell_size.{axis} = {metres};\n", where)
    return text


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
    # Shadows of clouds as well, unless the sun or the place they are drawn for has changed.
    text = replace(text, "	if (vis.scene->weather.IsVolumetricClouds() && vis.scene->weather.IsVolumetricCloudsCastShadow())\n	{\n		const Texture* weatherMapFirst", """	static XMFLOAT4X4 ara_shadowed = {};
	if (vis.scene->weather.IsVolumetricClouds() && vis.scene->weather.IsVolumetricCloudsCastShadow() && (ara_beat < 0 || ara_beat % 4 == 1 || std::memcmp(&ara_shadowed, &frameCB.cloudShadowLightSpaceMatrix, sizeof(ara_shadowed))))
	{
		std::memcpy(&ara_shadowed, &frameCB.cloudShadowLightSpaceMatrix, sizeof(ara_shadowed));
		const Texture* weatherMapFirst""", where)
    return replace(text, "		if (probe.texture.IsValid())\n		{\n			render_probe(probe, probe_aabb);\n", "		if (probe.texture.IsValid() && (ara_beat < 0 || ara_beat % 4 == 0))\n		{\n			render_probe(probe, probe_aabb);\n", where)


def cloud_noises(text):
    """Finer textures for the shape of the clouds, see araClouds.hlsli. The renderer's repeat every 1700 metres in steps of 26."""
    where = "wiRenderer.cpp"
    for name, old, new in (("shape", 64, 128), ("detail", 32, 64)):
        for side in ("width", "height", "depth"):
            text = replace(text, f"{name}_desc.{side} = {old};", f"{name}_desc.{side} = {new};", where)
    # Its second pass looks around each point for the highest cloud.
    text = replace(text, "			device->Dispatch(weatherThread, weatherThread, 1, cmd);\n", """			PostProcess turn = {};
			device->PushConstants(&turn, sizeof(turn), cmd);
			device->Dispatch(weatherThread, weatherThread, 1, cmd);
			device->Barrier(GPUBarrier::Memory(&texture_weatherMap), cmd);
			turn.params0.x = 1;
			device->PushConstants(&turn, sizeof(turn), cmd);
			device->Dispatch(weatherThread, weatherThread, 1, cmd);
""", where)
    # The slope of the map gives the height of the clouds: 256 levels would show as terraces.
    return replace(text, "		texture_desc.height = 1024;\n		texture_desc.format = Format::R8G8B8A8_UNORM;\n", "		texture_desc.height = 1024;\n		texture_desc.format = Format::R16G16B16A16_UNORM;\n", where)


def random_grid(text):
    """The noise of all surfaces is drawn from here: Hash2 in araSurface.hlsli for the whole numbers from 0 to 255. It takes the place of a picture that only holograms used."""
    where = "wiRenderer.cpp"
    text = replace(text, "wi::texturehelper::getRandom64x64()", "RandomGrid()", where)
    return replace(text, "void UpdatePerFrameData(\n", """static const Texture* RandomGrid()
{
	static Texture grid;
	if (grid.IsValid()) return &grid;
	wi::vector<XMUSHORT2> numbers;
	auto bits = [](int i) { const float f = float(i); uint32_t u; std::memcpy(&u, &f, 4); return u * 1664525u + 1013904223u; };
	for (int y = 0; y < 256; ++y) for (int x = 0; x < 256; ++x)
	{
		uint32_t a = bits(x), b = bits(y);
		for (int turn = 0; turn < 2; ++turn) { a += b * 1664525u; b += a * 1664525u; a ^= a >> 16; b ^= b >> 16; }
		numbers.push_back(XMUSHORT2(uint16_t(a >> 16), uint16_t(b >> 16)));
	}
	wi::texturehelper::CreateTexture(grid, numbers.data(), 256, 256, Format::R16G16_UNORM);
	return &grid;
}
int RandomGridIndex() { return GetDevice()->GetDescriptorIndex(RandomGrid(), SubresourceType::SRV); }
void UpdatePerFrameData(
""", where)


def dry_eyes(text):
    """The picture is only taken through the water when the camera is near or below it."""
    return replace(text, "			if (scene->weather.IsOceanEnabled())\n			{\n				wi::renderer::Postprocess_Underwater(", "			if (scene->weather.IsOceanEnabled() && camera->Eye.y < scene->weather.oceanParameters.waterHeight + 1 + 1.4f * scene->weather.oceanParameters.wave_amplitude)\n			{\n				wi::renderer::Postprocess_Underwater(", "wiRenderPath3D.cpp")


def mirrors(text):
    """The rays of reflections go through araMirror.hlsli instead of the renderer's three steps at half the size."""
    kinds = (("RTReflection", "rtreflection", "RTREFLECTION"), ("SSR", "ssr", "SSR"))
    for kind, name, _ in kinds:
        a = text.index(f"void Create{kind}Resources("); b = text.index(f'"{name}.texture_temporal_variance[1]");\n', a) + len(f'"{name}.texture_temporal_variance[1]");\n')
        own = text[a:b]
        i = own.index("	desc.format = Format::R16G16B16A16_FLOAT;\n	device->CreateTexture(&desc, nullptr, &res.texture_resolve);")
        own = own[:i]+"	desc.width = resolution.x;\n	desc.height = resolution.y;\n"+own[i:]
        own = replace(own, "	desc.format = Format::R16_FLOAT;\n	device->CreateTexture(&desc, nullptr, &res.texture_resolve_variance);", "	desc.format = Format::R16G16_FLOAT;\n	device->CreateTexture(&desc, nullptr, &res.texture_resolve_variance);", kind)
        if kind == "RTReflection": # room for four rays where mirrors move, see mirror_rays in stage.py
            own = replace(own, "	desc.width = resolution.x / downscale;\n	desc.height = resolution.y / downscale;\n", "	desc.width = resolution.x / downscale * std::min(downscale, 2u);\n	desc.height = resolution.y / downscale * std::min(downscale, 2u);\n", kind)
        own = replace(own, "	desc.format = Format::R16_FLOAT;\n	device->CreateTexture(&desc, nullptr, &res.texture_rayLengths);\n", "	device->CreateTexture(&desc, nullptr, &res.texture_rayLengths);\n", kind) # beside the length how the thing it met moved
        own = replace(own, f"	device->CreateTexture(&desc, nullptr, &res.texture_resolve_reprojectionDepth);\n	device->SetName(&res.texture_resolve_reprojectionDepth, \"{name}.texture_resolve_reprojectionDepth\");\n", "", kind)
        if kind == "RTReflection": # at most so many of them meet what the last picture does not show
            own += "	Places places;\n	places.Create(uint64_t(resolution.x / downscale) * (resolution.y / downscale) * 5 / 4);\n	places.of = wi::allocator::weak_ptr<void>(res.texture_resolve.internal_state);\n	Places::Keep(mirror_places, std::move(places));\n"
        text = text[:a]+own+text[b:]
        a = text.index(f"void Postprocess_{kind}("); b = text.index("\n}\n", a)
        own = text[a:b]
        for state in ("res.texture_resolve_reprojectionDepth.desc.layout, ResourceState::UNORDERED_ACCESS),\n",):
            own = own.replace("			GPUBarrier::Image(&res.texture_resolve_reprojectionDepth, "+state, "")
        own = own.replace("		device->ClearUAV(&res.texture_resolve_reprojectionDepth, 0, cmd);\n", "")
        if kind == "RTReflection":
            for side in ("width", "height"):
                own = replace(own, f"res.texture_rayIndirectSpecular.desc.{side};", f"res.texture_rayIndirectSpecular.desc.{side} / std::min(quality_downscalefactor(res.quality), 2u);", kind)
            own = replace(own, "(res.texture_rayIndirectSpecular.GetDesc().width + 7) / 8", "(postprocess.resolution.x + 7) / 8", kind)
            own = replace(own, "(res.texture_rayIndirectSpecular.GetDesc().height + 3) / 4", "(postprocess.resolution.y + 3) / 4", kind)
            own = replace(own, "			1,\n			cmd\n		);\n\n#endif // RTREFLECTION_WITH_RAYTRACING_PIPELINE\n", """			1,
			cmd
		);
		if (quality_downscalefactor(res.quality) == 2)
		{
			postprocess.params1.y = 1;
			device->PushConstants(&postprocess, sizeof(postprocess), cmd);
			device->Dispatch((postprocess.resolution.x * 3 + 7) / 8, (postprocess.resolution.y + 3) / 4, 1, cmd);
		}
		device->EventEnd(cmd);
		device->EventBegin("Places met", cmd);
		places->Close(cmd);
		device->BindComputeShader(&mirror_hits, cmd);
		device->PushConstants(&postprocess, sizeof(postprocess), cmd);
		device->BindResource(&places->met, 0, cmd);
		device->BindResource(&places->many, 1, cmd);
		device->DispatchIndirect(&places->many, 0, cmd);
		device->EventEnd(cmd);

#endif // RTREFLECTION_WITH_RAYTRACING_PIPELINE
""", kind)
            own = replace(own, "			&res.texture_rayLengths\n		};\n", "			&res.texture_rayLengths, &places->met, &places->many\n		};\n", kind)
            own = replace(own, "		//device->EventBegin(\"RTReflection Raytrace pass\", cmd);\n", "		const auto places = std::find_if(mirror_places.begin(), mirror_places.end(), [&](const Places& p) { return p.of.handle == res.texture_resolve.internal_state.handle; });\n		device->EventBegin(\"Rays\", cmd);\n		places->Open(cmd);\n", kind)
        i, j = own.index("	// Resolve pass:\n"), own.index("	res.frame++;")
        own = own[:i]+"	MirrorPictures(res, output, cmd, std::abs(roughnessCutoff));\n\n"+own[j:]
        text = text[:a]+own+text[b:]
    return replace(text, "void CreateRTReflectionResources(", """// The two steps of araMirror.hlsli. What they write is a UAV already, see the start of Postprocess_SSR
template<typename Resources>
static void MirrorPictures(const Resources& res, const Texture& output, CommandList cmd, float cutoff)
{
	const int now = res.frame % 2, before = 1 - now;
	LensStep push = lens_step;
	push.params0 = float4((float)quality_downscalefactor(res.quality), GetDDGIBlendSpeed(), cutoff, float(res.frame % 65536));
	auto step = [&](const char* name, SHADERTYPE shader, std::initializer_list<const GPUResource*> read, std::initializer_list<const GPUResource*> written)
	{
		device->EventBegin(name, cmd);
		device->BindComputeShader(&shaders[shader], cmd);
		device->PushConstants(&push, sizeof(push), cmd);
		device->BindResources(read.begin(), 0, (uint32_t)read.size(), cmd);
		device->BindUAVs(written.begin(), 0, (uint32_t)written.size(), cmd);
		device->Dispatch((res.texture_resolve.desc.width + 7) / 8, (res.texture_resolve.desc.height + 7) / 8, 1, cmd);
		wi::vector<GPUBarrier> done;
		for (const GPUResource* t : written)
			done.push_back(GPUBarrier::Image((const Texture*)t, ResourceState::UNORDERED_ACCESS, ((const Texture*)t)->desc.layout));
		device->Barrier(done.data(), (uint32_t)done.size(), cmd);
		device->EventEnd(cmd);
	};
	step("Mirrors, mix", CSTYPE_POSTPROCESS_SSR_RESOLVE, { &res.texture_rayIndirectSpecular, &res.texture_rayDirectionPDF, &res.texture_rayLengths, &res.texture_temporal[before], &res.texture_temporal_variance[before] }, { &res.texture_resolve, &res.texture_resolve_variance });
	step("Mirrors, blur", CSTYPE_POSTPROCESS_SSR_TEMPORAL, { &res.texture_resolve, &res.texture_resolve_variance }, { &res.texture_temporal[now], &res.texture_temporal_variance[now], &output });
}
static wi::vector<Places> mirror_places;
void CreateRTReflectionResources(""", "mirrors")


def gather_picture(text):
    """What the last step of the gather writes: on the left the light a surface gets, on the right what a rough one mirrors."""
    return replace(text, "			desc.width = internalResolution.x;\n			desc.height = internalResolution.y;\n			device->CreateTexture(&desc, nullptr, &rtRaytracedDiffuse);\n", "			desc.width = internalResolution.x * 2;\n			desc.height = internalResolution.y;\n			device->CreateTexture(&desc, nullptr, &rtRaytracedDiffuse);\n", "wiRenderPath3D.cpp")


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


def surroundings(text):
    """See room.cpp. Its rays need the shadow maps and what the reflections need, so they go with them."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "namespace wi\n{\n", "namespace ara { void trace_room(const wi::RenderPath3D& view, wi::graphics::CommandList cmd); bool mirrors_fast(const wi::RenderPath3D& view); }\nnamespace wi\n{\n", where)
    text = replace(text, "					getReflectionRoughnessCutoff()\n				);\n", "					ara::mirrors_fast(*this) ? -getReflectionRoughnessCutoff() : getReflectionRoughnessCutoff() // less than 0: Reflections.RayTracedFast, see mirror_rays in stage.py\n				);\n", where)
    return replace(text, "			if (getRaytracedReflectionEnabled())\n			{\n				wi::renderer::Postprocess_RTReflection(\n", "			ara::trace_room(*this, cmd);\n			if (getRaytracedReflectionEnabled())\n			{\n				wi::renderer::Postprocess_RTReflection(\n", where)


def steady_paths(text):
    """The paths of --truth all start from the same picture: no part of a pixel aside for smooth edges, see painting_paths in once.cpp."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "namespace wi\n{\n", "namespace ara { bool painting_paths(); bool ui_glass(); }\nnamespace wi\n{\n", where)
    text = replace(text, "			// GUI Background blurring:\n			{\n", "			// GUI Background blurring:\n			if (ara::ui_glass())\n			{\n", where)
    return replace(text, "		else if (wi::renderer::GetTemporalAAEnabled() && wi::renderer::GetWireframeMode()", "		else if (!ara::painting_paths() && wi::renderer::GetTemporalAAEnabled() && wi::renderer::GetWireframeMode()", where)


def kept_light(text):
    """The picture as light, before it becomes the colours of a screen, for ara shot --buffer hdr. The effects after it use the memory of rtMain again."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "\tvoid RenderPath3D::DeleteGPUResources()\n\t{\n", "\tbool ara_keep_light = false;\n\tTexture ara_light;\n\tvoid RenderPath3D::DeleteGPUResources()\n\t{\n", where)
    return replace(text, "\t\t\twi::renderer::Postprocess_Tonemap(\n", """\t\t\tif (ara_keep_light)
\t\t\t{
\t\t\t\tconst Texture& light = rt_first == nullptr ? *rt_read : *rt_first;
\t\t\t\tif (!ara_light.IsValid() || ara_light.desc.width != light.desc.width || ara_light.desc.height != light.desc.height || ara_light.desc.format != light.desc.format)
\t\t\t\t{
\t\t\t\t\tTextureDesc desc = light.desc;
\t\t\t\t\tdesc.mip_levels = 1;
\t\t\t\t\tdevice->CreateTexture(&desc, nullptr, &ara_light);
\t\t\t\t}
\t\t\t\tGPUBarrier to[] = { GPUBarrier::Image(&light, light.desc.layout, ResourceState::COPY_SRC), GPUBarrier::Image(&ara_light, ara_light.desc.layout, ResourceState::COPY_DST) };
\t\t\t\tdevice->Barrier(to, arraysize(to), cmd);
\t\t\t\tdevice->CopyTexture(&ara_light, 0, 0, 0, 0, 0, &light, 0, 0, cmd);
\t\t\t\tGPUBarrier back[] = { GPUBarrier::Image(&light, ResourceState::COPY_SRC, light.desc.layout), GPUBarrier::Image(&ara_light, ResourceState::COPY_DST, ara_light.desc.layout) };
\t\t\t\tdevice->Barrier(back, arraysize(back), cmd);
\t\t\t}
\t\t\twi::renderer::Postprocess_Tonemap(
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
    text = replace(text, "			push.slice_offset = impostor.textureIndex * impostorCaptureAngles * 3;\n", "			push.slice_offset = impostor.textureIndex * impostorCaptureAngles * 3 | int(impostor._flags >> 8) << 12; // with its shape, see picture_shape in resources.cpp\n", where)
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


def clear_some(text):
    """Clears parts of the picture that is being drawn, for the shadow maps that are drawn anew among others that stay, see lasting_maps."""
    return text[:text.rindex("}\n\n#endif // WICKEDENGINE_BUILD_VULKAN")] + """
	struct CommandQueue // the friend that may look into a command list
	{
		static VkCommandBuffer buffer(GraphicsDevice_Vulkan& device, CommandList cmd) { return device.GetCommandList(cmd).GetCommandBuffer(); }
		static VkDevice device(GraphicsDevice_Vulkan& device) { return device.device; }
		static VkImage image(const Texture& texture) { return to_internal(&texture)->resource; }
		static uint32_t number(GraphicsDevice_Vulkan& device, CommandList cmd, bool* compute) { auto& list = device.GetCommandList(cmd); *compute = list.queue == QUEUE_COMPUTE; return list.id; }
		static bool can_watch(GraphicsDevice_Vulkan& device) { return device.features_1_2.hostQueryReset && device.features2.features.pipelineStatisticsQuery; }
	};
}
namespace ara
{
	// deep, coloured: those parts, by number, whose depth and whose colours are cleared
	void clear_parts(wi::graphics::CommandList cmd, const wi::graphics::Rect* parts, uint32_t count, uint32_t deep, uint32_t coloured)
	{
		auto& device = *static_cast<wi::graphics::GraphicsDevice_Vulkan*>(wi::graphics::GetDevice());
		VkClearAttachment what[2] = {};
		what[0].aspectMask = VK_IMAGE_ASPECT_DEPTH_BIT; // zero is far away
		what[1].aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
		what[1].clearValue.color = { { 1, 1, 1, 0 } };
		VkClearRect rects[2][16];
		uint32_t counts[2] = {};
		for (uint32_t i = 0; i < std::min(count, 16u); ++i)
			for (uint32_t k = 0; k < 2; ++k)
				if ((k == 0 ? deep : coloured) >> i & 1)
					rects[k][counts[k]++] = { { { parts[i].left, parts[i].top }, { uint32_t(parts[i].right - parts[i].left), uint32_t(parts[i].bottom - parts[i].top) } }, 0, 1 };
		for (uint32_t k = 0; k < 2; ++k)
			if (counts[k] > 0)
				vkCmdClearAttachments(wi::graphics::CommandQueue::buffer(device, cmd), 1, &what[k], counts[k], rects[k]);
	}
	// Copies parts of one depth texture to the same places in another
	void copy_depth(wi::graphics::CommandList cmd, const wi::graphics::Texture& from, const wi::graphics::Texture& to, const wi::graphics::Rect* parts, uint32_t count)
	{
		auto& device = *static_cast<wi::graphics::GraphicsDevice_Vulkan*>(wi::graphics::GetDevice());
		static thread_local std::vector<VkImageCopy> copies;
		copies.clear();
		for (uint32_t i = 0; i < count; ++i)
		{
			const VkImageSubresourceLayers layers = { VK_IMAGE_ASPECT_DEPTH_BIT, 0, 0, 1 };
			const VkOffset3D at = { parts[i].left, parts[i].top, 0 };
			copies.push_back({ layers, at, layers, at, { uint32_t(parts[i].right - parts[i].left), uint32_t(parts[i].bottom - parts[i].top), 1 } });
		}
		vkCmdCopyImage(wi::graphics::CommandQueue::buffer(device, cmd), wi::graphics::CommandQueue::image(from), VK_IMAGE_LAYOUT_GENERAL, wi::graphics::CommandQueue::image(to), VK_IMAGE_LAYOUT_GENERAL, count, copies.data()); // the layout of COPY_SRC and COPY_DST
	}
}

#endif // WICKEDENGINE_BUILD_VULKAN
"""


def software_rays(text):
    """Light also bounces on cards that cannot trace rays themselves: compute shaders look through trees of triangles for it, see tree.inl. The renderer put every triangle of the
    world into one, in every frame."""
    a = text.index("	enum CSTYPES_BVH\n")
    return text[:a]+(here/"tree.inl").read_text()+"}\n"


def watched(text):
    """Tells the frame debugger what happens while it takes a picture apart, see watch.hpp and frame.cpp. Otherwise it costs a look at one flag."""
    where = "wiGraphicsDevice_Vulkan"
    text = replace(text, "#include \"wiGraphicsDevice_Vulkan.h\"\n", "#include \"wiGraphicsDevice_Vulkan.h\"\n#include \"watch.hpp\"\n", where)
    def tell(start, call): # at the start of a function
        nonlocal text
        i = text.index("GraphicsDevice_Vulkan::"+start)
        i = text.index("{\n", i)+2
        text = text[:i]+f"\t\tif (ara::watching) ara::{call};\n"+text[i:]
    tell("EventBegin(", "watch_begin(name, cmd)")
    tell("EventEnd(", "watch_end(cmd)")
    tell("Draw(uint32_t", "watch_work(ara::Work::Draw, vertexCount, false, cmd)")
    tell("DrawIndexed(uint32_t", "watch_work(ara::Work::Draw, indexCount, false, cmd)")
    tell("DrawInstanced(uint32_t", "watch_work(ara::Work::Draw, uint64_t(vertexCount) * instanceCount, false, cmd)")
    tell("DrawIndexedInstanced(uint32_t", "watch_work(ara::Work::Draw, uint64_t(indexCount) * instanceCount, false, cmd)")
    for name in ("DrawInstancedIndirect(", "DrawIndexedInstancedIndirect(", "DrawInstancedIndirectCount(", "DrawIndexedInstancedIndirectCount("): tell(name, "watch_work(ara::Work::Draw, 0, true, cmd)")
    tell("Dispatch(uint32_t", "watch_work(ara::Work::Dispatch, 0, false, cmd)")
    tell("DispatchIndirect(", "watch_work(ara::Work::Dispatch, 0, true, cmd)")
    tell("DispatchMesh(uint32_t", "watch_work(ara::Work::Mesh, 0, false, cmd)")
    for name in ("DispatchMeshIndirect(", "DispatchMeshIndirectCount("): tell(name, "watch_work(ara::Work::Mesh, 0, true, cmd)")
    tell("DispatchRays(", "watch_work(ara::Work::Rays, 0, false, cmd)")
    tell("BindUAV(", "watch_uav(resource, slot, subresource, cmd)")
    tell("BindComputeShader(", "watch_shader(cs->internal_state.get(), cmd)")
    tell("BindPipelineState(", "watch_shader((pso->desc.ps ? pso->desc.ps : pso->desc.vs ? pso->desc.vs : pso->desc.ms)->internal_state.get(), cmd)")
    tell("Barrier(const GPUBarrier*", "watch_barriers(barriers, numBarriers, cmd)")
    tell("RenderPassEnd(", "watch_pass_ends(cmd)")
    tell("QueryBegin(", "watch_query(heap->desc.type != GpuQueryType::TIMESTAMP, cmd)")
    tell("QueryEnd(", "watch_query(false, cmd)")
    text = replace(text, "		commandlist.renderpass_info = {};\n	}\n	void GraphicsDevice_Vulkan::BindScissorRects(", "		commandlist.renderpass_info = {};\n		if (ara::watching) ara::watch_pass_ended(cmd);\n	}\n	void GraphicsDevice_Vulkan::BindScissorRects(", where)
    text = replace(text, "		vkCmdBeginRendering(commandlist.GetCommandBuffer(), &info);\n\n		commandlist.renderpass_info = RenderPassInfo::from(images, image_count);\n", """		if (ara::watching) for (auto& a : color_attachments) a.storeOp = VK_ATTACHMENT_STORE_OP_STORE;
		if (ara::watching) depth_attachment.storeOp = stencil_attachment.storeOp = VK_ATTACHMENT_STORE_OP_STORE;
		vkCmdBeginRendering(commandlist.GetCommandBuffer(), &info);

		commandlist.renderpass_info = RenderPassInfo::from(images, image_count);
		if (ara::watching) ara::watch_pass(images, image_count, ara::raw_pass(commandlist.GetCommandBuffer(), info), cmd);
""", where)
    text = replace(text, "	void GraphicsDevice_Vulkan::SetName(GPUResource* pResource, const char* name) const\n	{\n", "	void GraphicsDevice_Vulkan::SetName(GPUResource* pResource, const char* name) const\n	{\n		if (pResource != nullptr && pResource->IsTexture()) ara::watch_name(pResource->internal_state.get(), name);\n", where)
    text = replace(text, "	void GraphicsDevice_Vulkan::SetName(Shader* shader, const char* name) const\n	{\n", "	void GraphicsDevice_Vulkan::SetName(Shader* shader, const char* name) const\n	{\n		if (shader != nullptr && shader->IsValid()) ara::watch_name(shader->internal_state.get(), name);\n", where)
    text = replace(text, "namespace wi::graphics\n{\n", "namespace ara { bool raw_pass(VkCommandBuffer cmd, const VkRenderingInfo& info); }\nnamespace wi::graphics\n{\n", where)
    return text[:text.rindex("#endif // WICKEDENGINE_BUILD_VULKAN")] + """namespace ara
{
	using namespace wi::graphics;
	static VkQueryPool stamped, counted;
	struct Pass
	{
		VkRenderingInfo info;
		VkRenderingAttachmentInfo colour[8], depth, stencil;
	};
	static std::mutex pass_lock;
	static std::unordered_map<VkCommandBuffer, Pass> passes;
	static GraphicsDevice_Vulkan& card() { return *static_cast<GraphicsDevice_Vulkan*>(wi::graphics::GetDevice()); }

	// Remembers a render pass, so that it can be interrupted for a copy and go on
	bool raw_pass(VkCommandBuffer cmd, const VkRenderingInfo& info)
	{
		if (info.flags != 0 || info.colorAttachmentCount > 8) return false;
		std::scoped_lock hold(pass_lock);
		auto& p = passes[cmd];
		p.info = info;
		for (uint32_t i = 0; i < info.colorAttachmentCount; ++i)
		{
			p.colour[i] = info.pColorAttachments[i];
			p.colour[i].loadOp = VK_ATTACHMENT_LOAD_OP_LOAD;
			if (p.colour[i].resolveMode != VK_RESOLVE_MODE_NONE) return false;
		}
		p.info.pColorAttachments = info.colorAttachmentCount ? p.colour : nullptr;
		if (info.pDepthAttachment) { p.depth = *info.pDepthAttachment; p.depth.loadOp = VK_ATTACHMENT_LOAD_OP_LOAD; p.info.pDepthAttachment = &p.depth; }
		if (info.pStencilAttachment) { p.stencil = *info.pStencilAttachment; p.stencil.loadOp = VK_ATTACHMENT_LOAD_OP_LOAD; p.info.pStencilAttachment = &p.stencil; }
		return info.pNext == nullptr;
	}
	void raw_pause(CommandList cmd) { vkCmdEndRendering(CommandQueue::buffer(card(), cmd)); }
	void raw_resume(CommandList cmd)
	{
		const auto buffer = CommandQueue::buffer(card(), cmd);
		std::scoped_lock hold(pass_lock);
		vkCmdBeginRendering(buffer, &passes[buffer].info);
	}
	bool raw_prepare()
	{
		const auto device = CommandQueue::device(card());
		if (!CommandQueue::can_watch(card())) return false;
		if (stamped == VK_NULL_HANDLE)
		{
			VkQueryPoolCreateInfo info = { VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO };
			info.queryType = VK_QUERY_TYPE_TIMESTAMP;
			info.queryCount = most_stamps;
			if (vkCreateQueryPool(device, &info, nullptr, &stamped) != VK_SUCCESS) return false;
			info.queryType = VK_QUERY_TYPE_PIPELINE_STATISTICS;
			info.queryCount = most_counts;
			info.pipelineStatistics = VK_QUERY_PIPELINE_STATISTIC_CLIPPING_INVOCATIONS_BIT | VK_QUERY_PIPELINE_STATISTIC_FRAGMENT_SHADER_INVOCATIONS_BIT;
			if (vkCreateQueryPool(device, &info, nullptr, &counted) != VK_SUCCESS) return false;
		}
		vkResetQueryPool(device, stamped, 0, most_stamps);
		vkResetQueryPool(device, counted, 0, most_counts);
		passes.clear();
		return true;
	}
	uint32_t raw_list(CommandList cmd, bool* compute) { return CommandQueue::number(card(), cmd, compute); }
	void raw_stamp(CommandList cmd, uint32_t index) { vkCmdWriteTimestamp2(CommandQueue::buffer(card(), cmd), VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT, stamped, index); }
	void raw_count(CommandList cmd, uint32_t index, bool begin)
	{
		const auto buffer = CommandQueue::buffer(card(), cmd);
		if (begin) vkCmdBeginQuery(buffer, counted, index, 0); else vkCmdEndQuery(buffer, counted, index);
	}
	void raw_results(uint32_t stamps, uint64_t* times, uint32_t counts, uint64_t* triangles_and_pixels)
	{
		const auto device = CommandQueue::device(card());
		if (stamps) vkGetQueryPoolResults(device, stamped, 0, stamps, stamps * sizeof(uint64_t), times, sizeof(uint64_t), VK_QUERY_RESULT_64_BIT);
		if (counts) vkGetQueryPoolResults(device, counted, 0, counts, counts * 2 * sizeof(uint64_t), triangles_and_pixels, 2 * sizeof(uint64_t), VK_QUERY_RESULT_64_BIT);
	}
}

#endif // WICKEDENGINE_BUILD_VULKAN
"""


def lasting_maps(text):
    """Shadow maps last: here they get places in the atlas that they keep, and the sun's maps stay where they are until the view has moved on. What is drawn into them, and how often,
    is decided in shadowmaps.inl. Before, every map was cleared and drawn for every picture."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", """namespace ara
{
	extern int viewer;
	void clear_parts(wi::graphics::CommandList cmd, const wi::graphics::Rect* parts, uint32_t count, uint32_t deep, uint32_t coloured); // wiGraphicsDevice_Vulkan.cpp
	void copy_depth(wi::graphics::CommandList cmd, const wi::graphics::Texture& from, const wi::graphics::Texture& to, const wi::graphics::Rect* parts, uint32_t count);
	constexpr int TILES = 16; // maps are wiped in squares of a sixteenth of their width
	struct MapLayer // what stands still in the light of one side of a lamp or in one map of the sun, see shadowmaps.inl
	{
		uint64_t visited = 0, drawn = 0, changed = 0; // the last pictures that looked after it, that drew it, and in which it was turned or something else stood there
		uint64_t aim = 0, things = 0;
		bool lasts = false, saved = false; // the map shows it, and there is a copy
		uint16_t over[TILES] = {}; // the squares where something was drawn over it, by rows
	};
	struct ShadowMap
	{
		wi::rectpacker::Rect place = {}; // in the atlas, with all its sides or steps. Empty when it has none
		int level = -1; // halved this many times
		uint64_t wanted = 0; // the last picture that asked for it
		uint64_t aim = 0, sight = 0; // when it was turned last, and what it lies in
		float own[10] = {}; // where the lamp stood, how it was turned, its range, cone and size
		bool sun = false, drifts = false; // smoke or water was in its light
		uint32_t glass = 0; // by side: something there colours light, see coloured_maps
		MapLayer layers[6];
	};
	static wi::unordered_map<uint64_t, ShadowMap> shadow_maps; // by light and viewer
	static wi::rectpacker::State shadow_atlas;
	static uint64_t atlas_number = 1; // of the texture: a new one is empty
	static bool atlas_empty = true;
	static uint64_t mix(uint64_t a, uint64_t b) { a ^= b + 0x9E3779B97F4A7C15ull + (a << 6) + (a >> 2); a *= 0xFF51AFD7ED558CCDull; return a ^ (a >> 33); }
	static uint64_t mix(uint64_t a, const void* data, size_t bytes) { for (size_t i = 0; i + 4 <= bytes; i += 4) { uint32_t v; std::memcpy(&v, (const char*)data + i, 4); a = mix(a, v); } return a; }
	struct Still { XMFLOAT4X4 at; uint64_t moved; };
	static wi::unordered_map<wi::ecs::Entity, Still> still; // where everything around the viewer stood in the last picture with rain
	static bool stands_still(wi::ecs::Entity what, const XMFLOAT4X4& at, uint64_t frame)
	{
		auto it = still.find(what);
		if (it == still.end()) { still[what] = { at, 0 }; return true; }
		if (std::memcmp(&it->second.at, &at, sizeof(at)) != 0) it->second = { at, frame };
		return it->second.moved == 0 || frame > it->second.moved + 60;
	}
	struct Shape { wi::vector<float> was; uint64_t number = 3; };
	static wi::unordered_map<wi::ecs::Entity, Shape> shapes; // of figures and cloth near a lamp, as they were when they last moved
	// A number that changes whenever these do by more than a tenth of a millimetre. 0 while they move. What swings never comes to rest completely
	static uint64_t steady(wi::ecs::Entity what, const float* now, size_t count)
	{
		Shape& kept = shapes[what];
		if (kept.was.size() == count)
		{
			float most = 0;
			for (size_t i = 0; i < count; ++i) most = std::max(most, std::abs(kept.was[i] - now[i]));
			if (most < 0.0001f) return kept.number;
		}
		kept.was.resize(count); std::memcpy(kept.was.data(), now, count * sizeof(float)); ++kept.number;
		return 0;
	}
	// The same for the bones of a figure or the points of a cloth. 0 too if nothing tells
	static uint64_t shape(const wi::scene::Scene& scene, wi::ecs::Entity id, const wi::scene::MeshComponent& mesh)
	{
		const auto* soft = scene.softbodies.GetComponent(id);
		const auto* rig = soft == nullptr && mesh.IsSkinned() ? scene.armatures.GetComponent(mesh.armatureID) : nullptr;
		const auto* bones = soft != nullptr ? &soft->boneData : rig != nullptr ? &rig->boneData : nullptr;
		if (bones == nullptr || bones->empty() || !mesh.morph_targets.empty()) return 0;
		return steady(soft != nullptr ? id : mesh.armatureID, (const float*)bones->data(), bones->size() * sizeof((*bones)[0]) / sizeof(float));
	}
}
namespace wi::renderer
{
""", where)
    # Places in the atlas
    a = text.index("		float iterative_scaling = 1;\n\n		while (iterative_scaling > 0.03f)\n")
    b = text.index("		wi::profiler::EndRange(range);\n	}\n\n	wi::profiler::EndRange(range); // Frustum Culling\n", a)
    text = text[:a] + """		const uint64_t frame = device->GetFrameCount();
		struct Want { uint64_t key; int index, w, h, parts; };
		static wi::vector<Want> wants;
		for (float scale = 1; scale > 0.03f; scale *= 0.5f)
		{
			wants.clear();
			if (vis.scene->weather.rain_amount > 0)
				wants.push_back({ uint64_t(ara::viewer), -1, 128, 128, 1 }); // the shelter from rain
			for (uint32_t lightIndex : vis.visibleLights)
			{
				const LightComponent& light = vis.scene->lights[lightIndex];
				if (light.IsInactive() || !light.IsCastingShadow() || light.IsStatic())
					continue;
				Want want = { uint64_t(vis.scene->lights.GetEntity(lightIndex)) * 8 + ara::viewer, int(lightIndex), 0, 0, 1 };
				if (light.GetType() == LightComponent::DIRECTIONAL)
				{
					want.parts = int(light.cascade_distances.size() + vis.scene->character_dedicated_shadows.size());
					want.h = light.forced_shadow_resolution >= 0 ? light.forced_shadow_resolution : int(max_shadow_resolution_2D * scale);
				}
				else
				{
					// A narrow beam needs less for the same sharpness, a panel that shines to all sides below it more, and a far lamp less. The size goes in halves, and stays for a while where two are as good
					const bool around = light.GetType() == LightComponent::POINT;
					const float open = light.GetType() == LightComponent::SPOT ? std::clamp(std::tan(std::min(light.outerConeAngle, 1.2f)), 0.25f, 2.0f) : 2;
					const float full = (light.forced_shadow_resolution >= 0 ? float(light.forced_shadow_resolution) : around ? float(max_shadow_resolution_cube) : max_shadow_resolution_2D * 0.5f * open) * scale;
					const float halves = std::log2(std::max(1.0f, wi::math::Distance(vis.camera->Eye, light.position) / std::max(0.001f, light.GetRange())));
					int& level = ara::shadow_maps[want.key].level;
					if (level < 0 || std::abs(halves - level) > 0.7f)
						level = int(halves + 0.5f);
					want.h = std::max(around ? 32 : 64, int(full) >> std::min(level, 8));
					want.parts = around ? 6 : 1;
				}
				want.w = want.h * want.parts;
				if (want.h > 8)
					wants.push_back(want);
			}
			bool fits = true;
			for (const Want& want : wants)
			{
				auto& map = ara::shadow_maps[want.key];
				fits &= map.place.w == want.w && map.place.h == want.h;
				map.wanted = frame;
			}
			if (!fits)
			{
				bool packed = false;
				for (int all = 1; all >= 0 && !packed; --all) // together with those that are out of sight just now, if there is room
				{
					ara::shadow_atlas.clear();
					for (const Want& want : wants)
					{
						wi::rectpacker::Rect rect = {};
						rect.id = int(ara::shadow_atlas.rects.size()); rect.w = want.w; rect.h = want.h;
						ara::shadow_atlas.add_rect(rect);
					}
					static wi::vector<ara::ShadowMap*> others;
					others.clear();
					for (auto it = ara::shadow_maps.begin(); it != ara::shadow_maps.end();)
					{
						if (it->second.wanted + 300 < frame) { it = ara::shadow_maps.erase(it); continue; }
						if ((it->second.wanted != frame || int(it->first % 8) != ara::viewer) && it->second.place.w > 0) // the other half of a split screen wants its own in the same picture
						{
							if (all)
							{
								wi::rectpacker::Rect rect = {};
								rect.id = int(wants.size() + others.size()); rect.w = it->second.place.w; rect.h = it->second.place.h;
								ara::shadow_atlas.add_rect(rect);
								others.push_back(&it->second);
							}
							else // somebody else draws there now
							{
								it->second.place = {};
								for (auto& layer : it->second.layers) layer.lasts = false;
							}
						}
						++it;
					}
					packed = ara::shadow_atlas.pack(16384); // as wide as any card that can do the rest goes
					if (!packed) { ara::shadow_atlas.width = ara::shadow_atlas.height = 0; continue; }
					for (const auto& rect : ara::shadow_atlas.rects)
						(rect.id < (int)wants.size() ? ara::shadow_maps[wants[rect.id].key] : *others[rect.id - wants.size()]).place = rect;
				}
				if (!packed)
					continue;
			}
			for (const Want& want : wants)
			{
				wi::rectpacker::Rect& rect = want.index < 0 ? vis.rain_blocker_shadow_rect : vis.visibleLightShadowRects[want.index];
				rect = ara::shadow_maps[want.key].place;
				rect.w /= want.parts;
			}
			if (!wants.empty() && ((int)shadowMapAtlas.desc.width < ara::shadow_atlas.width || (int)shadowMapAtlas.desc.height < ara::shadow_atlas.height))
			{
				TextureDesc desc;
				desc.width = uint32_t(ara::shadow_atlas.width);
				desc.height = uint32_t(ara::shadow_atlas.height);
				desc.format = format_depthbuffer_shadowmap;
				desc.bind_flags = BindFlag::DEPTH_STENCIL | BindFlag::SHADER_RESOURCE;
				desc.layout = ResourceState::SHADER_RESOURCE;
				device->CreateTexture(&desc, nullptr, &shadowMapAtlas);
				device->SetName(&shadowMapAtlas, "shadowMapAtlas");
				device->CreateTexture(&desc, nullptr, &shadowMapAtlas_Still);
				device->SetName(&shadowMapAtlas_Still, "shadowMapAtlas_Still");
				desc.format = format_rendertarget_shadowmap;
				desc.bind_flags = BindFlag::RENDER_TARGET | BindFlag::SHADER_RESOURCE;
				desc.clear.color[0] = 1;
				desc.clear.color[1] = 1;
				desc.clear.color[2] = 1;
				desc.clear.color[3] = 0;
				device->CreateTexture(&desc, nullptr, &shadowMapAtlas_Transparent);
				device->SetName(&shadowMapAtlas_Transparent, "shadowMapAtlas_Transparent");
				++ara::atlas_number;
				ara::atlas_empty = true;
			}
			break;
		}
""" + text[b:]
    # The wide maps of the sun
    text = replace(text, "inline void CreateDirLightShadowCams(const LightComponent& light, CameraComponent camera, SHCAM* shcams, size_t shcam_count, const wi::rectpacker::Rect& shadow_rect, const Sphere* dedicated_shadows = nullptr, size_t dedicated_shadow_count = 0)\n{\n",
"""struct SunMap // one step of the shadow of the sun, for one viewer
{
	SHCAM look;
	XMFLOAT3 center, to;
	uint64_t seen = 0, looked = 0, sight = 0; // the last picture that asked for it, that turned it, and what it lies in
};
static Texture shadowMapAtlas_Still; // copies of still layers, at the same places as in shadowMapAtlas
static wi::unordered_map<uint64_t, SunMap> sun_maps;
inline uint64_t sun_map_key(const LightComponent& light, int step) { return (uint64_t(&light) * 8 + ara::viewer) * 8 + step; }
inline void CreateDirLightShadowCams(const LightComponent& light, CameraComponent camera, SHCAM* shcams, size_t shcam_count, const wi::rectpacker::Rect& shadow_rect, const Sphere* dedicated_shadows = nullptr, size_t dedicated_shadow_count = 0)
{
""", where)
    text = replace(text, "			shcams[cascade].view_projection = XMMatrixMultiply(lightView, lightProjection);\n		}\n", "			shcams[cascade].view_projection = XMMatrixMultiply(lightView, lightProjection);\n		}\n@@", where)
    a = text.index("@@"); b = text.index("\n	}\n", a)
    text = text[:a] + text[a+2:b] + """
		// It stays where it is until the view has left its middle or the sun has moved on by half a dot
		const int step = cascade - int(dedicated_shadow_count);
		if (step >= 0 && shcam_count > 1)
		{
			const uint64_t frame = device->GetFrameCount();
			SunMap& kept = sun_maps[sun_map_key(light, step)];
			const uint64_t sight = ara::mix(ara::mix(ara::atlas_number, &shadow_rect.w, sizeof(shadow_rect.w) + sizeof(shadow_rect.h) + sizeof(shadow_rect.x) + sizeof(shadow_rect.y)), uint32_t(radius * 4));
			if (kept.seen != frame)
			{
				if (kept.seen + 1 != frame || kept.sight != sight || XMVectorGetX(XMVector3Length(XMVectorSubtract(center, XMLoadFloat3(&kept.center)))) > radius * (step < 2 ? 0.08f : 0.06f)
					|| XMVectorGetX(XMVector3Length(XMVectorSubtract(to, XMLoadFloat3(&kept.to)))) > 0.001f + 0.0004f * step)
				{
					kept.look = shcams[cascade];
					kept.sight = sight;
					kept.looked = frame;
					XMStoreFloat3(&kept.center, center);
					XMStoreFloat3(&kept.to, to);
				}
				kept.seen = frame;
			}
			shcams[cascade] = kept.look;
		}""" + text[b:]
    return text


def coloured_maps(text):
    """What glass, water and smoke let through is kept in a second picture beside the shadow maps, four times their size. It was cleared for every map and looked up with every shadow, though
    most scenes hold nothing of the kind. Now each light says which of its maps have something coloured in them, and only those are cleared and looked up."""
    where = "wiRenderer.cpp"
    text = replace(text, "	static wi::rectpacker::State shadow_atlas;\n", """	static wi::rectpacker::State shadow_atlas;
	// The flags of a light for shaders, see ShaderEntity::HasGlass
	static uint32_t glass_flags(wi::ecs::Entity light)
	{
		auto it = shadow_maps.find(uint64_t(light) * 8 + viewer);
		if (it == shadow_maps.end()) return 0;
		const uint32_t glass = it->second.glass;
		return (it->second.sun ? (glass & 3) | (glass >> 2 ? 4 : 0) : glass != 0) << 5;
	}
	static bool throws_colour(const wi::scene::Scene& scene, const wi::scene::MeshComponent& mesh)
	{
		for (const auto& subset : mesh.subsets)
			if (subset.materialIndex < scene.materials.GetCount() && scene.materials[subset.materialIndex].IsCastingShadow() && scene.materials[subset.materialIndex].GetFilterMask() & (wi::enums::FILTER_TRANSPARENT | wi::enums::FILTER_WATER))
				return true;
		return false;
	}
""", where)
    text = replace(text, "				shaderentity.SetFlags(ENTITY_FLAG_LIGHT_CASTING_SHADOW);\n", "				shaderentity.SetFlags(ENTITY_FLAG_LIGHT_CASTING_SHADOW);\n				shaderentity.SetFlags(ara::glass_flags(entity));\n", where, 4)
    return text


def own_shadow_maps(text):
    """The function that draws the shadow maps is ours, see shadowmaps.inl."""
    a = text.index("void DrawShadowmaps(\n")
    return text[:a] + (here/"shadowmaps.inl").read_text() + text[text.index("\n}\n", a)+3:]


def wide_panels(text):
    """Shining panels and tubes had shadows only within 45 degrees straight ahead and shone through the walls beside that. Now it is 150 degrees, and lightingHF lets the rest fade."""
    a, b = text.index("		static float backoffset = 1.0f;\n"), text.index("	}\n	else\n	{\n		shcam.init(light.position, light.rotation, 0.1f,")
    return text[:a] + "		XMFLOAT3 pos;\n		XMStoreFloat3(&pos, P);\n		shcam.init(pos, light.rotation, 0.05f, light.GetRange(), XM_PI * 150 / 180, XMVectorSet(0.0f, 0.0f, -1.0f, 0.0f), XMVectorSet(0.0f, 1.0f, 0.0f, 0.0f)); // it points to -Z\n" + text[b:]


def lamp_bodies(text):
    """What lies inside of a lamp's own Radius throws no shadow: a light in the middle of a bulb, a lantern or a chandelier would light nothing but the inside of it."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "namespace ara { static float lamp_body(const wi::scene::LightComponent& light) { return std::max(0.1f, std::min(light.radius, 0.5f * light.GetRange())); } }\nnamespace wi::renderer\n{\n", where)
    text = replace(text, "shcam.init(light.position, light.rotation, 0.1f, light.GetRange()", "shcam.init(light.position, light.rotation, ara::lamp_body(light), light.GetRange()", where)
    text = replace(text, "				const float FarZ = 0.1f;	// watch out", "				const float FarZ = ara::lamp_body(light);	// watch out", where)
    return replace(text, "			const float zNearP = 0.1f;\n			const float zFarP = std::max(1.0f, light.GetRange());\n", "			const float zNearP = ara::lamp_body(light);\n			const float zFarP = std::max(1.0f, light.GetRange());\n", where)


def shown(text):
    """The shaders can show one property of all surfaces instead of the picture, see shown in stage.py."""
    text = replace(text, "bool forceUnlit = false;\n", "bool forceUnlit = false;\nint ara_look = 0;\n", "wiRenderer.cpp")
    text = replace(text, "bool forceUnlit = false;\n", "bool forceUnlit = false;\nint ara_seed = 0;\nuint64_t ara_pictures = 0;\n", "wiRenderer.cpp") # the shaders have no other use for the field
    text = replace(text, "frameCB.frame_count = (uint)device->GetFrameCount();", "frameCB.frame_count = (uint)ara_pictures;", "wiRenderer.cpp") # see picture_count
    text = replace(text, "frameCB.blue_noise_phase = (frameCB.frame_count & 0xFF) * 1.6180339887f;", "frameCB.blue_noise_phase = float(ara_seed);", "wiRenderer.cpp")
    return replace(text, "	if (IsForceUnlit())\n", "	frameCB.options |= uint32_t(ara_look) << 24 | (wi::scene::ara_rays_finest ? 1u << 23 : 0u);\n	if (IsForceUnlit())\n", "wiRenderer.cpp")


def picture_count(text):
    """The device also counts on when a picture is saved, and the next one got other random numbers and other smooth edges than without that. This only counts what is drawn."""
    text = replace(text, "wi::math::GetHaltonSequence(wi::graphics::GetDevice()->GetFrameCount() % 256)", "wi::math::GetHaltonSequence(int(wi::renderer::ara_pictures % 256))", "wiRenderPath3D.cpp")
    return text.replace("namespace wi\n{\n", "namespace wi::renderer { extern uint64_t ara_pictures; }\nnamespace wi\n{\n", 1)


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
    text = replace(text, "const XMMATRIX& ViewProjection) const\n	{\n		if (mesh.GetLODCount() < 2)\n", "const XMMATRIX& ViewProjection) const\n	{\n		if (ara_rays_finest || mesh.GetLODCount() < 2) // the paths of --truth start on what the picture shows and must meet the same\n", where)
    return replace(text, "object.lod = ComputeObjectLODForView(object, aabb, mesh, camera.GetViewProjection());",
                   """auto level = [&](const CameraComponent& of) { return mesh.IsSkinned() ? (uint16_t)ara::figure_level(object.meshID, mesh, aabb, of, object.lod_bias) : (uint16_t)ComputeObjectLODForView(object, aabb, mesh, of.GetViewProjection()); };
					uint16_t finest = level(camera);
					for (auto* other : ara::other_eyes) finest = std::min(finest, level(*other));
					object.lod = finest;""", where)


def seats(text):
    """Several people at one window, see Seat in view.cpp: the arms of one are not in the picture of another, the body that is only a shadow for one stands there for the others,
    and particles move on once in a frame, not once for everybody who sees them."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "namespace ara { extern int viewer; int smoke_shadows(); bool plume_box(uint64_t emitter, wi::primitive::AABB& box); }\nnamespace wi::renderer\n{\n", where)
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
    text = replace(text, "					geometry.impostorSliceOffset = impostor->textureIndex", "					if (impostor->GetStaticImpostorCount() == 0) geometry.impostorSliceOffset = int(impostor->_flags >> 8) << 12 | impostor->textureIndex", where) # those draw themselves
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

\tstd::string& pipeline_file = *new std::string; // where the pipelines that the driver finished are kept, set before the device is made; never freed, a game that ends may still be writing
\tstatic VkDevice kept_device = VK_NULL_HANDLE;
\tstatic VkPipelineCache* kept_pipelines = nullptr;
\tstatic size_t kept_size = 0; // of what is in the file. As long as there are no more, nothing is written
\tvoid KeepPipelines(bool wait)
\t{
\t\tstatic wi::jobsystem::context writing;
\t\twriting.priority = wi::jobsystem::Priority::Low;
\t\tif (kept_pipelines != nullptr && !wi::jobsystem::IsBusy(writing)) wi::jobsystem::Execute(writing, [](wi::jobsystem::JobArgs) {
\t\t\tsize_t size = 0;
\t\t\tif (vkGetPipelineCacheData(kept_device, *kept_pipelines, &size, nullptr) != VK_SUCCESS || size == kept_size) return;
\t\t\twi::vector<uint8_t> data(size);
\t\t\tif (vkGetPipelineCacheData(kept_device, *kept_pipelines, &size, data.data()) != VK_SUCCESS) return;
\t\t\tkept_size = size;
\t\t\tstatic const std::string& part = *new std::string(pipeline_file + "." + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()) + ".new");
\t\t\tif (!wi::helper::FileWrite(part, data.data(), size)) return;
\t\t\tstd::error_code problem; // another game may be reading it right now, then this one tries again next time
\t\t\tstd::filesystem::rename(std::filesystem::u8path(part), std::filesystem::u8path(pipeline_file), problem);
\t\t\tif (problem) { std::filesystem::remove(std::filesystem::u8path(part), problem); kept_size = 0; }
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
\t\t\telse if (vulkan_check(vkCreateComputePipelines(device, pipelineCache, 1, &pipelineInfo, nullptr, &internal_state->pipeline_cs)) != VK_SUCCESS)
\t\t\t{
\t\t\t\twilog_error("The driver refuses compute shader %016llx, its work is left out", (unsigned long long)internal_state->hash);
\t\t\t\tinternal_state->stage_of_making = 2; // for ever. A picture without one step is better than a game that closes
\t\t\t}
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
\t\t\t\t\t\twilog_error("The driver refuses compute shader %016llx, its work is left out", (unsigned long long)shader->hash);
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
    text = replace(text, "\t\t\tif (!wi::helper::FileRead(get_shader_cache_path(), pipelineData))\n", "\t\t\tif (!wi::helper::FileExists(pipeline_file) || !wi::helper::FileRead(pipeline_file, pipelineData) || pipelineData.size() < 32 || pipelineData.size() > (200 << 20)) // a very large one is full of what nobody uses any more\n", where)
    text = replace(text, "\t\t\tvulkan_check(vkCreatePipelineCache(device, &createInfo, nullptr, &pipelineCache));\n\t\t}\n#endif\n", "\t\t\tvulkan_check(vkCreatePipelineCache(device, &createInfo, nullptr, &pipelineCache));\n\t\t\tkept_device = device;\n\t\t\tkept_pipelines = &pipelineCache;\n\t\t\tvkGetPipelineCacheData(device, pipelineCache, &kept_size, nullptr);\n\t\t}\n#endif\n", where)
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


def clear_air(text):
    """Shafts of light need something in the air. Without haze and without a lamp that asks for a beam the pass found nothing, for half a millisecond."""
    text = replace(text, "						if (light.IsVolumetricsEnabled())\n", "						if (light.IsVolumetricsEnabled() && (light.volumetric_boost > 0 || vis.scene->weather.fogDensity > 0))\n", "wiRenderer.cpp")
    return replace(text, "			if (!light.IsVolumetricsEnabled())\n				continue;\n\n			switch (type)", "			if (!light.IsVolumetricsEnabled() || (light.volumetric_boost <= 0 && vis.scene->weather.fogDensity <= 0))\n				continue;\n\n			switch (type)", "wiRenderer.cpp")


def cleared_for_nothing(text):
    """The last steps of a picture write every pixel of theirs, and cleared them all first."""
    for name, output in (("TemporalAA", "output"), ("Tonemap", "&output"), ("Sharpen", "&output"), ("Downsample4x", "&output"), ("LightShafts", "&output")):
        start = text.index(f"void Postprocess_{name}("); end = text.index("\n}\n", start)
        text = text[:start] + replace(text[start:end], f"	device->ClearUAV({output}, 0, cmd);\n	device->Barrier(GPUBarrier::Memory({output}), cmd);\n", "", "wiRenderer") + text[end:]
    return text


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
\t\tlater(starts("ddgi_raytraceCS") ? 2 : starts("visibility_surfaceCS") || starts("raytraceCS") || starts("araMirror") || starts("rtdiffuseCS") || starts("araGather") || starts("rtaoCS")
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


def thin_things(text):
    """Shadows began four texels behind what casts them, which is as much as a door is thick, and the sun shone through. The place that asks is moved off its own surface already, see AraShadowPoint."""
    return replace(text, "		rs.slope_scaled_depth_bias = -4.0f;\n", "		rs.slope_scaled_depth_bias = -1.5f;\n", "wiRenderer")


def each(*steps):
    """One change after the other."""
    def patch(text):
        for step in steps: text = step(text)
        return text
    return patch


def one_queue(text):
    """A card that lives in the processor gets everything on its one graphics queue. Its second one saves no time there (measured in eleven games), and starves as soon as two other
    programs draw: a job that takes a tenth of a second alone then went over the two seconds after which the system takes the card away. ARA_ONE_QUEUE=0 or 1 chooses by hand."""
    return replace(text, "	CommandList GraphicsDevice_Vulkan::BeginCommandList(QUEUE_TYPE queue)\n	{\n", """	CommandList GraphicsDevice_Vulkan::BeginCommandList(QUEUE_TYPE queue)
	{
		static const char* wish = getenv("ARA_ONE_QUEUE");
		if (queue == QUEUE_COMPUTE && (wish ? *wish != '0' : adapterType == AdapterType::IntegratedGpu))
			queue = QUEUE_GRAPHICS;
""", "wiGraphicsDevice_Vulkan")


def costs(text):
    """ARA_COST=FILE writes down what the driver says of every compute shader it makes: how many registers it takes, how long it is. The first number is the size of its file in spirv/, by which core/tools/cost.py knows it."""
    where = "wiGraphicsDevice_Vulkan"
    text = replace(text, "	bool GraphicsDevice_Vulkan::CreateShader(ShaderStage stage,", r"""	static const char* const cost_file = getenv("ARA_COST");
	static void write_cost(VkDevice device, VkPipeline pipeline, size_t size)
	{
		static std::mutex lock; std::scoped_lock hold(lock);
		VkPipelineInfoKHR of = { VK_STRUCTURE_TYPE_PIPELINE_INFO_KHR, nullptr, pipeline }; uint32_t parts = 0;
		vkGetPipelineExecutablePropertiesKHR(device, &of, &parts, nullptr);
		FILE* file = parts ? fopen(cost_file, "a") : nullptr;
		if (!file) return;
		for (uint32_t part = 0; part < parts; ++part)
		{
			VkPipelineExecutableInfoKHR which = { VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_INFO_KHR, nullptr, pipeline, part }; uint32_t many = 0;
			vkGetPipelineExecutableStatisticsKHR(device, &which, &many, nullptr);
			std::vector<VkPipelineExecutableStatisticKHR> all(many, { VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_STATISTIC_KHR });
			vkGetPipelineExecutableStatisticsKHR(device, &which, &many, all.data());
			fprintf(file, "%zu", size);
			for (auto& one : all)
				fprintf(file, one.format == VK_PIPELINE_EXECUTABLE_STATISTIC_FORMAT_FLOAT64_KHR ? "\t%s=%g" : "\t%s=%.0f", one.name, one.format == VK_PIPELINE_EXECUTABLE_STATISTIC_FORMAT_FLOAT64_KHR ? one.value.f64 : (double)one.value.u64);
			fprintf(file, "\n");
		}
		fclose(file);
	}
	bool GraphicsDevice_Vulkan::CreateShader(ShaderStage stage,""", where)
    text = replace(text, "				if (checkExtensionSupport(VK_EXT_CONDITIONAL_RENDERING_EXTENSION_NAME, available_deviceExtensions))\n", """				static VkPhysicalDevicePipelineExecutablePropertiesFeaturesKHR cost_features = { VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_EXECUTABLE_PROPERTIES_FEATURES_KHR };
				if (getenv("ARA_COST") && checkExtensionSupport(VK_KHR_PIPELINE_EXECUTABLE_PROPERTIES_EXTENSION_NAME, available_deviceExtensions))
				{
					enabled_deviceExtensions.push_back(VK_KHR_PIPELINE_EXECUTABLE_PROPERTIES_EXTENSION_NAME);
					*features_chain = &cost_features;
					features_chain = &cost_features.pNext;
				}

				if (checkExtensionSupport(VK_EXT_CONDITIONAL_RENDERING_EXTENSION_NAME, available_deviceExtensions))
""", where)
    text = replace(text, "			if (make_pipeline_later)\n", "			if (cost_file && vkGetPipelineExecutablePropertiesKHR) pipelineInfo.flags = VK_PIPELINE_CREATE_CAPTURE_STATISTICS_BIT_KHR;\n			if (make_pipeline_later && !pipelineInfo.flags)\n", where)
    return replace(text, "				internal_state->stage_of_making = 2; // for ever. A picture without one step is better than a game that closes\n			}\n", "				internal_state->stage_of_making = 2; // for ever. A picture without one step is better than a game that closes\n			}\n			else if (pipelineInfo.flags)\n				write_cost(device, internal_state->pipeline_cs, shadercode_size);\n", where)


def without_rays(text):
    """ARA_RAYS=0 makes any card one without ray tracing, to see what those get."""
    return replace(text, "			if (\n				raytracing_features.rayTracingPipeline == VK_TRUE &&", "			const char* rays = getenv(\"ARA_RAYS\");\n			if (\n				(!rays || *rays != '0') && raytracing_features.rayTracingPipeline == VK_TRUE &&", "wiGraphicsDevice_Vulkan")


def shade_in_order(text):
    """The last step of the ray traced contact shade wrote into a picture that the card was told is only read."""
    where = "wiRenderer.cpp"
    i = text.index("void Postprocess_RTAO("); j = text.index("\n}\n", i); part = text[i:j]
    part = replace(part, "GPUBarrier::Image(&res.scratch[1], res.scratch[1].desc.layout, ResourceState::UNORDERED_ACCESS),\n				};", "GPUBarrier::Image(&res.scratch[1], res.scratch[1].desc.layout, ResourceState::UNORDERED_ACCESS),\n					GPUBarrier::Image(&res.denoised, res.denoised.desc.layout, ResourceState::UNORDERED_ACCESS),\n				};", where)
    part = replace(part, "GPUBarrier::Image(&output, ResourceState::UNORDERED_ACCESS, output.desc.layout),", "GPUBarrier::Image(&output, ResourceState::UNORDERED_ACCESS, output.desc.layout),\n				GPUBarrier::Image(&res.denoised, ResourceState::UNORDERED_ACCESS, res.denoised.desc.layout),", where)
    return text[:i]+part+text[j:]
def depth_read_directly(text):
    """The depth that is drawn into is read as well, see once.cpp. It is not laid out for drawing then."""
    return replace(text, "					info.imageLayout = internal_state->defaultLayout;\n", "					info.imageLayout = internal_state->defaultLayout == VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL ? VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL : internal_state->defaultLayout;\n", "wiGraphicsDevice_Vulkan")


def dense_card(text):
    """Mesh shaders work on Vulkan as soon as the pixel shader says which of its inputs belong to a triangle, see depth_of_clusters in stage.py. That is why the renderer had them off:
    https://github.com/microsoft/DirectXShaderCompiler/issues/6862"""
    return replace(text, "				//capabilities |= GraphicsDeviceCapability::MESH_SHADER;\n", "				capabilities |= GraphicsDeviceCapability::MESH_SHADER;\n", "wiGraphicsDevice_Vulkan")


def dense_mesh(text):
    """Only dense models get clusters, and only of their finest level: the coarser clusters are made from it. See clusters.cpp."""
    where = "wiScene_Components.cpp"
    text = replace(text, "#define CLUSTERLOD_IMPLEMENTATION\n", "#include \"clusters.hpp\"\n#define CLUSTERLOD_IMPLEMENTATION // for clusters.cpp\n", where)
    text = replace(text, "		for (auto& x : cluster_ranges)\n", "		uint32_t first = 0, parts = 0;\n		GetLODSubsetRange(0, first, parts);\n		for (uint32_t i = 0; i < parts && !cluster_ranges.empty(); ++i)\n", where)
    text = replace(text, "			cnt = std::max(cnt, size_t(x.clusterOffset + x.clusterCount));\n", "			cnt = std::max(cnt, size_t(cluster_ranges[i].clusterOffset + cluster_ranges[i].clusterCount));\n", where)
    a = text.index("		if (wi::renderer::IsMeshShaderAllowed())\n		{\n			const size_t max_vertices = MESHLET_VERTEX_COUNT;")
    b = text.index("			bd.size = align(bd.size, uint64_t(sizeof(ShaderCluster)));\n")
    return text[:a] + "		if (wi::renderer::IsMeshShaderAllowed() && IsClusterLODEnabled() && !IsSkinned() && morph_targets.empty() && !indices.empty())\n		{\n			ara::build_clusters(*this, clusters, cluster_ranges);\n\n" + text[b:]


def dense_scene(text):
    """Each part of a mesh is drawn either way: as clusters, or from its index buffer. The groups of triangles that are counted here are those of the rest, see seen_clusters in stage.py."""
    where = "wiScene.cpp"
    text = replace(text, "namespace wi::scene\n{\n", "namespace wi::renderer { bool IsClustered(const wi::scene::MeshComponent& mesh, const wi::scene::MaterialComponent& material); }\nnamespace wi::scene\n{\n", where)
    return replace(text, """					if (wi::renderer::IsMeshShaderAllowed() && subsetIndex < mesh.cluster_ranges.size())
					{
						subsetGeometry.meshletOffset = mesh.cluster_ranges[subsetIndex].clusterOffset;
						subsetGeometry.meshletCount = mesh.cluster_ranges[subsetIndex].clusterCount;
					}
					else
					{
						subsetGeometry.meshletOffset = mesh.meshletCount;
						subsetGeometry.meshletCount = triangle_count_to_meshlet_count(subset.indexCount / 3u);
					}
					mesh.meshletCount += subsetGeometry.meshletCount;
""", """					if (material != nullptr && wi::renderer::IsClustered(mesh, *material))
					{
						subsetGeometry.meshletOffset = subsetGeometry.meshletCount = 0;
					}
					else
					{
						subsetGeometry.vb_clu = -1;
						subsetGeometry.meshletOffset = mesh.meshletCount;
						subsetGeometry.meshletCount = triangle_count_to_meshlet_count(subset.indexCount / 3u);
						mesh.meshletCount += subsetGeometry.meshletCount;
					}
""", where)



def dense_views(text):
    """See ChooseClusters in dense_models. Mirrors and pictures inside the picture choose while they draw."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "using namespace wi::enums;\n", "using namespace wi::enums;\nnamespace wi::renderer { void ChooseClusters(const Visibility& vis); }\n", where)
    return replace(text, "		wi::renderer::UpdateVisibility(visibility_main);\n", "		wi::renderer::UpdateVisibility(visibility_main);\n		wi::renderer::ChooseClusters(visibility_main);\n", where)


def roofs_first(text):
    """What is wet in the rain lies under no roof, and the map of the roofs is one of the shadow maps. The materials ask it, so in the rain the shadow maps are drawn before them. On a card with
    two queues they were being drawn at that very moment, and dry walls got wet squares. Without rain both go on side by side."""
    where = "wiRenderPath3D.cpp"
    a, b = text.index("		// Shadow maps:\n		CommandList cmd_shadowmap;\n"), text.index("		if (wi::renderer::GetVXGIEnabled() && getSceneUpdateEnabled())\n")
    maps = replace(text[a:b], "		CommandList cmd_shadowmap;\n		if (getShadowsEnabled())\n		{\n", "		CommandList cmd_shadowmap;\n		const bool raining = scene->weather.rain_amount > 0;\n		const auto draw_shadow_maps = [&]\n		{\n			if (!getShadowsEnabled())\n				return;\n", where)
    maps = replace(maps, "			});\n		}\n", "			});\n		};\n", where)
    text = text[:a] + "		if (!raining)\n			draw_shadow_maps();\n\n" + text[b:]
    return replace(text, "		cmd = device->BeginCommandList(QUEUE_COMPUTE);\n		device->WaitCommandList(cmd, cmd_maincamera_prepass);\n",
                   maps.rstrip() + "\n		if (raining)\n			draw_shadow_maps();\n\n		cmd = device->BeginCommandList(QUEUE_COMPUTE);\n		device->WaitCommandList(cmd, cmd_maincamera_prepass);\n		if (raining && cmd_shadowmap.IsValid())\n			device->WaitCommandList(cmd, cmd_shadowmap);\n", where)


def dense_models(text):
    """Draw what has clusters with them, see clusters.cpp. Things with holes, wind in them or points that move stay with their index buffer. The picture and its depth must agree on that, shadows need not.
    The renderer lets a shader choose the clusters, which costs more for every single thing that is drawn than all the choosing on the processor."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "#include \"clusters.hpp\"\nnamespace wi::renderer\n{\n", where)
    text = replace(text, " || renderPass == RENDERPASS_SHADOW || renderPass == RENDERPASS_RAINBLOCKER);\n", " || renderPass == RENDERPASS_SHADOW);\n", where)
    text = replace(text, "		const bool meshShaderRequested = !tessellatorRequested && mesh_shader && mesh.vb_clu.IsValid() && !wireframe;\n", "", where)
    text = replace(text, "			const MaterialComponent& material = vis.scene->materials[subset.materialIndex];\n\n			if (skip_planareflection_objects",
                   "			const MaterialComponent& material = vis.scene->materials[subset.materialIndex];\n			const bool meshShaderRequested = mesh_shader && !(shadowRendering && forceAlphaTestForDithering) && IsClustered(mesh, material);\n\n			if (skip_planareflection_objects", where)
    a, b = text.index("			ObjectPushConstants push;\n			push.geometryIndex = mesh.geometryOffset + subsetIndex;\n			push.materialIndex = subset.materialIndex;\n			push.instances = instanceBufferDescriptorIndex;"), text.index("			const MeshComponent::BufferView& ibv = provokingIBRequired ? mesh.ib_provoke : mesh.ib;")
    text = text[:b] + """			if (meshShaderPSO)
			{
				const uint32_t part = subsetIndex - first_subset;
				chosen.clear();
				for (const Drawn& drawn : batch_objects)
				{
					if (own != nullptr)
					{
						const uint32_t at = own->places[drawn.object];
						if (at == ~0u) continue;
						for (uint32_t i = 0; i < own->parts[at + part].y; ++i)
							chosen.push_back({ drawn.word, (own->parts[at + part].x + i) | 1u << 31 | (flags & DRAWSCENE_MAINCAMERA && renderPass == RENDERPASS_MAIN ? 1u << 30 : 0u) });
					}
					else ara::choose_clusters(mesh, part, pso->desc.rs->cull_mode == CullMode::NONE, vis.scene->matrix_objects[drawn.object], shadow_views != nullptr ? shadow_views[drawn.view] : main_view, drawn.word, chosen);
				}
				if (chosen.empty())
					continue;
				const GraphicsDevice::GPUAllocation list = device->AllocateGPU(chosen.size() * sizeof(chosen[0]), cmd);
				std::memcpy(list.data, chosen.data(), chosen.size() * sizeof(chosen[0]));
				push.instances = device->GetDescriptorIndex(&list.buffer, SubresourceType::SRV);
				push.geometryIndex = mesh.geometryOffset + part; // clusters are of the finest level
				device->BindPipelineState(pso, cmd);
				for (size_t at = 0; at < chosen.size(); at += 65535) // no card has to take more at once
				{
					push.instance_offset = uint(list.offset + at * sizeof(chosen[0]));
					device->PushConstants(&push, sizeof(push), cmd);
					device->DispatchMesh((uint32_t)std::min<size_t>(65535, chosen.size() - at), 1, 1, cmd);
				}
				continue;
			}

""" + text[b:]
    for back in ("				", "			"):
        text = replace(text, back + "if (meshShaderPSO)\n" + back + "{\n" + back + "	device->DispatchMesh((mesh.cluster_ranges[subsetIndex].clusterCount + 31) / 32, instancedBatch.instanceCount, 1, cmd);\n" + back + "}\n" + back + "else\n", "", where, 1)
    text = replace(text, "!tessellatorRequested && !meshShaderRequested)\n					{\n						// Passes that only need depth", "!tessellatorRequested && (!meshShaderRequested || renderPass == RENDERPASS_MAIN))\n					{\n						// Passes that only need depth", where)
    text = replace(text, "	} instancedBatch = {};\n", """	} instancedBatch = {};

	struct Drawn { uint32_t object, view, word; };
	static thread_local std::vector<Drawn> batch_objects; // the objects of this draw, when they have clusters
	static thread_local std::vector<XMUINT2> chosen;
	batch_objects.clear();
	const SeenClusters::View* own = shadow_views == nullptr ? seen.of(vis) : nullptr;
	const ara::ClusterView main_view = ViewOf(*vis.camera);
""", where)
    text = replace(text, "			instancedBatch = {};\n			instancedBatch.meshIndex = meshIndex;\n", "			instancedBatch = {};\n			batch_objects.clear();\n			instancedBatch.meshIndex = meshIndex;\n", where)
    text = replace(text, "			poi.Create(instanceIndex, camera_index, dither);\n", "			poi.Create(instanceIndex, camera_index, dither);\n			if (mesh_shader && !vis.scene->meshes[meshIndex].cluster_ranges.empty())\n				batch_objects.push_back({ instanceIndex, camera_index, poi.data });\n", where)
    text = replace(text, "void RenderMeshes(\n	const Visibility& vis,", """static thread_local const ara::ClusterView* shadow_views = nullptr; // while the objects of a shadow pass are drawn

static ara::ClusterView ViewOf(const CameraComponent& camera)
{
	ara::ClusterView view;
	view.eye = camera.Eye;
	view.forward = camera.At;
	view.flat = camera.IsOrtho();
	view.allowed = CLUSTER_LOD_ERROR_THRESHOLD / std::max(1e-6f, std::abs(camera.Projection._22) * 0.5f * camera.height);
	std::copy(std::begin(camera.frustum.planes), std::end(camera.frustum.planes), view.planes);
	return view;
}

// The clusters of the pictures of this frame. They are chosen once for the depth and the colour pass, and later passes find out here what a pixel shows: see seen_clusters in stage.py.
static struct SeenClusters
{
	static constexpr uint32_t room = 1u << 17; // sixteen million triangles
	static constexpr uint32_t size = room * sizeof(ShaderMeshlet) + room / 8;
	GPUBuffer written[GraphicsDevice::GetBufferCount()], read; // read: where the card is fast at it
	std::atomic<uint32_t> count{ 0 };
	uint64_t frame = ~0ull;
	struct View
	{
		uint64_t frame = ~0ull;
		wi::vector<uint32_t> objects, places; // those with clusters, and for every object of the scene where its parts begin
		wi::vector<XMUINT2> parts; // first and count
	};
	wi::unordered_map<const Visibility*, View> views; // only changes between frames

	const View* of(const Visibility& vis) const
	{
		auto it = views.find(&vis);
		return it == views.end() || it->second.frame != device->GetFrameCount() ? nullptr : &it->second;
	}
} seen;

void ChooseClusters(const Visibility& vis)
{
	if (!IsMeshShaderAllowed())
		return;
	if (!seen.read.IsValid())
	{
		GPUBufferDesc desc;
		desc.size = SeenClusters::size;
		desc.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::UNORDERED_ACCESS;
		desc.misc_flags = ResourceMiscFlag::BUFFER_RAW;
		device->CreateBuffer(&desc, nullptr, &seen.read);
		device->SetName(&seen.read, "seen_clusters");
		desc.bind_flags = BindFlag::NONE;
		desc.usage = Usage::UPLOAD;
		for (auto& buffer : seen.written)
		{
			device->CreateBuffer(&desc, nullptr, &buffer);
			std::memset(buffer.mapped_data, 0, desc.size);
		}
	}
	const uint64_t frame = device->GetFrameCount();
	if (seen.frame != frame)
	{
		seen.frame = frame;
		seen.count = 0;
		for (auto it = seen.views.begin(); it != seen.views.end();) it = it->second.frame + 100 < frame ? seen.views.erase(it) : std::next(it);
	}
	SeenClusters::View& view = seen.views[&vis];
	view.frame = frame;
	view.objects.clear();
	view.places.assign(vis.scene->objects.GetCount(), ~0u);
	uint32_t parts = 0;
	for (uint32_t index : vis.visibleObjects)
	{
		const ObjectComponent& object = vis.scene->objects[index];
		if (object.mesh_index >= vis.scene->meshes.GetCount() || !vis.scene->meshes[object.mesh_index].vb_clu.IsValid())
			continue;
		uint32_t first = 0, last = 0;
		vis.scene->meshes[object.mesh_index].GetLODSubsetRange(0, first, last);
		view.objects.push_back(index);
		view.places[index] = parts;
		parts += last;
	}
	view.parts.assign(parts, {});
	const ara::ClusterView from = ViewOf(*vis.camera);
	ShaderMeshlet* list = (ShaderMeshlet*)seen.written[device->GetBufferIndex()].mapped_data;
	wi::jobsystem::context ctx;
	wi::jobsystem::Dispatch(ctx, (uint32_t)view.objects.size(), 8, [&](wi::jobsystem::JobArgs args) {
		const uint32_t index = view.objects[args.jobIndex];
		const ObjectComponent& object = vis.scene->objects[index];
		const MeshComponent& mesh = vis.scene->meshes[object.mesh_index];
		uint32_t first = 0, last = 0;
		mesh.GetLODSubsetRange(0, first, last);
		for (uint32_t part = 0; part < last; ++part)
		{
			const uint32_t look = mesh.subsets[part].materialIndex;
			if (look >= vis.scene->materials.GetCount() || !IsClustered(mesh, vis.scene->materials[look]))
				continue;
			static thread_local std::vector<XMUINT2> chosen;
			chosen.clear();
			ara::choose_clusters(mesh, part, mesh.IsDoubleSided() || vis.scene->materials[look].IsDoubleSided(), vis.scene->matrix_objects[index], from, index, chosen);
			const uint32_t place = seen.count.fetch_add((uint32_t)chosen.size());
			if (place + chosen.size() > SeenClusters::room)
				continue;
			for (size_t i = 0; i < chosen.size(); ++i)
				list[place + i] = { index, mesh.geometryOffset + part, chosen[i].y << 7u, (look & 0xFFFFFF) | (uint(vis.scene->materials[look].shaderType) << 24u) };
			view.parts[view.places[index] + part] = { place, (uint32_t)chosen.size() };
		}
	});
	wi::jobsystem::Wait(ctx);
}

void RenderMeshes(\n	const Visibility& vis,""", where)
    text = replace(text, "	frameCB.cluster_lod_threshold = CLUSTER_LOD_ERROR_THRESHOLD;\n", "	frameCB.cluster_lod_threshold = (float)device->GetDescriptorIndex(&seen.read, SubresourceType::SRV);\n	frameCB.padding_clusterlod0 = (float)ara::smoke_shadows();\n", where)
    text = replace(text, "	PushBarrier(GPUBarrier::Memory(&counterBuffer));\n", """	PushBarrier(GPUBarrier::Memory(&counterBuffer));
	if (seen.read.IsValid() && seen.frame == device->GetFrameCount())
	{
		// What was chosen, and no cluster is marked as visible yet
		const GPUBuffer& written = seen.written[device->GetBufferIndex()];
		device->Barrier(GPUBarrier::Buffer(&seen.read, ResourceState::SHADER_RESOURCE, ResourceState::COPY_DST), cmd);
		if (const uint32_t count = std::min(seen.count.load(), SeenClusters::room))
			device->CopyBuffer(&seen.read, 0, &written, 0, count * sizeof(ShaderMeshlet), cmd);
		constexpr uint32_t marks = SeenClusters::room * sizeof(ShaderMeshlet);
		device->CopyBuffer(&seen.read, marks, &written, marks, SeenClusters::size - marks, cmd);
		device->Barrier(GPUBarrier::Buffer(&seen.read, ResourceState::COPY_DST, ResourceState::SHADER_RESOURCE), cmd);
	}
""", where)
    text = replace(text, "		device->EventBegin(\"UNIFORM\", cmd);\n		device->BindComputeShader(&shaders[binning ? CSTYPE_VISIBILITY_RESOLVE_UNIFORM_BINNING", """		if (seen.read.IsValid())
		{
			device->BindUAV(&seen.read, 8, cmd);
			device->Barrier(GPUBarrier::Buffer(&seen.read, ResourceState::SHADER_RESOURCE_COMPUTE, ResourceState::UNORDERED_ACCESS), cmd);
			PushBarrier(GPUBarrier::Buffer(&seen.read, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE_COMPUTE));
		}
		else device->BindUAV(&unbind, 8, cmd);
		device->EventBegin("UNIFORM", cmd);
		device->BindComputeShader(&shaders[binning ? CSTYPE_VISIBILITY_RESOLVE_UNIFORM_BINNING""", where)
    # The pixel shaders of the depth pass, told that their inputs come from the triangle
    text = replace(text, "wi::jobsystem::context mesh_shader_ctx;\n", "wi::jobsystem::context mesh_shader_ctx;\nstatic Shader cluster_depth[3];\n", where)
    text = replace(text, "		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::MS, shaders[MSTYPE_OBJECT], \"objectMS.cso\"); });\n",
                   """		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::MS, shaders[MSTYPE_OBJECT], "objectMS.cso"); });
		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::PS, cluster_depth[0], "objectPS_prepass.cso", ShaderModel::SM_6_0, { "ARA_PER_PRIMITIVE" }); });
		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::PS, cluster_depth[1], "objectPS_prepass_alphatest.cso", ShaderModel::SM_6_0, { "ARA_PER_PRIMITIVE" }); });
		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::PS, cluster_depth[2], "objectPS_prepass_depthonly_alphatest.cso", ShaderModel::SM_6_0, { "ARA_PER_PRIMITIVE" }); });
""", where)
    for name in ("MSTYPE_SHADOW_ALPHATEST], \"shadowMS_alphatest.cso", "MSTYPE_SHADOW_TRANSPARENT], \"shadowMS_transparent.cso"):
        text = replace(text, "		wi::jobsystem::Execute(mesh_shader_ctx, [](wi::jobsystem::JobArgs args) { LoadShader(ShaderStage::MS, shaders["+name+"\"); });\n", "", where)
    text = replace(text, "			LoadShader(ShaderStage::AS, shaders[ASTYPE_OBJECT], \"objectAS.cso\");\n", "", where)
    text = replace(text, "			desc.as = &shaders[ASTYPE_OBJECT];\n", "", where)
    text = replace(text, "										desc.as = realAS < SHADERTYPE_COUNT ? &shaders[realAS] : nullptr;\n", "", where)
    text = replace(text, "										desc.ms = realMS < SHADERTYPE_COUNT ? &shaders[realMS] : nullptr;\n", "										desc.ms = realMS < SHADERTYPE_COUNT ? &shaders[realMS] : nullptr;\n										wi::jobsystem::Wait(mesh_shader_ctx);\n", where)
    text = replace(text, "									Shader* own = nullptr;\n", "									if (mesh_shader && renderPass == RENDERPASS_PREPASS) desc.ps = &cluster_depth[alphatest ? 1 : 0];\n									if (mesh_shader && renderPass == RENDERPASS_PREPASS_DEPTHONLY && alphatest) desc.ps = &cluster_depth[2];\n									Shader* own = nullptr;\n", where)
    return replace(text, "bool SurfaceKeeps(int id) {", """bool IsClustered(const MeshComponent& mesh, const MaterialComponent& material)
{
	return MESH_SHADER_ALLOWED && mesh.vb_clu.IsValid() && !mesh.so_pos.IsValid() && mesh.GetTessellationFactor() <= 0 && material.GetFilterMask() == FILTER_OPAQUE && material.GetBlendMode() == BLENDMODE_OPAQUE
		&& !material.IsAlphaTestEnabled() && !material.IsUsingWind() && !material.IsCoplanarBlending() && material.customShaderID < 0
		&& !(material.userdata.x > 0 && material.userdata.x <= surface_functions.size() && surface_functions[material.userdata.x - 1].moves);
}
bool SurfaceKeeps(int id) {""", where)


def each_pixel_once(text):
    """The picture goes the way of once.cpp whenever visibility_shading_in_compute is on, which used to choose the renderer's own version of that."""
    where = "wiRenderPath3D.cpp"
    text = replace(text, "namespace wi\n{\n", "#include \"once.hpp\"\n#include \"fluid.hpp\"\nnamespace wi\n{\n", where)
    text = replace(text, "	void RenderPath3D::RenderTransparents(CommandList cmd) const\n	{\n		GraphicsDevice* device = wi::graphics::GetDevice();\n", "	void RenderPath3D::RenderTransparents(CommandList cmd) const\n	{\n		GraphicsDevice* device = wi::graphics::GetDevice();\n		ara::draw_fluids(*this, rtMain, depthBuffer_Main, rtVelocity, cmd);\n		ara::draw_gases(*this, rtMain, depthBuffer_Main, rtVelocity, cmd);\n", where)
    text = replace(text, "		prerender_happened = false;\n\n		GraphicsDevice* device = wi::graphics::GetDevice();\n", "		prerender_happened = false;\n		if (visibility_shading_in_compute) ara::once_of(*this).prepare(*scene, rtMain);\n\n		GraphicsDevice* device = wi::graphics::GetDevice();\n", where)
    text = replace(text, "			desc.bind_flags = BindFlag::DEPTH_STENCIL;\n			device->CreateTexture(&desc, nullptr, &depthBuffer_Main);\n", "			desc.bind_flags = BindFlag::DEPTH_STENCIL | BindFlag::SHADER_RESOURCE;\n			device->CreateTexture(&desc, nullptr, &depthBuffer_Main);\n", where)
    frame = "ara::Once::Frame{ &depthBuffer_Main, visibilityResources.depthbuffer, &rtVelocity, &rtMain, &visibilityResources.texture_normal_roughness, &rtRaytracedDiffuse, getRaytracedDiffuseEnabled() && getRaytracedReflectionEnabled() }"
    at = text.index("				drawscene_flags\n			);\n\n			wi::profiler::EndRange(range);\n			device->EventEnd(cmd);\n\n			device->RenderPassEnd(cmd);\n")
    end = text.index("			device->RenderPassEnd(cmd);\n", at) + len("			device->RenderPassEnd(cmd);\n")
    text = text[:end] + f"			if (visibility_shading_in_compute) ara::once_of(*this).sort({frame}, visibility_main.IsForegroundObjectVisible() ? foreground_depth_range : 0, cmd);\n" + text[end:]
    text = replace(text, "			wi::renderer::Visibility_Prepare(\n", "			if (!visibility_shading_in_compute) wi::renderer::Visibility_Prepare(\n", where)
    a = "			if (\n				getSSREnabled() ||\n				getSSGIEnabled() ||\n				getRaytracedReflectionEnabled() ||\n				getRaytracedDiffuseEnabled() ||\n				wi::renderer::GetScreenSpaceShadowsEnabled() ||\n				wi::renderer::GetRaytracedShadowsEnabled() ||\n				wi::renderer::GetVXGIEnabled()\n				)\n			{\n				// These post effects"
    text = replace(text, a, f"			if (visibility_shading_in_compute) ara::once_of(*this).matter({frame}, cmd);\n			else if" + a[len("			if"):], where)
    text = replace(text, "			if (rtVelocity.IsValid())\n			{\n				wi::renderer::Visibility_Velocity(", "			if (rtVelocity.IsValid() && !visibility_shading_in_compute)\n			{\n				wi::renderer::Visibility_Velocity(", where)
    text = replace(text, "				wi::renderer::Visibility_Shade(\n					visibilityResources,\n					rtMain,\n					cmd\n				);\n", f"				ara::once_of(*this).light({frame}, cmd);\n", where)
    text = replace(text, "namespace ara { bool painting_paths(); bool ui_glass(); }\n", "namespace ara { bool painting_paths(); bool ui_glass(); }\nnamespace wi::renderer { void Postprocess_RTDiffuse(const RTDiffuseResources& res, const wi::scene::Scene& scene, const wi::graphics::Texture& output, wi::graphics::CommandList cmd, float longest, const wi::graphics::Texture* left, const wi::graphics::Texture** half); }\n", where)
    text = replace(text, "					getRaytracedDiffuseRange()\n", f"					getRaytracedDiffuseRange(),\n					ara::once_of(*this).left_ready ? ara::once_of(*this).left : nullptr,\n					visibility_shading_in_compute && ara::once_of(*this).widens({frame}) ? ara::once_of(*this).half : nullptr\n", where)
    return replace(text, """				// In visibility compute shading, the impostors must still be drawn using rasterization:
				wi::renderer::DrawScene(
					visibility_main,
					RENDERPASS_MAIN,
					cmd,
					wi::renderer::DRAWSCENE_IMPOSTOR
				);
""", """				// Far pictures, and what has a material that is not lit once
				if (visibility_main.IsForegroundObjectVisible())
				{
					vp.min_depth = 1 - foreground_depth_range;
					vp.max_depth = 1;
					device->BindViewports(1, &vp, cmd);
					wi::renderer::DrawScene(visibility_main, RENDERPASS_MAIN, cmd, wi::renderer::DRAWSCENE_OPAQUE | wi::renderer::DRAWSCENE_FOREGROUND_ONLY | wi::renderer::DRAWSCENE_MAINCAMERA | 1u << 30);
				}
				vp.min_depth = 0;
				vp.max_depth = 1;
				device->BindViewports(1, &vp, cmd);
				wi::renderer::DrawScene(visibility_main, RENDERPASS_MAIN, cmd, (drawscene_flags & ~wi::renderer::DRAWSCENE_HAIRPARTICLE) | 1u << 30);
""", where)


def rest_of_the_picture(text):
    """With this flag DrawScene leaves out what once.cpp has already lit."""
    where = "wiRenderer.cpp"
    text = replace(text, "namespace wi::renderer\n{\n", "#include \"once.hpp\"\nnamespace wi::renderer\n{\n", where)
    text = replace(text, "			if ((object.GetFilterMask() & filterMask) == 0)\n				continue;\n\n			const float distance = wi::math::Distance(vis.camera->Eye, object.center);\n			if (distance > object.fadeDistance + object.radius)\n				continue;\n\n			renderQueue.add(object.mesh_index, instanceIndex, distance, object.sort_bits);\n", """			if ((object.GetFilterMask() & filterMask) == 0)
				continue;
			if (rest_only && object.mesh_index < vis.scene->meshes.GetCount())
			{
				const MeshComponent& mesh = vis.scene->meshes[object.mesh_index];
				if (std::all_of(mesh.subsets.begin(), mesh.subsets.end(), [&](const MeshComponent::MeshSubset& subset) { return subset.materialIndex >= vis.scene->materials.GetCount() || ara::lit_once(vis.scene->materials[subset.materialIndex]); }))
					continue;
			}

			const float distance = wi::math::Distance(vis.camera->Eye, object.center);
			if (distance > object.fadeDistance + object.radius)
				continue;

			renderQueue.add(object.mesh_index, instanceIndex, distance, object.sort_bits);
""", where)
    text = replace(text, "	const bool maincamera = flags & DRAWSCENE_MAINCAMERA;\n\n	device->EventBegin(\"DrawScene\", cmd);\n", "	const bool maincamera = flags & DRAWSCENE_MAINCAMERA;\n	const bool rest_only = flags & 1u << 30;\n\n	device->EventBegin(\"DrawScene\", cmd);\n", where)
    text = replace(text, "			if (skip_planareflection_objects && material.HasPlanarReflection())\n				continue;\n", "			if (skip_planareflection_objects && material.HasPlanarReflection())\n				continue;\n			if (flags & 1u << 30 && ara::lit_once(material))\n				continue;\n", where)
    text = replace(text, "		desc.format = Format::R11G11B10_FLOAT;\n		device->CreateTexture(&desc, nullptr, &res.texture_normal_roughness);\n", "		desc.format = Format::R16G16B16A16_UNORM; // the renderer's 11 bits show as steps in what mirrors\n		device->CreateTexture(&desc, nullptr, &res.texture_normal_roughness);\n", where)
    return replace(text, "bool SurfaceKeeps(int id) {", "GPUBuffer& SeenClustersBuffer();\nbool SurfaceKeeps(int id) {", where).replace("void ChooseClusters(const Visibility& vis)\n{\n", "GPUBuffer& SeenClustersBuffer() { return seen.read; }\nvoid ChooseClusters(const Visibility& vis)\n{\n", 1)


patches = {"wiJobSystem.cpp": quiet_end, "wiOcean.cpp": true_sea, "wiGPUBVH.cpp": software_rays, "wiEmittedParticle.cpp": coarse_haze, "wiScene_Components.cpp": each(light_ray_mesh, dense_mesh),
           "wiGraphicsDevice_Vulkan.cpp": each(device, lambda text: replace(text, "range.size = sizeof(uint32_t) * PUSH_CONSTANT_COUNT;", "range.size = 128; // 96 are too few for araLens.hlsli, and every card has these", "wiGraphicsDevice_Vulkan.cpp"), lent_scratch, clear_in_turn, spoken_checks, clear_some, dense_card, depth_read_directly, one_queue, without_rays, watched, costs),
           "wiRenderPath3D.cpp": each(lambda text: fine_colour(text).replace("wi::renderer::wi::", "wi::"), dry_eyes, camera_images, gather_picture, solid_bounce, surroundings, kept_light, steady_paths, dense_views, roofs_first, each_pixel_once, picture_count),
           "wiRenderer.cpp": each(fine_colour, cleared_for_nothing, shade_in_order, cloud_noises, random_grid, on_demand_pipelines, light_rays, lasting_shelter, bright_histogram, far_pictures, figures, sky_probe, sky_pace, steady_rays, little_by_little, probes_in_turn, gather, mirrors, large, far_lights, triangle_groups, own_pass_order, clear_air, seats, shown, wide_panels, lamp_bodies, lasting_maps, coloured_maps, thin_things, dense_models, rest_of_the_picture, own_shadow_maps),
           "wiScene.cpp": each(no_rain_particles, no_ghosts, light_ray_scene, trees_in_turn, figure_levels, bent_levels, far_picture_store, sky_probe_store, probe_shells, dense_scene)}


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
