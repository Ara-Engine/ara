#ifndef ARA_SOFT_HLSLI
#define ARA_SOFT_HLSLI
#include "araTogether.hlsli"
// A different start for every pixel, or for every four that share their samples, and another one in every frame
inline float AraTurn(uint2 pixel)
{
#ifdef ARA_TOGETHER
	pixel /= 2;
#endif
	return blue_noise(pixel).x * 2 * PI;
}
inline float AraOwnTurn(uint2 pixel) { return blue_noise(pixel).y * 2 * PI; }
// Points in a disk that lie evenly, however many there are
inline float2 AraSpot(uint i, uint count, float turn)
{
	float s, c;
	sincos(i * 2.3999632 + turn, s, c);
	return float2(c, s) * sqrt((i + 0.5) / count);
}
// Shadows of lamps that have a size: sharp where things touch, softer the farther the shadow falls. After Percentage-Closer Soft Shadows by Randima Fernando.
// size: metres of the lamp to the sides of its map, map: from the world to the map, at: the place in the map with its depth, deep: metres that it lies ahead of the lamp.
// there: false when this pixel has no place in the map, but one of those it shares the work with has.
inline half3 AraSoftShadow(in ShaderEntity light, in Surface surface, float2 size, float4x4 map, float3 at, float2 uv, float deep, bool there = true)
{
#if defined(DISABLE_SOFT_SHADOWMAP) || defined(TRANSPARENT)
	return shadow_2D(light, at.z, uv, 0, surface.pixel);
#else
	const float zoom = length(map[0].xyz);
	const float2 texel = 1 / (light.shadowAtlasMulAdd.xy * GetFrame().shadow_atlas_resolution), across = size * zoom * 0.5;
	float2 search = min(across * 0.5 * 2 / deep, 0.12); // as far as something a third of the way from the lamp could reach
	const bool small = max(search.x / texel.x, search.y / texel.y) < 2;

	// The depth in the map is linear in 1 / distance, and so is that of a flat surface across the map. Its slope keeps a wall from shading itself
	const float flat = dot(map[2].xyz, map[3].xyz), near = map[2].w - flat * map[3].w, facing = dot(surface.facenormal, surface.P - light.position);
	const float2 slope = abs(facing) > 0.001 ? near / (facing * zoom) * float2(dot(surface.facenormal, map[0].xyz), -dot(surface.facenormal, map[1].xyz)) / zoom * 2 : 0;

	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)];
	const float4 border = shadow_border_clamp(light, 0);
	const float2 scale = light.shadowAtlasMulAdd.xy, base = mad(uv, scale, light.shadowAtlasMulAdd.zw);
	const float turn = AraTurn(surface.pixel), own = AraOwnTurn(surface.pixel);
	const float slack = near * 0.004 / (deep * deep); // 4 mm
	uint i;
	float2 spread = texel * mad(light.GetRadius(), 8, 2);
	half3 shadow = 1;
	bool sure = false;
	[branch] if (!AraAll(small))
	{
		float4 found = 0; // how many are in the way, how far, how many were asked, and whether the place itself is in the shadow
		for (i = 0; i < 8 / ARA_STEP; ++i)
		{
			const float2 offset = AraSpot(i * ARA_STEP + AraFirst(), 8, turn) * search;
			const float depth = atlas.SampleLevel(sampler_point_clamp, clamp(mad(offset, scale, base), border.xy, border.zw), 0).r;
			const float over = depth - at.z - dot(slope, offset);
			found += over > slack ? float4(1, over, 1, 0) : float4(0, 0, 1, 0);
		}
		found = there ? found : 0;
		found.w = there && atlas.SampleCmpLevelZero(sampler_cmp_depth, base, at.z).r < 1;
		found = AraSum(found);
		sure = found.x + found.w == 0 || found.x == found.z && found.w * 8 == found.z * ARA_STEP; // most places lie all in the light or all in the shadow
		shadow = found.x == 0;
		sure = sure && !small;
		if (!small) spread = clamp(across * found.y / (max(1, found.x) * near) * 0.5, texel * 1.5, search * 1.5);
	}
	[branch] if (!AraAll(sure))
	{
		float4 lit = 0;
		for (i = 0; i < ARA_TAPS; ++i)
		{
			const float2 offset = AraSpot(i, ARA_TAPS, own) * spread;
			lit += float4(atlas.SampleCmpLevelZero(sampler_cmp_depth, clamp(mad(offset, scale, base), border.xy, border.zw), at.z + dot(slope, offset)).r, 1, 0, 0);
		}
		lit = AraSum(there ? lit : 0, float3(uv, 0), max(spread.x, spread.y));
		if (!sure) shadow = lit.x / max(1, lit.y);
	}
#ifndef DISABLE_TRANSPARENT_SHADOWMAP
	Texture2D<half4> colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	[branch] if (light.HasGlass())
	{
		const half4 tint = colours.SampleLevel(sampler_linear_clamp, base, 0);
		shadow *= lerp(1, tint.rgb, step((half)at.z, tint.a));
	}
#endif
	return there ? shadow : 1;
#endif
}
// Where the six maps of a lamp hold what is seen beside a place, and how far away the surface would be there. It goes on as a plane, so a wall doesn't shade itself
inline float2 AraCubePlace(in ShaderEntity light, in Surface surface, float2 offset, float3 side, float3 other, float3 to, float plane, out float there)
{
	const float3 ray = side * offset.x + other * offset.y - to, uv_slice = cubemap_to_uv(ray);
	const float across = dot(surface.facenormal, ray);
	there = max3(abs(ray)) * clamp(abs(across) > 0.0001 ? -plane / across : 1, 0.7, 1.4) * 0.994;
	const float4 border = shadow_border_clamp(light, uv_slice.z);
	return clamp(mad(float2(uv_slice.x + uv_slice.z, uv_slice.y), light.shadowAtlasMulAdd.xy, light.shadowAtlasMulAdd.zw), border.xy, border.zw);
}
// The same for a lamp that shines all around. to: from the place to the lamp.
inline half3 AraSoftCube(in ShaderEntity light, in Surface surface, float3 to)
{
#if defined(DISABLE_SOFT_SHADOWMAP) || defined(TRANSPARENT)
	return shadow_cube(light, to, surface.pixel);
#else
	const float deep = max3(abs(to)), size = light.GetRadius(), texel = 2 * deep / (light.shadowAtlasMulAdd.x * GetFrame().shadow_atlas_resolution.x);
	const float search = min(size * 2, 0.24 * deep);
	const bool small = search < 2 * texel;

	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)];
	const float near = light.GetCubemapDepthRemapNear(), far = light.GetCubemapDepthRemapFar(), plane = dot(surface.facenormal, to);
	const float3 side = normalize(cross(to, abs(to.y) < 0.9 * deep ? float3(0, 1, 0) : float3(1, 0, 0))), other = normalize(cross(to, side));
	const float turn = AraTurn(surface.pixel), own = AraOwnTurn(surface.pixel);
	float spread = texel * mad(size, 8, 2);
	half3 shadow = 1;
	bool sure = false;
	uint i;
	// First eight look for what is in the way and how far from the lamp, then twelve tell how much of the lamp is seen past it
	[branch] if (!AraAll(small))
	{
		float4 found = 0;
		for (i = 0; i < 8 / ARA_STEP; ++i)
		{
			float there;
			const float2 uv = AraCubePlace(light, surface, AraSpot(i * ARA_STEP + AraFirst(), 8, turn) * search, side, other, to, plane, there);
			const float blocker = far / max(0.000001, atlas.SampleLevel(sampler_point_clamp, uv, 0).r - near);
			found += blocker < there - 0.004 ? float4(1, blocker, 1, 0) : float4(0, 0, 1, 0);
		}
		found = AraSum(found);
		const float before = found.y / max(1, found.x), wide = size * (deep - before) / max(0.0001, before);
		sure = !small && (found.x == 0 || found.x == found.z && wide < search); // most places lie all in the light or all in the shadow
		shadow = found.x == 0;
		if (!small) spread = clamp(wide, texel * 1.5, search * 1.5);
	}
	[branch] if (!AraAll(sure))
	{
		float4 lit = 0;
		for (i = 0; i < ARA_TAPS; ++i)
		{
			float there;
			const float2 uv = AraCubePlace(light, surface, AraSpot(i, ARA_TAPS, own) * spread, side, other, to, plane, there);
			lit += float4(atlas.SampleCmpLevelZero(sampler_cmp_depth, uv, near + far / there).r, 1, 0, 0);
		}
		lit = AraSum(lit, surface.P, spread);
		if (!sure) shadow = lit.x / lit.y;
	}
#ifndef DISABLE_TRANSPARENT_SHADOWMAP
	// What glass lets through
	Texture2D<half4> colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	[branch] if (light.HasGlass())
	{
		float4 through = 0;
		for (i = 0; i < 4 / ARA_STEP; ++i)
		{
			float there;
			const half4 tint = colours.SampleLevel(sampler_linear_clamp, AraCubePlace(light, surface, AraSpot(i * ARA_STEP + AraFirst(), 4, turn) * spread, side, other, to, plane, there), 0);
			through += float4(lerp(1, tint.rgb, step((half)(near + far / deep), tint.a)), 1);
		}
		through = AraSum(through);
		shadow *= through.rgb / through.a;
	}
#endif
	return shadow;
#endif
}
#endif
