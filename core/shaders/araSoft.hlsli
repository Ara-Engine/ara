#ifndef ARA_SOFT_HLSLI
#define ARA_SOFT_HLSLI
// Shadows of lamps that have a size: sharp where things touch, softer the farther the shadow falls. After Percentage-Closer Soft Shadows by Randima Fernando.
// size: metres of the lamp to the sides of its map, map: from the world to the map, at: the place in the map with its depth, deep: metres that it lies ahead of the lamp.
inline half3 AraSoftShadow(in ShaderEntity light, in Surface surface, float2 size, float4x4 map, float3 at, float2 uv, float deep)
{
#if defined(DISABLE_SOFT_SHADOWMAP) || defined(TRANSPARENT)
	return shadow_2D(light, at.z, uv, 0, surface.pixel);
#else
	const float zoom = length(map[0].xyz);
	const float2 texel = 1 / (light.shadowAtlasMulAdd.xy * GetFrame().shadow_atlas_resolution), across = size * zoom * 0.5;
	const float2 search = min(across * 0.5 * 2 / deep, 0.12); // as far as something a third of the way from the lamp could reach
	[branch]
	if (max(search.x / texel.x, search.y / texel.y) < 2)
		return shadow_2D(light, at.z, uv, 0, surface.pixel);

	// The depth in the map is linear in 1 / distance, and so is that of a flat surface across the map. Its slope keeps a wall from shading itself
	const float flat = dot(map[2].xyz, map[3].xyz), near = map[2].w - flat * map[3].w, facing = dot(surface.facenormal, surface.P - light.position);
	const float2 slope = abs(facing) > 0.001 ? near / (facing * zoom) * float2(dot(surface.facenormal, map[0].xyz), -dot(surface.facenormal, map[1].xyz)) / zoom * 2 : 0;

	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)];
	const float4 border = shadow_border_clamp(light, 0);
	const float2 scale = light.shadowAtlasMulAdd.xy, base = mad(uv, scale, light.shadowAtlasMulAdd.zw);
	const half2x2 turn = dither_rot2x2(surface.pixel + GetTemporalAASampleRotation());
	const float2x2 golden = float2x2(-0.737369, -0.675490, 0.675490, -0.737369);
	const float slack = near * 0.004 / (deep * deep); // 4 mm
	float2 way = turn[0];
	float found = 0, sum = 0;
	uint i;
	for (i = 0; i < 8; ++i)
	{
		const float2 offset = way * sqrt((i + 0.5) / 8) * search;
		const float depth = atlas.SampleLevel(sampler_point_clamp, clamp(mad(offset, scale, base), border.xy, border.zw), 0).r;
		const float over = depth - at.z - dot(slope, offset);
		if (over > slack)
		{
			++found;
			sum += over;
		}
		way = mul(golden, way);
	}
	half3 shadow = atlas.SampleCmpLevelZero(sampler_cmp_depth, base, at.z).r;
	[branch]
	if (found > 0 && (found < 8 || shadow.r > 0)) // most places lie all in the light or all in the shadow
	{
		const float2 spread = clamp(across * sum / (found * near) * 0.5, texel * 1.5, search * 1.5);
		float lit = 0;
		for (i = 0; i < 12; ++i)
		{
			const float2 offset = way * sqrt((i + 0.5) / 12) * spread;
			lit += atlas.SampleCmpLevelZero(sampler_cmp_depth, clamp(mad(offset, scale, base), border.xy, border.zw), at.z + dot(slope, offset)).r;
			way = mul(golden, way);
		}
		shadow = lit / 12;
	}
#ifndef DISABLE_TRANSPARENT_SHADOWMAP
	Texture2D<half4> colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	const half4 tint = colours.SampleLevel(sampler_linear_clamp, base, 0);
	shadow *= lerp(1, tint.rgb, step((half)at.z, tint.a));
#endif
	return shadow;
#endif
}
#endif
