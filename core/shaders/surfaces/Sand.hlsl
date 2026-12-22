// Wind-blown sand with ripples and glittering grains. Param 0: x ripple strength 0..1, y ripple spacing in metres. Scan 0: the sand
void Surface(inout AraSurface s)
{
	float strength = Or(Param(0).x, 0.6), space = Or(Param(0).y, 0.12);
	float2 p = s.position.xz;
	float broad = Fbm(p * 0.12, 4), near = Fbm(p * 2.3, 3);
	float wave = (p.x + sin(p.y * 0.7 + broad * 6) * 0.5 + (Fbm(p * 0.8, 3) - 0.5) * 1.5) / space * 6.283;
	float k = Detail(space * 0.6) * strength * smoothstep(0.25, 0.55, broad + near * 0.3);
	float crest = sin(wave) + 0.35 * sin(wave * 2 + 0.8);
	AraScan r = ScanWorld(0, s.up);
	float3 color = r.color / max(0.02, ScanMean(0)) * float3(0.52, 0.41, 0.28) * lerp(0.8, 1.15, broad) * (0.93 + 0.14 * near) * (1 + crest * 0.06 * k);
	s.normal = normalize(NoiseNormal(s.up, s.position, 90, 0.05) + r.tilt * 0.7 + float3(cos(wave) + 0.7 * cos(wave * 2 + 0.8), 0, 0.12 * cos(wave)) * 0.16 * k);
	float glint = s.secondary ? 0 : step(0.9965, Hash(floor(p * 700))) * Detail(0.0016);
	s.color *= color; s.occlusion *= r.occlusion; s.roughness = lerp(0.9, 0.25, glint); s.porous = 1; s.soak = 0.9; s.puddle = 0.2;
}
