#define SURFACE_LOAD_QUAD_DERIVATIVES // the lamps of a square are the same for all of its pixels
#define SHADOW_MASK_ENABLED
#define PRIMITIVEID_FROM_MESHLET_OPTIMIZED
#define ARA_TOGETHER
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#include "raytracingHF.hlsli"
#include "brdf.hlsli"
#ifdef ARA_WIDENS // the light gathered for every fourth pixel is widened here, see araWiden.hlsli
#include "araGatherWay.hlsli"
static float3 ara_here, ara_right, ara_down, ara_ahead; static int2 ara_pixel; 
inline float3 AraSpot(int2 pixel, float ahead)
{
	const float3 way = ara_here + ara_right * (pixel.x - ara_pixel.x) + ara_down * (pixel.y - ara_pixel.y);
	return GetCamera().IsOrtho() ? way + ara_ahead * ahead : way * ahead;
}
#include "araWiden.hlsli"
Texture2D<float4> half_light : register(t5);
Texture2D<float4> half_ways : register(t6);
Texture2D<uint2> half_faces : register(t7);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> wide : register(u3); // the mirrors of the next picture look for it there
static float3 ara_onto, ara_back;
// For all pixels of a square at once: they lie between the same four corners, so each of them fetches one
inline void AraWidenAll(uint2 pixel, uint lane, float3 P, float3 ray, float hit_depth, float3 face, float3 N, float rough)
{
	const ShaderCamera camera = GetCamera(); const float up = dot(ray, camera.forward); const bool level = camera.IsOrtho();
	const float2 step = camera.internal_resolution_rcp * (level ? 1 : 1 / camera.z_far); ara_pixel = pixel; ara_ahead = ray / up;
	// Seen from the camera, so far for each metre ahead. Without perspective all look the same way, and what differs is where they start
	ara_right = (camera.frustum_corners.cornersFAR[1].xyz - camera.frustum_corners.cornersFAR[0].xyz) * step.x; ara_down = (camera.frustum_corners.cornersFAR[2].xyz - camera.frustum_corners.cornersFAR[0].xyz) * step.y;
	Spot s; s.any = true; s.P = P - camera.position; s.N = face; s.far = length(s.P);
	ara_here = level ? s.P - ara_ahead * (hit_depth * up + camera.z_near) : ara_ahead;
	const AraCorner own = AraCornerAt(half_light, half_ways, half_faces, pixel / 2 + int2(lane & 1, lane >> 1)); AraCorner corners[4];
	corners[0] = own; corners[0].share = AraCornerShare(lane, lane);
#define ARA_OTHER(i, read) { AraCorner c; c.light = read(own.light); c.way = read(own.way); c.P = read(own.P); c.N = read(own.N); c.any = read((uint)own.any) != 0; c.share = AraCornerShare(lane ^ i, lane); corners[i] = c; }
	ARA_OTHER(1, QuadReadAcrossX) ARA_OTHER(2, QuadReadAcrossY) ARA_OTHER(3, QuadReadAcrossDiagonal)
#undef ARA_OTHER
	AraWiden(corners, s, N, -ray, rough, ara_onto, ara_back);
}
#endif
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
#ifdef ARA_GATHERED
// For the rays of the next picture that meet this place, see gather_rays in stage.py
[[vk::image_format("r11g11b10f")]] RWTexture2D<float3> left : register(u1);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> left_sun : register(u2);
#endif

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
#ifdef ARA_WIDENS
#ifdef CLEARCOAT
	const float4 beneath = under[pixel]; const float3 fine = float3(beneath.xyz);
#else
	const float3 fine = way.xyz;
#endif
	AraWidenAll(pixel, lane & 3, P, ray.Direction, hit_depth, face, decode_normal(half2(fine.rg)), fine.b);
#endif
	if (!mine) return;
#ifdef ARA_WIDENS
	wide[pixel] = float4(ara_onto, 1);
#endif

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
#ifdef ARA_GATHERED
	half3 goes = surface.emissiveColor; half4 glints = 0;
#endif
	[branch] if (!(kind & ARA_KIND_PLAIN))
	{
		ara_open = AraOpen(surface.P, surface.N, true);
#ifdef ARA_GATHERED
		const half3 ambient = 0; // the rays have met the sky themselves
#else
		half3 ambient = GetAmbient(surface.N);
		ambient = lerp(ambient, ambient * surface.sss.rgb, saturate(surface.sss.a));
#endif
		Lighting lighting;
		lighting.create(0, 0, ambient, 0);
		[branch] if (camera.texture_ssr_index >= 0) ara_traced = bindless_textures_half4[descriptor_index(camera.texture_ssr_index)].SampleLevel(sampler_linear_clamp, uv, 0);
		ara_traced.a *= AraMirrors(way.b);
		ara_contact = push.front;
#ifdef ARA_WIDENS
		ara_lit = ara_onto * PI;
#endif
		TiledLighting(surface, lighting, lamps, camera);
		[branch] if (camera.texture_ssgi_index >= 0) surface.ssgi = bindless_textures_half4[descriptor_index(camera.texture_ssgi_index)].SampleLevel(sampler_linear_clamp, uv, 0).rgb;
		[branch] if (camera.texture_ao_index >= 0) surface.occlusion *= bindless_textures_half4[descriptor_index(camera.texture_ao_index)].SampleLevel(sampler_linear_clamp, uv, 0).r;
#ifdef ARA_GATHERED
		const half3 turned = max(0, EnvBRDFApprox(surface.f0, surface.roughness, 0.6)); // what shines back goes anywhere too, not as much as the eye sees at a slant
		const half3 straight = lighting.direct.diffuse / max(0.1, 1 - surface.F * (1 - saturate(surface.sss.a))) / PI, own = surface.albedo * (1 - turned);
		goes = min(own + turned, 0.9) * (lighting.indirect.diffuse + surface.ssgi) + min(own + turned * saturate(max3(surface.f0) * 4 - 0.4), 0.9) * straight + surface.emissiveColor;
		glints = half4(ara_sunny / PI * surface.f0, min(0.99, surface.roughness) + round(saturate(max3(surface.f0)) * 128)); // the rest of how it mirrors is up to the way of the ray
#endif
		ApplyLighting(surface, lighting, color);
		const half4 rim = thing.GetRimHighlight();
		color.rgb += rim.rgb * pow(1 - surface.NdotV, rim.w);
	}
	ApplyFog(length(surface.P - camera.position), surface.V, color);
	color.rgb = mul(saturationMatrix(material.GetSaturation()), color.rgb);
	light[pixel] = float4(saturateMediump(color).rgb, 1);
#ifdef ARA_GATHERED
	[branch] if (!any(pixel & 1)) { left[pixel >> 1] = max(0, saturateMediump(goes)) * half3(1.0055, 1.0055, 1.011); left_sun[pixel >> 1] = glints; }
#endif
}
