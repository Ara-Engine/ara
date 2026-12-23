#include "araFlat.hlsli"
// Every lamp on every cell of the light grid, with soft shadows walked through the distance field.
// Three images: all the light, and how much of it comes from the right and from above, colour by colour. That is enough for the relief of any picture.

inline float edge_at(AraFlatFrame f, float2 cell) { return map(f.field).SampleLevel(sampler_linear_clamp, cell / f.grid_size, 0).r; }

// How much of a round lamp a cell sees. Solid ground is a little clear at its skin, so its edges glow and its inside stays dark.
float seen(AraFlatFrame f, float2 from, float2 way, float far, float radius, float2 mask)
{
	float t = 0, soaked = 0;
	if (max(mask.x, mask.y) > 0.5)
	{
		const float limit = f.skin / f.cell * 5;
		for (uint i = 0; i < 16; ++i)
		{
			const float d = edge_at(f, from + way * t);
			if (d > 0.1 || t >= far) break;
			const float walk = max(0.75, -d);
			t += walk;
			soaked += walk;
			if (mask.x > 0.5 && soaked > limit) return 0;
		}
		if (mask.x <= 0.5) soaked = 0; // the lamp lights a hero whole
	}
	const float start = t, end = far - radius;
	float open = 1;
	for (uint i = 0; i < 40 && t < end; ++i)
	{
		const float d = edge_at(f, from + way * t), wide = max(0.35, radius * (t - start) / far);
		open = min(open, saturate(d / wide * 0.5 + 0.5 + saturate(1 - (t - start) * 0.5)));
		if (open <= 0) return 0;
		t += clamp(abs(d) * 0.9, 1, 96);
	}
	open = open * open * (3 - 2 * open);
	return open * exp(-soaked * f.cell / max(0.01, f.skin));
}

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	const AraFlatFrame f = load_frame();
	if (any(id.xy >= uint2(f.grid_size))) return;
	const float2 from = id.xy + 0.5, world = f.grid_corner + from * float2(1, -1) * f.cell, mask = map(f.mask)[id.xy].rg;
	const float inside = mask.x > 0.5 ? max(0, -edge_at(f, from)) * f.cell : 0;
	float3 all = f.ambient.rgb * lerp(1, exp(-inside / max(0.01, f.skin * 2)), f.ambient.w), right = 0, up = 0;
	for (uint i = 0; i < f.lights_count; ++i)
	{
		const AraFlatLight l = bindless_buffers[descriptor_index(f.lights)].Load<AraFlatLight>(f.lights_offset + i * 64);
		float2 to = l.at - world;
		float far = length(to), power = 1, reach = far;
		float3 color = l.color.rgb;
		if (l.kind == 2) { to = -l.way; reach = l.range; }
		else
		{
			if (far >= l.range) continue;
			const float x = far / l.range, fade = saturate(1 - x * x);
			power = fade * fade / (1 + 4 * x * x);
			to /= max(0.0001, far);
			if (l.kind == 1)
			{
				const float side = dot(-to, l.way);
				power *= smoothstep(cos(l.angle), cos(l.angle * (1 - l.edge)), far < 0.05 ? 1 : side);
			}
			// Far from a lamp only its deepest colour is left.
			color *= pow(saturate(color / max(0.0001, max3(color))), x * 0.7);
		}
		if (power <= 0.0005) continue;
		if (l.shadows) power *= seen(f, from, to * float2(1, -1), reach / f.cell, l.size / f.cell, mask);
		if (l.kind == 2 && !l.shadows) power *= exp(-inside / max(0.01, f.skin));
		const float3 light = color * power;
		const float lean = l.kind == 2 ? 0.8 : far / sqrt(far * far + l.height * l.height);
		all += light;
		right += light * to.x * lean;
		up += light * to.y * lean;
	}
	bindless_rwtextures[descriptor_index(push.maps.x)][id.xy] = float4(all, 1);
	bindless_rwtextures[descriptor_index(push.maps.y)][id.xy] = float4(right, 1);
	bindless_rwtextures[descriptor_index(push.maps.z)][id.xy] = float4(up, 1);
}
