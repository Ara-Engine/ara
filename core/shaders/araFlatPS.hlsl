#include "araFlatSample.hlsli"

float hash(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float noise(float2 p)
{
	const float2 i = floor(p), f = p - i, u = f * f * (3 - 2 * f);
	return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + 1), u.x), u.y);
}
float clouds(float2 p)
{
	float sum = 0, weight = 0.5;
	for (uint i = 0; i < 4; ++i) { sum += noise(p) * weight; p = p * 2.03 + 17.1; weight *= 0.5; }
	return sum / 0.9375;
}

// Light at a place, for a surface that leans towards n. A flat picture gets all of it, whatever side it comes from.
float3 light_at(AraFlatFrame f, float2 world, float2 n)
{
	if (f.light < 0) return f.ambient.rgb;
	const float2 uv = (world - f.grid_corner) * float2(1, -1) / f.cell / f.grid_size;
	float3 all = map(f.light).SampleLevel(sampler_linear_clamp, uv, 0).rgb;
	if (any(n)) all = max(all * 0.06, all + (n.x * map(f.light_x).SampleLevel(sampler_linear_clamp, uv, 0).rgb + n.y * map(f.light_y).SampleLevel(sampler_linear_clamp, uv, 0).rgb) * f.relief);
	// Close to a lamp its light turns white, so things keep their own colours there.
	const float strong = max3(all);
	all = lerp(all, strong, saturate((strong - 0.55) * 0.5) * 0.35);
	if (strong > 0.9) all *= (0.9 + (strong - 0.9) * 0.35) / strong; // and nothing right beside it burns out
	if (f.bands > 0)
	{
		// Light in steps, broken up by a pattern the way old games did it
		static const float grain[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
		const uint2 at = uint2(int2(floor(world / max(f.art, f.pixel) + 0.001)) & 3);
		const float top = max(0.0001, max3(all));
		const float level = sqrt(top) * f.bands, step = floor(level + (grain[at.y * 4 + at.x] + 0.5) / 16);
		all *= pow(step / f.bands, 2) / top;
	}
	return all;
}
// Places on the grid of the art's own pixels
inline float2 snap(AraFlatFrame f, float2 world) { return f.art > 0 ? (floor(world / f.art) + 0.5) * f.art : world; }

float4 water(AraFlatFrame f, AraSprite s, float2 world)
{
	// Everything drawn so far is seen twice: upside down on the surface, and a little shifted below it.
	world = snap(f, world);
	const float top = s.at.y + abs(s.up.y), one = max(f.art, f.pixel);
	const float swell = (sin(world.x * 2.1 + f.time * 1.7) * 0.5 + sin(world.x * 4.7 - f.time * 2.3) * 0.3) * s.extra * 0.06;
	const float surface = top - 2 * one + (f.art > 0 ? round(swell / one) * one : swell), deep = surface - world.y;
	if (deep < 0) return 0;
	const float ripple = sin(world.y * 26 + f.time * 2.6 + sin(world.x * 1.3 + f.time * 0.7) * 2) * saturate(deep * 1.6 + 0.15) * s.extra * 0.07;
	float2 mirror = float2(world.x + ripple, surface + deep * 0.82), under = float2(world.x + ripple * 0.5, world.y);
	if (f.art > 0) { mirror = snap(f, mirror); under = snap(f, under); }
	const float2 scale = float2(1, -1) / f.pixel / f.target_size;
	const float2 uv = (mirror - f.corner) * scale;
	const float3 above = map(f.behind).SampleLevel(sampler_linear_clamp, clamp(uv, 0.002, 0.998), 0).rgb;
	const float3 below = map(f.behind).SampleLevel(sampler_linear_clamp, (under - f.corner) * scale, 0).rgb;
	float4 tint = unpack_rgba(s.color); tint.rgb = RemoveSRGBCurve(tint.rgb);
	const float3 here = light_at(f, float2(world.x, max(world.y, surface - 0.4)), 0);
	float3 color = lerp(below, tint.rgb * here, saturate(tint.a * (0.35 + deep * 0.14)));
	const float mirrored = s.glow * saturate(1 - deep * 0.42) * smoothstep(-0.02, 0.06, uv.y);
	color = lerp(color, above * lerp(1, tint.rgb * 2, 0.25), mirrored * 0.55); // what is in the water stays visible
	const float glint = step(0.93, noise(float2(world.x * 3 + f.time * 0.6, world.y * 9 - f.time * 0.4))) * saturate(1 - deep * 0.8);
	color += here * glint * 0.18;
	if (deep < one) color = lerp(color, RemoveSRGBCurve(unpack_rgba(s.mix).rgb) * (here + 0.15), unpack_rgba(s.mix).a);
	return float4(color, 1);
}

float4 main(AraFlatVertex input) : SV_Target
{
	const AraFlatFrame f = load_frame();
	const AraSprite s = load_sprite(input.index);
	const uint kind = s.flags & 15;
	const float2 dx = ddx(input.local), dy = ddy(input.local);
	float4 color = 0;
	float3 glow = 0;
	float2 world = input.world;

	[branch]
	if (kind == KIND_IMAGE)
	{
		AraTexel t = take(s, input.local, dx, dy);
		const bool inside = all(input.local >= 0) && all(input.local <= 1);
		if (!inside) t.color.a = 0;
		color = t.color;
		float line_ = 0;
		[branch]
		if ((s.outline >> 24) > 0)
		{
			// Next to the picture, but not in it
			const float2 step_ = 1 / max(1, abs(s.uv.zw - s.uv.xy) * s.size);
			for (uint i = 0; i < 4; ++i)
			{
				const float2 l = input.local + float2(i == 0 ? step_.x : i == 1 ? -step_.x : 0, i == 2 ? step_.y : i == 3 ? -step_.y : 0);
				if (all(l > 0) && all(l < 1)) line_ = max(line_, bindless_textures[NonUniformResourceIndex(s.image)].SampleLevel(sampler_point_clamp, lerp(s.uv.xy, s.uv.zw, l), 0).a);
			}
			line_ = saturate(line_ * unpack_rgba(s.color).a - color.a);
		}
		clip(max(color.a, line_) - 0.002);
		world = s.at + s.right * (t.local.x * 2 - 1) - s.up * (t.local.y * 2 - 1);
		[branch]
		if (s.lit > 0)
		{
			float2 n = 0;
			[branch]
			if (s.normal >= 0)
			{
				n = bindless_textures[NonUniformResourceIndex(s.normal)].SampleLevel(sampler_linear_clamp, t.uv, 0).rg * 2 - 1;
				n = select(abs(n) < 0.02, 0, n);
				n = n.x * normalize(s.right) + n.y * normalize(s.up);
			}
			color.rgb *= lerp(1, light_at(f, world, n), s.lit);
		}
		if (s.glow > 0)
			glow = (s.glowmap >= 0 ? bindless_textures[NonUniformResourceIndex(s.glowmap)].SampleLevel(sampler_linear_clamp, t.uv, 0).rgb : t.color.rgb) * s.glow;
		const float4 mix_ = unpack_rgba(s.mix);
		color.rgb = lerp(color.rgb, RemoveSRGBCurve(mix_.rgb) * (1 + mix_.a), mix_.a);
		if (line_ > 0)
		{
			const float4 rim = unpack_rgba(s.outline);
			const float a = line_ * rim.a;
			color = float4((color.rgb * color.a + RemoveSRGBCurve(rim.rgb) * a) / max(0.001, color.a + a), saturate(color.a + a));
		}
	}
	else if (kind == KIND_DISC)
	{
		if (s.flags & FLAG_CRISP) world = snap(f, world);
		const float2 half_ = float2(length(s.right), length(s.up)), p = float2(dot(world - s.at, s.right / half_.x), dot(world - s.at, s.up / half_.y)) / half_;
		color = unpack_rgba(s.color);
		color.rgb = RemoveSRGBCurve(color.rgb);
		color.a *= pow(saturate(1 - dot(p, p)), max(0.5, s.extra));
		if (s.lit > 0) color.rgb *= lerp(1, light_at(f, world, 0), s.lit);
		glow = color.rgb * s.glow;
	}
	else if (kind == KIND_MIST)
	{
		// uv: size of the clouds, drift in x and y, how ragged. repeat: thick at the bottom, thick at the top.
		world = snap(f, world);
		const float2 at = world / max(0.1, s.uv.x) + s.uv.yz * f.time / max(0.1, s.uv.x);
		float thick = clouds(at * float2(0.5, 1) + clouds(at * 0.6 + f.time * 0.02) * 0.7);
		thick = lerp(1, smoothstep(0.3, 0.85, thick), s.uv.w) * lerp(s.repeat.y, s.repeat.x, smoothstep(0, 1, input.local.y));
		color = unpack_rgba(s.color);
		color.rgb = RemoveSRGBCurve(color.rgb);
		color.a = saturate(color.a * thick);
		// Bright air is thicker to the eye than dark air, which makes the shafts and the pools of light.
		const float3 here = light_at(f, world, 0);
		color.rgb *= lerp(1, here * (1 + s.extra), s.lit);
	}
	else if (kind == KIND_WATER)
	{
		return water(f, s, world);
	}
	else
	{
		color = lerp(unpack_rgba(s.color), unpack_rgba(s.mix), saturate(f.art > 0 ? (floor(input.local.y * abs(s.up.y) * 2 / f.art) + 0.5) * f.art / (abs(s.up.y) * 2) : input.local.y));
		color.rgb = RemoveSRGBCurve(color.rgb);
		if (s.lit > 0) color.rgb *= lerp(1, light_at(f, snap(f, world), 0), s.lit);
		glow = color.rgb * s.glow;
	}
	return float4((color.rgb + glow) * color.a, s.flags & FLAG_ADD ? 0 : color.a);
}
