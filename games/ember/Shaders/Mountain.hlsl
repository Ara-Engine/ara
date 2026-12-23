// The mountain: wind-carved snow, trodden where the road runs, and layered rock where it is too steep for it.
// Param 0: x steepness where rock begins. Param 3: rock colour. Tex 0: painted cover (red path). Scans: 3 rock, 5 snow
void Surface(inout AraSurface s)
{
	float3 p = s.position; float slope = 1 - s.up.y, start = Or(Param(0).x, 0.28), broad = Fbm(p.xz * 0.11 + 9, 4), wide = Fbm(p.xz * 0.012, 3);
	float trodden = HasTex(0) ? smoothstep(0.1, 0.8, Tex(0, MeshUV()).r) : 0, rock = smoothstep(start - 0.04, start + 0.2, slope + (broad - 0.5) * 0.35 + (Fbm(p * 0.7, 4) - 0.5) * 0.5 * smoothstep(0.02, 0.2, slope));
	// Snow: long ridges across the wind, soft dunes under them, crumbs and sparkle up close
	AraScan snow = ScanGround(5); float2 w = float2(dot(p.xz, float2(0.82, -0.57)), dot(p.xz, float2(0.57, 0.82)));
	float4 ridge = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(float3(w.x * 0.55 + Fbm(p.xz * 0.3, 2), 0, w.y * 1.9), 1, 4), dune = FbmD(float3(p.x, 0, p.z), 0.33, 3), crumb = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(p, lerp(11, 6, trodden), 3);
	float3 carve = float3(ridge.x * 0.82 * 0.55 + ridge.z * 0.57 * 1.9, 0, -ridge.x * 0.57 * 0.55 + ridge.z * 0.82 * 1.9);
	float3 n = Bump(normalize(s.up + snow.tilt * 0.7), carve * 0.09 * (1 - trodden) * Detail(0.5) + dune.xyz * 0.28 + crumb.xyz * lerp(0.006, 0.030, trodden) * Detail(0.06));
	float3 color = lerp(float3(0.60, 0.69, 0.84), float3(0.86, 0.89, 0.94), saturate(ridge.w * 0.5 + dune.w * 0.35 + snow.height * 0.3)); color = lerp(color, color * float3(0.72, 0.70, 0.69), trodden * (0.35 + 0.65 * smoothstep(0.35, 0.6, crumb.w)));
	float2 grain = floor(p.xz * 380); float spark = s.secondary ? 0 : step(0.994, Hash(grain)) * step(0.5, frac(Hash(grain + 5) + dot(s.view, float3(3.1, 2.3, 4.7)))) * Detail(0.003) * (1 - rock);
	s.color = color; s.roughness = lerp(0.66, 0.12, spark); s.normal = n; s.emissive += spark * 0.25; s.porous = 0.3; s.puddle = -1;
	[branch] if (rock > 0.001)
	{
		AraScan q = ScanWorld(3, s.up), big = ScanWorld(3, s.up, 5.7); float3 mean = max(0.02, ScanMean(3)); float grey = 1;
		float layers = 0.75 + 0.5 * Fbm(float3(p.x * 0.05, p.y * 0.55 + Fbm(p.xz * 0.06, 3) * 6, p.z * 0.05), 4); float3 tone = Param(3).rgb * dot(q.color / mean, 0.333) * lerp(1, dot(big.color / mean, 0.333), 0.7) * layers * lerp(0.75, 1.2, wide);
		float3 tilt = q.tilt * 0.8 + big.tilt * 1.2; float ledge = smoothstep(0.62, 0.86, normalize(s.up + tilt).y + (broad - 0.5) * 0.35), over = saturate(ScanOver(rock, q.height * 0.5 + big.height * 0.5, 0.5) - ledge * 0.9);
		s.color = lerp(s.color, tone, over); s.roughness = lerp(s.roughness, q.roughness, over); s.occlusion *= lerp(1, q.occlusion * big.occlusion, over); s.normal = normalize(lerp(s.normal, normalize(s.up + tilt), over)); s.porous = 0.6; s.emissive *= 1 - over;
	}
	s.shelter = 1; // the snow that lies here is in the picture already
}
