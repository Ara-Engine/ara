// The billows of the clouds, drawn once. See araClouds.hlsli.
#include "globals.hlsli"
#include "araNoise.hlsli"

RWTexture3D<float4> output : register(u0);

[numthreads(8, 8, 8)]
void main(uint3 id : SV_DispatchThreadID)
{
	uint3 size; output.GetDimensions(size.x, size.y, size.z);
	float3 p = (id + 0.5) / size;
	float3 bend = float3(AraFbm(p, 4, 2), AraFbm(p + 0.31, 4, 2), AraFbm(p + 0.63, 4, 2)); // or the billows sit in rows like eggs
	float bulk = saturate(0.5 + 0.7 * AraFbm(p, 3, 3)), heaps = AraHeaps(frac(p + bend * 0.07 + 1), 5);
	output[id] = float4(saturate(heaps * 0.75 + bulk * 0.25), bulk, saturate(0.5 + 0.5 * AraFbm(p, 12, 3)), heaps);
}
