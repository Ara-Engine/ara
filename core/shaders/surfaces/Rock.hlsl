// Weathered rock on any shape: a scan from three sides at two sizes, with moss on what faces up.
// Param 0: x size compared to life, y moss 0..1. Param 1: moss colour. Scan 0: the rock
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 1), want = Param(0).y;
	float3 p = s.local + ObjectRandom() * 60, px = ToLocal(ara_px), py = ToLocal(ara_py), mean = ScanMean(0);
	AraScan r = ScanSides(0, p, s.local_up, px, py, size), big = ScanSides(0, p + 7.7, s.local_up, px, py, size * 4.3);
	float3 tilt = r.tilt * 0.8 + big.tilt * 0.8;
	float3 color = ScanTint(r, 0, s.color) * lerp(1, big.color / max(0.02, mean), 0.5);
	s.roughness = r.roughness; s.occlusion *= r.occlusion * big.occlusion;
	float3 world = ToWorld(normalize(s.local_up + tilt));
	[branch] if (want > 0)
	{
		float moss = smoothstep(1 - want, 1.25 - want, world.y * 0.75 + (Fbm(p * 1.6, 4) - 0.5) * 1.1 + (0.5 - r.height) * 0.4);
		float3 tint = any(Param(1).rgb) ? Param(1).rgb : float3(0.09, 0.13, 0.035);
		color = lerp(color, tint * (0.5 + 0.9 * Noise(p * 14)), moss); s.roughness = lerp(s.roughness, 0.95, moss);
		world = normalize(lerp(world, NoiseNormal(s.up, s.position, 24, 0.5), moss * 0.6));
	}
	s.color = color; s.normal = world;
	s.porous = 0.75; s.soak = 0.45;
}
