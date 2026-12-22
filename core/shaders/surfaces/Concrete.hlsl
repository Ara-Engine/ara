// Cast concrete with stains, pores and hairline cracks.
// Param 0: x size of the formwork panels in metres (0 none), y wear 0..1. Scan 0: the concrete
void Surface(inout AraSurface s)
{
	float3 p = s.local + ObjectRandom() * 40;
	float wear = Or(Param(0).y, 0.45), panel = Param(0).x;
	AraFace f = Face(s.local, s.local_up);
	AraScan r = ScanSides(0, p, s.local_up, ToLocal(ara_px), ToLocal(ara_py));
	float4 broad = FbmD(p, 0.55, 4);
	float streak = Fbm(float3(p.x * 2.1, p.y * 0.22, p.z * 2.1), 3) * saturate(1 - abs(s.local_up.y) * 1.5);
	float3 color = r.color / max(0.02, ScanMean(0)) * lerp(float3(0.34, 0.325, 0.30), float3(0.45, 0.445, 0.43), saturate(0.78 + 0.68 * (broad.w - 0.5)));
	color *= lerp(1, 0.55, smoothstep(0.5, 0.85, streak) * wear);
	color = lerp(color, color * float3(0.8, 0.72, 0.6), smoothstep(0.55, 0.8, Noise(p * 0.8 + 9)) * wear * 0.6);
	float2 slope = 0;
	float dark = 0;
	[branch] if (!s.secondary)
	{
		// Air pores: most of them pinpricks, a few big ones, ragged and in clusters
		float2 rag = f.at * 17 + 0.09 * float2(Noise(f.at * 190), Noise(f.at * 190 + 31));
		float3 pore = Cells(rag);
		float rare = saturate((pore.z - 0.55) / 0.45), wide = 0.025 + 0.11 * pow(rare, 5);
		float hole = (1 - smoothstep(wide * 0.35, wide, pore.x)) * step(1 - 0.75 * smoothstep(0.42, 0.75, Noise(f.at * 1.7 + 13)), pore.z) * Detail(0.012) * lerp(0.6, 1, rare);
		dark = max(hole, Cracks(f.at * 0.42 + p.xy * 0.01, 0.006, wear * 0.75) * 0.85);
	}
	[branch] if (panel > 0)
	{
		float2 q = f.at / panel, c = abs(frac(q) - 0.5) * panel, edge = panel * 0.5 - c;
		float w = max(0.006, PixelSize());
		float2 seam = 1 - smoothstep(w * 0.5, w, edge);
		dark = max(dark, max(seam.x, seam.y) * 0.75 * saturate(0.008 / w));
		color *= 0.9 + 0.2 * Hash(floor(q));
		float2 tie = abs(c - panel * 0.3);
		float d = length(tie), hole = 1 - smoothstep(0.012, 0.018, d);
		dark = max(dark, hole);
	}
	s.color *= color * (1 - dark * 0.75);
	s.roughness = saturate(r.roughness + dark * 0.1);
	s.occlusion *= r.occlusion * (1 - dark * 0.6);
	s.normal = ToWorld(Bump(normalize(s.local_up + r.tilt), broad.xyz * 0.01));
	s.porous = 0.9;
}
