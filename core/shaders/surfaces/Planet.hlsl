// A world seen from space: continents, seas, ice, clouds and the lights of cities at night. Give it a ball.
// Param 0: x share of sea (0.001 none), y clouds 0..1, z city lights, w seed. Param 1: rgb land. Param 2: rgb dry land. Param 3: rgb sea. Param 4: x craters 0..1, y ice 0..1 (0.001 none), z turns of the clouds per minute
float Craters(float3 n, float scale, out float3 slope)
{
	slope = 0; float3 p = n * scale, i = floor(p); float sum = 0;
	for (int z = -1; z <= 1; ++z) for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		float3 g = i + float3(x, y, z), at = g + float3(Hash(g), Hash(g + 7.1), Hash(g + 13.3)), to = p - at; float size = 0.18 + 0.38 * pow(Hash(g + 3.3), 3), d = length(to) / size;
		if (d < 1.5) { float bowl = d < 1 ? d * d - 1 : 0, rim = exp(-pow((d - 1) * 5, 2)); sum += bowl * 0.8 + rim * 0.5; slope += normalize(to) * ((d < 1 ? 2 * d * 0.8 : 0) - 10 * (d - 1) * rim * 0.5) / size * 0.2; }
	}
	return sum;
}
// Height of the land less a half, how mottled it is, how far the climate strays, and how much cloud there is in their own turning frame, before it breaks up into small ones
float4 Keep(float3 n)
{
	float clouds = Param(0).y, seed = Param(0).w; float3 p = n + seed * 5.13, bend = float3(Fbm(p * 1.9 + 3.1, 3), Fbm(p * 1.9 + 8.7, 3), Fbm(p * 1.9 + 14.9, 3)) - 0.5;
	float4 r = float4(Fbm(p * 1.7 + bend * 1.5, 8) - 0.5, Fbm(p * 21 + bend * 6, 5), Fbm(p * 3.3 + 40, 4) - 0.5, 0);
	if (clouds > 0)
	{
		// Storms wind them up, against the clock in the north
		float3 q = n; float eye = 0;
		for (int i = 0; i < 14; ++i)
		{
			float side = i % 2 ? 1 : -1, high = lerp(0.35, 0.85, Hash(float2(i, seed + 0.3))) * side, around = Hash(float2(i, seed + 9.1)) * 6.283, size = lerp(0.03, 0.2, pow(Hash(float2(i, seed + 4.7)), 2)), sn, cs, wide = sqrt(1 - high * high);
			float3 axis = float3(cos(around) * wide, high, sin(around) * wide); float far = max(0, 1 - dot(q, axis)) / (size * size * 0.5), turn = side * 4.2 * exp(-far * 1.6) * lerp(1, 0.6, size * 5); sincos(turn, sn, cs);
			q = q * cs + cross(axis, q) * sn + axis * dot(axis, q) * (1 - cs); eye += exp(-far * 1.1) * 0.13 - exp(-far * 60) * 0.3;
		}
		q += seed * 5.13; float3 curl = float3(Fbm(q * 2.3 + 51, 4), Fbm(q * 2.3 + 63, 4), Fbm(q * 2.3 + 77, 4)) - 0.5, c = q * float3(2.6, 4.2, 2.6) + curl * 1.7;
		// Much of it over the equator and where the storms pass, little over the deserts between
		float high = abs(n.y), belt = 0.07 * exp(-pow(high / 0.13, 2)) + 0.07 * exp(-pow((high - 0.74) / 0.2, 2)) - 0.09 * exp(-pow((high - 0.4) / 0.16, 2));
		r.w = Fbm(c, 8) + (Fbm(q * 1.4 + 90, 3) - 0.5) * 0.55 + belt + eye;
	}
	return r;
}
// The same clouds with their small ones: heaps where there are few, threads where they are thin
float Cover(float3 n, float much, float clouds, float radius)
{
	float3 p = n + Param(0).w * 5.13, q = p * 26 + much * 5; float fine = Fbm(q, 6) - 0.5, heaps = 1 - abs(Fbm(p * 74 + fine * 3, 4) * 2 - 1);
	return smoothstep(0.75 - clouds * 0.34, 1.15 - clouds * 0.34, much + fine * 0.62 + (heaps - 0.62) * 0.3 * Detail(radius / 74));
}
void Surface(inout AraSurface s)
{
	float3 n = normalize(s.local_up), sun = normalize(ToLocal((float3)GetSunDirection())); float day = dot(n, sun), radius = max(1, length(s.local));
	float3 p = n + Param(0).w * 5.13;
	float sea = Or(Param(0).x, 0.55), clouds = Param(0).y, ice = Or(Param(4).y, 0.35);
	float3 land = any(Param(1).rgb) ? Param(1).rgb : float3(0.042, 0.062, 0.024), dry = any(Param(2).rgb) ? Param(2).rgb : float3(0.36, 0.24, 0.13), water = any(Param(3).rgb) ? Param(3).rgb : float3(0.004, 0.015, 0.04);
	float4 kept = Kept(n);
	float up = kept.x + 0.14 - sea * 0.26, dead = sea < 0.0015 ? 1 : 0, ground = max(dead, smoothstep(0, 0.006, up)), detail = kept.y; // without a sea there is no snow either
	// Hills throw light and shade where the sun is low
	float3 slope = 0; const float e = 0.006;
	[branch] if (!s.secondary)
	{
		detail += (Noise(p * 760) - 0.5) * 0.12 * Detail(radius / 760);
		if (ground > 0) slope = (float3(Kept(n + float3(e, 0, 0)).x, Kept(n + float3(0, e, 0)).x, Kept(n + float3(0, 0, e)).x) - kept.x) / e * 0.2 * ground;
	}
	float hot = 1 - abs(n.y) + kept.z * 0.5;
	float3 color = lerp(land, dry, smoothstep(0.62, 0.86, hot + (detail - 0.5) * 0.35)) * (0.65 + 0.7 * detail);
	color = lerp(color, lerp(float3(0.2, 0.17, 0.14), dry * 0.7, dead) * (0.6 + detail), smoothstep(0.1, 0.17, up)); color = lerp(color, 0.72, smoothstep(0.16, 0.21, up + (detail - 0.5) * 0.06) * (1 - dead));
	[branch] if (Param(4).x > 0 && !s.secondary) { float3 a, b; float c = Craters(p, 5, a) * 0.6 + Craters(p + 3.7, 14, b) * 0.4; slope += (a * 0.6 + b * 0.4) * Param(4).x; color *= 1 + c * 0.35 * Param(4).x; }
	float shelf = exp(min(0, up) * 26);
	color = lerp(lerp(water, water * 2 + float3(0.0, 0.022, 0.022), shelf), color, ground);
	float cold = smoothstep(1.02 - ice * 0.42, 1.07 - ice * 0.42, abs(n.y) + (detail - 0.5) * 0.14 + (ground - 0.5) * 0.03); color = lerp(color, float3(0.78, 0.84, 0.9), cold); ground = max(ground, cold);
	// Clouds drift, shade what is under them, and have a bright side themselves
	float over = 0; float3 white = 0;
	[branch] if (clouds > 0.0015)
	{
		float sn, cs; sincos(Time() * Param(4).z * 0.105, sn, cs); float3 m = float3(n.x * cs - n.z * sn, n.y, n.x * sn + n.z * cs), to = float3(sun.x * cs - sun.z * sn, sun.y, sun.x * sn + sun.z * cs);
		to = normalize(to - m * dot(to, m) + 1e-5); over = Cover(m, Kept(m).w, clouds, radius); float3 ahead = m + to * 0.004; float before = over;
		[branch] if (!s.secondary) before = Cover(ahead, Kept(ahead).w, clouds, radius);
		white = lerp(0.42, 0.74, over) * clamp(1 + (over - before) * lerp(1.3, 0.35, saturate(day)), 0.45, 1.3); color *= 1 - Cover(m + to * 0.012, Kept(m + to * 0.012).w, clouds, radius) * 0.6;
	}
	// Cities sit on coasts and plains
	float3 glow = 0;
	[branch] if (Param(0).z > 0 && day < 0.12)
	{
		float where = smoothstep(0.5, 0.68, Fbm(p * 6.1 + 70, 4) + shelf * 0.12) * ground * (1 - cold) * smoothstep(0.12, 0.02, up), spots = pow(Noise(p * 160), 5) * 1.6 + pow(Noise(p * 430 + 5), 7) * 2.4 * Detail(radius / 430);
		glow = float3(1, 0.56, 0.2) * where * spots * smoothstep(0.1, -0.12, day) * (1 - over * 0.85) * Param(0).z;
	}
	s.color = lerp(color, white, over); s.roughness = lerp(lerp(0.24, 0.92, ground), 0.95, over); s.reflectance = lerp(0.02, 0.04, ground); s.metalness = 0; s.emissive = glow;
	// Light reddens on its long way through the air at dusk
	s.color *= lerp(float3(1, 1, 1), float3(1.1, 0.62, 0.36), (1 - smoothstep(0.0, 0.28, day)) * saturate(clouds * 4));
	s.normal = ToWorld(Bump(n, slope * (1 - over) + 0)); s.occlusion = 1; s.porous = 0; s.puddle = -1; s.shelter = 1;
}
