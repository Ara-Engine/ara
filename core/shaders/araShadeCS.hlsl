#define SURFACE_LOAD_QUAD_DERIVATIVES // the lamps of a square are the same for all of its pixels
#define SHADOW_MASK_ENABLED
#define PRIMITIVEID_FROM_MESHLET_OPTIMIZED
#define ARA_TOGETHER
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#include "raytracingHF.hlsli"
#include "brdf.hlsli"
#include "shadingHF.hlsli"
#include "araOnce.hlsli"
// The light on everything that araMatterCS found, see araOnce.hlsli. One shader for all materials, and one more for those with clear coat.
PUSHCONSTANT(push, AraOncePush);

StructuredBuffer<uint> lists : register(t0);
Texture2D<float4> normal : register(t1);
Texture2D<float4> colour : register(t2);
Texture2D<float4> shine : register(t3);
#ifdef CLEARCOAT
Texture2D<float4> under : register(t4);
#endif

[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u0);

inline bool AraSameFace(half3 own, half3 other, float3 way) { return dot(own, other) > 0.96 && abs(dot(way, own)) < 0.25 * length(way) + 0.002; }

[numthreads(64, 1, 1)]
void main(uint group : SV_GroupID, uint lane : SV_GroupIndex)
{
	const uint2 tile = unpack_pixel(lists[push.list * push.tiles + group]), pixel = tile * 8 + remap_lane_quads(lane);
	ShaderCamera camera = GetCamera();
	const uint lamps = flatten2D(tile / VISIBILITY_TILED_CULLING_GRANULARITY, camera.entity_culling_tilecount.xy) * SHADER_ENTITY_TILE_BUCKET_COUNT;
	const uint id = all(pixel < camera.internal_resolution) ? texture_primitiveID[pixel] : 0;
	const float4 mirrors = shine[pixel], way = normal[pixel];
	const uint kind = uint(round(mirrors.a * 255)), smooth = uint(round(way.a * 65535));
#ifdef CLEARCOAT
	const bool mine = id != 0 && (kind & ARA_KIND_COAT);
#else
	const bool mine = id != 0 && !(kind & ARA_KIND_COAT);
#endif

	const float2 uv = (pixel + 0.5) * camera.internal_resolution_rcp;
	const RayDesc ray = CreateCameraRay(pixel);
	const float depth = texture_depth[pixel], near = camera.z_near, far = camera.z_far;
	const float ahead = camera.IsOrtho() ? near + (1 - depth) * (far - near) : near * far / (near + depth * (far - near)); // not from the renderer, whose version is off by metres in the distance
	const float hit_depth = (ahead - near) / max(0.0001, dot(ray.Direction, camera.forward));
	const float3 P = ray.Origin + ray.Direction * hit_depth;
	const half3 face = decode_normal(half2(smooth & 255, smooth >> 8) / 255);

	// Which pixels of its square can help this one
	const bool lit = mine && !(kind & ARA_KIND_PLAIN);
	const float3 px = QuadReadAcrossX(P) - P, py = QuadReadAcrossY(P) - P, pd = QuadReadAcrossDiagonal(P) - P;
	const float reach = sqr(0.2 * GetScene().ddgi.cell_size.y);
	ara_near = bool3(QuadReadAcrossX(lit) && dot(px, px) < reach, QuadReadAcrossY(lit) && dot(py, py) < reach, QuadReadAcrossDiagonal(lit) && dot(pd, pd) < reach);
	ara_flat = bool3(QuadReadAcrossX(lit) && AraSameFace(face, QuadReadAcrossX(face), px), QuadReadAcrossY(lit) && AraSameFace(face, QuadReadAcrossY(face), py), QuadReadAcrossDiagonal(lit) && AraSameFace(face, QuadReadAcrossDiagonal(face), pd));
	ara_corner = (lane + GetFrame().temporalaa_samplerotation) & 3;
	if (!mine) return;

	PrimitiveID prim;
	prim.init();
	prim.unpack(id);
	ShaderMaterial material = load_material(prim.materialIndex);
	ShaderMeshInstance thing = load_instance(prim.instanceIndex);

	const float4 scatters = colour[pixel];
	Surface surface;
	surface.init();
	surface.create(material);
	surface.pixel = pixel;
	surface.screenUV = uv;
	surface.layerMask = material.layerMask & thing.layerMask;
	surface.hit_depth = hit_depth;
	surface.P = P;
	surface.V = -ray.Direction;
	surface.facenormal = face;
	surface.albedo = scatters.rgb * scatters.rgb;
	surface.occlusion = scatters.a;
	surface.f0 = mirrors.rgb * mirrors.rgb;
	surface.baseColor = half4(surface.albedo + max(0, surface.f0 - 0.05), 1);
	[branch] if (kind & ARA_KIND_GLOWS) surface.emissiveColor = light[pixel].rgb;
#ifdef CLEARCOAT
	const float4 below = under[pixel];
	surface.clearcoat.N = decode_normal(way.rg);
	surface.clearcoat.roughness = way.b;
	surface.clearcoat.factor = below.a;
	surface.N = decode_normal(below.rg);
	surface.roughness = below.b;
#else
	surface.N = decode_normal(way.rg);
	surface.roughness = way.b;
#endif
	surface.update();

	half4 color = half4(surface.emissiveColor, 1);
	[branch] if (!(kind & ARA_KIND_PLAIN))
	{
		ara_open = AraOpen(surface.P, surface.N, true);
		half3 ambient = GetAmbient(surface.N);
		ambient = lerp(ambient, ambient * surface.sss.rgb, saturate(surface.sss.a));
		Lighting lighting;
		lighting.create(0, 0, ambient, 0);
		[branch] if (camera.texture_ssr_index >= 0) ara_traced = bindless_textures_half4[descriptor_index(camera.texture_ssr_index)].SampleLevel(sampler_linear_clamp, uv, 0);
		ara_traced.a *= saturate((0.6 - way.b) * 8);
		TiledLighting(surface, lighting, lamps, camera);
		[branch] if (camera.texture_ssgi_index >= 0) surface.ssgi = bindless_textures_half4[descriptor_index(camera.texture_ssgi_index)].SampleLevel(sampler_linear_clamp, uv, 0).rgb;
		[branch] if (camera.texture_ao_index >= 0) surface.occlusion *= bindless_textures_half4[descriptor_index(camera.texture_ao_index)].SampleLevel(sampler_linear_clamp, uv, 0).r;
		ApplyLighting(surface, lighting, color);
		const half4 rim = thing.GetRimHighlight();
		color.rgb += rim.rgb * pow(1 - surface.NdotV, rim.w);
	}
	ApplyFog(length(surface.P - camera.position), surface.V, color);
	color.rgb = mul(saturationMatrix(material.GetSaturation()), color.rgb);
	light[pixel] = float4(saturateMediump(color).rgb, 1);
}
