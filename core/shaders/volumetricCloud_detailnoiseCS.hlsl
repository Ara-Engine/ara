// The small lobes on the billows (red) and the torn shreds at their bases (green), drawn once. See araClouds.hlsli.
#include "globals.hlsli"
#include "araNoise.hlsli"

RWTexture3D<float4> output : register(u0);

[numthreads(8, 8, 8)]
void main(uint3 id : SV_DispatchThreadID)
{
	uint3 size; output.GetDimensions(size.x, size.y, size.z);
	float3 p = (id + 0.5) / size;
	float3 bend = float3(AraFbm(p, 5, 2), AraFbm(p + 0.31, 5, 2), AraFbm(p + 0.63, 5, 2));
	float heaps = AraHeaps(frac(p + bend * 0.06 + 1), 4), shreds = abs(AraFbm(p, 4, 3));
	output[id] = float4(heaps, saturate(1 - shreds * 1.8), 0, 0);
}
