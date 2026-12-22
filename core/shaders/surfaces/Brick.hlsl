// Brickwork in running bond. White uses natural brick red.
// Param 0: x brick length, y brick height, z wear 0..1. Param 1: mortar colour
void Surface(inout AraSurface s)
{
	float2 size = float2(Or(Param(0).x, 0.225), Or(Param(0).y, 0.075));
	float wear = Or(Param(0).z, 0.4), gap = min(size.x, size.y) * 0.075;
	AraFace f = Face(s.local, s.local_up);
	float2 q = f.at / size;
	float row = floor(q.y);
	q.x += fmod(abs(row), 2) * 0.5 + (Hash(float2(row, 3)) - 0.5) * 0.03;
	float2 cell = floor(q), at = (q - cell - 0.5) * size;
	float4 grain = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(s.local, 34, 4);
	float2 edge = size * 0.5 - gap - abs(at) + (grain.w - 0.5) * 0.012 * wear;
	float round = size.y * 0.09, inside = min(edge.x, edge.y), w = max(round, PixelSize());
	float up = smoothstep(-w * 0.3, w, inside);
	float2 slope = (edge.x < edge.y ? float2(sign(at.x), 0) : float2(0, sign(at.y))) * (1 - smoothstep(0, w, abs(inside - w * 0.35))) * Detail(gap * 2);
	float id = Hash(cell), id2 = Hash(cell + 91);
	float3 color = lerp(float3(0.30, 0.085, 0.05), float3(0.43, 0.17, 0.10), id);
	color = lerp(color, float3(0.15, 0.06, 0.05), step(0.88, id2) * 0.8);
	color *= 0.75 + 0.5 * grain.w;
	color = lerp(color, 0.55, smoothstep(0.62, 0.9, Fbm(s.local * 1.1 + 13, 3)) * wear * 0.35); // salt
	float3 mortar = (any(Param(1).rgb) ? Param(1).rgb : float3(0.38, 0.36, 0.33)) * (0.75 + 0.4 * grain.w);
	s.color = lerp(mortar, s.color * color, up);
	s.roughness = lerp(0.94, 0.8 + (grain.w - 0.5) * 0.2, up);
	s.occlusion *= lerp(0.55, 1, up);
	s.normal = ToWorld(Bump(Bump(s.local_up, grain.xyz * 0.0025), f, slope * 0.9));
	s.porous = 0.95; s.soak = 0.5;
	s.puddle = (1 - up) * 0.4;
}
