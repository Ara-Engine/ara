// A road along its mesh coordinates: u across in metres from the left edge, v along in metres.
// Param 0: x width, y lanes, z wear, w shoulder width. Param 1: marking colour. Uses Asphalt for the surface itself.
void Surface(inout AraSurface s)
{
	float width = Or(Param(0).x, 8), lanes = Or(Param(0).y, 2), wear = Or(Param(0).z, 0.35), shoulder = Or(Param(0).w, 0.45);
	float2 p = s.position.xz;
	float broad = Fbm(p * 0.23, 3), patchy = Fbm(p * 1.3 + 40, 3), size = 0.011, show = Detail(size * 1.4);
	float4 stone = float4(0, 0, 0.6, 0.5);
	[branch] if (show > 0 && !s.secondary) stone = lerp(stone, Pebbles(p / size, 0.45), show);
	float u = s.uv.x, v = s.uv.y, lane = (width - shoulder * 2) / lanes, across = (u - shoulder) / lane;
	// Tyres polish two lines in every lane
	float track = abs(abs(frac(across) - 0.5) - 0.25) * lane;
	float polish = (1 - smoothstep(0.12, 0.5, track)) * step(0, across) * step(across, lanes);
	float grit = lerp(0.075, 0.115, broad) * lerp(0.8, 1.15, patchy) * lerp(1, 0.78, polish);
	float3 color = grit * lerp(float3(0.92, 0.96, 1.02), float3(1.05, 1, 0.93), stone.w) * lerp(0.42, lerp(0.8, 1.7, stone.w * stone.w), stone.z);
	color *= 1 + Speckle(p, 0.02) * 0.34 * (1 - 0.7 * show);
	float crack = Cracks(p * 0.5, 0.012, wear * 0.7), tar = Cracks(p * 0.15 + 50, 0.014, wear * 0.5);
	color = lerp(color, 0.016, max(crack, tar) * 0.92);
	// Paint
	float w = max(0.004, length(ara_ux) + length(ara_uy)), mark = 0;
	float left = abs(u - shoulder), right = abs(u - (width - shoulder));
	mark = 1 - smoothstep(0.06, 0.06 + w, min(left, right));
	float k = round(across);
	if (k > 0.5 && k < lanes - 0.5)
	{
		bool middle = abs(k - lanes * 0.5) < 0.1;
		float d = abs(across - k) * lane, dash = smoothstep(0, w, frac(v / 9) * 9) * smoothstep(0, w, 3 - frac(v / 9) * 9);
		mark = max(mark, (1 - smoothstep(0.055, 0.055 + w, d)) * (middle && lanes > 2.5 ? 1 : dash));
	}
	float chipped = smoothstep(0.25, 0.6, Fbm(p * 7, 3) + stone.z * 0.18 + 0.32 - wear * 0.4) * (1 - crack);
	mark *= chipped;
	s.color *= lerp(color, (any(Param(1).rgb) ? Param(1).rgb : float3(0.62, 0.61, 0.57)) * (0.75 + 0.25 * patchy), mark * 0.9);
	s.roughness = lerp(lerp(0.93, 0.74, stone.z) - polish * 0.1, 0.55, max(tar, mark));
	s.occlusion *= lerp(0.72, 1, stone.z);
	s.normal = normalize(s.up + float3(stone.x, 0, stone.y) * 0.55 * Bumps(size, 0.25) * (1 - max(tar, mark * 0.5)));
	s.porous = lerp(0.85, 0.3, mark);
	s.puddle = (broad - 0.5) * 0.7 + polish * 0.12;
}
