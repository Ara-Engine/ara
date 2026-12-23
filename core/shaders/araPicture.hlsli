// The light on the flat picture of a far tree, for its four corners. It changes little across a tree, so that no pixel has to ask for the shadow and the bounced light by itself. For impostorVS.hlsl and impostorPS.hlsl
#ifndef ARA_PICTURE_HLSLI
#define ARA_PICTURE_HLSLI

struct AraFar
{
	half4 sun;		// what arrives of the first light in the sky, and how open the place is
	half4 bounce;	// and of light from all around, and how much of that is missing
	half3 sees;		// how much of the sky is mirrored
};

#ifdef ARA_PICTURE_CORNER
inline AraFar AraFarLight(float3 P, half3 N, float3 V)
{
	AraFar far; far.sun = 0; far.bounce = 0; far.sees = 1;
	far.sun.a = AraOpen(P, N, true);
	[branch] if (GetScene().ddgi.probe_buffer >= 0)
	{
		half3 way, color; const half3 R = reflect(-V, N);
		far.bounce.rgb = ddgi_sample_irradiance(P, N, way, color); far.sees = ara_sees_sky(R, GetAmbient(R)); far.bounce.a = ara_beyond;
	}
	[branch] if (!directional_lights().empty())
	{
		ShaderEntity light = load_entity(directional_lights().first_item());
		half3 color = light.GetColor().rgb * saturate(far.sun.a * 40);
		[branch] if (light.IsCastingShadow() && (GetFrame().options & OPTION_BIT_DISABLE_SHADOWMAPS) == 0)
		{
			if (GetFrame().options & OPTION_BIT_VOLUMETRICCLOUDS_CAST_SHADOW) color *= shadow_2D_volumetricclouds(P);
			color *= AraSmokeShadow(P);
			const uint count = light.GetShadowCascadeCount();
			for (uint cascade = 0; cascade < count; ++cascade)
			{
				const float3 at = mul((float3x4)load_entitymatrix(light.GetMatrixIndex() + cascade), float4(P, 1)).xyz, uv = clipspace_to_uv(at);
				if (!is_saturated(uv)) continue;
				color *= shadow_2D(light, at.z, uv.xy, cascade, uint2(3, 5)); break;
			}
		}
		if (GetFrame().options & OPTION_BIT_REALISTIC_SKY) color *= GetAtmosphericLightTransmittance(GetWeather().atmosphere, P, light.GetDirection(), texture_transmittancelut);
		far.sun.rgb = color;
	}
	return far;
}
#else
static AraFar ara_far;
inline void AraFarSun(ShaderEntity light, Surface surface, inout Lighting lighting)
{
	SurfaceToLight to; to.create(surface, light.GetDirection());
	if (!any(to.NdotL_sss)) return;
	lighting.direct.diffuse += ara_far.sun.rgb * BRDF_GetDiffuse(surface, to);
	lighting.direct.specular += ara_far.sun.rgb * (1 - GetWeather().rain_length) * BRDF_GetSpecular(surface, to);
}
#endif
#endif
