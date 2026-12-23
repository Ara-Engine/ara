#include "globals.hlsli"
// Fog of war over the finished picture: how dark it is over every place of the land, seen from above. See draw_shroud in view.cpp and Shroud in WorldMap.cs.
struct AraShroudPush { float4x4 to_world; float4 area; int depth, map; uint color; };
PUSHCONSTANT(push, AraShroudPush);

// Four samples that weigh like a cubic spline, so the squares of the map do not show
float Smooth(Texture2D<float4> map, float2 uv)
{
	float2 size; map.GetDimensions(size.x, size.y);
	const float2 p = uv * size - .5, i = floor(p), f = p - i, g = 1 - f;
	const float2 w0 = g * g * g / 6, w1 = (4 - 6 * f * f + 3 * f * f * f) / 6, w3 = f * f * f / 6, w2 = 1 - w0 - w1 - w3;
	const float2 a = w0 + w1, b = w2 + w3, from = (i - .5 + w1 / a) / size, to = (i + 1.5 + w3 / b) / size;
	return a.y * (a.x * map.SampleLevel(sampler_linear_clamp, from, 0).a + b.x * map.SampleLevel(sampler_linear_clamp, float2(to.x, from.y), 0).a)
		+ b.y * (a.x * map.SampleLevel(sampler_linear_clamp, float2(from.x, to.y), 0).a + b.x * map.SampleLevel(sampler_linear_clamp, to, 0).a);
}

float4 main(float4 at : SV_Position, float2 uv : TEXCOORD) : SV_Target
{
	const float raw = bindless_textures_float[descriptor_index(push.depth)].SampleLevel(sampler_point_clamp, uv, 0);
	if (raw == 0) return 0; // the sky
	const float4 p = mul(push.to_world, float4(uv_to_clipspace(uv), raw, 1));
	const float2 land = (p.xz / p.w - push.area.xy) * push.area.zw;
	return float4(unpack_rgba(push.color).rgb, Smooth(bindless_textures[descriptor_index(push.map)], float2(land.x, 1 - land.y)));
}
