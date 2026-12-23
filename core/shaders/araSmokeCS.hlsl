#include "globals.hlsli"
#ifdef MARCH
#include "shadingHF.hlsli"
#endif
#include "raytracingHF.hlsli"
#include "araGas.hlsli"
// A gas on the screen: MARCH goes through it for one pixel of four, PUT lays that over the picture
struct AraSmokePush { uint2 from; float2 size; float moved; };	// the corner of the part of the screen where the gas is, in small pixels; one of them; how many seconds passed for it since the last picture
PUSHCONSTANT(push, AraSmokePush);

#ifdef MARCH
StructuredBuffer<AraGas> gases : register(t0);
Texture3D<float4> matter : register(t1);
Texture3D<float4> lit : register(t2);
StructuredBuffer<uint> kept : register(t3);
Texture3D<float4> speed : register(t4);
RWTexture2D<float4> smoke : register(u0);	// its light, and how much of what is behind it gets through
RWTexture2D<float> behind : register(u1);	// how far it could look
RWTexture2D<float2> drift : register(u2);	// which way it came since the last picture, for what adds the pictures up. Beyond 5 where there is hardly any

[numthreads(8, 8, 1)]
void main(uint2 p : SV_DispatchThreadID)
{
	p += push.from;
	ShaderCamera camera = GetCamera();
	const AraGas gas = gases[0];
	const float2 uv = (p + 0.5) * push.size;
	if (any(uv > 1 + push.size)) return;
	const uint2 full = min(uint2(uv * camera.internal_resolution), camera.internal_resolution - 1);
	const RayDesc ray = CreateCameraRay(full);
	const float ahead = compute_lineardepth(texture_depth.SampleLevel(sampler_point_clamp, uv, 0));
	behind[p] = ahead;
	drift[p] = 9;
	const float slant = dot(ray.Direction, camera.forward);
	// In cells from here on
	const float3 o = (ray.Origin - gas.origin) / gas.cell, d = ray.Direction;
	const float3 a = -o / d, b = (gas.size - o) / d, near = min(a, b), far = max(a, b);
	const float first = max(0, max(near.x, max(near.y, near.z))), last = min(ahead / slant / gas.cell, min(far.x, min(far.y, far.z)));
	if (last <= first) { smoke[p] = float4(0, 0, 0, 1); return; }
	const float stride = max(0.7, (last - first) / 110);
	float t = first + stride * blue_noise(full).x;
	float3 light = 0;
	float through = 1, depth = 0, weight = 0, shines = 0;
	for (uint i = 0; i < 130 && t < last && through > 0.01; ++i)
	{
		const float3 at = o + d * t;
		const int3 block = int3(at) / 4;
		if (kept[(block.z * gas.blocks.y + block.y) * gas.blocks.x + block.x] < 3) { t += max(stride, 3); continue; }
		const float4 m = matter.SampleLevel(sampler_linear_clamp, at / gas.size, 0);
		const float rim = AraRim(gas, at), dense = m.x * rim * gas.thick * gas.cell * stride;
		const float3 flame = AraFlame(m.y, gas.flame) * gas.bright * rim;
		if (dense > 0.0005 || any(flame > 0.001))
		{
			const float lost = 1 - exp(-dense);
			const float3 glows = flame * stride * gas.cell * 2.2;
			light += through * (lit.SampleLevel(sampler_linear_clamp, at / (2 * ceil(gas.size * 0.5)), 0).rgb * gas.color * lost + glows * (1 - lost * 0.5));
			shines += through * max3(glows);
			depth += t * through * (lost + 0.02);
			weight += through * (lost + 0.02);
			through *= 1 - lost;
		}
		t += stride;
	}
	if (weight > 0)
	{
		const float3 at = o + d * (depth / weight);
		if (1 - through + shines > 0.5)	// otherwise what is behind it counts, or that would smear
		{
			const float3 P = gas.origin + at * gas.cell, flow = speed.SampleLevel(sampler_linear_clamp, (at + 0.5) / gas.size, 0).xyz * gas.cell;
			const float4 before = mul(camera.previous_view_projection, float4(P - flow * push.moved, 1)), now = mul(camera.view_projection, float4(P, 1));
			if (before.w > 0) drift[p] = clamp(((before.xy / before.w - camera.temporalaa_jitter_prev) - (now.xy / now.w - camera.temporalaa_jitter)) * float2(0.5, -0.5), -1, 1);
		}
		const half4 fog = GetFog(depth / weight * gas.cell, camera.position, ray.Direction);	// as far as it hides what is behind it
		light = lerp(light, fog.rgb * (1 - through), fog.a);
	}
	smoke[p] = float4(saturateMediump(light), through);
}
#endif

#ifdef PUT
Texture2D<float4> smoke : register(t0);
Texture2D<float> behind : register(t1);
Texture2D<float2> drift : register(t2);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u0);
[[vk::image_format("rg16f")]] RWTexture2D<float2> velocity : register(u1);

[numthreads(8, 8, 1)]
void main(uint2 p : SV_DispatchThreadID)
{
	p += push.from * 2;
	ShaderCamera camera = GetCamera();
	if (any(p >= camera.internal_resolution)) return;
	const float2 uv = (p + 0.5) * camera.internal_resolution_rcp, q = uv / push.size - 0.5;
	const float own = compute_lineardepth(texture_depth[p]);
	const int2 c = floor(q);
	const float2 f = q - c;
	float4 sum = 0;
	float weights = 1e-5;
	for (int i = 0; i < 4; ++i)	// only from those that look as far, so that nothing gets a fringe
	{
		const int2 o = int2(i & 1, i >> 1), s = max(c + o, 0);
		const float w = (o.x ? f.x : 1 - f.x) * (o.y ? f.y : 1 - f.y) / (0.02 + abs(behind[s] - own) / own);
		sum += smoke[s] * w;
		weights += w;
	}
	sum /= weights;
	if (sum.a >= 0.9995 && all(sum.rgb <= 0.0005)) return;
	light[p] = float4(light[p].rgb * sum.a + sum.rgb, light[p].a);
	const float2 way = drift[min(p / 2, uint2(1 / push.size))];
	if (way.x < 5) velocity[p] = way;
}
#endif
