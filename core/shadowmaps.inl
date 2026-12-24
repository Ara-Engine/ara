// Draws the shadow maps, in place of the renderer's own DrawShadowmaps: see own_shadow_maps in renderer.py.
//
// Maps last. Each map of the sun and each side of a lamp has two layers. What stands still stays in the map, and is drawn anew only when the light turns, when something else stands there, or now
// and then to be safe. Where leaves and grass sway in the wind the maps take turns, every second picture close by and less often further away. What moves is drawn over it for every picture, less
// often in the light of far lamps, and wiped off again with a copy of the still layer: only where it was, and only maps that something moves in need the copy. Before, all of it was drawn for every
// picture: a quarter of the time in most games, and one visitor in a hall kept all its lamps busy. ARA_STILL=0 in the environment draws everything for every picture, to compare.
//
// Glass, water and smoke go into a second atlas that holds the colour of the light behind them. Each light says whether there is any, see ara::ShadowMap::glass, and nobody looks there otherwise.
enum : uint8_t { STANDS = 1, SWAYS = 2, MOVES = 3 }; // SWAYS: with the wind
struct Rest { wi::ecs::Entity id; uint64_t moved; };
static wi::vector<Rest> rests; // of each object
struct MapTask // a map of the sun or a side of a lamp that is drawn now
{
	uint32_t light = 0, side = 0;
	bool sun = false;
	uint32_t shift = 0; // of a sun: where its bits are in sun_holds
	bool builds = false, direct = false; // draws the still layer anew, or everything at once because no layer would last
	bool tints = false; // draws the colours too
	bool saves = false; // the still layer has to be copied before something is drawn over it
	uint16_t over[ara::TILES] = {}, wiped[ara::TILES] = {}; // where something moves over it now, and where the still layer has to be put back
	SHCAM look;
	ara::ShadowMap* map = nullptr;
};
static wi::vector<MapTask> map_tasks;
static constexpr uint32_t SUN_MAPS = 5; // for each sun, see ara_light_set
static wi::vector<uint16_t> sun_holds; // of each object: which maps of the first two suns it is in, SUN_MAPS bits each

// Marks the squares that a box covers in a map
static void cover(const SHCAM& look, const AABB& box, int size, uint16_t* rows)
{
	const XMMATRIX turn = look.view_projection;
	float left = 1, right = -1, top = -1, bottom = 1;
	for (int i = 0; i < 8; ++i)
	{
		XMFLOAT4 at;
		XMStoreFloat4(&at, XMVector4Transform(XMVectorSet(i & 1 ? box._max.x : box._min.x, i & 2 ? box._max.y : box._min.y, i & 4 ? box._max.z : box._min.z, 1), turn));
		if (at.w < 0.01f) // beside or behind the lamp
		{
			std::fill(rows, rows + ara::TILES, uint16_t(0xFFFF));
			return;
		}
		left = std::min(left, at.x / at.w); right = std::max(right, at.x / at.w);
		bottom = std::min(bottom, at.y / at.w); top = std::max(top, at.y / at.w);
	}
	const float edge = 3.0f / size;
	auto square = [](float share) { return std::clamp(int(std::floor(share * ara::TILES)), 0, ara::TILES - 1); };
	const int first = square(left * 0.5f + 0.5f - edge), last = square(right * 0.5f + 0.5f + edge);
	for (int y = square(0.5f - top * 0.5f - edge); y <= square(0.5f - bottom * 0.5f + edge); ++y)
		rows[y] |= uint16_t((2u << last) - (1u << first));
}
// The same squares as few rectangles, in the map at x, y
static void rectangles(const uint16_t* rows, int x0, int y0, int size, wi::vector<wi::graphics::Rect>& out)
{
	for (int y = 0, end; y < ara::TILES; y = end)
	{
		for (end = y + 1; end < ara::TILES && rows[end] == rows[y];) ++end;
		for (int x = 0, stop; x < ara::TILES; x = stop)
		{
			const uint32_t on = rows[y] >> x & 1;
			for (stop = x + 1; stop < ara::TILES && (rows[y] >> stop & 1u) == on;) ++stop;
			if (on)
				out.push_back({ x0 + x * size / ara::TILES, y0 + y * size / ara::TILES, x0 + stop * size / ara::TILES, y0 + end * size / ara::TILES });
		}
	}
}

void DrawShadowmaps(const Visibility& vis, CommandList cmd)
{
	if (IsWireRender() || !IsShadowsEnabled() || !shadowMapAtlas.IsValid() || (vis.visibleLights.empty() && vis.scene->weather.rain_amount <= 0))
		return;

	ScopedCPUProfiling("Shadowmap Rendering");
	ScopedGPUProfiling("Shadowmap Rendering", cmd);
	device->EventBegin("DrawShadowmaps", cmd);
	BindCommonResources(cmd);

	const Scene& scene = *vis.scene;
	const uint64_t frame = device->GetFrameCount();
	const size_t count = scene.aabb_objects.size();
	const bool shadow_lod_override = IsShadowLODOverrideEnabled();
	const XMVECTOR EYE = vis.camera->GetEye();
	BoundingFrustum cam_frustum;
	BoundingFrustum::CreateFromMatrix(cam_frustum, vis.camera->GetProjection());
	std::swap(cam_frustum.Near, cam_frustum.Far);
	cam_frustum.Transform(cam_frustum, vis.camera->GetInvView());
	XMStoreFloat4(&cam_frustum.Orientation, XMQuaternionNormalize(XMLoadFloat4(&cam_frustum.Orientation)));

	// ---- What stands, what sways and what moves

	static wi::unordered_map<wi::ecs::Entity, uint64_t> asked; // the parts of a figure share its bones
	asked.clear();
	if (ara::shapes.size() > 2 * scene.objects.GetCount() + 64)
		ara::shapes.clear();
	auto figure = [&](wi::ecs::Entity id, const MeshComponent& mesh) -> uint64_t {
		const wi::ecs::Entity key = mesh.IsSkinned() && !scene.softbodies.Contains(id) ? mesh.armatureID : id;
		auto it = asked.find(key);
		return it != asked.end() ? it->second : (asked[key] = ara::shape(scene, id, mesh));
	};
	// With the wind, or in a way that only a game's own surface knows. The engine's own surfaces only move what has weights for the wind, see make_mesh
	auto sways = [&](const MeshComponent& mesh) {
		return std::any_of(mesh.subsets.begin(), mesh.subsets.end(), [&](const MeshComponent::MeshSubset& subset) {
			if (subset.indexCount == 0 || subset.materialIndex >= scene.materials.GetCount())
				return false;
			const MaterialComponent& material = scene.materials[subset.materialIndex];
			const SurfaceFunction* surface = material.userdata.x > 0 && material.userdata.x <= surface_functions.size() ? &surface_functions[material.userdata.x - 1] : nullptr;
			return material.IsUsingWind() || (surface != nullptr && surface->moves && (subset.flags & 1u << 30 || surface->file.compare(0, 9, "surfaces/") != 0));
		});
	};
	auto casts = [&](size_t i) {
		const ObjectComponent& object = scene.objects[i];
		return (scene.aabb_objects[i].layerMask & vis.layerMask) && object.IsRenderable() && object.IsCastingShadow() && object.mesh_index < scene.meshes.GetCount();
	};
	auto smokes = [&](uint32_t emitter, AABB& box) {
		const wi::ecs::Entity id = scene.emitters.GetEntity(emitter);
		const MaterialComponent* material = scene.materials.GetComponent(id);
		return material != nullptr && material->IsCastingShadow() && !scene.emitters[emitter].IsInactive() && ara::plume_box(id, box);
	};
	static wi::vector<uint8_t> kinds; // of each object that some light has asked about
	kinds.assign(count, 0);
	if (rests.size() < count)
		rests.resize(count, { wi::ecs::INVALID_ENTITY, 0 });
	auto kind = [&](size_t i) -> uint8_t {
		if (kinds[i] != 0)
			return kinds[i];
		const wi::ecs::Entity id = scene.objects.GetEntity(i);
		const ObjectComponent& object = scene.objects[i];
		const MeshComponent& mesh = scene.meshes[object.mesh_index];
		Rest& rest = rests[i];
		if (rest.id != id)
			rest = { id, frame }; // what is new may be a shot or a splinter
		if (std::memcmp(&scene.matrix_objects[i], &scene.matrix_objects_prev[i], sizeof(XMFLOAT4X4)) != 0 || (mesh.streamoutBuffer.IsValid() && figure(object.meshID, mesh) == 0))
			rest.moved = frame;
		// All that has come to rest joins the still layer in the same picture, not one by one
		return kinds[i] = frame - frame % 16 < rest.moved + 30 ? MOVES : sways(mesh) ? SWAYS : STANDS;
	};

	auto name = [&](size_t i) { return ara::mix(scene.objects.GetEntity(i), (uint64_t)scene.meshes[scene.objects[i].mesh_index].generalBuffer.internal_state.get()); };
	auto too_far = [&](size_t i, float further = 0) {
		const ObjectComponent& object = scene.objects[i];
		return wi::math::DistanceSquared(EYE, object.center) > sqr(object.draw_distance + object.radius + further); // not fadeDistance: far trees go on as pictures
	};

	// ---- What each map needs

	map_tasks.clear();
	// aim: another number whenever the light has turned. things: the sum of the names of all that stands there. due: it is this map's turn. least: the layer lasts this many pictures even if something changes
	auto decide = [&](MapTask& task, uint64_t aim, uint64_t things, bool due, uint64_t least) {
		ara::MapLayer& layer = task.map->layers[task.side];
		static const bool never = std::getenv("ARA_STILL") != nullptr && *std::getenv("ARA_STILL") == '0'; // draws everything for every picture, to compare
		const bool turned = never || layer.aim != aim, restless = never || layer.changed + 3 > frame;
		if (turned || layer.things != things)
			layer.changed = frame;
		layer.aim = aim;
		layer.things = things;
		layer.visited = frame;
		const bool lasts = layer.lasts && !turned && !due && (layer.changed <= layer.drawn || frame - layer.drawn < least);
		task.direct = !lasts && restless && (turned || least == 1);
		task.builds = !lasts && !task.direct;
		if (lasts)
			std::copy(std::begin(layer.over), std::end(layer.over), task.wiped);
		else
			layer.saved = false;
		if (task.builds)
			layer.drawn = frame;
		layer.lasts = !task.direct;
		std::copy(std::begin(task.over), std::end(task.over), layer.over);
		task.saves = !task.direct && !layer.saved && std::any_of(std::begin(task.over), std::end(task.over), [](uint16_t row) { return row != 0; });
		layer.saved |= task.saves;
	};

	for (auto it = sun_maps.begin(); it != sun_maps.end();)
		it = it->second.seen + 300 < frame ? sun_maps.erase(it) : std::next(it);
	sun_holds.assign(count, 0);
	uint32_t suns = 0;
	XMMATRIX sun_views[2][SUN_MAPS];
	for (uint32_t lightIndex : vis.visibleLights)
	{
		const LightComponent& light = scene.lights[lightIndex];
		const bool sun = light.GetType() == LightComponent::DIRECTIONAL, around = light.GetType() == LightComponent::POINT;
		auto it = ara::shadow_maps.find(uint64_t(scene.lights.GetEntity(lightIndex)) * 8 + ara::viewer);
		if (light.IsInactive() || !light.IsCastingShadow() || light.IsStatic() || it == ara::shadow_maps.end() || ((around ? max_shadow_resolution_cube : max_shadow_resolution_2D) == 0 && light.forced_shadow_resolution < 0))
			continue;
		ara::ShadowMap& map = it->second;
		const wi::rectpacker::Rect& place = vis.visibleLightShadowRects[lightIndex];
		SHCAM looks[6];
		uint32_t sides = 0;
		if (sun)
		{
			const uint32_t steps = std::min(uint32_t(light.cascade_distances.size()), SUN_MAPS);
			if (steps == 0 || suns == 2)
				continue;
			CreateDirLightShadowCams(light, *vis.camera, looks, steps, place);
			sides = (1u << steps) - 1;
			for (uint32_t side = 0; side < steps; ++side)
				sun_views[suns][side] = looks[side].view_projection;
			++suns;
		}
		else
		{
			if (around)
				CreateCubemapCameras(light.position, ara::lamp_body(light), std::max(1.0f, light.GetRange()), looks, arraysize(looks));
			else
				CreateSpotLightShadowCam(light, looks[0]);
			for (uint32_t side = 0; side < (around ? 6u : 1u); ++side)
				if (cam_frustum.Intersects(looks[side].boundingfrustum))
					sides |= 1u << side;
			// Less than a quarter of a dot does not show
			const float own[] = { light.position.x, light.position.y, light.position.z, light.rotation.x, light.rotation.y, light.rotation.z, light.rotation.w, light.GetRange(), light.outerConeAngle, ara::lamp_body(light) };
			const uint64_t sight = ara::mix(ara::atlas_number, uint64_t(map.place.x) << 40 | uint64_t(map.place.y) << 20 | uint64_t(map.place.h) << 4 | uint64_t(light.GetType()));
			bool same = map.sight == sight;
			for (int i = 0; i < 10; ++i)
				same &= std::abs(map.own[i] - own[i]) <= (i < 3 ? 0.002f : i < 7 ? std::min(light.outerConeAngle, 0.8f) * 0.25f / std::max(1, map.place.h) : 0);
			if (!same)
			{
				std::memcpy(map.own, own, sizeof(own));
				map.sight = sight;
				map.aim = frame;
			}
		}
		const float away = sun ? 0 : wi::math::Distance(vis.camera->Eye, light.position);
		const uint64_t pace = std::min(4, 1 + int(away / 18)); // what moves in the light of a far lamp may lag
		if (!sun)
			for (uint32_t side = 0; side < 6; ++side)
				if (map.layers[side].aim == map.aim && map.layers[side].visited + pace > frame)
					sides &= ~(1u << side);
		if (sides == 0)
			continue;

		MapTask fresh;
		fresh.light = lightIndex;
		fresh.sun = sun;
		fresh.shift = sun ? (suns - 1) * SUN_MAPS : 0;
		fresh.map = &map;
		MapTask tasks[6];
		uint64_t things[6] = {};
		uint32_t windy = 0; // the sides that something sways in
		std::fill(std::begin(tasks), std::end(tasks), fresh);
		const Sphere reach = light.GetSphere();
		for (size_t i = 0; i < count; ++i)
		{
			const AABB& box = scene.aabb_objects[i];
			if ((!sun && !reach.intersects(box)) || !casts(i))
				continue;
			uint32_t in = 0;
			for (uint32_t left = sides; left != 0; left &= left - 1)
			{
				const uint32_t side = firstbitlow(left);
				if ((!sun || side < countbits(sides) - scene.objects[i].cascadeMask) && looks[side].frustum.CheckBoxFast(box))
					in |= 1u << side;
			}
			if (in == 0)
				continue;
			if (sun)
				sun_holds[i] |= uint16_t(in << (suns - 1) * SUN_MAPS);
			const uint8_t what = kind(i);
			if (what == MOVES && too_far(i))
				continue;
			if (what == SWAYS)
				windy |= in;
			const uint64_t called = what == MOVES ? 0 : name(i);
			for (; in != 0; in &= in - 1)
				if (what == MOVES)
					cover(looks[firstbitlow(in)], box, place.w, tasks[firstbitlow(in)].over);
				else
					things[firstbitlow(in)] += called;
		}
		if (away < 25)
			for (uint32_t i : vis.visibleHairs)
				for (uint32_t left = sun ? sides & 7 : sides; left != 0; left &= left - 1)
					if (looks[firstbitlow(left)].frustum.CheckBoxFast(scene.hairs[i].aabb))
						windy |= left & -int(left);
		bool drifts = sun || (scene.ocean.IsValid() && light.position.y - light.GetRange() < scene.weather.oceanParameters.waterHeight + 1);
		AABB box;
		for (uint32_t i : vis.visibleEmitters)
			drifts = drifts || (smokes(i, box) && reach.intersects(box));

		for (uint32_t left = sides; left != 0; left &= left - 1)
		{
			const uint32_t side = firstbitlow(left), swaying = windy >> side & 1;
			MapTask& task = tasks[side];
			task.side = side;
			task.look = looks[side];
			if (sun)
			{
				// Maps with leaves and grass take turns. In two pictures these move less than a dot of the nearest map
				static constexpr uint64_t paces[SUN_MAPS] = { 2, 2, 4, 4, 8 }, turns[SUN_MAPS] = { 0, 1, 0, 2, 1 }, least[SUN_MAPS] = { 1, 1, 2, 2, 4 };
				decide(task, sun_maps[sun_map_key(light, side)].looked, things[side], swaying ? frame % paces[side] == turns[side] : frame - map.layers[side].drawn >= 120 + side * 11, least[side]);
			}
			else
				decide(task, map.aim, things[side], swaying && pace == 1 ? (frame + lightIndex + side) % 2 == 0 : frame - map.layers[side].drawn >= (swaying ? pace : 120 + (lightIndex * 7 + side) % 60), 1);
			const bool touched = task.builds || task.direct || std::any_of(std::begin(task.over), std::end(task.over), [](uint16_t row) { return row != 0; }) || std::any_of(std::begin(task.wiped), std::end(task.wiped), [](uint16_t row) { return row != 0; });
			task.tints = touched || drifts || map.drifts;
			if (task.tints)
				map_tasks.push_back(task);
		}
		map.drifts = drifts;
		map.sun = sun;
	}

	// ---- Views: maps, or sides of maps, that are drawn together

	CameraCB cb = camera_cb_null;
	constexpr uint32_t max_camera_count = arraysize(CameraCB::cameras);
	const uint32_t max_viewport_count = std::min(device->GetMaxViewportCount(), max_camera_count);
	Viewport viewports[max_camera_count];
	wi::graphics::Rect scissors[max_camera_count];
	SHCAM shcams[max_camera_count];
	uint32_t view_sides[max_camera_count] = {}, view_shifts[max_camera_count] = {};
	uint32_t view_count = 0;
	uint32_t standers = 0, movers = 0; // the views that get what stands or sways, and what moves
	uint32_t wiped = 0, tinted = 0, pictured = 0, grown = 0; // the views that are cleared first, that get what colours light, flat pictures of far trees, and grass
	struct Group // of one light
	{
		uint32_t light = 0, views = 0;
		Sphere reach;
		bool sun = false;
		uint32_t shift = 0;
		ara::ShadowMap* map = nullptr;
	};
	Group groups[max_camera_count];
	uint32_t group_count = 0;

	float ahead = 0; // so far beyond their draw distance objects are drawn too, for layers that last while the viewer comes nearer
	auto flush_shadows = [&] {
		if (view_count == 0)
			return;
		device->EventBegin("Shadowmap batch", cmd);
		renderQueue.init();
		renderQueue_transparent.init();
		uint32_t coloured = 0; // the views that have glass, water or smoke in them
		for (size_t i = 0; i < count; ++i)
		{
			if (!casts(i))
				continue;
			if (too_far(i, ahead))
				continue;
			const ObjectComponent& object = scene.objects[i];
			const AABB& aabb = scene.aabb_objects[i];
			uint32_t in = 0;
			for (uint32_t group = 0; group < group_count; ++group)
			{
				const Group& g = groups[group];
				if (g.sun ? sun_holds[i] == 0 : !g.reach.intersects(aabb))
					continue;
				for (uint32_t views = g.views; views != 0; views &= views - 1)
				{
					const uint32_t view = firstbitlow(views);
					if (g.sun ? sun_holds[i] >> (g.shift + view_sides[view]) & 1 : shcams[view].frustum.CheckBoxFast(aabb))
						in |= 1u << view;
				}
			}
			if (pictured != 0 && wi::math::DistanceSquared(EYE, object.center) > sqr(object.fadeDistance + object.radius))
				in &= ~pictured;
			const uint32_t filterMask = object.GetFilterMask();
			const uint32_t solid = filterMask & FILTER_OPAQUE ? in & (kind(i) == MOVES ? movers : standers) : 0;
			const uint32_t tint = filterMask & (FILTER_TRANSPARENT | FILTER_WATER) && in & tinted && ara::throws_colour(scene, scene.meshes[object.mesh_index]) ? in & tinted : 0;
			const uint32_t shown = solid | tint;
			if (shown == 0)
				continue;
			// No finer than the map can hold, and no finer than the picture shows it. In all maps of the sun the same, whether they are drawn together or not
			uint8_t shadow_lod = 0xFF;
			if (shadow_lod_override)
			{
				const MeshComponent& mesh = scene.meshes[object.mesh_index];
				if (!mesh.streamoutBuffer.IsValid() && mesh.GetLODCount() > 1)
					for (uint32_t views = solid | tint, view; views != 0; views &= views - 1)
					{
						view = firstbitlow(views);
						const uint32_t held = cb.cameras[view].IsOrtho() ? sun_holds[i] >> view_shifts[view] & ((1u << SUN_MAPS) - 1) : 0;
						shadow_lod = std::min(shadow_lod, (uint8_t)scene.ComputeObjectLODForView(object, aabb, mesh, held != 0 ? sun_views[view_shifts[view] / SUN_MAPS][firstbitlow(held)] : shcams[view].view_projection));
					}
				shadow_lod = shadow_lod == 0xFF ? (uint8_t)object.lod : std::max(shadow_lod, (uint8_t)object.lod);
			}
			RenderBatch batch;
			if (solid != 0)
			{
				batch.Create(object.mesh_index, uint32_t(i), 0, object.sort_bits, uint16_t(solid), shadow_lod);
				renderQueue.add(batch);
			}
			if (tint != 0)
			{
				batch.Create(object.mesh_index, uint32_t(i), 0, object.sort_bits, uint16_t(tint), shadow_lod);
				renderQueue_transparent.add(batch);
				coloured |= tint;
			}
		}

		// Smoke and the sea are only drawn into the two nearest maps of the sun
		uint32_t near_views = 0, sea = 0;
		for (uint32_t views = tinted; views != 0; views &= views - 1)
			if (!cb.cameras[firstbitlow(views)].IsOrtho() || view_sides[firstbitlow(views)] < 2)
				near_views |= views & -int(views);
		static wi::vector<uint32_t> smoky; // the views of each emitter
		smoky.assign(vis.visibleEmitters.size(), 0);
		AABB box;
		for (size_t i = 0; i < smoky.size(); ++i)
			if (near_views != 0 && smokes(vis.visibleEmitters[i], box))
			{
				for (uint32_t views = near_views; views != 0; views &= views - 1)
					if (shcams[firstbitlow(views)].frustum.CheckBoxFast(box))
						smoky[i] |= views & -int(views);
				coloured |= smoky[i];
			}
		if (scene.ocean.IsValid())
			for (uint32_t views = near_views; views != 0; views &= views - 1)
				if (shcams[firstbitlow(views)].frustum.CheckBoxFast(scene.ocean.GetAABB(cb.cameras[firstbitlow(views)].position)))
					sea |= views & -int(views);
		coloured |= sea;
		uint32_t faded = 0;
		for (uint32_t group = 0; group < group_count; ++group)
		{
			for (uint32_t views = groups[group].views & tinted; views != 0; views &= views - 1)
			{
				const uint32_t view = firstbitlow(views), bit = 1u << view_sides[view];
				uint32_t& glass = groups[group].map->glass;
				// The picture drawn now still looks up what the last one had
				if (glass & bit || coloured >> view & 1)
					faded |= 1u << view;
				glass = coloured >> view & 1 ? glass | bit : glass & ~bit;
			}
		}
		ara::clear_parts(cmd, scissors, view_count, wiped, faded);

		device->BindDynamicConstantBuffer(cb, CBSLOT_RENDERER_CAMERA, cmd);
		device->BindViewports(view_count, viewports, cmd);
		device->BindScissorRects(view_count, scissors, cmd);

		if (!renderQueue.empty() || !renderQueue_transparent.empty())
		{
			renderQueue.sort_opaque();
			renderQueue_transparent.sort_transparent();
			ara::ClusterView views[arraysize(cb.cameras)];
			for (uint32_t i = 0; i < view_count; ++i)
			{
				const ShaderCamera& camera = cb.cameras[i];
				const XMFLOAT4X4& m = camera.view_projection;
				views[i].eye = camera.position;
				views[i].forward = camera.forward;
				views[i].flat = m._14 == 0 && m._24 == 0 && m._34 == 0;
				views[i].allowed = 2 * CLUSTER_LOD_ERROR_THRESHOLD / std::max(1e-6f, std::sqrt(m._12 * m._12 + m._22 * m._22 + m._32 * m._32) * 0.5f * camera.internal_resolution.y); // two texels: the edge of a shadow is softer than that
				std::copy(std::begin(camera.frustum.planes), std::end(camera.frustum.planes), views[i].planes);
			}
			shadow_views = views;
			RenderMeshes(vis, renderQueue, RENDERPASS_SHADOW, FILTER_OPAQUE, cmd, 0, view_count);
			shadow_views = nullptr;
			RenderMeshes(vis, renderQueue_transparent, RENDERPASS_SHADOW, FILTER_TRANSPARENT | FILTER_WATER, cmd, 0, view_count);
		}
		if (pictured != 0)
			RenderImpostors(vis, RENDERPASS_SHADOW, cmd, pictured);
		for (uint32_t i : vis.visibleHairs)
		{
			const HairParticleSystem& hair = scene.hairs[i];
			const MaterialComponent* material = scene.materials.GetComponent(scene.hairs.GetEntity(i));
			uint32_t in = 0;
			for (uint32_t views = grown; views != 0; views &= views - 1)
				if (const uint32_t view = firstbitlow(views); shcams[view].frustum.CheckBoxFast(hair.aabb))
					in |= 1u << view;
			if (material != nullptr && in != 0)
				hair.Draw(*material, RENDERPASS_SHADOW, cmd, uint16_t(in));
		}
		for (size_t i = 0; i < smoky.size(); ++i)
			if (smoky[i] != 0)
				scene.emitters[vis.visibleEmitters[i]].DrawForShadowmap(*scene.materials.GetComponent(scene.emitters.GetEntity(vis.visibleEmitters[i])), cmd, uint16_t(smoky[i]));
		if (sea != 0)
			scene.ocean.RenderForShadowmap(cmd, uint16_t(sea));

		view_count = group_count = 0;
		wiped = tinted = pictured = grown = standers = movers = 0;
		device->EventEnd(cmd);
	};
	// still: what stands or sways is drawn into it. moving: what moves
	auto add_view = [&](const MapTask& task, bool still, bool moving, bool wipe, bool tint) {
		if (view_count == max_viewport_count)
			flush_shadows();
		const LightComponent& light = scene.lights[task.light];
		if (group_count == 0 || groups[group_count - 1].light != task.light)
			groups[group_count++] = { task.light, 0, light.GetSphere(), task.sun, task.shift, task.map };
		const uint32_t view = view_count++, bit = 1u << view;
		groups[group_count - 1].views |= bit;
		view_sides[view] = task.side;
		view_shifts[view] = task.shift;
		if (still)
			standers |= bit;
		if (moving)
			movers |= bit;
		if (wipe)
			wiped |= bit;
		if (tint)
			tinted |= bit;
		if (task.sun && still && (task.side > 0 || light.cascade_distances.size() == 1))
			pictured |= bit;
		if (still && (!task.sun || task.side < 2))
			grown |= bit;
		shcams[view] = task.look;
		const wi::rectpacker::Rect& place = vis.visibleLightShadowRects[task.light];
		Viewport& vp = viewports[view];
		vp = {};
		vp.top_left_x = float(place.x + task.side * place.w);
		vp.top_left_y = float(place.y);
		vp.width = float(place.w);
		vp.height = float(place.h);
		scissors[view].from_viewport(vp);
		ShaderCamera& camera = cb.cameras[view];
		camera = camera_cb_null.cameras[0];
		camera.position = vis.camera->Eye;
		camera.internal_resolution = uint2(place.w, place.h);
		camera.internal_resolution_rcp = float2(1.0f / place.w, 1.0f / place.h);
		XMStoreFloat4x4(&camera.view, task.look.view);
		XMStoreFloat4x4(&camera.view_projection, task.look.view_projection);
		XMStoreFloat4x4(&camera.inverse_view_projection, XMMatrixInverse(nullptr, task.look.view_projection));
		for (int i = 0; i < arraysize(camera.frustum.planes); ++i)
			camera.frustum.planes[i] = task.look.frustum.planes[i];
		if (task.sun)
		{
			camera.options = SHADERCAMERA_OPTION_ORTHO;
			camera.forward = XMFLOAT3(-light.direction.x, -light.direction.y, -light.direction.z);
		}
	};

	RenderPassImage rp[] = {
		RenderPassImage::DepthStencil(&shadowMapAtlas, RenderPassImage::LoadOp::LOAD, RenderPassImage::StoreOp::STORE, ResourceState::SHADER_RESOURCE, ResourceState::DEPTHSTENCIL, ResourceState::SHADER_RESOURCE),
		RenderPassImage::RenderTarget(&shadowMapAtlas_Transparent, RenderPassImage::LoadOp::LOAD, RenderPassImage::StoreOp::STORE, ResourceState::SHADER_RESOURCE, ResourceState::SHADER_RESOURCE),
	};
	auto begin_pass = [&] {
		for (auto& image : rp)
			image.loadop = ara::atlas_empty ? RenderPassImage::LoadOp::CLEAR : RenderPassImage::LoadOp::LOAD;
		ara::atlas_empty = false;
		device->RenderPassBegin(rp, arraysize(rp), cmd);
	};

	// ---- What stands still

	if (std::any_of(map_tasks.begin(), map_tasks.end(), [](const MapTask& task) { return task.builds; }))
	{
		device->EventBegin("Still shadows", cmd);
		begin_pass();
		ahead = 8;
		for (const MapTask& task : map_tasks)
			if (task.builds)
				add_view(task, true, false, true, false);
		flush_shadows();
		ahead = 0;
		device->RenderPassEnd(cmd);
		device->EventEnd(cmd);
	}
	static wi::vector<wi::graphics::Rect> parts;
	auto copy = [&](bool back) { // the still layers that something is drawn over for the first time, or back where something was drawn over one
		static constexpr uint16_t all[ara::TILES] = { 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF, 0xFFFF };
		parts.clear();
		for (const MapTask& task : map_tasks)
			if (const wi::rectpacker::Rect& place = vis.visibleLightShadowRects[task.light]; back || task.saves)
				rectangles(back ? task.wiped : all, place.x + int(task.side) * place.w, place.y, place.w, parts);
		if (parts.empty())
			return;
		const Texture &from = back ? shadowMapAtlas_Still : shadowMapAtlas, &to = back ? shadowMapAtlas : shadowMapAtlas_Still;
		device->EventBegin(back ? "Wipe moving shadows" : "Keep still shadows", cmd);
		const GPUBarrier before[] = { GPUBarrier::Image(&from, ResourceState::SHADER_RESOURCE, ResourceState::COPY_SRC), GPUBarrier::Image(&to, ResourceState::SHADER_RESOURCE, ResourceState::COPY_DST) };
		const GPUBarrier after[] = { GPUBarrier::Image(&from, ResourceState::COPY_SRC, ResourceState::SHADER_RESOURCE), GPUBarrier::Image(&to, ResourceState::COPY_DST, ResourceState::SHADER_RESOURCE) };
		device->Barrier(before, arraysize(before), cmd);
		ara::copy_depth(cmd, from, to, parts.data(), uint32_t(parts.size()));
		device->Barrier(after, arraysize(after), cmd);
		device->EventEnd(cmd);
	};
	copy(false);
	copy(true);

	// ---- What moves

	begin_pass();
	for (const MapTask& task : map_tasks)
		add_view(task, task.direct, true, task.direct, true);
	flush_shadows();

	// ---- The shelter from rain

	if (scene.weather.rain_amount > 0)
	{
		const auto& place = vis.rain_blocker_shadow_rect;
		SHCAM shcam;
		CreateDirLightShadowCams(scene.rain_blocker_dummy_light, *vis.camera, &shcam, 1, place);
		const wi::graphics::Rect part = { place.x, place.y, place.x + place.w, place.y + place.h };
		ara::clear_parts(cmd, &part, 1, 1, 0);
		renderQueue.init();
		for (size_t i = 0; i < count; ++i)
			if (scene.aabb_objects[i].layerMask & vis.layerMask && scene.objects[i].IsRenderable() && shcam.frustum.CheckBoxFast(scene.aabb_objects[i]) && ara::stands_still(scene.objects.GetEntity(i), scene.matrix_objects[i], frame))
				renderQueue.add(scene.objects[i].mesh_index, uint32_t(i), 0, scene.objects[i].sort_bits);
		if (!renderQueue.empty())
		{
			if (ara::still.size() > 2 * scene.objects.GetCount() + 64)
				ara::still.clear();
			device->EventBegin("Rain Blocker", cmd);
			XMStoreFloat4x4(&cb.cameras[0].view_projection, shcam.view_projection);
			for (int i = 0; i < arraysize(cb.cameras[0].frustum.planes); ++i)
				cb.cameras[0].frustum.planes[i] = shcam.frustum.planes[i];
			Viewport vp;
			vp.top_left_x = float(place.x);
			vp.top_left_y = float(place.y);
			vp.width = float(place.w);
			vp.height = float(place.h);
			device->BindDynamicConstantBuffer(cb, CBSLOT_RENDERER_CAMERA, cmd);
			device->BindViewports(1, &vp, cmd);
			device->BindScissorRects(1, &part, cmd);
			renderQueue.sort_opaque();
			RenderMeshes(vis, renderQueue, RENDERPASS_RAINBLOCKER, FILTER_OBJECT_ALL, cmd);
			device->EventEnd(cmd);
		}
	}

	device->RenderPassEnd(cmd);
	device->EventEnd(cmd);
}
