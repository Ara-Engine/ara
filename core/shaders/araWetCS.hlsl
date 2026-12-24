#ifdef SHADE
#define TRANSPARENT
#define DISABLE_DECALS
#endif
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#ifndef SMOOTH
#include "raytracingHF.hlsli"
#endif
#ifdef SHADE
#include "brdf.hlsli"
#include "shadingHF.hlsli"
#endif
#include "araLiquid.hlsli"
// Many round drops become one surface: their depth is smoothed without touching the edges, then lit as a liquid. What is behind it is seen bent and in its colour.
struct AraWetPush { int2 way; float size, pixels; uint2 from; };	// where the neighbours are; metres to smooth over; pixels of a metre at one metre; the corner of the part of the screen where the liquid is
PUSHCONSTANT(push, AraWetPush);
static const float ARA_FAR = 1e5;

#ifdef SMOOTH
Texture2D<float> front : register(t0);
RWTexture2D<float> smooth : register(u0);

[numthreads(8, 8, 1)]
void main(uint2 p : SV_DispatchThreadID)
{
	p += push.from;
	const float own = front[p];
	if (own >= ARA_FAR) { smooth[p] = own; return; }
	const float reach = clamp(push.size * push.pixels / own, 1, 26);
	const int many = int(ceil(reach));
	float sum = own, weights = 1;
	for (int side = -1; side <= 1; side += 2)
	{
		float before = own;
		for (int i = 1; i <= many; ++i)
		{
			const float there = front[int2(p) + push.way * (i * side)];
			if (there > own + push.size * 1.5) continue;					// something behind it, or nothing
			const float near = max(there, own - push.size * 0.5);			// what stands before it pulls a little, so that the edge has no step
			const float w = exp(-4.5 * sqr(i / reach));
			sum += near * w;
			weights += w;
		}
	}
	smooth[p] = sum / weights;
}
#endif

#ifdef SHADE
StructuredBuffer<AraPool> pools : register(t0);
Texture2D<float> front : register(t1);
Texture2D<float2> thick : register(t2);
Texture2D<float4> scene : register(t3);
Texture3D<float4> flow : register(t4);
RWTexture2D<float4> wet : register(u0);

inline float2 On(float3 world) { const float4 p = mul(GetCamera().view_projection, float4(world, 1)); return p.w > 0 ? clipspace_to_uv(p.xy / p.w) : -1; }
inline float Ahead(float2 uv) { return compute_lineardepth(texture_depth.SampleLevel(sampler_point_clamp, uv, 0)); }
// The slope of smooth noise
float3 Swell(float3 p)
{
	const float3 cell = floor(p), f = p - cell, u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
	float h[8];
	for (uint i = 0; i < 8; ++i) h[i] = hash1(dot(cell + float3(i & 1, (i >> 1) & 1, i >> 2), float3(1, 57, 113)));
	const float3 a = float3(h[1] - h[0], h[2] - h[0], h[4] - h[0]);
	const float b = h[0] - h[1] - h[2] + h[3], c = h[0] - h[2] - h[4] + h[6], d = h[0] - h[1] - h[4] + h[5], e = -h[0] + h[1] + h[2] - h[3] + h[4] - h[5] - h[6] + h[7];
	return du * (a + float3(b * u.y + d * u.z + e * u.y * u.z, b * u.x + c * u.z + e * u.x * u.z, c * u.y + d * u.x + e * u.x * u.y));
}
// Smooth noise from 0 to 1
float Cloud(float3 p)
{
	const float3 cell = floor(p), f = p - cell, u = f * f * (3 - 2 * f);
	float h[8];
	for (uint i = 0; i < 8; ++i) h[i] = hash1(dot(cell + float3(i & 1, (i >> 1) & 1, i >> 2), float3(1, 57, 113)));
	return lerp(lerp(lerp(h[0], h[1], u.x), lerp(h[2], h[3], u.x), u.y), lerp(lerp(h[4], h[5], u.x), lerp(h[6], h[7], u.x), u.y), u.z);
}
inline float Slag(float3 p) { return Cloud(p * 5) * 0.55 + Cloud(p * 13) * 0.3 + Cloud(p * 31) * 0.15; }
// How far it is to the border between two plates
float Crack(float3 p)
{
	const float3 cell = floor(p);
	float a = 9, b = 9;
	for (int i = 0; i < 27; ++i)
	{
		const float3 c = cell + float3(i % 3, i / 3 % 3, i / 9) - 1;
		const float n = dot(c, float3(1, 57, 113));
		const float d = distance(p, c + float3(hash1(n), hash1(n + 1000), hash1(n + 2000)));
		if (d < a) { b = a; a = d; } else b = min(b, d);
	}
	return b - a;
}
// What a mirrored ray meets on the screen, and how sure that is
float4 Mirrored(float3 from, float3 way, float jitter)
{
	ShaderCamera camera = GetCamera();
	float last = 0, stride = 0.06;
	for (uint i = 0; i < 18; ++i)
	{
		const float t = last + stride * (i ? 1 : 0.5 + jitter);
		stride *= 1.45;
		const float3 p = from + way * t;
		const float2 uv = On(p);
		const float2 rim = min(uv, 1 - uv);
		if (min(rim.x, rim.y) <= 0) return 0;
		const float mine = dot(p - camera.position, camera.forward), there = Ahead(uv);
		if (mine > there)
		{
			if (mine - there > max(0.6, (t - last) * 1.6)) { last = t; continue; }
			float a = last, b = t;
			for (uint k = 0; k < 4; ++k) { const float m = (a + b) * 0.5; const float3 q = from + way * m; if (dot(q - camera.position, camera.forward) > Ahead(On(q))) b = m; else a = m; }
			const float2 at = On(from + way * b), side = min(at, 1 - at);
			return float4(scene.SampleLevel(sampler_linear_clamp, at, 0).rgb, saturate(min(side.x, side.y) * 12));
		}
		last = t;
	}
	return 0;
}
[numthreads(8, 8, 1)]
void main(uint2 p : SV_DispatchThreadID)
{
	p += push.from;
	ShaderCamera camera = GetCamera();
	if (any(p >= camera.internal_resolution)) return;
	const float own = front[p];
	const AraPool pool = pools[0];
	const float2 uv = (p + 0.5) * camera.internal_resolution_rcp;
	const RayDesc ray = CreateCameraRay(p);
	// With the eye in it, everything lies behind liquid
	const float3 eye = (camera.position - pool.origin) / (pool.cell * pool.size);
	const bool inside = all(eye == saturate(eye)) && flow.SampleLevel(sampler_linear_clamp, eye, 0).w > ARA_REST * 0.45;
	const float3 leaves = ((select(ray.Direction > 0, 1, 0) - eye) * pool.cell * pool.size) / ray.Direction;
	const float dim = min(leaves.x, min(leaves.y, leaves.z)), slant = dot(ray.Direction, camera.forward);
	const float3 clear = inside ? exp(-min(dim, min(own, Ahead(uv)) / slant) * pool.loss) : 1;
	const float3 murk = pool.color.rgb * (GetAmbient(float3(0, 1, 0)) * 2 + pool.glow) * (1 - clear);
	if (own >= ARA_FAR) { wet[p] = inside ? float4(scene[p].rgb * clear + murk, 1) : 0; return; }
	const float3 D = ray.Direction / dot(ray.Direction, camera.forward);
	const float3 P = camera.position + D * own;
	float3 dx = 0, dy = 0;
	{
		// The slope towards the nearer neighbour, so that edges stay out of it
		const RayDesc rx = CreateCameraRay(p + uint2(1, 0)), ry = CreateCameraRay(p + uint2(0, 1));
		const float3 sx = rx.Direction / dot(rx.Direction, camera.forward) - D, sy = ry.Direction / dot(ry.Direction, camera.forward) - D;
		const float r = front[p + int2(1, 0)] - own, l = own - front[p - int2(1, 0)], d = front[p + int2(0, 1)] - own, u = own - front[p - int2(0, 1)];
		const float x = abs(r) < abs(l) ? r : l, y = abs(d) < abs(u) ? d : u;
		dx = sx * own + (D + sx) * x;
		dy = sy * own + (D + sy) * y;
	}
	const float3 V = -ray.Direction;
	float3 N = normalize(cross(dy, dx));
	if (dot(N, V) < 0) N = -N;
	// Small waves too fine for the simulation. They fade where a pixel holds a whole one
	const float fine = saturate(1.5 - own * 0.05) * saturate(1 - pool.thick * 3);
	if (fine > 0)
	{
		const float3 at = P * 2.6 + float3(0.31, 0.9, 0.17) * GetTime();
		N = normalize(N + (Swell(at) * 0.6 + Swell(at * 2.3 - 1.7 * GetTime()) * 0.4) * 0.16 * fine);
	}
	const float2 much = thick.SampleLevel(sampler_linear_clamp, uv, 0);
	const float behind = max(0, Ahead(uv) - own) / max(0.05, dot(ray.Direction, camera.forward));
	const float through = min(much.x, behind);
	const float foam = saturate(much.y / max(1e-4, much.x) * 1.6 - 0.1) * saturate(much.x / (0.35 * pool.cell));

	// What is behind it, where the light really comes from: it breaks at the surface
	const float3 broken = refract(-V, N, 1 / 1.33);
	float2 at = saturate(1 - abs(1 - abs(On(P + broken * min(through, 4))))); // beside the screen it turns back
	if (Ahead(at) < own) at = uv;
	const float3 light_through = exp(-through * pool.loss);
	float3 color = scene.SampleLevel(sampler_linear_clamp, at, 0).rgb * light_through;

	Surface surface;
	surface.init();
	surface.P = P;
	surface.N = N;
	surface.V = V;
	surface.pixel = p;
	surface.screenUV = uv;
	surface.f0 = 0.02;
	surface.albedo = 1;
	float white = foam, skin = 0;
	surface.roughness = lerp(0.06, 0.6, foam);
	surface.facenormal = N;
	surface.update();
	ara_open = AraOpen(P, N, true);
	Lighting lighting;
	lighting.create(0, 0, GetAmbient(N), 0);
	TiledLighting(surface, lighting, GetFlatTileIndex(p, camera) + camera.entity_culling_tile_bucket_count_flat, camera);
	const float sunny = saturate(dot(lighting.direct.diffuse, 1.0 / 3) / max(0.001, dot(lighting.direct.diffuse + lighting.indirect.diffuse, 1.0 / 3)));
	const float deep = through * saturate(-broken.y);
	[branch] if (sunny > 0.1 && pool.thick < 0.3 && light_through.g > 0.05) // the waves gather the sun into lines on the ground
	{
		const float lines = min(2.5, caustic_pattern((P + broken * min(through, 4)).xz * 0.8, GetTime() * 0.6));
		color *= 1 + (lines * 1.3 - 0.3) * sunny * smoothstep(0.02, 0.5, deep) * exp(-0.35 * deep);
	}
	const float3 falls = lighting.direct.diffuse + lighting.indirect.diffuse;	// on something white here

	// Its own colour: light that comes back out of it before it is lost
	color += pool.color.rgb * falls * (1 - light_through);
	if (pool.crust > 0)
	{
		// Cooled skin in plates, with the heat between them
		const float3 at = P * 3 + Swell(P * 5) * 0.12;
		const float crack = min(Crack(at), 0.04 + Crack(at * 2.9 + 7) * 0.8);
		skin = smoothstep(0, 0.1, crack - 0.3 * sqr(1 - saturate(foam * 1.4)));
	}
	float3 glow = pool.color.rgb * pool.glow;
	if (pool.crust > 0 && pool.glow > 0)
	{
		// It is not the same heat everywhere: slag swims on it and runs along with it, and where it is thin it has cooled. What is hotter is brighter and whiter
		const float3 speed = flow.SampleLevel(sampler_linear_clamp, (P - pool.origin) / (pool.cell * pool.size), 0).xyz * pool.cell;
		const float lasts = 0.4, a = frac(GetTime() / lasts), b = frac(GetTime() / lasts + 0.5);
		const float slag = lerp(Slag(P - speed * a * lasts), Slag(P - speed * b * lasts + 3.7), abs(1 - 2 * a));
		skin *= 1 - saturate(length(speed) * 2 - 0.4);
		const float heat = saturate(1.08 - smoothstep(0.42, 0.72, slag) * 0.6 - foam * 0.3) * lerp(0.6, 1, saturate(much.x / (1.5 * pool.cell)));
		glow = pow(pool.color.rgb, lerp(1.4, 0.8, heat)) * pool.glow * lerp(0.06, 1.25, heat * heat * heat);
	}
	color += glow * (1 - dot(light_through, 1.0 / 3)) * lerp(1, 0.004, sqrt(skin));
	if (pool.crust > 0) { color = lerp(color, falls * 0.03, skin); white = 0; }
	const float facing = saturate(dot(N, V)), fresnel = 0.02 + 0.98 * pow(1 - facing, 5);
	color *= 1 - fresnel;
	color = lerp(color, falls * 0.82, white * 0.9);
	const float4 seen = Mirrored(P + N * pool.cell * 0.3, reflect(-V, N), blue_noise(p).x);
	color += lerp(lighting.indirect.specular, seen.rgb * fresnel, seen.a) * (1 - max(white, skin)) + lighting.direct.specular;
	half4 all = half4(color, 1);
	ApplyFog(length(P - camera.position), V, all);
	wet[p] = float4(saturateMediump(all).rgb * clear + murk, inside ? 1 : saturate(much.x / (0.06 * pool.cell)));
}
#endif

#ifdef PUT
Texture2D<float> front : register(t0);
Texture2D<float4> wet : register(t1);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u0);
[[vk::image_format("rg16f")]] RWTexture2D<float2> velocity : register(u1);

[numthreads(8, 8, 1)]
void main(uint2 p : SV_DispatchThreadID)
{
	p += push.from;
	ShaderCamera camera = GetCamera();
	const float4 over = wet[p];
	if (over.a <= 0) return;
	light[p] = float4(lerp(light[p].rgb, over.rgb, over.a), light[p].a);
	if (front[p] >= ARA_FAR) return;
	const RayDesc ray = CreateCameraRay(p);
	const float4 before = mul(camera.previous_view_projection, float4(ray.Origin + ray.Direction / dot(ray.Direction, camera.forward) * front[p], 1));
	const float2 now = uv_to_clipspace((p + 0.5) * camera.internal_resolution_rcp);
	velocity[p] = before.w > 0 ? clamp(((before.xy / before.w - camera.temporalaa_jitter_prev) - (now - camera.temporalaa_jitter)) * float2(0.5, -0.5), -1, 1) : 0;
}
#endif
