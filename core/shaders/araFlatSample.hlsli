#include "araFlat.hlsli"

struct AraTexel { float4 color; float2 uv; float2 local; };

// Where in the image a point of the shape is. Repeated pictures start over.
inline float2 image_uv(AraSprite s, float2 local) { return lerp(s.uv.xy, s.uv.zw, frac(local * s.repeat - 1e-6 * (local >= 1))); }

// One colour of a sprite. Crisp art keeps hard pixels at any size and angle, softened only over the one screen pixel where two of them meet.
AraTexel take(AraSprite s, float2 local, float2 dx, float2 dy)
{
	AraTexel t;
	t.color = unpack_rgba(s.color);
	t.color.rgb = RemoveSRGBCurve(t.color.rgb);
	t.local = local;
	t.uv = 0;
	if (s.image < 0)
		return t;
	const float2 rect = s.uv.zw - s.uv.xy;
	const float2 low = min(s.uv.xy, s.uv.zw), high = max(s.uv.xy, s.uv.zw);
	float2 uv = all(s.repeat == 1) ? lerp(s.uv.xy, s.uv.zw, local) : image_uv(s, local);
	const float2 ux = dx * rect * s.repeat, uy = dy * rect * s.repeat;
	Texture2D image = bindless_textures[NonUniformResourceIndex(s.image)];
	const float2 half_texel = 0.5 / s.size;
	if (s.flags & FLAG_CRISP)
	{
		const float2 p = uv * s.size, wide = max(1e-4, (abs(ux) + abs(uy)) * s.size), seam = floor(p + 0.5);
		if (max(wide.x, wide.y) < 1.5)
			uv = (seam + clamp((p - seam) / wide, -0.5, 0.5)) / s.size;
		uv = clamp(uv, low + half_texel, high - half_texel);
		t.color *= image.SampleLevel(sampler_linear_clamp, uv, 0);
		// Light falls on whole pixels of the art.
		const float2 centre = (floor(p) + 0.5) / s.size;
		if (all(s.repeat == 1)) t.local = (centre - s.uv.xy) / rect;
		t.uv = clamp(centre, low + half_texel, high - half_texel);
	}
	else
	{
		uv = clamp(uv, low + half_texel, high - half_texel);
		t.color *= image.SampleGrad(sampler_linear_clamp, uv, ux, uy);
		t.uv = uv;
	}
	return t;
}
