// The clouds on the screen, a sixteenth of its pixels in each frame, and those in reflections (VOLUMETRICCLOUD_CAPTURE). See araClouds.hlsli for their shape.
#include "globals.hlsli"
#include "volumetricCloudsHF.hlsli"
#include "skyAtmosphere.hlsli"
#include "lightingHF.hlsli"
#include "fogHF.hlsli"
#include "ShaderInterop_Postprocess.h"
#include "araClouds.hlsli"

PUSHCONSTANT(postprocess, PostProcess);

Texture3D<float4> texture_shapeNoise : register(t0);
Texture3D<float4> texture_detailNoise : register(t1);
Texture2D<float4> texture_curlNoise : register(t2);
Texture2D<float4> texture_weatherMapFirst : register(t3);

RWTexture2D<float4> texture_render : register(u0);
RWTexture2D<float2> texture_cloudDepth : register(u1);

#ifdef VOLUMETRICCLOUD_CAPTURE
static const int ara_steps = 40; static const float ara_coarse = 2.5; static const bool ara_fine = false;
#else
static const int ara_steps = 96; static const float ara_coarse = 1; static const bool ara_fine = true;
#endif

// Optical depth between a point in a cloud and the sun
float AraToSun(AraLayer s, float3 p, float3 L, float lod, float shift)
{
	float sum = 0, from = 0, size = 60;
	for (int i = 0; i < 4; ++i)
	{
		float3 q = p + L * (from + size * lerp(0.35, 0.65, shift)); float h = AraCloudHeight(s, q);
		if (h > s.rise || h < 0) break;
		float roof, notch, d = AraCloudBody(s, texture_weatherMapFirst, q, h, L, roof);
		if (d > 0) sum += size * AraCloudThick(s, AraCloudShape(s, texture_shapeNoise, texture_detailNoise, q, h, d, lod + i * 0.7, false, notch), h);
		from += size; size *= 2.3;
	}
	return sum;
}

// Lamps that are marked to light the clouds, such as a beacon or a burning city
float3 AraLampsInClouds(float3 p)
{
	float3 sum = 0;
	for (uint i = 0; i < lights().item_count(); ++i)
	{
		ShaderEntity light = load_entity(lights().first_item() + i);
		if (!(light.GetFlags() & ENTITY_FLAG_LIGHT_VOLUMETRICCLOUDS)) continue;
		float3 to = light.position - p; float far = dot(to, to), range = light.GetRange();
		if (far >= range * range) continue;
		if (light.GetType() == ENTITY_TYPE_POINTLIGHT) sum += light.GetColor().rgb * attenuation_pointlight(far, range, light.GetRange2Rcp());
		else if (light.GetType() == ENTITY_TYPE_SPOTLIGHT)
		{
			float turn = dot(to / sqrt(far), light.GetDirection());
			if (turn > light.GetConeAngleCos()) sum += light.GetColor().rgb * attenuation_spotlight(far, range, light.GetRange2Rcp(), turn, light.GetAngleScale(), light.GetAngleOffset());
		}
	}
	return sum * 100000 * UniformPhase();
}

// What the air between here and there does to light that comes from there
float3 AraThroughAir(float3 light, float cover, float2 uv, float3 eye, float3 ray, float where)
{
	if (GetFrame().options & OPTION_BIT_REALISTIC_SKY_AERIAL_PERSPECTIVE)
	{
		float4 air = GetAerialPerspectiveTransmittance(uv, eye + ray * where, eye, texture_cameravolumelut);
		light = (1 - air.a) * light + air.rgb * GetWeather().sky_exposure * cover;
	}
	if (GetFrame().options & OPTION_BIT_HEIGHT_FOG)
	{
		float4 fog = GetFog(where, eye, ray);
		light = lerp(light, fog.rgb * cover, fog.a);
	}
	return light;
}

// Sunlight that reaches a point high up, and the light of the sky there
void AraLightUpThere(float3 p, out float3 sun, out float3 sky)
{
	sun = GetSunColor(); sky = GetZenithColor();
	if (!(GetFrame().options & OPTION_BIT_REALISTIC_SKY)) return;
	sun *= GetAtmosphericLightTransmittance(GetWeather().atmosphere, p, GetSunDirection(), texture_transmittancelut);
	sky = texture_skyluminancelut.SampleLevel(sampler_point_clamp, float2(0.5, 0.5), 0).rgb * GetWeather().sky_exposure;
}

// Streaks of ice along a ray, premultiplied
float4 AraIce(AraLayer s, float2 uv, float3 eye, float3 ray, float limit, float ahead, out float where)
{
	const float high = 8500; where = 0;
	float under = eye.y - high + dot(eye.xz, eye.xz) / (2 * ara_earth), a = max(1e-12, dot(ray.xz, ray.xz) / (2 * ara_earth)), b = ray.y + dot(eye.xz, ray.xz) / ara_earth;
	if (s.ice <= 0 || under >= 0) return 0;
	float D = b * b - 4 * a * under, t = ARA_FAR(under, D), far = 1 - smoothstep(50000, 150000, t);
	if (t > limit || far <= 0) return 0;
	float3 p = eye + ray * t; float2 at = float2(dot(p.xz, s.way) - s.far, dot(p.xz, float2(-s.way.y, s.way.x))) / 48000; // drawn out along the wind
	float thick = texture_weatherMapFirst.SampleLevel(sampler_linear_wrap, at, 0).a * (0.55 + 0.9 * texture_weatherMapFirst.SampleLevel(sampler_linear_wrap, at.yx * float2(7, 2) + 0.4, 0).a);
	thick *= s.ice * 1.6 / max(0.25, abs(ray.y));
	float cover = 1 - exp(-min(thick, 1.2)); float3 sun, sky; AraLightUpThere(p, sun, sky);
	where = t;
	return float4(AraThroughAir((sun * (ahead * 0.8 + 2.4 * UniformPhase()) + sky * 0.6) * cover, cover, uv, eye, ray, t), cover) * far;
}

// Clouds along a ray up to limit metres, premultiplied, and how far away they are on average
float4 AraClouds(uint2 pixel, float2 uv, float3 eye, float3 ray, float limit, out float where)
{
	AraLayer s = AraSkyLayer(); float2 span;

	const float3 L = GetSunDirection(); const float toward = dot(ray, L);
	float2 noise = blue_noise(pixel).xy;
	float3 light = 0, sun = 0, sky = 0, ground = 0; float through = 1, sum = 0, weight = 0, shade = 0, shaded = 2; // how much light still came through where the sun was last looked for

	// Light that was scattered once or a few times goes on ahead; the rest wanders in every direction and reaches deep.
	const float ahead = 0.85 * HgPhase(0.72, -toward) + 0.15 * HgPhase(-0.2, -toward), wide = 1.4 * HgPhase(0.35, -toward), even = 3.1 * UniformPhase();

	float4 ice = AraIce(s, uv, eye, ray, limit, ahead, where);
	if (!AraCloudSpan(s, eye, ray, span)) return ice;
	span.y = min(span.y, min(limit, 130000));
	if (span.x >= span.y) return ice;

	float t = span.x + noise.x * min(60 + span.x * 0.008, span.y - span.x), leap = 0; int i = 0;
	[loop] for (; i < ara_steps && t < span.y; ++i)
	{
		float3 p = eye + ray * t; float h = AraCloudHeight(s, p), least = (28 + t * 0.0045 + t * t * 1.2e-7) * ara_coarse, roof;
		float d = AraCloudBody(s, texture_weatherMapFirst, p, h, ray, roof);
		const float body = d; float notch = 0;
		if (d > 0) d = AraCloudShape(s, texture_shapeNoise, texture_detailNoise, p, h, d, log2(1 + t / 26000) + (ara_fine ? 0 : 1), ara_fine && t < 40000 && through > 0.1, notch);
		if (d <= 0) { leap = max(body > 0 ? -d * 0.5 : -d, least * (1 + i * 0.05)); t += leap; continue; }
		if (leap > least * 0.5) { t -= leap * noise.x; leap = 0; continue; } // meet the surface at another depth in each picture, or its steps show

		float step = least * lerp(2.2, 0.5, through), thick = AraCloudThick(s, d, h);
		if (weight == 0)
		{
			AraLightUpThere(p, sun, sky);
			ground = 0.25 * (sun * saturate(L.y) / PI + sky);
		}
		if (through < shaded * 0.65) { shade = AraToSun(s, p, L, log2(1 + t / 26000), noise.y); shaded = through; }
		// Folds between the billows lie in the shade of their sides. Light from the sky comes in from above, a little from the ground at the base.
		float skin = 1 - 0.45 * exp(-d / 45), fold = exp(-(body - d) / 350) * lerp(1, exp(-notch / 60), 0.5);
		float3 source = sun * (ahead * exp(-shade) + wide * exp(-0.3 * shade) * skin + even * skin * lerp(0.45, 1.1, fold) / (1 + 0.27 * shade))
			+ sky * lerp(0.3, 1.1, fold) / (1 + 0.08 * s.sigma * roof) + ground * 0.8 / (1 + 0.1 * s.sigma * h) + AraLampsInClouds(p);
		float left = exp(-thick * step);
		light += through * (1 - left) * source;
		sum += through * (1 - left) * t; weight += through * (1 - left);
		through *= left;
		if (through < 0.01) { through = 0; break; }
		t += step;
	}
	if (weight <= 0) return ice;
	where = sum / weight;
	const float seen = 1 - smoothstep(60000, 125000, where); // far away they melt into the haze
	float4 clouds = float4(AraThroughAir(light, 1 - through, uv, eye, ray, where), 1 - through) * seen;
	return clouds + ice * (1 - clouds.a);
}

static const uint2 ara_order[4] = { uint2(0, 0), uint2(1, 0), uint2(0, 1), uint2(1, 1) };

#ifdef VOLUMETRICCLOUD_CAPTURE
[numthreads(POSTPROCESS_BLOCKSIZE, POSTPROCESS_BLOCKSIZE, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	for (uint i = 0; i < (volumetricclouds_frame == 0 ? 4 : 1); ++i)
	{
		uint2 at = id.xy * 2 + ara_order[ComputeCheckerBoardIndex(id.xy, uint(volumetricclouds_frame + i) % 4)];
		float2 uv = (at + 0.5) * postprocess.params0.zw; float where;
		float4 now = AraClouds(id.xy, uv, GetCamera().position, normalize(decode_hemioct(uv * 2 - 1).xzy), 1e9, where);
		texture_render[at] = lerp(texture_render[at], now, volumetricclouds_frame < 4 ? 1 : 0.12);
	}
}
#else
[numthreads(POSTPROCESS_BLOCKSIZE, POSTPROCESS_BLOCKSIZE, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	uint2 at = id.xy * 2 + ara_order[ComputeCheckerBoardIndex(id.xy, uint(volumetricclouds_frame) % 4)];
	const float2 uv = (at + frac(float2(0.7548777, 0.5698403) * (uint(volumetricclouds_frame) / 4 % 1024))) * postprocess.params0.zw; // somewhere else in its pixel each time, for smooth edges
	const float depth = texture_depth.SampleLevel(sampler_point_clamp, uv, 1).r;
	float3 to = reconstruct_position(uv, depth) - GetCamera().position; float far = depth == 0 ? FLT_MAX : length(to), where;
	texture_render[id.xy] = AraClouds(id.xy, uv, GetCamera().position, normalize(to), far, where);
	texture_cloudDepth[id.xy] = float2(where > 0 ? where : min(far, 130000), far);
}
#endif
