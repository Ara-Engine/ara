#include "globals.hlsli"
#include "ShaderInterop_DDGI.h"
// Which of the light probes have their turn in this frame, see ara_turns in stage.py. The steps after this one start for them alone: most of the twenty thousand wait, and starting work for
// each only to find that out took longer than all the rays.
PUSHCONSTANT(push, DDGIPushConstants);
RWStructuredBuffer<uint> turns : register(u0); // for how many probes, as the groups to be started, and from the fifth number on which

[numthreads(64, 1, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const uint probe = DTid.x;
	bool mine = probe < GetScene().ddgi.probe_count;
	[branch] if (mine)
	{
		const DDGIProbe known = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)][probe];
		const uint age = push.frameIndex == 0 ? 0 : ara_age(known, ddgi_probe_coord(probe));
		mine = (probe + push.frameIndex) % ara_turns(push.rayCount, known, age, push.newTurns) == 0;
	}
	const uint all = WaveActiveCountBits(mine), own = WavePrefixCountBits(mine); uint begin = 0;
	if (WaveIsFirstLane() && all > 0) InterlockedAdd(turns[0], all, begin);
	begin = WaveReadLaneFirst(begin);
	if (mine) turns[4 + begin + own] = probe;
}
