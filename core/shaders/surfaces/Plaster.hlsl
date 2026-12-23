// A painted wall or ceiling indoors: plaster under a roller, uneven by a hand's breadth, with hairline cracks and stains where it is old.
// Param 0: x texture of the paint 0..1, y wear 0..1, z gloss 0..1
void Surface(inout AraSurface s)
{
	float rough = Or(Param(0).x, 0.35), wear = Or(Param(0).y, 0.12), gloss = Param(0).z;
	float3 p = s.local + ObjectRandom() * 30;
	AraFace f = Face(s.local, s.local_up);
	float4 broad = FbmD(p, 1.1, 3);
	float cloud = Fbm(p * 0.45 + 7, 3), upright = saturate(1 - abs(s.local_up.y) * 1.5);
	// Water that ran down once leaves a border, and dust gathers in blots
	float stain = saturate((Fbm(float3(p.x * 1.3, p.y * lerp(1.3, 0.35, upright), p.z * 1.3) + 11, 4) - 0.56) * 6), border = stain * (1 - stain) * 4;
	float3 color = s.color * (0.97 + 0.06 * cloud);
	color *= lerp(1, float3(0.80, 0.74, 0.62), saturate(stain * 0.55 + border * 0.6) * smoothstep(0.1, 0.9, wear));
	color *= 1 - 0.28 * wear * smoothstep(0.45, 0.75, Fbm(p * 2.1 + 3, 4));
	float3 normal = broad.xyz * 0.0035;
	float crack = 0, bare = 0;
	[branch] if (!s.secondary)
	{
		// The roller leaves small rounded grains, trowels leave long shallow marks
		float4 grain = FbmD(p, 170, 2), trowel = FbmD(p * float3(1, 1.6, 1), 7, 3);
		normal += grain.xyz * 0.00065 * rough * Detail(0.004) + trowel.xyz * 0.0011 * rough;
		crack = Cracks(f.at * 0.5 + broad.w * 0.1, 0.004, saturate(wear * 0.9 - 0.05)) * Detail(0.004);
	}
	// Where it is worst the paint came off, and the older coat shows with a rim
	[branch] if (wear > 0.35)
	{
		float4 n = FbmD(p, 1.9, 5); float edge = n.w + (Noise(p * 0.5 + 20) - 0.5) * 0.3, at = 1.02 - wear * 0.42;
		bare = smoothstep(at, at + 0.012, edge); float rim = smoothstep(at - 0.03, at, edge) - bare;
		color = lerp(color, float3(0.46, 0.42, 0.36) * (0.8 + 0.4 * Noise(p * 30)), bare); normal += n.xyz * rim * 0.012; s.occlusion *= 1 - bare * 0.15;
	}
	s.color = color * (1 - crack * 0.6);
	s.roughness = saturate(lerp(0.92, 0.32, gloss) + (cloud - 0.5) * 0.12 + bare * 0.4);
	s.reflectance = 0.035;
	s.normal = ToWorld(Bump(s.local_up, normal));
	s.occlusion *= 1 - crack * 0.4;
	s.porous = lerp(0.8, 0.1, gloss * (1 - bare));
}
