// Ceramic or stone tiles with joints.
// Param 0: x tile size, y joint width, z variation 0..1, w gloss 0..1. Param 1: second colour for a checker, w > 0 turns it on. Param 2: joint colour
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 0.3), joint = Or(Param(0).y, 0.004), vary = Or(Param(0).z, 0.3), gloss = Or(Param(0).w, 0.8);
	AraFace f = Face(s.local, s.local_up);
	float2 q = f.at / size, cell = floor(q), at = (q - cell - 0.5) * size, edge = size * 0.5 - joint * 0.5 - abs(at);
	float d = min(edge.x, edge.y), w = max(joint * 0.8, PixelSize());
	float up = smoothstep(-w * 0.5, w * 0.5, d), id = Hash(cell);
	float3 color = s.color;
	if (Param(1).w > 0 && fmod(abs(cell.x + cell.y), 2) > 0.5) color = Param(1).rgb;
	float4 veins = FbmD(s.local + id * 20, 3, 4);
	color *= 1 + (id - 0.5) * 0.35 * vary + (veins.w - 0.5) * 0.5 * vary;
	float3 grout = any(Param(2).rgb) ? Param(2).rgb : float3(0.20, 0.19, 0.175);
	s.color = lerp(grout * (0.7 + 0.5 * Noise(s.local * 60)), color, up);
	s.roughness = lerp(0.9, lerp(0.7, 0.07, gloss) + (Fbm(s.local * 4, 3) - 0.3) * 0.16, up);
	s.occlusion *= lerp(0.6, 1, up);
	float2 slope = (edge.x < edge.y ? float2(sign(at.x), 0) : float2(0, sign(at.y))) * (1 - smoothstep(0, joint * 1.5, abs(d))) * Detail(joint * 2) * 0.7;
	slope += (Hash2(cell + 7) - 0.5) * 0.012 * vary;
	s.normal = ToWorld(Bump(s.local_up, f, slope));
	s.porous = lerp(0.9, 0.05, up * gloss);
	s.puddle = (1 - up) * 0.4;
}
