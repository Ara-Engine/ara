// Hewn stone. Every stone brings its tone in the vertex colour; the photographed rock gives it grain, water has left dark streaks and frost lies in its pores.
// Scans: 0 broken rock, 1 dressed face
void Surface(inout AraSurface s)
{
	float3 p = s.position, tone = s.color;
	AraScan rough = ScanSides(0, p, s.up, ara_px, ara_py, 0.8), fine = ScanSides(1, p + 3.1, s.up, ara_px, ara_py, 0.55);
	float worn = smoothstep(0.35, 0.65, Fbm(p * 0.9, 3)); AraScan r = ScanMix(fine, rough, worn);
	float3 grain = r.color / max(0.02, lerp(ScanMean(1), ScanMean(0), worn)); grain = lerp(dot(grain, 0.333), grain, 0.35);
	s.color = tone * lerp(1, grain, 0.85) * lerp(0.82, 1.12, Fbm(p * 0.35 + 5, 3));
	float wall = 1 - abs(s.up.y), drip = Fbm(float3(p.x * 1.7, p.y * 0.12, p.z * 1.7), 4);
	s.color *= lerp(1, 0.55, wall * smoothstep(0.5, 0.75, drip));
	// Snow blown into corners and joints lies in patches, so that the stone shows between them
	float flat_top = smoothstep(0.8, 0.97, s.up.y), blown = Fbm(p.xz * 0.23 + 3, 4) + (0.5 - r.height) * 0.3;
	float frost = smoothstep(0.6, 0.78, Fbm(p * 2.3 + 11, 4) + (r.height - 0.5) * 0.25);
	s.color = lerp(s.color, float3(0.5, 0.55, 0.62), frost * 0.22 * wall);
	s.shelter = max(s.shelter, flat_top * (1 - smoothstep(0.30, 0.46, blown)) * 0.92);
	s.roughness = lerp(r.roughness, 0.7, frost * 0.5) * lerp(1, 0.72, flat_top); s.occlusion *= r.occlusion; s.normal = ToWorld(normalize(ToLocal(s.up) + r.tilt * 0.9));
	s.porous = 0.7; s.soak = 0.5;
}
