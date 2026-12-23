#include "araFlat.hlsli"
// Light from everything that glows, and light that lit ground gives back, by radiance cascades: many probes that look a short way in few
// directions, and ever fewer probes that look ever farther in more directions. The cost is the same however many things glow.
// values.x: level, or -1 to add the result to the light of the lamps. values.y: number of levels. maps: next level, output, and x and y for the last step.

static const float FIRST = 3; // cells that the first level looks

float3 shine(AraFlatFrame f, float2 cell)
{
	const float2 uv = cell / f.grid_size;
	float3 light = map(f.glow).SampleLevel(sampler_linear_clamp, uv, 0).rgb;
	if (f.bounce > 0 && map(f.mask).SampleLevel(sampler_point_clamp, uv, 0).r > 0.5)
		light += map(f.stuff).SampleLevel(sampler_linear_clamp, uv, 0).rgb * map(f.direct).SampleLevel(sampler_linear_clamp, uv, 0).rgb * f.bounce;
	return light;
}

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	const AraFlatFrame f = load_frame();
	const uint2 size = uint2(f.grid_size);
	if (any(id.xy >= size)) return;
	const int level = push.values.x;
	const Texture2D next = map(push.maps.x);
	RWTexture2D<float4> output = bindless_rwtextures[descriptor_index(push.maps.y)];
	[branch]
	if (level < 0)
	{
		// The ground's skin sees what the air in front of it sees.
		float2 at = id.xy + 0.5;
		const float4 field = map(f.field)[id.xy];
		float share = 1;
		if (field.r < 0)
		{
			const float2 out_ = field.zw - at;
			at = field.zw + out_ / max(0.5, length(out_)) * 2.5;
			if (map(f.mask)[id.xy].r > 0.5) share = exp(field.r * f.cell / max(0.01, f.skin));
		}
		const float2 probes = f.grid_size / 2, p = clamp(at / 2, 0.5, probes - 0.5);
		float3 all = 0, right = 0, up = 0;
		for (uint i = 0; i < 4; ++i)
		{
			const float3 light = next.SampleLevel(sampler_linear_clamp, (float2(i & 1, i >> 1) * probes + p) / f.grid_size, 0).rgb;
			float s, c;
			sincos((i + 0.5) * PI / 2, s, c);
			all += light; right += light * c; up -= light * s;
		}
		const float k = share * 0.25 * 4;
		output[id.xy] = float4(map(f.direct)[id.xy].rgb + all * k, 1);
		bindless_rwtextures[descriptor_index(push.maps.z)][id.xy] = float4(map(push.values.z)[id.xy].rgb + right * k, 1);
		bindless_rwtextures[descriptor_index(push.maps.w)][id.xy] = float4(map(push.values.w)[id.xy].rgb + up * k, 1);
		return;
	}
	const uint side = 2u << level, turns = side * side;
	const uint2 probes = size / side, tile = id.xy / probes, probe = id.xy % probes;
	const uint turn = tile.y * side + tile.x;
	const float2 at = (probe + 0.5) * side;
	float s, c;
	sincos((turn + 0.5) * 2 * PI / turns, s, c);
	const float2 way = float2(c, s);
	const float longer = pow(4, level), start = FIRST * (longer - 1) / 3, end = FIRST * (longer * 4 - 1) / 3;
	float3 light = 0;
	bool open = true;
	float t = start;
	for (uint i = 0; i < 20 && t < end; ++i)
	{
		const float2 p = at + way * t;
		if (any(p < 0) || any(p >= f.grid_size)) break;
		const float d = map(f.field).SampleLevel(sampler_linear_clamp, p / f.grid_size, 0).g;
		if (d < 0.6) { light = shine(f, p); open = false; break; }
		t += max(0.6, d * 0.95);
	}
	if (open && level + 1 < push.values.y)
	{
		const uint side2 = side * 2;
		const float2 probes2 = f.grid_size / side2, p = clamp(at / side2, 0.5, probes2 - 0.5);
		for (uint i = 0; i < 4; ++i)
		{
			const uint k = turn * 4 + i;
			light += next.SampleLevel(sampler_linear_clamp, (float2(k % side2, k / side2) * probes2 + p) / f.grid_size, 0).rgb * 0.25;
		}
	}
	output[id.xy] = float4(light, 1);
}
