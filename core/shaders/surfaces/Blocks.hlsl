// The sides of blocks, see Blocks.cs. One picture holds 16 by 16 others, and every side picks one of them.
// Tex 0: the pictures, Tex 1: how they lean, how open each point is, and how much it glows. The sides are painted by where they are, see Blocks.cs.
// Vertex colour: which picture, whether some blocks mirror it, metal, roughness. Param 0: x strength of the relief, y size of a block, z 1 for plants and 2 for leaves and glass, whose picture is the Map
void Vertex(inout AraVertex v)
{
	[branch] if (v.sway <= 0) return;
	float2 wind = Wind().xz; float blow = length(wind); if (blow < 0.01) return;
	float gust = Noise(v.position.xz * 0.11 - wind * v.time * 0.12) * 1.4 - 0.2 + 0.25 * sin(v.time * 5 + dot(v.position.xz, 2.3));
	v.position.xz += wind / blow * gust * min(blow, 9) * 0.02 * v.sway;
}
// One of the pictures, at the point p of it. How coarse is told by the distance: pixels on the edge of a triangle do not know, and would show a mix of all pictures.
AraUV One(float which, float2 p, float pixels)
{
	float level = clamp(log2(max(1, pixels)), 0, 6), rim = 0.5 * exp2(level) / 64;
	AraUV u; u.at = (float2(fmod(which, 16), floor(which / 16)) + clamp(p, rim, 1 - rim)) / 16; u.dx = float2(exp2(level) / 1024, 0); u.dy = u.dx.yx; return u;
}
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).y, 1); float3 n = s.local_up, block = floor(s.position / size - n * 0.5); // no two blocks are quite the same, and wide patches are lighter and darker
	float tone = lerp(1, 0.92 + 0.16 * Hash(block + 0.37), Detail(1)) * lerp(0.86, 1.14, Fbm(s.position.xz * 0.045, 3));
	float pixels = s.distance * 0.0016 * 64 / size * min(4, rsqrt(max(0.06, abs(dot(s.up, s.view))))); // of the picture in one of the screen, less sharp at a slant
	[branch] if (Param(0).z > 0)
	{
		float2 cell = floor(s.uv * 16); AraUV u = One(cell.x + cell.y * 16, frac(s.uv * 16), pixels * 0.7); float4 look = Tex(0, u);
		s.alpha = look.a; s.color = look.rgb * tone; s.emissive = look.rgb * look.rgb * Tex(1, u).a * 16; s.porous = 0.3;
		if (Param(0).z < 2) s.normal = normalize(float3(0, 1, 0) + n * 0.15);
		return;
	}
	float4 own = VertexColor(s);
	float3 right = abs(n.x) > 0.5 ? float3(0, 0, 1) : float3(1, 0, 0), up = abs(n.y) > 0.5 ? float3(0, 0, 1) : float3(0, 1, 0);
	float2 at = frac(float2(dot(s.local, right), dot(s.local, up)) / size), flip = own.g > 0.5 ? sign(Hash2(block.xz + block.y * 17.3) - 0.5) : 1, p = lerp(1 - at, at, flip * 0.5 + 0.5); AraUV u = One(round(own.r * 255), float2(p.x, 1 - p.y), pixels); // images count down
	float4 look = Tex(0, u), relief = Tex(1, u);
	// Close by the picture alone would be a blur
	float grain = (Noise(s.position * 71) - 0.5) * Detail(0.014) + (Noise(s.position * 190) - 0.5) * Detail(0.005) * 0.7;
	s.alpha = 1; s.color = look.rgb * tone * (1 + grain * 0.7); s.roughness = own.a; s.metalness = own.b; s.emissive = look.rgb * look.rgb * relief.a * 16;
	float near = Detail(0.05); float2 lean = (relief.xy * 2 - 1) * flip * Or(Param(0).x, 1.4) * near;
	// Rounded edges, a finger wide
	float2 far = min(at, 1 - at), side = float2(at.x < 0.5 ? -1 : 1, at.y < 0.5 ? -1 : 1), edge = smoothstep(0.035, 0, far) * Detail(0.04);
	lean += side * edge * 0.45; s.occlusion *= lerp(1, relief.b, near) * (1 - 0.35 * max(edge.x, edge.y));
	s.normal = ToWorld(normalize(n + right * lean.x + up * lean.y)); s.porous = own.b > 0.2 || own.a < 0.3 ? 0 : 0.8; s.soak = 0.8;
}
