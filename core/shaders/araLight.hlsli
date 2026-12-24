#ifndef ARA_LIGHT_HLSLI
#define ARA_LIGHT_HLSLI
// All lamps that reach a pixel, for araShadeCS.hlsl. The renderer's functions light_... work out the light of each, but not its shadow: that is done here, where the four pixels of a square
// can do it together, see araTogether.hlsli. All pixels of a wave see the same lamps in the same order.

// The shadow of the sun: sharp where things touch, softer the farther it falls, as wide as the sun is in the sky. After Percentage-Closer Soft Shadows by Randima Fernando.
inline half3 AraSunShadow(in ShaderEntity light, in Surface surface)
{
	// The smallest map that has the place. Towards its edge more and more pixels take the next one, so that no line is seen
	const uint count = light.GetShadowCascadeCount(), looks = 8, taps = 8;
	const half early = dither(surface.pixel + GetTemporalAASampleRotation());
	const float straight = abs(dot(surface.facenormal, light.GetDirection())), steep = min(sqrt(saturate(1 - straight * straight)) / max(straight, 0.01), 4);
	// A dense mesh has the picture's own detail in the picture and the map's in the map. The two lie up to a pixel apart, which must not put it into its own shadow
	const float pixel = GetCamera().IsOrtho() ? 0 : distance(surface.P, GetCamera().position) * 2 / (GetCamera().projection[1][1] * GetCamera().internal_resolution.y);
	float4x4 map = 0;
	uint cascade = count;
	float3 at = 0;
	float dot_size = 1;
	for (uint i = 0; i < count; ++i)
	{
		map = load_entitymatrix(light.GetMatrixIndex() + i);
		dot_size = 2 / (length(map[0].xyz) * light.shadowAtlasMulAdd.x * GetFrame().shadow_atlas_resolution.x);
		at = mul((float3x4)map, float4(surface.P + light.GetDirection() * (dot_size * (0.1 + 0.5 * steep) + pixel), 1)).xyz;
		const float edge = max(max(abs(at.x), abs(at.y)), abs(at.z * 2 - 1));
		if (edge > 1 || i + 1 < count && (edge - 0.8) * 5 > early) continue;
		cascade = i;
		break;
	}
	const bool there = cascade < count;
	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)], colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	const float2 base = mad(clipspace_to_uv(at.xy) + float2(min(cascade, count - 1), 0), light.shadowAtlasMulAdd.xy, light.shadowAtlasMulAdd.zw);
	const float4 border = shadow_border_clamp(light, min(cascade, count - 1));
	// All in metres across the light: how far a step goes in the map, and how much nearer to the sun a flat surface is there, so that a slope doesn't shade itself
	const float zoom = length(map[0].xyz), deep = length(map[2].xyz), facing = dot(surface.facenormal, map[2].xyz) / deep;
	const float2 across = float2(0.5, -0.5) * zoom * light.shadowAtlasMulAdd.xy;
	const float2 slope = clamp(-float2(dot(surface.facenormal, map[0].xyz), dot(surface.facenormal, map[1].xyz)) / (zoom * (abs(facing) > 0.01 ? facing : 0.01)), -6, 6) * deep;
	const float wide = light.GetRadius() * 0.093, search = max(wide * 40, dot_size * 2), turn = AraTurn(surface.pixel), own = blue_noise(surface.pixel).y * 2 * PI; // the real sun has 0.00465 metres in one, which are 0.05 of a light
	uint k;
	float4 found = 0; // how many are in the way, how far, how many were asked, and whether the place itself is in the shadow
	for (k = 0; k < looks / ARA_STEP; ++k)
	{
		const float2 way = AraSpot(k * ARA_STEP + AraFirst(), looks, turn) * search;
		const float over = atlas.SampleLevel(sampler_point_clamp, clamp(mad(way, across, base), border.xy, border.zw), 0).r - at.z - dot(slope, way);
		found += over > 0.01 * deep ? float4(1, over, 1, 0) : float4(0, 0, 1, 0);
	}
	found = there ? found : 0;
	found.w = there && atlas.SampleCmpLevelZero(sampler_cmp_depth, base, at.z).r < 1;
	found = AraSum(found);
	const bool sure = found.x + found.w == 0 || found.x == found.z && found.w * looks == found.z * ARA_STEP;
	half3 shadow = found.x == 0;
	const float spread = clamp(wide * found.y / (max(1, found.x) * deep), dot_size * 2, search);
	const bool glass = light.HasGlass(cascade);
	[branch] if (!AraAll(sure && !glass))
	{
		float4 lit = 0;
		for (k = 0; k < taps; ++k)
		{
			const float2 way = AraSpot(k, taps, own) * spread, uv = clamp(mad(way, across, base), border.xy, border.zw);
			const float want = at.z + dot(slope, way);
			half3 tint = 1;
			[branch] if (glass)
			{
				const half4 colour = colours.SampleLevel(sampler_linear_clamp, uv, 0);
				tint = lerp(1, colour.rgb, step((half)want, colour.a));
			}
			lit += float4(atlas.SampleCmpLevelZero(sampler_cmp_depth, uv, want).r * tint, 1);
		}
		lit = AraSum(there ? lit : 0, float3(base / across, 0), spread);
		if (!sure || glass) shadow = lit.rgb / max(1, lit.a);
	}
	return there ? shadow : 1;
}

inline half3 AraLampShadow(in ShaderEntity light, in Surface surface)
{
	const float3 to = light.position - surface.P;
	[branch] if (light.GetType() == ENTITY_TYPE_POINTLIGHT) return AraSoftCube(light, surface, to - AraLampPoint(light, surface, to, max3(abs(to))));
	const bool panel = light.GetType() == ENTITY_TYPE_RECTLIGHT;
	const float4x4 map = load_entitymatrix(light.GetMatrixIndex());
	float4 at = mul(map, float4(surface.P + AraLampPoint(light, surface, to, abs(dot(to, light.GetDirection())) / length(map[0].xyz)), 1));
	at.xyz /= at.w;
	const float2 uv = clipspace_to_uv(at.xy), size = panel ? float2(max(0.01, light.GetLength()), max(0.01, light.GetHeight())) : light.GetRadius() * 2;
	const bool there = is_saturated(uv) && at.w > 0;
	half3 shadow = AraSoftShadow(light, surface, size, map, at.xyz, uv, at.w, there);
	if (panel) shadow *= there ? 1 - smoothstep(0.35, 1, length(at.xy)) : 0;
	return shadow;
}

// Whether any light of a lamp can reach a place. It costs little, while most lamps of a tile miss most of its pixels
inline bool AraReaches(in ShaderEntity light, in Surface surface)
{
	if ((light.layerMask & surface.layerMask) == 0) return false;
	const float wrap = max3(surface.sss.rgb);
	[branch] if (light.GetType() == ENTITY_TYPE_DIRECTIONALLIGHT) return ara_open > 0 && dot(light.GetDirection(), surface.N) + wrap > 0;
	const float3 to = light.position - surface.P;
	const float far2 = dot(to, to), range = light.GetRange() + light.GetLength();
	if (far2 > range * range) return false;
	[branch] if (light.GetType() == ENTITY_TYPE_RECTLIGHT) return dot(to, rotate_vector(half3(0, 0, 1), light.GetQuaternion())) != 0;
	const float far = sqrt(far2);
	if (light.GetType() == ENTITY_TYPE_SPOTLIGHT && dot(to, light.GetDirection()) < light.GetConeAngleCos() * far) return false;
	return dot(to, surface.N) + (wrap + 0.02) * far + light.GetRadius() + light.GetLength() > 0;
}

inline void AraLamps(inout Surface surface, inout Lighting lighting, uint lamps, in ShaderCamera camera)
{
	const bool shadows = surface.IsReceiveShadow(), masks = (GetFrame().options & OPTION_BIT_SHADOW_MASK) && (camera.options & SHADERCAMERA_OPTION_USE_SHADOW_MASK) && camera.texture_rtshadow_index >= 0;
	const bool maps = !((GetFrame().options & OPTION_BIT_RAYTRACED_SHADOWS) && camera.texture_rtshadow_index >= 0 && (camera.options & SHADERCAMERA_OPTION_USE_SHADOW_MASK));
	surface.SetReceiveShadow(false); // the functions of the renderer shall not look for it again
	const ShaderEntityIterator all = lights(), suns = directional_lights();
	if (all.empty()) return;
	for (uint bucket = all.first_bucket(); bucket <= all.last_bucket(); ++bucket)
	{
		uint bits = all.mask_entity(bucket, load_entitytile(camera, lamps + bucket));
		if (!suns.empty() && bucket >= suns.first_bucket() && bucket <= suns.last_bucket()) bits |= suns.mask_entity(bucket, ~0u); // the sun is in no tile, for it is everywhere
		bits = WaveReadLaneFirst(bits);
		while (bits != 0)
		{
			const uint index = bucket * 32 + firstbitlow(bits);
			bits &= bits - 1;
			ShaderEntity light = load_entity(index);
			const uint type = light.GetType();
			const bool reached = AraReaches(light, surface);
			[branch] if (WaveActiveAnyTrue(reached))
			{
				half3 shadow = 1;
				[branch] if (light.IsCastingShadow() && WaveActiveAnyTrue(reached && shadows))
				{
					if (type == ENTITY_TYPE_DIRECTIONALLIGHT && (GetFrame().options & OPTION_BIT_VOLUMETRICCLOUDS_CAST_SHADOW)) shadow *= shadow_2D_volumetricclouds(surface.P);
					if (type == ENTITY_TYPE_DIRECTIONALLIGHT) shadow *= AraSmokeShadow(surface.P);
					if (type == ENTITY_TYPE_DIRECTIONALLIGHT && !any(surface.sss.rgb)) shadow *= saturate(dot(surface.facenormal, light.GetDirection()) * 12); // what faces away has no bumps in the sun, also where no map says so
					const uint own = index - all.first_item();
					[branch] if (masks && own < 16) shadow *= bindless_textures2DArray_half4[descriptor_index(camera.texture_rtshadow_index)][uint3(surface.pixel, own)].r;
					[branch] if (maps)
					{
						[branch] if (type == ENTITY_TYPE_DIRECTIONALLIGHT) shadow *= AraSunShadow(light, surface);
						else shadow *= AraLampShadow(light, surface);
					}
				}
				if (!shadows) shadow = 1;
				[branch] if (reached && any(shadow > 0.001)) switch (type)
				{
				case ENTITY_TYPE_DIRECTIONALLIGHT: light_directional(light, surface, lighting, shadow); break;
				case ENTITY_TYPE_SPOTLIGHT: light_spot(light, surface, lighting, shadow); break;
				case ENTITY_TYPE_RECTLIGHT: light_rect(light, surface, lighting, shadow); break;
				default: light_point(light, surface, lighting, shadow); break;
				}
			}
		}
	}
	surface.SetReceiveShadow(shadows);
}
#endif
