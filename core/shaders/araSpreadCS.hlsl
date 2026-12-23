#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#include "araOnce.hlsli"
PUSHCONSTANT(push, AraOncePush);
RWByteAddressBuffer counts : register(u0);

#ifdef STARTS
// Where each list begins: right behind the one before
[numthreads(1, 1, 1)]
void main()
{
	uint start = 0;
	for (uint i = 1; i < push.lists; ++i)
	{
		const uint many = counts.Load(ARA_AT_COUNT + i * 4);
		counts.Store(ARA_AT_START + i * 4, start);
		counts.Store(i * 12, (many + 15) / 16);
		start += many;
	}
}
#else
// Put the groups of four pixels into the lists of their materials, see araOnce.hlsli
Texture2D<uint> chosen : register(t0);
RWStructuredBuffer<uint> lists : register(u1);

[numthreads(64, 1, 1)]
void main(uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
	const uint2 pixel = group.xy * 8 + remap_lane_quads(lane);
	const uint list = chosen[pixel];
	bool speaks = AraSpeaks(lane, list);
	while (speaks)
	{
		const uint now = WaveReadLaneFirst(list);
		[branch] if (list == now)
		{
			const uint many = WaveActiveCountBits(true), mine = WavePrefixCountBits(true);
			uint at = 0;
			if (WaveIsFirstLane()) counts.InterlockedAdd(ARA_AT_START + now * 4, many, at);
			lists[WaveReadLaneFirst(at) + mine] = pack_pixel(pixel / 2);
			speaks = false;
		}
	}
}
#endif
