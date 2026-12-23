#ifndef ARA_DECK_HLSLI
#define ARA_DECK_HLSLI
// A closed cloud cover seen from below. Volumetric clouds cannot show one well: they are lit from above, end in steps and cost the most when
// the whole sky is full. This draws the underside directly: billows that thin out here and there, with the sun behind them.

// 0 single clouds, 1 no gap left
inline float AraOvercast() { return GetWeather().rain_length; }
// Brightness of the grey light that comes through
inline float AraDim() { return dot(GetSunColor(), float3(0.3, 0.55, 0.15)) * (0.06 + saturate(GetSunDirection().y)) * GetWeather().sky_exposure; }
// Lightning somewhere in the clouds, seen along V: bright around the bolt, a faint light everywhere else. spread 1 is even.
inline float3 AraFlash(float3 V, float spread)
{
	float4 f = GetWeather().rain_color;
	float near = saturate(dot(V, f.xyz) * 0.5 + 0.5);
	return f.w * lerp(0.05 + 0.35 * pow(near, 8) + 1.6 * pow(near, 90), 0.16, spread) * float3(0.72, 0.84, 1);
}
// Air under the cover: what far things fade into
inline float3 AraHaze() { return AraDim() * 0.125 * float3(0.98, 1, 1.03) + AraFlash(0, 1) * 0.3; }

// Smooth noise about -1..1, with its slope in yz
float3 AraWave(float2 p)
{
	float2 i = floor(p), f = p - i, u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
	uint2 q = uint2(int2(i) + 32768);
	uint4 h = uint4(q.x, q.x + 1, q.x, q.x + 1) * 1597334677u ^ uint4(q.y, q.y, q.y + 1, q.y + 1) * 3812015801u;
	h = (h ^ (h >> 15)) * 2246822519u; h ^= h >> 13;
	float4 a = (h & 0xffff) * (6.2831853 / 65536), gx = cos(a), gy = sin(a);
	float4 v = gx * float4(f.x, f.x - 1, f.x, f.x - 1) + gy * float4(f.y, f.y, f.y - 1, f.y - 1);
	float4 w = float4((1 - u.x) * (1 - u.y), u.x * (1 - u.y), (1 - u.x) * u.y, u.x * u.y);
	float k = v.x - v.y - v.z + v.w;
	return 1.5 * float3(dot(v, w), dot(gx, w) + du.x * (v.y - v.x + k * u.y), dot(gy, w) + du.y * (v.z - v.x + k * u.x));
}

// Light from a closed cover along a view direction. Without detail it is even, for the light on surfaces.
float3 AraDeck(float3 V, bool detail)
{
	float up = max(V.y, 0.004), dim = AraDim();
	float3 L = GetSunDirection();
	float toward = saturate(dot(V, L));
	float3 warm = lerp(1, GetSunColor() / max(1e-4, dot(GetSunColor(), float3(0.3, 0.55, 0.15))), 0.8);
	float glow = 0.03 * pow(toward, 8) + 0.10 * pow(toward, 90);
	if (!detail) // the average of what is drawn below, so that surfaces get as much light as the sky seems to give
		return dim * (0.272 * exp(-0.485 * GetWeather().rain_speed) * (0.92 + 0.12 * saturate(up * 2)) * float3(0.97, 0.99, 1.03) + glow * 0.8 * warm) + AraFlash(V, 0.7) * 0.6;

	// Kilometres to the cover. It curves down with the planet.
	const float R = 6371, H = max(0.4, GetWeather().volumetric_clouds.cloudStartHeight * 0.001);
	float t = sqrt(R * R * up * up + 2 * R * H + H * H) - R * up, far = 1 - exp(-t * 0.065);
	float angle = GetWeather().volumetric_clouds.layerFirst.windAngle;
	float2 way = float2(cos(angle), sin(angle)), p = V.xz * t;
	p = float2((dot(p, way) - GetWeather().volumetric_clouds.layerFirst.gradientSmall.z * 0.001) * 0.88, dot(p, float2(-way.y, way.x))); // drawn out along the wind and carried by it
	float width = t * 0.0014 / max(up, 0.02); // of one pixel, so that far detail fades instead of flickering

	// Broad banks, and billows of all sizes on them. Large billows hang down round and meet in folds, small ones fray.
	float bank = AraWave(p * 0.16 + float2(7, 0)).x, drift = AraWave(p * 0.16 + float2(0, 31)).x;
	float2 q = p + float2(bank, drift), sun = float2(dot(L.xz, way), dot(L.xz, float2(-way.y, way.x)));
	float depth = AraWave(q * 0.2 + float2(3, 0)).x * 1.5, relief = 0, scale = 0.55, strength = 0.6;
	for (int i = 0; i < 7; ++i)
	{
		float3 n = AraWave(q * scale + float2(17.3, 9.1) * i);
		float k = strength * saturate(1.4 - width * scale * 2), arch = sqrt(n.x * n.x + 0.006), share = i < 4 ? 1 : 0.5;
		depth += k * lerp(n.x * 0.6, 0.38 - arch * 1.5, share);
		relief += k * lerp(0.6, -1.5 * n.x / arch, share) * dot(n.yz, sun) * 0.18;
		q = float2(q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8); sun = float2(sun.x * 0.8 - sun.y * 0.6, sun.x * 0.6 + sun.y * 0.8);
		scale *= 2.03; strength *= 0.56;
	}
	float thin = exp(-1.6 * GetWeather().rain_speed * clamp(depth * 0.75 + 0.55, 0, 2));
	float light = lerp(0.095, 0.205, smoothstep(0.05, 0.75, thin)) * (1 + clamp(relief * 0.9, -0.3, 0.5));
	float3 color = dim * (light * lerp(float3(0.94, 0.985, 1.045), float3(1.015, 1, 0.965), saturate(thin * 1.7)) + glow * thin * 2.4 * warm);
	float3 flash = AraFlash(V, 0);
	color += flash * lerp(0.35, 1.3, smoothstep(0.02, 0.8, thin)) * (1 + clamp(relief, -0.4, 0.6));
	return lerp(color, AraHaze() * (1 + glow * 4 * warm) + flash * 0.4, far * 0.9);
}
#endif
