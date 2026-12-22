#include "araFlat.hlsli"
// What is brighter than white bleeds: ever smaller copies, added up again on the way back. values.x: 0 first, 1 smaller, 2 larger. values.yz: output size.

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	const uint2 size = uint2(push.values.yz);
	if (any(id.xy >= size)) return;
	const Texture2D input = map(push.maps.x);
	RWTexture2D<float4> output = bindless_rwtextures[descriptor_index(push.maps.y)];
	const float2 uv = (id.xy + 0.5) / size;
	float2 texel; input.GetDimensions(texel.x, texel.y); texel = 1 / texel;
	float3 sum = 0;
	[branch]
	if (push.values.x < 2)
	{
		float total = 0;
		for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
		{
			float3 c = input.SampleLevel(sampler_linear_clamp, uv + float2(x, y) * texel * 1.5, 0).rgb;
			float w = (x == 0 ? 2 : 1) * (y == 0 ? 2 : 1);
			if (push.values.x == 0)
			{
				const float top = max3(c);
				c *= max(0, top - 0.85) / max(0.001, top);
				w /= 1 + top * 0.25; // one very bright pixel must not blink
			}
			sum += c * w; total += w;
		}
		output[id.xy] = float4(sum / total, 1);
		return;
	}
	for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
		sum += input.SampleLevel(sampler_linear_clamp, uv + float2(x, y) * texel, 0).rgb * (x == 0 ? 2 : 1) * (y == 0 ? 2 : 1);
	output[id.xy] = float4(map(push.maps.z)[id.xy].rgb + sum / 16 * 0.85, 1);
}
