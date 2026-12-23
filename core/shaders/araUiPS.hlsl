#include "araUi.hlsli"

float rounded_box(float2 p, float2 half_size, float4 radius)
{
	float r = p.x < 0 ? (p.y < 0 ? radius.x : radius.w) : (p.y < 0 ? radius.y : radius.z);
	r = min(r, min(half_size.x, half_size.y));
	float2 d = abs(p) - half_size + r;
	return min(max(d.x, d.y), 0) + length(max(d, 0)) - r;
}

// The soft dark edge under light letters: how much of the letter lies within q.soft pixels. Its neighbours in the atlas do not count.
float halo(AraQuad q, float2 p, float2 size)
{
	float sum = 0, total = 0;
	for (uint i = 0; i < 20; ++i)
	{
		float far = sqrt((i + 0.5) / 20), s, c;
		sincos(i * 2.399963, s, c);
		float2 t = (p + float2(c, s) * far * q.soft) / size + 0.5;
		float weight = 1 - far * far * 0.8;
		total += weight;
		if (all(t >= 0) && all(t <= 1))
			sum += weight * bindless_textures[NonUniformResourceIndex(q.image)].SampleLevel(sampler_linear_clamp, lerp(q.uv.xy, q.uv.zw, t), 0).r;
	}
	return saturate(sum / total * 2.2);
}

float4 main(AraUiVertex input) : SV_Target
{
	AraQuad q = load_quad(input.index);
	float2 pixel = input.pos.xy;
	if (any(pixel < q.clip.xy) || any(pixel > q.clip.zw))
		discard;
	float2 p = input.local;
	float2 half_size = abs(q.rect.zw) * 0.5;
	float2 t = saturate(p / max(half_size * 2, 0.0001) + 0.5);
	float4 color = lerp(q.color, q.color2, t.y);
	float cover = 1;
	if (q.kind == 0 || q.kind == 5 || q.kind == 1)
	{
		float d = rounded_box(p, half_size, q.radius);
		float edge = max(0.5, q.soft);
		cover = q.soft > 0 ? smoothstep(edge, -edge, d) : saturate(0.5 - d);
		if (q.border > 0)
			cover *= saturate(0.5 + d + q.border);
		if (q.kind == 1 && q.image >= 0)
		{
			float2 uv = lerp(q.uv.xy, q.uv.zw, t);
			float2 size;
			bindless_textures[NonUniformResourceIndex(q.image)].GetDimensions(size.x, size.y);
			float2 wide = max(abs(q.uv.zw - q.uv.xy) * size / max(half_size * 2, 1e-4), 1e-4); // texels in a screen pixel
			float level = 0;
			if (q.border == -1) // pixel art: whole texels, softened only where a screen pixel lies across two of them
			{
				float2 at = uv * size, seam = floor(at + .5);
				uv = (seam + clamp((at - seam) / wide, -.5, .5)) / size;
			}
			else if ((level = max(0, log2(max(wide.x, wide.y)) - 0.5)) > 0) // smaller than it was painted. A part of a picture does not blend with its neighbours
			{
				float2 inside = min(0.5 * exp2(ceil(level)) / size, abs(q.uv.zw - q.uv.xy) * 0.5);
				uv = clamp(uv, min(q.uv.xy, q.uv.zw) + inside, max(q.uv.xy, q.uv.zw) - inside);
			}
			float4 image = bindless_textures[NonUniformResourceIndex(q.image)].SampleLevel(sampler_linear_clamp, uv, level);
			if (q.border == -2) // filmed by a camera: real brightness, which needs an exposure and a curve of its own
			{
				float3 mean = 0;
				for (uint i = 0; i < 9; ++i)
					mean += min(bindless_textures[NonUniformResourceIndex(q.image)].SampleLevel(sampler_linear_clamp, 0.25 + float2(i % 3, i / 3) * 0.25, 5).rgb, 4) / 9;
				float3 x = image.rgb * 0.3 / max(0.02, dot(mean, float3(0.3, 0.59, 0.11)));
				x = saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14));
				image = float4(pow(x, 1 / 2.2), 1);
			}
			color *= image;
		}
		if (q.kind == 5 && push.blur >= 0)
		{
			float3 back = bindless_textures[descriptor_index(push.blur)].SampleLevel(sampler_linear_clamp, (pixel - push.scene.xy) * push.scene.zw, 0).rgb;
			color.rgb = lerp(saturate(back), color.rgb, color.a);
			color.a = q.uv.x;
		}
	}
	else if (q.kind == 2)
	{
		if (q.image < 0)
			cover = 0;
		else if (q.soft > 0)
			cover = halo(q, p, half_size * 2);
		else
		{
			cover = bindless_textures[NonUniformResourceIndex(q.image)].SampleLevel(sampler_linear_clamp, lerp(q.uv.xy, q.uv.zw, t), 0).r;
			cover = pow(cover, lerp(1, 0.78, dot(color.rgb, float3(0.3, 0.6, 0.1)))); // light letters look thinner than dark ones
		}
	}
	else if (q.kind == 3)
	{
		// Arc: uv = start, sweep, thickness, round ends. Angles run clockwise from the top.
		float r = min(half_size.x, half_size.y) - q.uv.z * 0.5;
		float middle = q.uv.x + q.uv.y * 0.5, reach = abs(q.uv.y) * 0.5;
		float s, c;
		sincos(middle, s, c);
		float2 v = float2(p.x * c + p.y * s, p.x * s - p.y * c); // middle of the arc points along +y
		float a = atan2(v.x, v.y);
		float along = abs(a) - reach;
		float2 tip = float2(sin(reach), cos(reach)) * r;
		float ends = q.uv.w > 0 ? length(float2(abs(v.x), v.y) - tip) - q.uv.z * 0.5 : max(abs(length(p) - r) - q.uv.z * 0.5, along * r);
		float d = along <= 0 ? abs(length(p) - r) - q.uv.z * 0.5 : ends;
		cover = q.soft > 0 ? smoothstep(q.soft, -q.soft, d) : saturate(0.5 - d);
		color = lerp(q.color, q.color2, saturate(a / max(0.0001, reach * 2) + 0.5));
	}
	else if (q.kind == 4)
	{
		float2 d = q.rect.zw - q.rect.xy;
		float reach = length(d) * 0.5, thick = q.border * 0.5;
		float dist = length(float2(max(abs(p.x) - reach, 0), p.y)) - thick;
		cover = saturate(0.5 - dist);
		color = lerp(q.color, q.color2, saturate(p.x / max(0.0001, reach * 2) + 0.5));
	}
	else if (q.kind == 6)
	{
		// Outline of the highlighted objects: covered nearby, but not here.
		cover = 0;
		if (push.mask >= 0)
		{
			Texture2D mask = bindless_textures[descriptor_index(push.mask)];
			float here = mask.SampleLevel(sampler_linear_clamp, (pixel - push.scene.xy) * push.scene.zw, 0).r;
			for (uint i = 0; i < 16; ++i)
			{
				float s, c;
				sincos(i * 0.3926991, s, c);
				cover = max(cover, mask.SampleLevel(sampler_linear_clamp, (pixel + float2(c, s) * q.border - push.scene.xy) * push.scene.zw, 0).r);
			}
			cover *= 1 - here * 0.93;
		}
	}
	float alpha = color.a * cover;
	// Slow gradients on a dark ground would show steps
	float noise = (q.kind != 2 && any(q.color != q.color2)) || q.kind == 1 ? frac(52.9829189 * frac(dot(floor(pixel), float2(0.06711056, 0.00583715)))) - 0.5 : 0;
	return float4(color.rgb * alpha + noise / 255 * alpha, q.additive ? 0 : alpha);
}
