// Bare metal with brushing, smudges, scratches and rust. The material's colour is the metal's own colour.
// Param 0: x rust 0..1, y brushing 0..1, z polish 0..1, w dull grey coat 0..1, as on zinc-dipped steel left outside
void Surface(inout AraSurface s)
{
	float rust = Param(0).x, brush = Param(0).y, polish = Or(Param(0).z, 0.55);
	float3 p = s.local + ObjectRandom() * 30;
	AraFace f = Face(s.local, s.local_up);
	float smudge = Fbm(p * 2.2, 4), stroke = Fbm(f.at * float2(3, 420), 2) * Detail(0.006) + 0.5 * (1 - Detail(0.006));
	float scratch = 0;
	[branch] if (!s.secondary)
	{
		float2 q = mul(float2x2(0.8, 0.6, -0.6, 0.8), f.at) * float2(1.3, 46);
		scratch = smoothstep(0.93, 1, Noise(q + Fbm(f.at * 2, 2) * 6)) * step(0.45, Noise(f.at * 3)) * Detail(0.02);
	}
	float rough = lerp(0.55, 0.12, polish) + (smudge - 0.5) * 0.22 + scratch * 0.2 + (stroke - 0.5) * 0.3 * brush;
	float3 metal = s.color * float3(0.60, 0.59, 0.575) * (0.88 + 0.2 * smudge);
	float2 slope = float2(0, (stroke - 0.5) * 0.16 * brush + scratch * 0.12);
	float3 n = Bump(s.local_up, f, slope);
	float coat = Param(0).w;
	metal = lerp(metal, s.color * (0.82 + 0.3 * smudge), coat); rough = lerp(rough, 0.62 + 0.25 * (smudge - 0.5), coat);
	float eaten = 0;
	[branch] if (rust > 0)
	{
		float4 spread = FbmD(p, 1.7, 5), flakes = FbmD(p + 9, 24, 4);
		eaten = smoothstep(1.02 - rust, 1.14 - rust, spread.w + (flakes.w - 0.5) * 0.35);
		float3 red = lerp(float3(0.075, 0.030, 0.016), float3(0.27, 0.110, 0.042), saturate(flakes.w * 1.3 - 0.1));
		metal = lerp(metal, red, eaten);
		rough = lerp(rough, 0.92, eaten);
		n = normalize(lerp(n, Bump(s.local_up, flakes.xyz * 0.006 + spread.xyz * 0.01), eaten));
	}
	s.color = metal;
	s.metalness = (1 - eaten) * (1 - 0.75 * coat);
	s.roughness = saturate(rough);
	s.normal = ToWorld(n);
	s.porous = eaten * 0.8;
}
