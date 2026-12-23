// Shadows of the clouds: how much of them lies between each point of a slanted plane and the sun. See araClouds.hlsli for their shape.
#include "globals.hlsli"
#include "skyAtmosphere.hlsli"
#include "ShaderInterop_Postprocess.h"
#include "araClouds.hlsli"

PUSHCONSTANT(postprocess, PostProcess);

Texture3D<float4> texture_shapeNoise : register(t0);
Texture3D<float4> texture_detailNoise : register(t1);
Texture2D<float4> texture_weatherMapFirst : register(t3);

RWTexture2D<float4> texture_render : register(u0);

[numthreads(POSTPROCESS_BLOCKSIZE, POSTPROCESS_BLOCKSIZE, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	AraLayer s = AraSkyLayer();
	float3 o = reconstruct_position((id.xy + 0.5) * postprocess.resolution_rcp, 1, GetFrame().cloudShadowLightSpaceMatrixInverse), L = GetSunDirection();
	float2 span; float last = 0, sum = 0, inside = 0;
	if (AraCloudSpan(s, o, L, span) && span.x < GetFrame().cloudShadowFarPlaneKm * SKY_UNIT_TO_M)
	{
		const float least = max(50, (span.y - span.x) / 24);
		for (float t = span.x + least * 0.5; t < span.y;)
		{
			float3 p = o + L * t; float h = AraCloudHeight(s, p); float roof, notch;
			float d = AraCloudBody(s, texture_weatherMapFirst, p, h, L, roof);
			if (d > 0) d = AraCloudShape(s, texture_shapeNoise, texture_detailNoise, p, h, d, 1, false, notch);
			if (d <= 0) { t += max(-d * 0.6, least); continue; }
			sum += AraCloudThick(s, d, h) * least; inside += least; last = t;
			t += least;
		}
	}
	// Distance to the side of the clouds that faces the sun, mean extinction, and all of it
	texture_render[id.xy] = float4(last * M_TO_SKY_UNIT, sum / max(1, inside), sum, 1);
}
