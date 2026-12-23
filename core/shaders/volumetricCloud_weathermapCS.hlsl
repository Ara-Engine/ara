// The map of the sky for araClouds.hlsli, drawn once. It repeats after 48 km.
// Red: where clouds are, see AraSkyLayer for how much of it lies above a value. Green: how high they get. Blue: the most red within 1200 metres, so that rays can leap. Alpha: streaks of ice high above.
#include "globals.hlsli"
#include "araNoise.hlsli"
#include "ShaderInterop_Postprocess.h"

PUSHCONSTANT(postprocess, PostProcess);

RWTexture2D<float4> output : register(u0);

[numthreads(16, 16, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	uint2 size; output.GetDimensions(size.x, size.y);
	if (postprocess.params0.x)
	{
		float most = 0;
		for (int y = -26; y <= 26; y += 2) for (int x = -26; x <= 26; x += 2)
			most = max(most, output[(id.xy + size + int2(x, y)) % size].r);
		output[id.xy] = float4(output[id.xy].rg, most + 0.004, output[id.xy].a);
		return;
	}
	float2 p = (id.xy + 0.5) / size;
	float2 bend = float2(AraFbm(float3(p, 0.13), 9, 3), AraFbm(float3(p, 0.47), 9, 3)) * 0.012;
	float2 q = frac(p + bend + 1);
	// Large heaps with smaller ones around them, in groups
	float a = AraCells(float3(q, 0.5 / 17), 17), b = AraCells(float3(q, 3.5 / 37), 37), c = AraCells(float3(q, 7.5 / 71), 71);
	float heap = max(max(1 - a * a * 1.1, 0.85 - b * b), max(0, 0.62 - c * c * 0.9));
	float where = heap + AraFbm(float3(p, 0.71), 5, 4) * 0.3 + AraFbm(float3(p, 0.29), 30, 2) * 0.08;
	// Threads that are drawn out along x and curl at their ends, in loose fields
	float2 curl = float2(AraFbm(float3(p, 0.17), 6, 3), AraFbm(float3(p, 0.53), 6, 3)) * 0.05, r = frac(p + curl + 1);
	float field = saturate(0.5 + AraFbm(float3(p, 0.83), 4, 3) * 1.3), thread = 0.5 + 0.5 * AraFbm(float3(r.x, frac(r.y * 6), 0.37), 8, 5);
	float ice = field * field * saturate(thread * 1.9 - 0.35) * (0.6 + 0.8 * saturate(0.5 + AraFbm(float3(r.x, frac(r.y * 3), 0.59), 40, 3)));
	output[id.xy] = float4(mad(where, 0.6, 0.15), saturate(0.5 + AraFbm(float3(p, 0.91), 7, 2) * 1.1), 0, 1 - exp(-ice * 0.9));
}
