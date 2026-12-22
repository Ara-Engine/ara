// Fresh snow with soft drifts and sparkle. Param 0: x crust 0..1. Scan 0: the snow
void Surface(inout AraSurface s)
{
	float3 p = s.position;
	float4 drift = FbmD(p, 0.5, 4), crumb = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(p, 14, 4);
	AraScan r = ScanWorld(0, s.up);
	float3 n = Bump(normalize(s.up + r.tilt * 0.8), drift.xyz * 0.10 + crumb.xyz * lerp(0.004, 0.012, Param(0).x));
	float2 grain = floor(p.xz * 420);
	float spark = s.secondary ? 0 : step(0.995, Hash(grain)) * step(0.5, frac(Hash(grain + 5) + dot(s.view, float3(3.1, 2.3, 4.7)))) * Detail(0.0028);
	s.color *= lerp(float3(0.70, 0.77, 0.88), float3(0.88, 0.90, 0.93), saturate(drift.w * 0.5 + r.height * 0.6));
	s.normal = n; s.roughness = lerp(0.62, 0.1, spark); s.emissive += spark * 0.35; s.porous = 0.3; s.puddle = -1;
}
