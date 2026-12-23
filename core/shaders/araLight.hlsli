#ifndef ARA_LIGHT_HLSLI
#define ARA_LIGHT_HLSLI
// All lamps that reach a pixel, for araShadeCS.hlsl. The renderer's functions light_... work out the light of each, but not its shadow: that is done here, where the four pixels of a square
// can do it together, see araTogether.hlsli. All pixels of a wave see the same lamps in the same order.

inline half3 AraSunShadow(in ShaderEntity light, in Surface surface, half NdotL)
{
	// The smallest map that has the place. Towards its edge more and more pixels take the next one, so that no line is seen
	const uint count = light.GetShadowCascadeCount(), taps = 16;
	const half early = dither(surface.pixel + GetTemporalAASampleRotation());
	uint cascade = count;
	float3 at = 0;
	for (uint i = 0; i < count; ++i)
	{
		at = mul((float3x4)load_entitymatrix(light.GetMatrixIndex() + i), float4(AraShadowPoint(light, surface, i, NdotL), 1)).xyz;
		const float edge = max(max(abs(at.x), abs(at.y)), abs(at.z * 2 - 1));
		if (edge > 1 || i + 1 < count && (edge - 0.8) * 5 > early) continue;
		cascade = i;
		break;
	}
	Texture2D<half4> atlas = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_index)], colours = bindless_textures_half4[descriptor_index(GetFrame().texture_shadowatlas_transparent_index)];
	const float2 spread = GetFrame().shadow_atlas_resolution_rcp.xy * mad(light.GetRadius(), 8, 2), base = mad(clipspace_to_uv(at.xy) + float2(cascade, 0), light.shadowAtlasMulAdd.xy, light.shadowAtlasMulAdd.zw);
	const float4 border = shadow_border_clamp(light, cascade);
	float4 lit = float4(0, 0, 0, taps / ARA_STEP);
	[branch] if (light.HasGlass(cascade))
	{
		[unroll] for (uint k = 0; k < taps / ARA_STEP; ++k)
		{
			const float2 uv = clamp(mad(vogel_points[k * ARA_STEP + AraFirst()], spread, base), border.xy, border.zw);
			const half4 tint = colours.SampleLevel(sampler_linear_clamp, uv, 0);
			lit.rgb += atlas.SampleCmpLevelZero(sampler_cmp_depth, uv, at.z).r * lerp(1, tint.rgb, step((half)at.z, tint.a));
		}
	}
	else
	{
		[unroll] for (uint k = 0; k < taps / ARA_STEP; ++k)
			lit.rgb += atlas.SampleCmpLevelZero(sampler_cmp_depth, clamp(mad(vogel_points[k * ARA_STEP + AraFirst()], spread, base), border.xy, border.zw), at.z).r;
	}
	if (cascade == count) lit.rgb = lit.a;
	lit = AraSum(lit);
	return half3(lit.rgb / lit.a);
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
					const uint own = index - all.first_item();
					[branch] if (masks && own < 16) shadow *= bindless_textures2DArray_half4[descriptor_index(camera.texture_rtshadow_index)][uint3(surface.pixel, own)].r;
					[branch] if (maps)
					{
						[branch] if (type == ENTITY_TYPE_DIRECTIONALLIGHT) shadow *= AraSunShadow(light, surface, dot(light.GetDirection(), surface.N));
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
