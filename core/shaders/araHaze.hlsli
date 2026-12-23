#ifndef ARA_HAZE_HLSLI
#define ARA_HAZE_HLSLI
// Light for spray, dust and thin smoke, found at the corners of each picture instead of in every pixel. Many large layers of haze cost
// little this way, and nobody sees a difference on things without a surface.
#define TRANSPARENT
#define DISABLE_TRANSPARENT_SHADOWMAP
#define EMITTEDPARTICLE_LIGHTING
#include "shadingHF.hlsli"
#include "fogHF.hlsli"

inline void AraHaze(ShaderMaterial material, float3 P, out half3 light, out half4 air)
{
	light = 1; air = 0;
	[branch] if ((material.userdata.w & 4) == 0) return;
	ShaderCamera camera = GetCamera();
	float4 clip = mul(camera.view_projection, float4(P, 1));
	float2 uv = clip.w > 0.01 ? saturate(clipspace_to_uv(clip.xy / clip.w)) : 0.5;
	min16uint2 pixel = min(uint2(uv * camera.internal_resolution), camera.internal_resolution - 1);
	float3 V = camera.position - P;
	float dist = max(length(V), 0.001);
	V /= dist;
	float3 right = normalize(cross(float3(0, 1, 0), V) + float3(1e-5, 0, 0));
	ara_volume = true; ara_plus = ara_minus = 0.5; ara_sprite = float3x3(right, cross(V, right), V); // the same from every side
	Surface surface;
	surface.init();
	surface.create(material, half4(1, 1, 1, 1), half4(1, 1, 0, 0));
	surface.f0 = 0; surface.P = P; surface.N = V; surface.V = V; surface.pixel = pixel; surface.extinction = 0;
	surface.update();
	Lighting lighting;
	lighting.create(0, 0, 0, 0);
	TiledLighting(surface, lighting, GetFlatTileIndex(pixel, camera), camera);
	half3 sky = lighting.indirect.diffuse; ara_open = AraOpen(P, 0);
	const half beyond = GetScene().ddgi.probe_buffer < 0 ? 1 : ara_beyond; // where no probes are
	[branch] if (beyond > 0) sky += (GetAmbient(float3(0, 1, 0)) + GetAmbient(V) + GetAmbient(float3(0, -1, 0))) / 3 * beyond;
	light = lighting.direct.diffuse + sky;
	air = GetFog(dist, camera.position, -V);
}

// A puff is round and begins in front of its flat picture. The picture alone would end on the ground along a level line; AraVolume lets it fade out there instead.
inline float AraFront(ShaderMaterial material, float3 P, float size, float4 pos)
{
	if ((material.userdata.w & 1) == 0) return pos.z;
	float3 V = GetCamera().position - P;
	float dist = max(length(V), 0.001);
	float4 front = mul(GetCamera().view_projection, float4(P + V * (min(0.3 * size, 0.5 * dist) / dist), 1));
	return front.w > 0 ? front.z / front.w * pos.w : pos.z;
}
#endif
