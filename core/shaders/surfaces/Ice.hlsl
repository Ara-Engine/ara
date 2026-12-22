// Thick ice with cracks frozen at different depths. Param 0: x snow dusting 0..1
void Surface(inout AraSurface s)
{
	AraFace f = Face(s.position, s.up);
	float3 inside = -s.view / max(0.25, dot(s.view, s.up)) * 0.6;
	float2 along = float2(dot(inside, f.right), dot(inside, f.up));
	float veil = 0, crack = 0;
	for (int i = 0; i < 3; ++i)
	{
		float depth = 0.04 + i * 0.16;
		float2 q = f.at + along * depth;
		crack += Cracks(q * (0.5 + i * 0.35) + i * 13, 0.012 + i * 0.006, 0.95) * (1 - i * 0.28);
		veil += Fbm(q * 1.5 + i * 7, 4) * 0.33;
	}
	float dust = smoothstep(1 - Param(0).x, 1.25 - Param(0).x, Fbm(f.at * 0.9, 4));
	float3 color = lerp(float3(0.03, 0.12, 0.17), float3(0.28, 0.48, 0.56), saturate(veil * 1.2 - 0.25));
	color = lerp(color, float3(0.75, 0.87, 0.92), saturate(crack) * 0.75);
	s.color *= lerp(color, 0.85, dust);
	s.roughness = lerp(0.04 + Fbm(f.at * 5, 3) * 0.12, 0.7, dust); s.reflectance = 0.05; s.porous = 0;
	s.normal = NoiseNormal(s.up, s.position, 3, 0.02 + dust * 0.1);
}
