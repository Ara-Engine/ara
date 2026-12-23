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
// The same for a lamp that shines all around. to: from the place to the lamp.
inline half3 AraSoftCube(in ShaderEntity light, in Surface surface, float3 to)
{
#if defined(DISABLE_SOFT_SHADOWMAP) || defined(TRANSPARENT)
	return shadow_cube(light, to, surface.pixel);
#else
	const float deep = max3(abs(to)), size = light.GetRadius(), texel = 2 * deep / (light.shadowAtlasMulAdd.x * GetFrame().shadow_atlas_resolution.x);
	const float search = min(size * 2, 0.24 * deep);
	[branch]
	if (search < 2 * texel)
		return shadow_cube(light, to, surface.pixel);

	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)];
	const float near = light.GetCubemapDepthRemapNear(), far = light.GetCubemapDepthRemapFar(), plane = dot(surface.facenormal, to);
	const float3 side = normalize(cross(to, abs(to.y) < 0.9 * deep ? float3(0, 1, 0) : float3(1, 0, 0))), other = normalize(cross(to, side));
	const half2x2 turn = dither_rot2x2(surface.pixel + GetTemporalAASampleRotation());
	const float2x2 golden = float2x2(-0.737369, -0.675490, 0.675490, -0.737369);
	float2 way = turn[0];
	float found = 0, sum = 0, lit = 0, spread = search * 0.5;
	uint i;
	for (i = 0; i < 20; ++i)
	{
		// First eight looks for what is in the way and how far from the lamp, then twelve that tell how much of the lamp is seen past it
		const bool looks = i < 8;
		if (i == 8)
		{
			if (found == 0)
				break;
			const float before = sum / found;
			spread = clamp(size * (deep - before) / before, texel * 1.5, search * 1.5);
		}
		const float2 offset = way * (looks ? sqrt((i + 0.5) / 8) * search : sqrt((i - 7.5) / 12) * spread);
		way = mul(golden, way);
		const float3 ray = side * offset.x + other * offset.y - to;
		const float across = dot(surface.facenormal, ray); // the surface goes on as a plane, so a wall doesn't shade itself
		const float there = max3(abs(ray)) * clamp(abs(across) > 0.0001 ? -plane / across : 1, 0.7, 1.4) * 0.994;
		const float3 uv_slice = cubemap_to_uv(ray);
		const float4 border = shadow_border_clamp(light, uv_slice.z);
		const float2 uv = clamp(mad(float2(uv_slice.x + uv_slice.z, uv_slice.y), light.shadowAtlasMulAdd.xy, light.shadowAtlasMulAdd.zw), border.xy, border.zw);
		if (looks)
		{
			const float blocker = far / max(0.000001, atlas.SampleLevel(sampler_point_clamp, uv, 0).r - near);
			if (blocker < there - 0.004)
			{
				++found;
				sum += blocker;
			}
		}
		else
			lit += atlas.SampleCmpLevelZero(sampler_cmp_depth, uv, near + far / there).r;
	}
	half3 shadow = found == 0 ? 1 : lit / 12;
#ifndef DISABLE_TRANSPARENT_SHADOWMAP
	// What glass lets through
	Texture2D<half4> colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	half3 through = 0;
	for (i = 0; i < 4; ++i)
	{
		const float2 offset = way * sqrt((i + 0.5) / 4) * spread;
		const float3 uv_slice = cubemap_to_uv(side * offset.x + other * offset.y - to);
		const float4 border = shadow_border_clamp(light, uv_slice.z);
		const half4 tint = colours.SampleLevel(sampler_linear_clamp, clamp(mad(float2(uv_slice.x + uv_slice.z, uv_slice.y), light.shadowAtlasMulAdd.xy, light.shadowAtlasMulAdd.zw), border.xy, border.zw), 0);
		through += lerp(1, tint.rgb, step((half)(near + far / deep), tint.a));
		way = mul(golden, way);
	}
	shadow *= through / 4;
#endif
	return shadow;
#endif
}
#endif
