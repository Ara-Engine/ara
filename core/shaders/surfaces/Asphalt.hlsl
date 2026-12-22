// Road surface with visible stones, worn patches, cracks and sealed joints. Lies in world space, so pieces join up.
// Param 0: x wear 0..1, y stone size in metres
void Surface(inout AraSurface s)
{
	float wear = Or(Param(0).x, 0.4), size = Or(Param(0).y, 0.011);
	AraFace f = Face(s.position, s.up);
	float2 p = f.at;
	float broad = Fbm(p * 0.23, 3), patchy = Fbm(p * 1.3 + 40, 3);
	float show = Detail(size * 1.4);
	float4 stone = float4(0, 0, 0.6, 0.5);
	[branch] if (show > 0 && !s.secondary) stone = lerp(stone, Pebbles(p / size, 0.45), show);
	float grit = lerp(0.075, 0.118, broad) * lerp(0.75, 1.2, patchy);
	float3 color = grit * lerp(float3(0.92, 0.96, 1.02), float3(1.05, 1, 0.93), stone.w) * lerp(0.42, lerp(0.8, 1.75, stone.w * stone.w), stone.z);
	color *= 1 + Speckle(p, 0.02) * 0.34 * (1 - 0.7 * show);
	float crack = 0, tar = 0;
	[branch] if (wear > 0)
	{
		crack = Cracks(p * 0.55, 0.012, wear * 0.7);
		tar = Cracks(p * 0.16 + 50, 0.014, wear * 0.55);
	}
	color = lerp(color, 0.016, max(crack, tar) * 0.92);
	s.color *= color;
	s.roughness = lerp(lerp(0.93, 0.74, stone.z), 0.42, tar);
	s.occlusion *= lerp(0.72, 1, stone.z) * (1 - crack * 0.5);
	float4 lumps = s.secondary ? 0 : FbmD(s.position, 3.1, 3);
	s.normal = normalize(s.up + (f.right * stone.x + f.up * stone.y) * 0.55 * Bumps(size, 0.25) * (1 - tar) - (lumps.xyz - s.up * dot(lumps.xyz, s.up)) * 0.006);
	s.porous = 0.85;
	s.puddle = (broad - 0.5) * 0.8 + crack * 0.6;
}
