// The picture as light would paint it. From every pixel that araMatterCS worked out one path goes on through the scene, from bounce to bounce, and at each of them asks a lamp
// whether it is seen from there. The mean of hundreds of pictures is the yardstick for the one that is drawn in a few milliseconds: nothing in it is guessed, taken from the
// screen or left over from before. Things that araShadeCS does not light, like water, glass and smoke, come on top as always. See truth in once.cpp and --truth.
#define RTAPI
#define ARA_EVERY_SURFACE
#define TEXTURE_SLOT_NONUNIFORM
#define DISABLE_HALF_PRECISION
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#include "raytracingHF.hlsli"
#include "brdf.hlsli"
#include "shadingHF.hlsli"
#include "araLamps.hlsli"
#include "araOnce.hlsli"
PUSHCONSTANT(push, AraOncePush);

StructuredBuffer<uint> lists : register(t0);
Texture2D<float4> normal : register(t1);
Texture2D<float4> colour : register(t2);
Texture2D<float4> shine : register(t3);
#ifdef CLEARCOAT
Texture2D<float4> under : register(t4);
#endif
Texture2D<float4> smooth : register(t5); // the light on every surface, without its noise once the last path is in
Texture2D<float4> places : register(t6); // the surfaces it belongs to: which way they look and how far they are
[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u0);
RWTexture2D<float4> total : register(u1); // of all paths so far, and of the squares of how bright they were
RWTexture2D<float4> smoother : register(u2);
static const float3 ara_bright = float3(0.2126, 0.7152, 0.0722);
// What a surface gives back at all. The light on it varies less than its colours do.
inline float3 Back(uint2 pixel) { const float3 a = colour[pixel].rgb, b = shine[pixel].rgb; return a * a + b * b + 0.01; }
#define last_step (push.front > 0) // no more paths: show what the filter made of them

// The filter is through, but each picture that shows its light looks past the pixels' middles by another part of a pixel, for smooth edges. So take it from where the same surface was
float3 Found(uint2 pixel, float3 N, float far)
{
	const ShaderCamera camera = GetCamera(); const float2 off = camera.temporalaa_jitter * float2(0.5, -0.5) * camera.internal_resolution; // in pixels
	float3 sum = 0, next = 0; float total_weight = 0, least = 1e9;
	for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		const int2 there = clamp(int2(pixel) + int2(x, y), 0, int2(camera.internal_resolution) - 1); const float4 place = places[there];
		if (place.a <= 0) continue;
		const float2 apart = float2(x, y) + off; const float unlike = abs(place.a - far) / (0.01 * far + 0.01) + 8 * (1 - dot(place.xyz, N)), w = exp(-2 * dot(apart, apart) - unlike * unlike);
		sum += smooth[there].rgb * w; total_weight += w;
		if (unlike < least) { least = unlike; next = smooth[there].rgb; }
	}
	return total_weight > 0.01 ? sum / total_weight : next;
}

#ifdef ARA_CLEAN
// A wavelet filter in five steps, each twice as wide (Dammertz et al. 2010, Schied et al. 2017). A pixel only takes in others on the same face whose light is within what
// its own noise explains, so the more paths there were the less it touches: edges of shadows stay where they are.
struct Spot { float3 P, N, face; float far; bool any; };
inline Spot Look(int2 pixel)
{
	const ShaderCamera camera = GetCamera(); Spot s = (Spot)0; s.any = all(pixel >= 0) && all(pixel < int2(camera.internal_resolution)) && texture_primitiveID[pixel] != 0;
	if (!s.any) return s;
	const RayDesc ray = CreateCameraRay(pixel); const float4 n = normal[pixel]; const uint low = uint(round(n.a * 65535));
	s.far = (compute_lineardepth(texture_depth[pixel]) - camera.z_near) / max(0.0001, dot(ray.Direction, camera.forward)); s.P = ray.Origin + ray.Direction * s.far; s.N = decode_normal(n.rg); s.face = decode_normal(float2(low & 255, low >> 8) / 255);
	return s;
}
// The light and its variance, which is less than 0 for what is no number: one of those would spread through the whole filter
inline float4 Known(int2 pixel)
{
	const float4 c = smooth[pixel]; if (push.list > 0) return c;
	if (any(isnan(c)) || any(isinf(c))) return float4(0, 0, 0, -1);
	const float n = push.material; const float3 mean = c.rgb / n, back = Back(pixel);
	return float4(mean / back, max(0, c.a / n - sqr(dot(mean, ara_bright))) / max(1, n - 1) / sqr(dot(back, ara_bright)));
}
[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 at = DTid.xy; const Spot s = Look(at); if (!s.any) { smoother[at] = 0; return; }
	if (push.list == 5) { smoother[at] = float4(s.N, s.far); return; }
	const float4 own = Known(at); const float bright = dot(own.rgb, ara_bright); const int wide = 1 << push.list; int x, y;
	float noise = 0, all = 0; // of one pixel it is a guess
	for (y = -2; y <= 2; ++y) for (x = -2; x <= 2; ++x) { const float known = Known(at + int2(x, y)).a; if (known >= 0 && Look(at + int2(x, y)).any) { const float w = exp(-0.5 * (x * x + y * y)); noise += known * w; all += w; } }
	const bool lost = own.a < 0; const float slack = lost ? 1e9 : 4 * sqrt(noise / all) + 0.00001; float4 sum = lost ? 0 : own; float total_weight = lost ? 0.0001 : 1;
	for (y = -2; y <= 2; ++y) for (x = -2; x <= 2; ++x)
	{
		if (x == 0 && y == 0) continue;
		const int2 there = at + int2(x, y) * wide; const Spot o = Look(there); if (!o.any) continue;
		const float4 c = Known(there); if (c.a < 0) continue; const float3 way = o.P - s.P;
		const float off = max(abs(dot(way, s.face)), abs(dot(way, o.face))) / (0.002 * s.far + 0.003);
		float w = exp(-0.35 * (x * x + y * y) - off * off - abs(dot(c.rgb, ara_bright) - bright) / slack) * pow(saturate(dot(s.N, o.N)), 64);
		if (!(w > 0)) continue; // no number either, for what has no place
		sum += float4(c.rgb * w, c.a * w * w); total_weight += w;
	}
	smoother[at] = float4(sum.rgb / total_weight, sum.a / sqr(total_weight));
}
#else

// Whether something takes the light away between two places, and what glass leaves of it. Pictures of leaves have holes.
float3 Unseen(RayDesc ray, inout RNG rng)
{
	float3 left = 1;
	wiRayQuery q;
	q.TraceRayInline(scene_acceleration_structure, RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH, 1 /* raytracing_inclusion_mask_shadow */, ray);
	while (q.Proceed())
	{
		PrimitiveID prim; prim.init();
		prim.primitiveIndex = q.CandidatePrimitiveIndex(); prim.instanceIndex = q.CandidateInstanceID(); prim.subsetIndex = AraRayPart(q.CandidateInstanceID(), q.CandidateGeometryIndex());
		ShaderMaterial material = load_material(load_geometry(load_instance(prim.instanceIndex).geometryOffset + prim.subsetIndex).materialIndex);
		if (!material.IsCastingShadow()) continue;
		[branch] if (material.IsTransparent() || material.GetAlphaTest() > 0)
		{
			Surface s; s.init(); s.V = -ray.Direction; s.hit_depth = q.CandidateTriangleRayT();
			if (!s.load(prim, q.CandidateTriangleBarycentrics())) continue;
			if (material.IsTransparent()) { left *= lerp(1, s.albedo * s.transmission, s.opacity); continue; }
			if (s.opacity < 1 - material.GetAlphaTest()) continue;
		}
		q.CommitNonOpaqueTriangleHit();
	}
	return q.CommittedStatus() == COMMITTED_TRIANGLE_HIT ? 0 : left;
}

// What one lamp brings to a surface, on behalf of all of them
float3 Lamp(Surface surface, float slack, inout RNG rng)
{
	if (lights().item_count() == 0) return 0;
	float share;
	ShaderEntity lamp = load_entity(ara_lamp(surface.P, surface.N, rng, share));
	if (share <= 0 || (lamp.layerMask & surface.layerMask) == 0) return 0;
	float3 L = 0, power = lamp.GetColor().rgb; float far = FLT_MAX;
	if (lamp.GetType() == ENTITY_TYPE_DIRECTIONALLIGHT)
	{
		L = lamp.GetDirection().xyz;
		L = normalize(L + sample_hemisphere_cos(L, rng) * lamp.GetRadius() * 0.0465); // the size of its disc for the sun itself, see araLight.hlsli
		if (GetFrame().options & OPTION_BIT_REALISTIC_SKY) power *= GetAtmosphericLightTransmittance(GetWeather().atmosphere, surface.P, L, texture_transmittancelut);
	}
	else
	{
		const float3 middle = normalize(lamp.position - surface.P); float3 at = lamp.position; float front = 1; float2 on = 0;
		if (lamp.GetType() == ENTITY_TYPE_RECTLIGHT)
		{
			const float4 turn = lamp.GetQuaternion(); const float3 right = rotate_vector(float3(1, 0, 0), turn), up = rotate_vector(float3(0, 1, 0), turn);
			on = rng.next_float2() * 2 - 1; at += right * 0.5 * on.x * lamp.GetLength() + up * 0.5 * on.y * lamp.GetHeight();
			front = saturate(dot(normalize(surface.P - at), cross(up, right)));
		}
		else
		{
			if (lamp.GetType() == ENTITY_TYPE_POINTLIGHT) at += lamp.GetDirection() * (rng.next_float() - 0.5) * lamp.GetLength();
			at += sample_hemisphere_cos(normalize(at - surface.P), rng) * lamp.GetRadius();
		}
		const float3 way = at - surface.P; const float far2 = dot(way, way), range = lamp.GetRange();
		if (far2 >= range * range) return 0;
		far = sqrt(far2); L = way / max(0.0001, far);
		if (lamp.GetType() == ENTITY_TYPE_SPOTLIGHT)
		{
			const float along = dot(middle, lamp.GetDirection());
			if (along <= lamp.GetConeAngleCos()) return 0;
			power *= attenuation_spotlight(far2, range, lamp.GetRange2Rcp(), along, lamp.GetAngleScale(), lamp.GetAngleOffset());
		}
		else power *= front * attenuation_pointlight(far2, range, lamp.GetRange2Rcp());
		power *= ara_pattern(lamp, surface.P, on);
	}
	SurfaceToLight to; to.create(surface, L); to.F = F_Schlick(surface.f0, to.VdotH);
	if (!any(to.NdotL_sss) || !any(power)) return 0;
	const float3 back = surface.albedo / PI * BRDF_GetDiffuse(surface, to) + BRDF_GetSpecular(surface, to);
	RayDesc ray; ray.Origin = surface.P + surface.facenormal * (dot(surface.facenormal, L) < 0 ? -slack : slack); ray.Direction = L; ray.TMin = 0.0001; ray.TMax = max(0.0002, far - lamp.GetRadius() * 0.5);
	return power * back * share * (lamp.IsCastingShadow() ? Unseen(ray, rng) : 1);
}

// The tiny mirrors that make up a rough surface: one of those that V sees (Dupuy and Benyoub, Sampling Visible GGX Normals with Spherical Caps)
float3 Facet(float3 V, float3 N, float a, float2 chance)
{
	const float3x3 frame = get_tangentspace(N); const float3 v = mul(frame, V), w = normalize(float3(v.xy * a, max(0.0001, v.z)));
	const float z = (1 - chance.y) * (1 + w.z) - w.z, r = sqrt(saturate(1 - z * z)); float s, c; sincos(chance.x * 2 * PI, s, c);
	const float3 h = float3(r * c, r * s, z) + w;
	return normalize(mul(normalize(float3(h.xy * a, max(0, h.z))), frame));
}
// Where a mirroring layer sends the path, and how much of it is left
float3 Mirrored(float3 V, float3 N, float roughness, float3 f0, float more, inout RNG rng, inout float3 energy)
{
	const float a = sqr(clamp(roughness, min_roughness, 1)); const float3 H = Facet(V, N, a, rng.next_float2()), L = reflect(-V, H);
	const float nl = dot(N, L), nv = max(0.0001, dot(N, V)), vh = saturate(dot(V, H));
	if (nl <= 0) { energy = 0; return N; }
	const float seen = 2 * nv / (nv + sqrt(a * a + (1 - a * a) * nv * nv)); // as many as the chance above took into account
	energy *= F_Schlick(f0, vh) * (1 + f0 * more) * 4 * nv * nl * V_SmithGGXCorrelated(a, max(nv, roughness * 0.2), max(nl, roughness * 0.2)) / seen;
	return L;
}

// Follow the light back. slack: how far to step away from the first surface, which is known less exactly the farther it is
float3 Path(Surface surface, float slack, inout RNG rng)
{
	float3 found = 0, energy = 1;
	for (uint bounce = 0; bounce < 16; ++bounce)
	{
		found += energy * Lamp(surface, slack, rng);

		const float3 V = surface.V; float3 L; bool through = false;
#ifdef CLEARCOAT
		const float coat = bounce == 0 ? max3(surface.clearcoat.F) : 0, first = coat > 0 ? clamp(coat, 0.2, 0.8) : 0;
		if (rng.next_float() < first)
		{
			energy *= surface.clearcoat.factor / first;
			L = Mirrored(V, surface.clearcoat.N, surface.clearcoat.roughness, 0.04, 0, rng, energy);
		}
		else
#endif
		{
#ifdef CLEARCOAT
			energy *= (1 - coat) / (1 - first);
#endif
			const float shiny = dot(surface.F, 0.333), dull = dot(surface.albedo, 0.333), chance = shiny + dull > 0 ? clamp(shiny / (shiny + dull), dull > 0.001 ? 0.1 : 1, 0.95) : 1;
			if (rng.next_float() < chance)
			{
				energy /= chance;
				L = Mirrored(V, surface.N, surface.roughness, surface.f0, surface.multiscatter, rng, energy);
			}
			else
			{
				const bool leaf = surface.sss.a > 0; // light shines through it, so it may come from anywhere
				L = leaf ? mul(hemispherepoint_uniform(rng.next_float(), rng.next_float()), get_tangentspace(surface.N)) : sample_hemisphere_cos(surface.N, rng);
				if (leaf && rng.next_float() < 0.5) { L = reflect(L, surface.N); through = true; }
				SurfaceToLight to; to.create(surface, L);
				energy *= surface.albedo / (1 - chance) * BRDF_GetDiffuse(surface, to) * (leaf ? 4 : 1 / max(0.0001, saturate(dot(surface.N, L))));
			}
		}
		if (!through && dot(L, surface.facenormal) <= 0) break; // the fine normal leans, the surface does not
		if (bounce > 1) { const float on = min(0.95, max3(energy)); if (rng.next_float() >= on) break; energy /= on; }
		if (!any(energy)) break;

		RayDesc ray; ray.Origin = surface.P + surface.facenormal * (through ? -slack : slack); ray.Direction = L; ray.TMin = 0.0001; ray.TMax = FLT_MAX;
		wiRayQuery q;
		q.TraceRayInline(scene_acceleration_structure, RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_CULL_BACK_FACING_TRIANGLES, push.lists, ray);
		while (q.Proceed())
		{
			PrimitiveID prim; prim.init();
			prim.primitiveIndex = q.CandidatePrimitiveIndex(); prim.instanceIndex = q.CandidateInstanceID(); prim.subsetIndex = AraRayPart(q.CandidateInstanceID(), q.CandidateGeometryIndex());
			ShaderMaterial material = load_material(load_geometry(load_instance(prim.instanceIndex).geometryOffset + prim.subsetIndex).materialIndex);
			if (material.IsTransparent() || !material.IsCastingShadow()) continue;
			[branch] if (material.GetAlphaTest() > 0)
			{
				Surface s; s.init(); s.V = -L; s.hit_depth = q.CandidateTriangleRayT();
				if (!s.load(prim, q.CandidateTriangleBarycentrics()) || s.opacity < 1 - material.GetAlphaTest()) continue;
			}
			q.CommitNonOpaqueTriangleHit();
		}
		if (q.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
		{
			// The sun is a lamp of its own
			found += energy * (IsStaticSky() ? GetStaticSkyColor(L) : GetDynamicSkyColor(L, false));
			break;
		}
		PrimitiveID prim; prim.init();
		prim.primitiveIndex = q.CommittedPrimitiveIndex(); prim.instanceIndex = q.CommittedInstanceID(); prim.subsetIndex = AraRayPart(q.CommittedInstanceID(), q.CommittedGeometryIndex());
		surface.init();
		surface.SetBackface(!q.CommittedTriangleFrontFace());
		surface.V = -L; surface.hit_depth = q.CommittedRayT();
		if (!surface.load(prim, q.CommittedTriangleBarycentrics())) break;
		surface.P = ray.Origin + L * q.CommittedRayT(); surface.V = -L;
#ifdef CLEARCOAT
		surface.clearcoat.factor = 0;
#endif
		surface.update();
		if (dot(surface.facenormal, surface.V) < 0) surface.facenormal = -surface.facenormal;
		slack = 0.0005;
		found += energy * surface.emissiveColor;
		if (surface.material.IsUnlit()) break;
	}
	return found;
}

[numthreads(64, 1, 1)]
void main(uint group : SV_GroupID, uint lane : SV_GroupIndex)
{
	const uint2 tile = unpack_pixel(lists[push.list * push.tiles + group]), pixel = tile * 8 + remap_lane_quads(lane);
	ShaderCamera camera = GetCamera();
	const uint id = all(pixel < camera.internal_resolution) ? texture_primitiveID[pixel] : 0;
	const float4 mirrors = shine[pixel], way = normal[pixel], scatters = colour[pixel];
	const uint kind = uint(round(mirrors.a * 255)), low = uint(round(way.a * 65535));
#ifdef CLEARCOAT
	const bool mine = id != 0 && (kind & ARA_KIND_COAT);
#else
	const bool mine = id != 0 && !(kind & ARA_KIND_COAT);
#endif
	if (!mine) return;

	// The same surface as in araShadeCS
	const RayDesc ray = CreateCameraRay(pixel);
	const float depth = texture_depth[pixel], near = camera.z_near, far = camera.z_far;
	const float ahead = camera.IsOrtho() ? near + (1 - depth) * (far - near) : near * far / (near + depth * (far - near));
	PrimitiveID prim; prim.init(); prim.unpack(id);
	ShaderMaterial material = load_material(prim.materialIndex);
	Surface surface; surface.init(); surface.create(material);
	surface.pixel = pixel; surface.layerMask = material.layerMask & load_instance(prim.instanceIndex).layerMask;
	surface.hit_depth = (ahead - near) / max(0.0001, dot(ray.Direction, camera.forward));
	surface.P = ray.Origin + ray.Direction * surface.hit_depth;
	surface.V = -ray.Direction;
	surface.facenormal = decode_normal(float2(low & 255, low >> 8) / 255);
	surface.albedo = scatters.rgb * scatters.rgb;
	surface.f0 = mirrors.rgb * mirrors.rgb;
	surface.baseColor = float4(surface.albedo + max(0, surface.f0 - 0.05), 1);
	const float3 own = (kind & ARA_KIND_GLOWS) ? light[pixel].rgb : 0;
#ifdef CLEARCOAT
	const float4 below = under[pixel];
	surface.clearcoat.N = decode_normal(way.rg); surface.clearcoat.roughness = way.b; surface.clearcoat.factor = below.a;
	surface.N = decode_normal(below.rg); surface.roughness = below.b;
#else
	surface.N = decode_normal(way.rg); surface.roughness = way.b;
#endif
	surface.update();

	float3 mean = 0;
	[branch] if (last_step) mean = Found(pixel, decode_normal(way.rg), surface.hit_depth) * Back(pixel);
	else if (!(kind & ARA_KIND_PLAIN))
	{
		RNG rng; rng.init(pixel, push.material);
		float3 found = Path(surface, 0.0005 + 0.0002 * surface.hit_depth, rng);
		float4 sum = push.material > 0 ? total[pixel] : 0;
		if (any(isnan(found)) || any(isinf(found))) found = sum.rgb / max(1, push.material);
		total[pixel] = sum += float4(found, sqr(dot(found, ara_bright)));
		mean = sum.rgb / (push.material + 1);
	}
	else total[pixel] = 0;
	float4 color = float4(own + mean, 1);
	ApplyFog(length(surface.P - camera.position), surface.V, color);
	color.rgb = mul(saturationMatrix(material.GetSaturation()), color.rgb);
	light[pixel] = float4(saturateMediump(color).rgb, 1);
}
#endif // ARA_CLEAN
