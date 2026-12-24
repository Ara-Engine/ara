	// The triangles through which compute shaders send their rays on cards that cannot trace rays themselves. Two trees in the same buffers: one of what moves, made anew for every
	// picture, and behind it one of what stands still, made again when some of that has changed. Both hold light versions of what is near.
	// A tree of pairs is built from the triangles in the order of a space filling curve, as the renderer does it, and then becomes one with four boxes in each knot: see araTreeCS.hlsl.
	static void make(GPUBuffer& buffer, uint32_t stride, uint64_t size, ResourceMiscFlag kind, const char* name)
	{
		GPUBufferDesc desc;
		desc.bind_flags = BindFlag::SHADER_RESOURCE | BindFlag::UNORDERED_ACCESS;
		desc.stride = stride;
		desc.size = stride * size;
		desc.misc_flags = kind;
		GetDevice()->CreateBuffer(&desc, nullptr, &buffer);
		GetDevice()->SetName(&buffer, name);
	}
	struct Part { uint32_t object, subset, triangles; };
	struct Tree
	{
		uint32_t base = 0;     // its place in the shared buffers
		uint32_t capacity = 0; // of the buffers below, which only the making of it needs
		GPUBuffer count, order, curve, parents, done, pairs;
		wi::vector<Part> parts;
		uint32_t triangles = 0;
		uint64_t shape = 0;    // what it was made of
		bool stale = true;

		void Fit()
		{
			if (capacity > 0 && triangles <= capacity) return;
			capacity = std::max(1024u, triangles + triangles / 4);
			stale = true;
			make(order, sizeof(uint), capacity, ResourceMiscFlag::BUFFER_STRUCTURED, "Tree::order");
			make(curve, sizeof(uint), capacity, ResourceMiscFlag::BUFFER_STRUCTURED, "Tree::curve");
			make(parents, sizeof(uint), capacity * 2, ResourceMiscFlag::BUFFER_STRUCTURED, "Tree::parents");
			make(done, sizeof(uint), (capacity + 31) / 32, ResourceMiscFlag::BUFFER_STRUCTURED, "Tree::done");
			make(pairs, sizeof(BVHNode), capacity * 2, ResourceMiscFlag::BUFFER_RAW, "Tree::pairs");
			make(count, sizeof(uint), 1, ResourceMiscFlag::BUFFER_STRUCTURED, "Tree::count");
		}
	};
	static constexpr uint32_t most_moving = 60000, most_still = 400000; // triangles. The first number is known to the shaders too, see knots in stage.py
	static Tree moving, still;
	static Shader read_triangles, build_pairs, grow_boxes, build_knots;

	// What goes into them
	static void ChooseParts(const Scene& scene)
	{
		struct Known { wi::ecs::Entity entity; uint64_t place; uint32_t moved; };
		static wi::vector<Known> known; // by the number of the object
		static uint32_t now = 1000, since = 0;
		static XMFLOAT3 middle = {};
		static float reach = 100;
		++now;
		++since;
		const XMFLOAT3 eye = scene.ddgi.grid_min;
		if (wi::math::DistanceSquared(eye, middle) > 64)
		{
			middle = eye;
			reach = std::min(100.f, reach * 1.2f);
		}
		auto mix = [](uint64_t& sum, uint64_t value) { sum = (sum ^ value) * 1099511628211ull; sum ^= sum >> 29; };
		constexpr uint64_t nothing = 14695981039346656037ull;
		auto add = [&](wi::vector<Part>& parts, size_t i, const MeshComponent& mesh, int level)
		{
			uint32_t first = 0, last = 0, total = 0;
			mesh.GetLODSubsetRange(level, first, last);
			for (uint32_t s = first; s < last && s < 256; ++s)
			{
				const MeshComponent::MeshSubset& subset = mesh.subsets[s];
				const MaterialComponent* material = scene.materials.GetComponent(subset.materialID);
				if (subset.indexCount < 3 || material == nullptr || !material->IsCastingShadow() || (material->GetFilterMask() & wi::enums::FILTER_TRANSPARENT))
					continue;
				parts.push_back({ (uint32_t)i, s, subset.indexCount / 3 });
				total += subset.indexCount / 3;
			}
			return total;
		};
		const size_t many = scene.objects.GetCount(), before = known.size();
		known.resize(many);
		struct Mover { size_t object; float away; };
		static wi::vector<Mover> movers;
		uint64_t shape;
		for (;; reach *= 0.75f)
		{
			movers.clear();
			still.parts.clear();
			still.triangles = 0;
			shape = nothing;
			for (size_t i = 0; i < many; ++i)
			{
				const ObjectComponent& object = scene.objects[i];
				if (object.meshID == INVALID_ENTITY || object.mesh_index >= scene.meshes.GetCount() || !object.IsRenderable() || !object.IsCastingShadow() /* grass */)
					continue;
				const float away = wi::math::Distance(object.center, middle) - object.radius;
				if (away > reach || object.radius < 0.01f * away)
					continue;
				const MeshComponent& mesh = scene.meshes[object.mesh_index];
				uint64_t place = nothing;
				for (int k = 0; k < 16; k += 2)
				{
					uint64_t two;
					std::memcpy(&two, scene.matrix_objects[i].m[k / 4] + k % 4, sizeof(two));
					mix(place, two);
				}
				Known& was = known[i];
				const wi::ecs::Entity entity = scene.objects.GetEntity(i);
				if (was.entity != entity)
					was = { entity, place, before == 0 ? 0 : now }; // something new may be about to move
				else if (was.place != place)
				{
					was.place = place;
					was.moved = now;
				}
				if (mesh.IsSkinned() || now - was.moved < 40)
				{
					movers.push_back({ i, away });
					continue;
				}
				const int levels = (int)mesh.GetLODCount();
				const uint32_t some = add(still.parts, i, mesh, away > reach * 0.3f ? levels - 1 : std::min(levels > 6 ? 3 : 2, levels - 1));
				still.triangles += some;
				if (some > 0) mix(shape, uint64_t(i) << 40 ^ uint64_t(entity) << 20 ^ uint64_t(object.meshID) ^ uint64_t(some) << 50);
			}
			if (still.triangles <= most_still || reach < 15)
				break;
		}
		// The nearest of what moves. When a whole level has just come, all of it is new, and what finds no room here has to wait
		std::sort(movers.begin(), movers.end(), [](const Mover& a, const Mover& b) { return a.away < b.away; });
		moving.parts.clear();
		moving.triangles = 0;
		for (const Mover& m : movers)
		{
			const size_t had = moving.parts.size();
			const MeshComponent& mesh = scene.meshes[scene.objects[m.object].mesh_index];
			const int levels = (int)mesh.GetLODCount();
			const uint32_t some = add(moving.parts, m.object, mesh, m.away > 25 ? levels - 1 : std::min(levels > 6 ? 3 : 2, levels - 1));
			if (moving.triangles + some <= most_moving)
			{
				moving.triangles += some;
				continue;
			}
			moving.parts.resize(had);
			known[m.object].moved = 0;
		}
		// A tree with things that are gone leads the rays astray: that one must not stay for a single picture. What only began or ceased to move may wait a little
		bool astray = false;
		static wi::vector<std::pair<uint32_t, wi::ecs::Entity>> inside;
		for (auto& [object, entity] : inside)
			if (object >= many || scene.objects.GetEntity(object) != entity || scene.objects[object].meshID == INVALID_ENTITY || !scene.objects[object].IsRenderable()) { astray = true; break; }
		if (shape != still.shape && (astray || since > 20))
		{
			still.shape = shape;
			still.stale = true;
			since = 0;
			inside.clear();
			for (const Part& p : still.parts)
				if (inside.empty() || inside.back().first != p.object) inside.push_back({ p.object, scene.objects.GetEntity(p.object) });
		}
	}

	void GPUBVH::Update(const wi::scene::Scene& scene)
	{
		ChooseParts(scene);
		still.base = most_moving;
		moving.Fit();
		still.Fit();
		if (!primitiveCounterBuffer.IsValid())
			make(primitiveCounterBuffer, sizeof(uint), 2, ResourceMiscFlag::BUFFER_STRUCTURED, "Trees::counts");
		if (still.capacity + most_moving > primitiveCapacity)
		{
			primitiveCapacity = still.capacity + most_moving;
			still.stale = true;
			make(primitiveBuffer, sizeof(BVHPrimitive), primitiveCapacity, ResourceMiscFlag::BUFFER_RAW, "Trees::triangles");
			make(bvhNodeBuffer, 64, primitiveCapacity, ResourceMiscFlag::BUFFER_RAW, "Trees::knots"); // an AraKnot, see knots in stage.py
		}
	}

	static void Grow(Tree& tree, const GPUBuffer& triangles, const GPUBuffer& knots, CommandList cmd)
	{
		GraphicsDevice* device = GetDevice();
		device->Barrier(GPUBarrier::Buffer(&tree.count, ResourceState::SHADER_RESOURCE, ResourceState::COPY_DST), cmd);
		device->UpdateBuffer(&tree.count, &tree.triangles, cmd);
		device->Barrier(GPUBarrier::Buffer(&tree.count, ResourceState::COPY_DST, ResourceState::SHADER_RESOURCE), cmd);
		if (tree.triangles == 0) return;
		const uint32_t groups = (tree.triangles + BVH_BUILDER_GROUPSIZE - 1) / BVH_BUILDER_GROUPSIZE;
		auto all_written = [&] { device->Barrier(GPUBarrier::Memory(), cmd); };
		{
			device->BindComputeShader(&read_triangles, cmd);
			const GPUResource* uavs[] = { &tree.order, &triangles, &tree.curve };
			device->BindUAVs(uavs, 0, arraysize(uavs), cmd);
			struct { uint32_t object, subset, triangles, first, base; } push = {};
			push.base = tree.base;
			for (const Part& part : tree.parts)
			{
				push.object = part.object;
				push.subset = part.subset;
				push.triangles = part.triangles;
				device->PushConstants(&push, sizeof(push), cmd);
				push.first += part.triangles;
				device->Dispatch((part.triangles + BVH_BUILDER_GROUPSIZE - 1) / BVH_BUILDER_GROUPSIZE, 1, 1, cmd);
			}
			all_written();
		}
		wi::gpusortlib::Sort(tree.triangles, tree.curve, tree.count, 0, tree.order, cmd);
		all_written();
		{
			device->BindComputeShader(&build_pairs, cmd);
			const GPUResource* uavs[] = { &tree.pairs, &tree.parents, &tree.done };
			device->BindUAVs(uavs, 0, arraysize(uavs), cmd);
			const GPUResource* res[] = { &tree.count, &tree.order, &tree.curve };
			device->BindResources(res, 0, arraysize(res), cmd);
			device->Dispatch(groups, 1, 1, cmd);
			all_written();
		}
		{
			device->BindComputeShader(&grow_boxes, cmd);
			const GPUResource* uavs[] = { &tree.pairs, &tree.done };
			device->BindUAVs(uavs, 0, arraysize(uavs), cmd);
			const GPUResource* res[] = { &tree.count, &tree.order, &triangles, &tree.parents };
			device->BindResources(res, 0, arraysize(res), cmd);
			device->Dispatch(groups, 1, 1, cmd);
			all_written();
		}
		{
			device->BindComputeShader(&build_knots, cmd);
			device->BindUAV(&knots, 0, cmd);
			device->BindResource(&tree.count, 0, cmd);
			device->BindResource(&tree.pairs, 1, cmd);
			device->PushConstants(&tree.base, sizeof(tree.base), cmd);
			device->Dispatch(groups, 1, 1, cmd);
		}
	}
	void GPUBVH::Build(const Scene& scene, CommandList cmd) const
	{
		static uint32_t shown[2] = { ~0u, ~0u };
		if (!still.stale && moving.triangles == 0 && shown[1] == 0)
			return;
		GraphicsDevice* device = GetDevice();
		auto range = wi::profiler::BeginRangeGPU("Triangles for rays", cmd);
		device->EventBegin("Triangles for rays", cmd);
		const GPUBarrier write[] = {
			GPUBarrier::Buffer(&primitiveBuffer, ResourceState::SHADER_RESOURCE, ResourceState::UNORDERED_ACCESS),
			GPUBarrier::Buffer(&bvhNodeBuffer, ResourceState::SHADER_RESOURCE, ResourceState::UNORDERED_ACCESS),
			GPUBarrier::Buffer(&primitiveCounterBuffer, ResourceState::SHADER_RESOURCE, ResourceState::COPY_DST),
		};
		device->Barrier(write, arraysize(write), cmd);
		if (still.stale) Grow(still, primitiveBuffer, bvhNodeBuffer, cmd);
		if (moving.triangles > 0) Grow(moving, primitiveBuffer, bvhNodeBuffer, cmd);
		if (still.stale) shown[0] = still.triangles;
		shown[1] = moving.triangles;
		still.stale = false;
		device->UpdateBuffer(&primitiveCounterBuffer, shown, cmd);
		const GPUBarrier read[] = {
			GPUBarrier::Buffer(&primitiveBuffer, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE),
			GPUBarrier::Buffer(&bvhNodeBuffer, ResourceState::UNORDERED_ACCESS, ResourceState::SHADER_RESOURCE),
			GPUBarrier::Buffer(&primitiveCounterBuffer, ResourceState::COPY_DST, ResourceState::SHADER_RESOURCE),
		};
		device->Barrier(read, arraysize(read), cmd);
		device->EventEnd(cmd);
		wi::profiler::EndRange(range);
	}
	void GPUBVH::Clear()
	{
		primitiveCapacity = 0;
	}
	void GPUBVH::Initialize()
	{
		auto load = [](uint64_t = 0)
		{
			wi::renderer::LoadShader(ShaderStage::CS, read_triangles, "bvh_primitivesCS.cso");
			wi::renderer::LoadShader(ShaderStage::CS, build_pairs, "bvh_hierarchyCS.cso");
			wi::renderer::LoadShader(ShaderStage::CS, grow_boxes, "bvh_propagateaabbCS.cso");
			wi::renderer::LoadShader(ShaderStage::CS, build_knots, "araTreeCS.cso");
		};
		static wi::eventhandler::Handle handle = wi::eventhandler::Subscribe(wi::eventhandler::EVENT_RELOAD_SHADERS, load);
		load();
	}
