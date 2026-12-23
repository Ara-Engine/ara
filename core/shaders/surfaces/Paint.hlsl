// Painted steel that has been used: dust, scratches down to primer, chips with rust that runs down.
// Param 0: x wear 0..1, y gloss from dull like chalk to 1, a new car, z dirt 0..1
void Surface(inout AraSurface s)
{
	float wear = Or(Param(0).x, 0.3), gloss = Or(Param(0).y, 0.6), dirt = Or(Param(0).z, 0.3);
	float3 p = s.local + ObjectRandom() * 30;
	AraFace f = Face(s.local, s.local_up);
	float4 chipNoise = FbmD(p, 4.5, 5);
	float edge = chipNoise.w + (Noise(p * 0.8) - 0.5) * 0.45;
	float chip = smoothstep(1.12 - wear * 0.55, 1.14 - wear * 0.55, edge), rim = smoothstep(1.09 - wear * 0.55, 1.12 - wear * 0.55, edge) - chip;
	float run = Fbm(float3(p.x * 9, p.y * 0.7, p.z * 9), 3) * saturate(1 - abs(s.local_up.y) * 1.4);
	float grime = saturate(Fbm(p * 1.4 + 4, 4) * 1.5 - 0.55) * dirt;
	float3 color = s.color * (0.93 + 0.14 * Noise(p * 0.5));
	float3 rust = lerp(float3(0.10, 0.035, 0.02), float3(0.33, 0.12, 0.035), Noise(p * 40));
	color = lerp(color, rust, chip);
	color = lerp(color, float3(0.25, 0.11, 0.05), smoothstep(0.55, 0.85, run) * wear * 0.55);
	color = lerp(color, float3(0.17, 0.15, 0.12), grime * 0.75);
	s.color = color;
	s.metalness = 0;
	s.roughness = saturate(lerp(lerp(0.9, 0.18, pow(gloss, 0.52)) + grime * 0.45 + (Fbm(p * 5, 3) - 0.5) * 0.1, 0.9, chip));
	s.normal = ToWorld(Bump(s.local_up, chipNoise.xyz * (chip * 0.006 + rim * 0.02) + (s.secondary ? 0 : FbmD(p, 60, 2).xyz * 0.00025)));
	s.occlusion *= 1 - chip * 0.2;
	s.porous = lerp(0.1, 0.8, max(chip, grime));
}
