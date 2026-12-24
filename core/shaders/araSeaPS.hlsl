// The surface of the sea. Built on the renderer's oceanSurfacePS (MIT, Turanszkij); what differs:
// the steepness of waves too small or too far for a pixel turns into roughness and into a spread mirror picture instead of vanishing,
// a wave mirrors what its slope really points at, light is lost colour by colour along the way through the water,
// thin crests let the sun through, and foam lies on the water and moves with it.
#define DISABLE_DECALS
#define DISABLE_ENVMAPS
#define DISABLE_TRANSPARENT_SHADOWMAP
#define DISABLE_SOFT_SHADOWMAP
#define TRANSPARENT
#define WATER
#include "globals.hlsli"
#include "oceanSurfaceHF.hlsli"
#include "objectHF.hlsli"
#include "araDry.hlsli"
#include "araSea.hlsli"

Texture2D<float4> texture_ocean_displacementmap : register(t0);
Texture2D<float4> texture_gradientmap : register(t1);
Texture2D<float4> texture_perlin : register(t2);

// Bubbles: soft cells in three sizes, 0 to 1.
float Froth(float2 at)
{
	float2 bend = float2(noise_simplex_2D(at * 0.35), noise_simplex_2D(at * 0.35 + 40)) * 0.6;
	float a = noise_voronoi(at * 0.9 + bend, GetTime() * 0.5).x, b = noise_voronoi(at * 2.3 - bend, GetTime() * 0.7).x, c = noise_voronoi(at * 6.1 + bend, GetTime()).x;
	return saturate(a * 0.55 + b * 0.35 + c * 0.25);
}

// How much light comes through the water from a point below it, colour by colour.
float3 AraSeaPassed(float3 bottom, float3 P, float4 plane, bool from_below, bool from_above)
{
	if (from_below) return 1;
	float way = distance(bottom, P);
	const float deep = -dot(float4(bottom, 1), plane);
	if (from_above) way = max(way, deep) + max(0, deep); // the light came down through it too
	return exp(-way * xOceanExtinctionColor.rgb);
}

float4 main(PSIn input) : SV_TARGET
{
#ifdef SHADOWMAPRENDERING
	float4 color = 1;
	color.rgb += caustics(input.uv * 10);
	color.a = input.pos.z; // secondary depth
	return color;
#else
	ShaderCamera camera = GetCameraIndexed(input.cameraIndex);
	float lineardepth = camera.IsOrtho() ? ((1 - input.pos.z) * camera.z_far) : input.pos.w;
	const float2 screen = input.pos.xy * camera.internal_resolution_rcp;
	const float3 P = input.GetPos3D();
	float4 pos2D = mul(camera.view_projection, float4(P, 1));
	if (pos2D.z / pos2D.w > OCEAN_NEARPLANE_CUTOFF)
		discard;
	if (AraDry(P))
		discard;

	float3 V = input.GetViewVector();
	const float dist = length(V);
	V /= dist;
	const uint2 pixel = input.pos.xy;
	const float patch_length = rcp(xOceanPatchSizeRecip);

	// Slopes: the simulated waves, the same waves smaller for what the simulation cannot hold, and far away noise that does not repeat.
	const float2 step_x = ddx(input.uv), step_y = ddy(input.uv);
	float4 waves = texture_gradientmap.SampleGrad(sampler_aniso_wrap, input.uv, step_x, step_y);
	float2 small = 0;
	for (uint i = 1; i <= 3; ++i)
	{
		const float s = exp2(i);
		small += texture_gradientmap.SampleGrad(sampler_aniso_wrap, input.uv * s, step_x * s, step_y * s).rg;
	}
	float2 slope = (waves.rg + small / 3) / (xOceanTexelLength * 2);
	const float steep = AraSeaSteepness();
	const float drift = -GetTime() * xOceanTimeScale * 6 * xOceanPatchSizeRecip;
	const float2 noise_uv = input.uv * patch_length / 60;
	float2 noise = texture_perlin.Sample(sampler_linear_wrap, noise_uv * 1.12 + drift).xy * 1.4 + texture_perlin.Sample(sampler_linear_wrap, noise_uv * 0.59 + drift).xy * 1.6 + texture_perlin.Sample(sampler_linear_wrap, noise_uv * 0.23 + drift).xy * 2.2;
	const float away = smoothstep(0.4, 3, dist * xOceanPatchSizeRecip);
	slope = lerp(slope, noise * 1.46 * steep, away);
	[branch]
	if (camera.texture_waterriples_index >= 0)
		slope += bindless_textures_half4[descriptor_index(camera.texture_waterriples_index)].SampleLevel(sampler_linear_clamp, screen, 0).rg * 0.0125 / (xOceanTexelLength * 2);
	const float3 N = normalize(float3(slope.x, 1, slope.y));

	// How much of the steepness this pixel averages away, as the spread of the slopes along one direction.
	const float texels = max(length(step_x), length(step_y)) * xOceanActualDim;
	const float lost = saturate(log2(max(1, texels * 2)) / (log2(xOceanActualDim * 0.5 / max(1, AraSeaPeak())) + 1));
	const float spread2 = steep * steep * 0.5 * lost + 0.0009 * saturate(steep * 12);
	const float spread = sqrt(spread2);

	float foam = 0;
	Surface surface;
	surface.init();
	surface.SetReceiveShadow(true);
	surface.pixel = pixel;
	surface.albedo = xOceanWaterColor.rgb;
	surface.f0 = 0.02;
	surface.P = P;
	surface.N = N;
	surface.V = V;
	surface.sss = 1;
	surface.sss_inv = 1.0f / ((1 + surface.sss) * (1 + surface.sss));
	surface.extinction = xOceanExtinctionColor.rgb;

	const float4 water_plane = camera.reflection_plane;
	const bool camera_below_water = dot(float4(camera.position, 1), water_plane) < 0;

	float3 behind = 0;
	float edge = 1; // the thin rim where water meets land
	[branch]
	if (camera.texture_depth_index >= 0)
	{
		const float gap = abs(compute_lineardepth(texture_depth[pixel]) - lineardepth);
		const float shore = saturate(exp(-gap * 1.6)) * saturate(gap * 6);
		edge = saturate(gap * 5);
		const float crest = waves.b * (1 - away * 0.6);
		foam = saturate(max(shore, crest));
		[branch]
		if (foam > 0.01)
		{
			const float froth = Froth(input.uv * patch_length);
			foam = smoothstep(1 - foam, 1.45 - foam * 0.65, froth + foam * 0.18) * saturate(foam * 3);
		}
	}

	surface.roughness = lerp(pow(2 * spread2 + 0.0002, 0.25), 0.7, foam);
	surface.update();

	Lighting lighting;
	lighting.create(0, 0, GetAmbient(N), 0);
	TiledLighting(surface, lighting, GetFlatTileIndex(pixel, camera), camera);

	// Mirror picture: four slopes from the spread, each weighted by how much of it faces the eye.
	[branch]
	if (camera_below_water)
	{
		const float VdotN = abs(dot(V, N));
		surface.F = smoothstep(0.4, 0.6, 1 - VdotN);
		if (camera.texture_reflection_index >= 0)
		{
			float4 at = mul(camera.reflection_view_projection, float4(P, 1));
			lighting.indirect.specular += bindless_textures[descriptor_index(camera.texture_reflection_index)].SampleLevel(sampler_linear_mirror, clipspace_to_uv(at.xy / at.w) + N.xz * 0.1, 0).rgb * surface.F * saturate(dist * 0.1);
		}
	}
	else
	{
		const float2 toward = V.xz / max(0.0001, length(V.xz));
		const bool probe = GetScene().globalprobe >= 0;
		float reach = 400;
		[branch]
		if (camera.texture_reflection_index >= 0 && camera.texture_reflection_depth_index >= 0)
		{
			// How far away is what still water would mirror here?
			float4 at = mul(camera.reflection_view_projection, float4(P, 1));
			const float2 uv = clipspace_to_uv(at.xy / at.w);
			const float depth = bindless_textures[descriptor_index(camera.texture_reflection_depth_index)].SampleLevel(sampler_point_clamp, uv, 0).r;
			if (depth > 0)
				reach = clamp(distance(reconstruct_position(uv, depth, camera.reflection_inverse_view_projection), P), 0.5, 400);
		}
		static const float quantiles[4] = { -1.15, -0.32, 0.32, 1.15 };
		const float jitter = (InterleavedGradientNoise(pixel, GetFrame().frame_count % 8) - 0.5) * 0.7;
		float3 mirrored = 0;
		float fresnel = 0, total = 0.0001;
		for (uint t = 0; t < 4; ++t)
		{
			const float2 tilt = slope + toward * (quantiles[t] + jitter) * spread;
			const float3 n = normalize(float3(tilt.x, 1, tilt.y));
			const float facing = dot(n, V);
			if (facing <= 0.001)
				continue;
			const float F = 0.02 + 0.98 * pow(1 - facing, 5);
			float3 R = reflect(-V, n);
			R.y = max(abs(R.y), 0.01);
			R = normalize(R);
			float3 seen = 0;
			float inside = 0;
			[branch]
			if (camera.texture_reflection_index >= 0)
			{
				float4 at = mul(camera.reflection_view_projection, float4(P + R * reach, 1));
				const float2 uv = clipspace_to_uv(at.xy / at.w);
				const float2 rim = min(uv, 1 - uv) * 12;
				inside = at.w > 0 ? saturate(min(rim.x, rim.y)) : 0;
				if (inside > 0)
					seen = bindless_textures[descriptor_index(camera.texture_reflection_index)].SampleLevel(sampler_linear_clamp, uv, 0).rgb;
			}
			[branch]
			if (inside < 1 && probe)
			{
				TextureCube<half4> cubemap = bindless_cubemaps_half4[descriptor_index(GetScene().globalprobe)];
				seen = lerp(cubemap.SampleLevel(sampler_linear_clamp, R, surface.roughness * f16tof32(GetScene().globalprobe_mipcount16f)).rgb, seen, inside);
			}
			mirrored += seen * F * facing;
			fresnel += F * facing;
			total += facing;
		}
		surface.F = fresnel / total;
		lighting.indirect.specular += mirrored / total * (1 - foam);
	}

	// What lies under the water, bent by the waves. Water scatters light on its way, so the further something is behind it the softer its outline:
	// four looks spread around the bent one, those that would meet something in front of the water do not count.
	float3 passed = 0, shown = 0;
	[branch]
	if (camera.texture_refraction_index >= 0)
	{
		Texture2D texture_refraction = bindless_textures[descriptor_index(camera.texture_refraction_index)];
		const float3 below = reconstruct_position(screen, texture_depth.SampleLevel(sampler_point_clamp, screen, 0));
		const float straight = min(distance(below, P), 30), closer = rcp(max(1, lineardepth * 0.25));
		const float2 bent = mul((float3x3)camera.view, float3(N.x, 0, N.z)).xy * float2(-1, 1) * 0.25 * saturate(straight * 0.5) * closer;
		const float2 wide = float2(camera.internal_resolution.y * camera.internal_resolution_rcp.x, 1) * (0.014 + 0.25 * spread) * straight * rcp(max(1, lineardepth));
		const float turn = InterleavedGradientNoise(pixel, GetFrame().frame_count % 8) * 2 * PI;
		const float2 texel = camera.internal_resolution_rcp * 4;
		float looks = 0;
		behind = texture_refraction.SampleLevel(sampler_linear_mirror, screen, 0).rgb;
		for (uint l = 0; l < 4; ++l)
		{
			float2 around; sincos(turn + l * PI * 0.5, around.y, around.x);
			const float2 uv = screen + bent + around * wide * (l % 2 ? 1 : 0.5);
			float nearest = texture_depth.SampleLevel(sampler_point_clamp, uv, 0);
			const float exact = nearest;
			nearest = max(nearest, max(max(texture_depth.SampleLevel(sampler_point_clamp, uv + texel, 2), texture_depth.SampleLevel(sampler_point_clamp, uv - texel, 2)),
				max(texture_depth.SampleLevel(sampler_point_clamp, uv + texel * float2(1, -1), 2), texture_depth.SampleLevel(sampler_point_clamp, uv + texel * float2(-1, 1), 2))));
			if (!camera_below_water && dot(float4(reconstruct_position(uv, nearest), 1), water_plane) >= 0)
				continue;
			const float3 through_it = AraSeaPassed(reconstruct_position(uv, exact), P, water_plane, camera_below_water, V.y > 0);
			passed += through_it; shown += through_it * texture_refraction.SampleLevel(sampler_linear_mirror, uv, 0).rgb; ++looks;
		}
		if (looks == 0)
		{
			passed = AraSeaPassed(below, P, water_plane, camera_below_water, V.y > 0); shown = passed * behind; looks = 1;
		}
		passed /= looks; shown /= looks;
	}

	const float3 light = lighting.direct.diffuse / PI + lighting.indirect.diffuse * GetGIBoost();
	float3 body = xOceanWaterColor.rgb * light;

	// The sun through thin crests that stand between it and the eye.
	const float3 L = GetSunDirection();
	const float high = saturate((P.y - xOceanWaterHeight) / max(0.05, AraSeaHeight()) + 0.25);
	const float through = pow(saturate(dot(V, normalize(float3(-L.x, 0.15, -L.z)))), 3) * saturate(length(slope) * 3) * high * (1 - away) * saturate(L.y * 6);
	body += xOceanWaterColor.rgb * exp(-xOceanExtinctionColor.rgb * 2) * lighting.direct.diffuse / PI * through * 6;

	float4 color = 1;
	color.rgb = (body * (1 - passed) + shown) * (1 - surface.F) + lighting.direct.specular + lighting.indirect.specular;
	color.rgb = lerp(color.rgb, 0.82 * light + lighting.direct.specular * 0.2, foam);
	color.rgb = lerp(camera.texture_refraction_index >= 0 ? behind : color.rgb, color.rgb, edge);
	color.rgb = saturateMediump(color.rgb);

	color.a = smoothstep(0.0, 0.1, saturate(1 - saturate(dist * camera.z_far_rcp))); // blend out at the end of the world
	ApplyAerialPerspective(screen, P, color);
	ApplyFog(dist, V, color);
	return saturateMediump(color);
#endif // SHADOWMAPRENDERING
}
