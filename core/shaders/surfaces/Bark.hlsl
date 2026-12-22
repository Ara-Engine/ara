// Tree bark. Scan 0: the bark, wrapped around the trunk. Param 0: x birch 0..1, pale peeling bark with dark bands computed over it
void Surface(inout AraSurface s)
{
	float birch = Param(0).x;
	float2 q = s.uv; // around, along, both in metres
	float3 p = s.local;
	float grain = Fbm(float3(p.x * 7, p.y * 1.5, p.z * 7), 4), fine = Fbm(p * 34, 3);
	AraUV u = ScanUV(0, q, ara_ux, ara_uy);
	float3 along = normalize(cross(s.local_up, cross(float3(0, 1, 0.01), s.local_up)));
	AraScan r = ScanOnce(0, u, normalize(cross(along, s.local_up)), along);
	float3 rough = ScanTint(r, 0, s.color);
	rough = lerp(rough, float3(0.10, 0.13, 0.05), smoothstep(0.6, 0.85, grain) * 0.35); // moss
	float band = smoothstep(0.62, 0.72, Fbm(float3(p.x * 2.2, p.y * 11, p.z * 2.2), 3)) + smoothstep(0.7, 0.8, Fbm(float3(p.x, p.y * 1.4, p.z) * 2, 2));
	float3 pale = s.color * lerp(0.86, 1.05, fine) * lerp(1, 0.16, saturate(band));
	s.color = lerp(rough, pale, birch);
	s.roughness = lerp(r.roughness, 0.7, birch * (1 - saturate(band)));
	s.occlusion *= lerp(r.occlusion, 1, birch);
	s.normal = ToWorld(normalize(s.local_up + r.tilt * lerp(1, 0.12, birch)));
	s.porous = 0.7; s.soak = 0.7; s.puddle = -1;
}
