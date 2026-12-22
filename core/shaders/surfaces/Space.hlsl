// Stars, a galaxy, glowing gas and the disc of the sun, for Weather.Dome.
// Param 0: x share of the sky with gas 0..1, y brightness of stars, z seed, w width of the sun in degrees
// Param 1: rgb first colour of the gas, w its brightness. Param 2: rgb second colour, w brightness of the sun. Param 3: xyz axis of the galaxy, w its brightness

float3 Axis() { return normalize(any(Param(3).xyz) ? Param(3).xyz : float3(0.35, 0.8, -0.5)); }
// Stars of one size range on the faces of a cube around the eye. More are lit where "many" is high. steep: how rare bright ones are
float3 Stars(float3 way, float cells, float pixel, float power, float many, float steep)
{
	float3 a = abs(way); float2 p; float side;
	if (a.x > max(a.y, a.z)) { p = way.zy / a.x; side = way.x > 0 ? 1 : 2; } else if (a.y > a.z) { p = way.xz / a.y; side = way.y > 0 ? 3 : 4; } else { p = way.xy / a.z; side = way.z > 0 ? 5 : 6; }
	float bend = 1 / (1 + dot(p, p)); // cells near the edges of a face look smaller
	p = p * cells + side * 317; float2 cell = floor(p), dice = Hash2(cell), more = Hash2(cell + 7.7);
	if (more.x > many) return 0;
	float2 off = (p - cell - 0.2 - 0.6 * dice) / cells * sqrt(bend);
	const float dot0 = 0.0004; float size = max(pixel * 0.6, dot0), light = pow(more.y, steep) + 0.02, r2 = dot(off, off);
	float heat = frac(dice.x * 57.3);
	float3 tint = heat < 0.2 ? float3(1, 0.6, 0.36) : heat < 0.55 ? float3(1, 0.93, 0.82) : float3(0.66, 0.79, 1);
	return tint * light * power * dot0 * dot0 / (size * size) * exp(-r2 / (size * size));
}
// The galaxy and the gas, and in alpha how freely stars shine through them
float4 Keep(float3 way)
{
	float gas = Param(0).x, seed = Param(0).z * 3.71;
	// The disc of the galaxy: a band with dust lanes
	float across = dot(way, Axis()), rough = Fbm(way * 3.1 + seed, 5), band = exp(-pow(across * 3.4 + (rough - 0.5) * 0.8, 2));
	float lane = smoothstep(0.42, 0.62, Fbm(way * 5.3 + 31 + seed, 6)) * exp(-pow(across * 7, 2));
	float milk = band * smoothstep(0.25, 0.8, rough) * (1 - lane * 0.85) * Or(Param(3).w, 1);
	// Gas: folded twice, so it has filaments and hollows
	float3 q = way * 1.9 + seed; float3 fold = float3(Fbm(q + 4.1, 4), Fbm(q + 17.7, 4), Fbm(q + 31.3, 4));
	float cloud = Fbm(q + fold * 1.9, 8), ridge = 1 - abs(Fbm(q * 2.1 + fold * 2.6 + 9, 7) * 2 - 1);
	float thick = smoothstep(1 - gas * 0.62 - 0.22, 1.02 - gas * 0.2, cloud + ridge * 0.16), core = pow(thick, 3);
	float3 first = any(Param(1).rgb) ? Param(1).rgb : float3(0.05, 0.24, 0.42), second = any(Param(2).rgb) ? Param(2).rgb : float3(0.62, 0.24, 0.16);
	float3 glow = lerp(first, second, smoothstep(0.42, 0.62, fold.x + (ridge - 0.6) * 0.3)) * (thick * 0.25 + core * 0.9) * (0.25 + ridge * ridge * 1.2);
	return float4(glow * Or(Param(1).w, 0.09) + float3(0.7, 0.68, 0.72) * milk * 0.02, 1 - saturate(lane * 0.8 + core * 0.7));
}
void Surface(inout AraSurface s)
{
	float3 way = -s.view, sun = normalize((float3)GetSunDirection());
	float pixel = PixelSize() / max(1, s.distance), angle = acos(clamp(dot(way, sun), -1, 1));
	float4 kept = Kept(way); float3 light = kept.rgb;
	if (!s.secondary)
	{
		float band = exp(-pow(dot(way, Axis()) * 3.4, 2)), power = Or(Param(0).y, 1) * kept.a;
		light += (Stars(way, 11, pixel, 40, 0.3, 7) + Stars(way, 40, pixel, 8, 0.22 + band * 0.2, 8) + Stars(way, 130, pixel, 1.6, 0.08 + band * 0.3 * Or(Param(3).w, 1), 6)) * power;
	}
	float wide = max(0.05, Or(Param(0).w, 0.6)) * 0.5 * 0.01745, power = Or(Param(2).w, 900);
	light += (float3)GetSunColor() / max(1e-3, max(GetSunColor().r, GetSunColor().g)) * power * (smoothstep(wide + max(pixel, wide * 0.06), wide, angle) + 0.012 * exp(-angle / (wide * 1.6)) + 0.0009 * exp(-angle * 9));
	s.color = 0; s.reflectance = 0; s.metalness = 0; s.roughness = 1; s.emissive = light; s.porous = 0; s.puddle = -1; s.shelter = 1; s.occlusion = 1;
}
