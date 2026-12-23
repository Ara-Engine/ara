#include "araFlat.hlsli"
// How far every cell of the light grid is from the nearest edge of something solid, found by jumping: each cell asks its neighbours
// at half the previous distance what they know. values.x: 0 start, 1 jump by values.y, 2 finish. xy the nearest edge, zw the nearest thing a ray of bounced light can meet.

static const float NONE = -4096;

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	const AraFlatFrame f = load_frame();
	const int2 size = int2(f.grid_size), here = int2(id.xy);
	if (any(here >= size)) return;
	RWTexture2D<float4> output = bindless_rwtextures[descriptor_index(push.maps.y)];
	[branch]
	if (push.values.x == 0)
	{
		const Texture2D mask = map(f.mask), glow = map(f.glow);
		const bool full = max(mask[here].r, mask[here].g) > 0.5;
		bool edge = false;
		static const int2 around[4] = { int2(1, 0), int2(-1, 0), int2(0, 1), int2(0, -1) };
		for (uint i = 0; i < 4; ++i)
		{
			const float2 there = mask[clamp(here + around[i], 0, size - 1)].rg;
			edge = edge || (max(there.r, there.g) > 0.5) != full;
		}
		const bool meets = full || max3(glow[here].rgb) > 0.02;
		output[here] = float4(edge ? here + 0.5 : NONE, meets ? here + 0.5 : NONE);
		return;
	}
	const Texture2D input = map(push.maps.x);
	const float2 at = here + 0.5;
	float4 best = input[here];
	[branch]
	if (push.values.x == 1)
	{
		float2 near = float2(dot(best.xy - at, best.xy - at), dot(best.zw - at, best.zw - at));
		for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
		{
			if (x == 0 && y == 0) continue;
			const float4 other = input[clamp(here + int2(x, y) * push.values.y, 0, size - 1)];
			const float2 far = float2(dot(other.xy - at, other.xy - at), dot(other.zw - at, other.zw - at));
			if (far.x < near.x) { near.x = far.x; best.xy = other.xy; }
			if (far.y < near.y) { near.y = far.y; best.zw = other.zw; }
		}
		output[here] = best;
		return;
	}
	const float2 mask = map(f.mask)[here].rg;
	const float edge = min(400, length(best.xy - at)) + 0.5;
	output[here] = float4(max(mask.x, mask.y) > 0.5 ? -edge : edge, min(400, length(best.zw - at)), best.xy);
}
