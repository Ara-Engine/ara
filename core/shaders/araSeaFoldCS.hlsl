#include "globals.hlsli"
#include "ShaderInterop_Ocean.h"
#include "araSea.hlsli"

// Slopes, foam and folding of the sea. Built on the renderer's oceanUpdateGradientFoldingCS (MIT, Turanszkij), which has no foam that lasts.
Texture2D<float4> displacement : register(t0);
RWTexture2D<float4> output : register(u0);

[numthreads(OCEAN_COMPUTE_TILESIZE, OCEAN_COMPUTE_TILESIZE, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const uint mask = xOceanOutWidth - 1;
	const float3 left = displacement[uint2((DTid.x - 1) & mask, DTid.y)].xyz, right = displacement[uint2((DTid.x + 1) & mask, DTid.y)].xyz;
	const float3 back = displacement[uint2(DTid.x, (DTid.y - 1) & mask)].xyz, front = displacement[uint2(DTid.x, (DTid.y + 1) & mask)].xyz;
	const float2 gradient = { left.z - right.z, back.z - front.z };
	const float2 Dx = (right.xy - left.xy) * 0.5 * xOceanGridLen, Dy = (front.xy - back.xy) * 0.5 * xOceanGridLen;
	const float fold = max(0, 1 - (1 + Dx.x) * (1 + Dy.y) + Dx.y * Dy.x);

	// Crests that fold more than others break into foam. The higher the sea, the more of them do. The foam then fades over seconds.
	const float usual = xOceanChoppyScale * AraSeaSteepness();
	const float rare = clamp(2.75 - 0.55 * log(max(0.05, AraSeaHeight())), 1.7, 5);
	const float fresh = smoothstep(rare - 0.4, rare + 0.6, fold / max(0.02, usual));
	const float foam = max(fresh, output[DTid.xy].b * exp(-GetDeltaTime() * 0.55) - GetDeltaTime() * 0.03);
	output[DTid.xy] = float4(gradient, saturate(foam), fold);
}
