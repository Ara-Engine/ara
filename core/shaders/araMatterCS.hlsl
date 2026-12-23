#define SURFACE_LOAD_QUAD_DERIVATIVES
#define SURFACE_LOAD_ENABLE_WIND
#define SVT_FEEDBACK
#define TEXTURE_SLOT_NONUNIFORM
#define PRIMITIVEID_FROM_MESHLET_OPTIMIZED
#define ARA_MATTER
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
static uint ara_model; // the part of a model that the pixel shows
static float3 ara_turn_x = 0, ara_turn_y = 0; // how the smooth normal goes on along its triangle
inline float3 AraUnit(float3 v) { return v * rsqrt(max(1e-8, dot(v, v))); }
inline uint3 AraCorners(uint triangle_, ShaderGeometry model)
{
	[branch] if (model.vb_clu >= 0 && model.tessellation_factor == 0)
	{
		// Not a copy of the cluster, which would fill the registers with its 192 numbers
		StructuredBuffer<ShaderCluster> clusters = bindless_structured_cluster[NonUniformResourceIndex(descriptor_index(model.vb_clu))];
		const uint which = triangle_ >> 7, corners = clusters[which].triangles[triangle_ & 0x7F].raw;
		return uint3(clusters[which].vertices[corners & 0xFF], clusters[which].vertices[corners >> 8 & 0xFF], clusters[which].vertices[corners >> 16 & 0xFF]);
	}
	Buffer<uint> list = bindless_buffers_uint[NonUniformResourceIndex(descriptor_index(model.ib))];
	const uint first = triangle_ * 3 + model.indexOffset;
	return uint3(list[first], list[first + 1], list[first + 2]);
}
#include "raytracingHF.hlsli"
#include "surfaceHF.hlsli"
#include "araOnce.hlsli"
// What the pixels of a material are made of, see araOnce.hlsli. There is one of these shaders for every surface function, with and without clear coat.
PUSHCONSTANT(push, AraOncePush);

StructuredBuffer<uint> lists : register(t0);
Texture2D<uint> chosen : register(t1);
ByteAddressBuffer counts : register(t2);

[[vk::image_format("rgba16")]] RWTexture2D<unorm float4> normal : register(u0);
[[vk::image_format("rgba8")]] RWTexture2D<unorm float4> colour : register(u1);
[[vk::image_format("rgba8")]] RWTexture2D<unorm float4> shine : register(u2);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u3);
[[vk::image_format("rg16f")]] RWTexture2D<float2> velocity : register(u4);
#ifdef CLEARCOAT
[[vk::image_format("rgba16")]] RWTexture2D<unorm float4> under : register(u5);
#endif

// Bumps that change from one pixel to the next cannot be drawn: they make the surface rougher instead. What counts is how the bumps differ from those beside, plus how the triangle itself bends.
inline float AraUneven(float3 N, uint who, float3 face)
{
	const float3 own = N - face, bump_x = QuadReadAcrossX(own) - own, bump_y = QuadReadAcrossY(own) - own;
	const float3 x = ara_turn_x + (QuadReadAcrossX(who) == who ? bump_x : 0), y = ara_turn_y + (QuadReadAcrossY(who) == who ? bump_y : 0);
	return min(0.5 * (dot(x, x) + dot(y, y)), 0.2);
}
inline float AraRougher(float roughness, float uneven)
{
	const float r = roughness * roughness;
	return sqrt(sqrt(saturate(r * r + uneven)));
}

[numthreads(64, 1, 1)]
void main(uint group : SV_GroupID, uint lane : SV_GroupIndex)
{
	const uint entry = group * 16 + lane / 4, many = counts.Load(ARA_AT_COUNT + push.list * 4), end = counts.Load(ARA_AT_START + push.list * 4); // which has moved to the end by now
	const uint2 pixel = unpack_pixel(lists[end - many + min(entry, many - 1)]) * 2 + uint2(lane & 1, lane >> 1 & 1);
	ShaderCamera camera = GetCamera();
	const uint lamps = flatten2D(pixel / TILED_CULLING_BLOCKSIZE, camera.entity_culling_tilecount.xy) * SHADER_ENTITY_TILE_BUCKET_COUNT;
	const RayDesc ray = CreateCameraRay(pixel);
	const float3 right = QuadReadAcrossX(ray.Direction), down = QuadReadAcrossY(ray.Direction);
	const float2 uv = (pixel + 0.5) * camera.internal_resolution_rcp;

	Surface surface;
	surface.init();
	surface.pixel = pixel;
	surface.screenUV = uv;
	PrimitiveID prim;
	prim.init();
	bool mine = entry < many && all(pixel < camera.internal_resolution) && chosen[pixel] == push.list;
	[branch] if (mine)
	{
		const uint id = texture_primitiveID[pixel];
		const ShaderMeshlet piece = load_meshlet((id & 0x1FFFFFF) - 1);
		[branch] if (mine = (piece.materialIndex_shaderType & 0xFFFFFF) == push.material) // several may share a list
		{
			prim.primitiveIndex = piece.primitiveOffset + (id >> 25);
			prim.instanceIndex = piece.instanceIndex;
			prim.materialIndex = push.material;
			prim.shaderType = piece.materialIndex_shaderType >> 24;
			ara_model = piece.geometryIndex;
			mine = surface.load(prim, ray.Origin, ray.Direction, right, down, lamps);
		}
	}
	const uint who = mine ? prim.instanceIndex + 1 : 0;
	const float3 face = surface.facenormal;
	const float uneven = AraUneven(surface.N, who, face);
#ifdef CLEARCOAT
	const float uneven_top = AraUneven(surface.clearcoat.N, who, face);
#endif
	if (!mine) return;

	const float roughness = AraRougher(surface.roughness, uneven);
	const bool plain = prim.shaderType == SHADERTYPE_UNLIT;
	const uint2 smooth = uint2(round(saturate(encode_normal(face)) * 255));
	const float smooth_normal = (smooth.x | smooth.y << 8) / 65535.0;
	uint kind = plain ? ARA_KIND_PLAIN : 0;
#ifdef CLEARCOAT
	kind |= ARA_KIND_COAT;
	normal[pixel] = float4(encode_normal(surface.clearcoat.N), AraRougher(surface.clearcoat.roughness, uneven_top), smooth_normal);
	under[pixel] = float4(encode_normal(surface.N), roughness, surface.clearcoat.factor);
#else
	normal[pixel] = float4(encode_normal(surface.N), roughness, smooth_normal);
#endif
	colour[pixel] = float4(plain ? 0 : sqrt(saturate(surface.albedo)), surface.occlusion);
	const float3 glow = plain ? surface.baseColor.rgb + surface.emissiveColor : surface.emissiveColor;
	[branch] if (any(glow > 0))
	{
		kind |= ARA_KIND_GLOWS;
		light[pixel] = float4(saturateMediump(glow), 1);
	}
	shine[pixel] = float4(plain ? 0 : sqrt(saturate(surface.f0)), kind / 255.0);

	const float4 before = mul(camera.previous_view_projection, float4(surface.pre, 1));
	velocity[pixel] = before.w > 0 ? clamp(((before.xy / before.w - camera.temporalaa_jitter_prev) - (uv_to_clipspace(uv) - camera.temporalaa_jitter)) * float2(0.5, -0.5), -1, 1) : 0;
}
