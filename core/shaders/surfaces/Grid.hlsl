// One-metre squares for blocking out a level. Strong lines every five metres.
void Surface(inout AraSurface s)
{
	AraFace f = Face(s.position, s.local_up);
	if (abs(s.up.y) < 0.6 && abs(s.up.y) > 0.4) f = Face(s.position, s.up);
	f = Face(s.position, s.up);
	float2 g = abs(frac(f.at - 0.5) - 0.5), big = abs(frac(f.at / 5 - 0.5) - 0.5) * 5;
	float w = max(0.012, PixelSize()), wide = max(0.03, PixelSize());
	float thin = (1 - smoothstep(w * 0.5, w, min(g.x, g.y))) * saturate(0.03 / w), strong = (1 - smoothstep(wide * 0.5, wide, min(big.x, big.y))) * saturate(0.12 / wide);
	float check = fmod(abs(floor(f.at.x) + floor(f.at.y)), 2);
	s.color *= lerp(0.30, 0.34, check * Detail(0.5) + 0.5 * (1 - Detail(0.5)));
	s.color = lerp(s.color, 0.62, max(thin * 0.45, strong * 0.8));
	s.roughness = 0.75; s.porous = 0.3;
}
