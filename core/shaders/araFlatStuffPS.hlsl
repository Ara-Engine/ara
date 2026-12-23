#include "araFlatSample.hlsli"
// What the light grid knows of the world: the colour of things, what glows, and what light cannot pass.

struct Stuff { float4 color : SV_Target0; float4 glow : SV_Target1; float4 mask : SV_Target2; };

Stuff main(AraFlatVertex input)
{
	const AraSprite s = load_sprite(input.index);
	const uint kind = s.flags & 15;
	Stuff o = (Stuff)0;
	if (any(input.local < 0) || any(input.local > 1)) discard;
	float4 color;
	float3 glow;
	if (kind == KIND_DISC)
	{
		const float2 p = input.local * 2 - 1;
		color = unpack_rgba(s.color);
		color.rgb = RemoveSRGBCurve(color.rgb);
		color.a *= pow(saturate(1 - dot(p, p)), max(0.5, s.extra));
		glow = color.rgb * s.glow;
	}
	else
	{
		const AraTexel t = take(s, input.local, ddx(input.local), ddy(input.local));
		color = t.color;
		glow = s.glowmap >= 0 ? bindless_textures[NonUniformResourceIndex(s.glowmap)].SampleLevel(sampler_linear_clamp, t.uv, 0).rgb * s.glow : color.rgb * s.glow;
	}
	clip(color.a - 0.02);
	const float cover = s.flags & FLAG_ADD ? 0 : color.a;
	o.color = float4(color.rgb * color.a, cover);
	o.glow = float4(glow * color.a, cover);
	o.mask = float4(s.flags & FLAG_SOLID ? color.a : 0, s.flags & FLAG_CASTS ? color.a : 0, 0, 0);
	return o;
}
