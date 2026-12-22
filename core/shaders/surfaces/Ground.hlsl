// Flat ground in world space, so that pieces join up: a scan, and another one growing over it. Param 0: x size compared to life, y share of the cover 0..1.
// Param 1: colour of the cover. Scans: 0 ground, 1 cover
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 1), green = Param(0).y, broad = Fbm(s.position.xz * 0.3, 4), wide = Fbm(s.position.xz * 0.03, 3);
	AraScan r = ScanWorld(0, s.up, size); r.color = ScanTint(r, 0, s.color);
	[branch] if (green > 0)
	{
		AraScan q = ScanWorld(1, s.up); [flatten] if (any(Param(1).rgb)) q.color = ScanTint(q, 1, Param(1).rgb);
		float share = smoothstep(1 - green, 1.25 - green, broad * 0.7 + Fbm(s.position.xz * 3, 3) * 0.4);
		r = ScanMix(r, q, ScanOver(share, q.height, r.height));
	}
	s.color = r.color * lerp(0.82, 1.15, lerp(broad, wide, 0.5)); s.roughness = r.roughness; s.occlusion *= r.occlusion; s.normal = normalize(s.up + r.tilt);
	s.porous = 1; s.soak = 0.9; s.puddle = 0.3 + (0.5 - r.height) * 0.7 * Detail(0.05);
}
