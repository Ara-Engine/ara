#ifndef ARA_SMOKE_SHADOW_HLSLI
#define ARA_SMOKE_SHADOW_HLSLI
// What the smoke of the gases takes from the sun, see draw_gases in gas.cpp. Every gas has a tile in one picture, seen from the sun: how much smoke there is in all, where its middle is and how far it reaches from there, in metres.
static const uint ARA_SHADE_TILE = 128, ARA_SHADE_ROW = 4;

inline void AraShadeAxes(float3 sun, out float3 right, out float3 up)
{
	right = normalize(cross(sun, abs(sun.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
	up = cross(right, sun);
}
// Light that was scattered on its way still arrives in part
inline float AraSmokeThrough(float deep) { return 0.6 * exp(-deep) + 0.4 * exp(-deep * 0.22); }

inline half AraSmokeShadow(float3 P)
{
	const int list = int(GetFrame().padding_clusterlod0) - 1;	// the field has no other use
	[branch] if (list < 0) return 1;
	ByteAddressBuffer all = bindless_buffers[descriptor_index(list)];
	const uint2 head = all.Load2(0);
	const float3 sun = asfloat(all.Load3(16));
	float3 right, up;
	AraShadeAxes(sun, right, up);
	float deep = 0;
	for (uint i = 0; i < min(head.x, 8); ++i)
	{
		const float4 ball = asfloat(all.Load4(32 + i * 16));
		const float3 to = P - ball.xyz;
		const float2 at = float2(dot(to, right), dot(to, up)) / ball.w;
		const float along = dot(to, sun);
		if (any(abs(at) > 1) || along > ball.w) continue;
		const float2 pixel = float2(i % ARA_SHADE_ROW, i / ARA_SHADE_ROW) * ARA_SHADE_TILE + clamp((at * 0.5 + 0.5) * ARA_SHADE_TILE, 0.5, ARA_SHADE_TILE - 0.5);
		const float3 smoke = bindless_textures[descriptor_index(int(head.y))].SampleLevel(sampler_linear_clamp, pixel / float2(ARA_SHADE_TILE * ARA_SHADE_ROW, ARA_SHADE_TILE * 2), 0).rgb;
		deep += smoke.r * saturate((smoke.g + smoke.b - along) / (2 * smoke.b + 0.01));
	}
	return AraSmokeThrough(deep);
}
#endif
