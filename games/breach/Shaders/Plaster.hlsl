// Painted plaster that has seen better days: trowel marks, damp stains, paint that flakes off to the grey underneath, hairline cracks.
// Param 0: x share of flaked paint 0..1, y grime 0..1
void Surface(inout AraSurface s)
{
	float flaked = Or(Param(0).x, 0.3), grime = Or(Param(0).y, 0.5);
	float3 p = s.local + ObjectRandom() * 40; // every wall its own
	AraFace f = Face(p, s.local_up);
	float broad = Fbm(p * 0.7, 4), fine = Fbm(p * 6, 4), grit = Noise(p * 180) * Detail(0.006);
	float edge = Fbm(p * 1.9 + 11, 5) + (fine - 0.5) * 0.12, bare = smoothstep(0.0, 0.012 + PixelSize() * 2, edge - lerp(0.78, 0.52, flaked));
	float rim = smoothstep(0.035, 0.0, abs(edge - lerp(0.78, 0.52, flaked))) * Detail(0.01);
	float crack = Cracks(f.at * 1.3, 0.0022, 0.35) * (1 - bare);
	float damp = smoothstep(0.5, 0.8, Fbm(float3(p.x * 2.2, p.y * 0.45, p.z * 2.2) + 3, 4)) * grime;
	float3 paint = s.color * (0.88 + 0.2 * broad + 0.05 * fine);
	float3 under = float3(0.36, 0.335, 0.30) * (0.75 + 0.45 * fine + 0.12 * grit);
	s.color = lerp(paint, under, bare);
	s.color *= 1 - rim * 0.22 - crack * 0.55;
	s.color = lerp(s.color, s.color * float3(0.66, 0.56, 0.43), damp * 0.75);
	s.roughness = lerp(0.62 + 0.12 * fine, 0.93, bare);
	s.normal = NoiseNormal(s.normal, s.position, 5, 0.035);
	s.normal = NoiseNormal(s.normal, s.position, 60, (0.03 + 0.12 * bare) * Detail(0.02));
	s.occlusion *= 1 - rim * 0.3 - crack * 0.4;
}
