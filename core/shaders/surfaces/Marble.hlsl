// Polished stone with veins, whole or in slabs that were cut from different places.
// Param 0: x slab size in metres (negative for one piece), y veins 0..1, z polish 0..1, w wear 0..1. Param 1: colour of the veins. Param 2: second stone, w > 0 lays a checkerboard
float Vein(float3 p, float sharp) { float n = Fbm(p, 4); return pow(saturate(1 - abs(n - 0.5) * 2 * sharp), 3); }
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 0.6), veins = Or(Param(0).y, 0.6), polish = Or(Param(0).z, 0.85), wear = Or(Param(0).w, 0.2);
	AraFace f = Face(s.local, s.local_up);
	float2 cell = 0, tilt = 0; float up = 1, id = 0; bool second = false;
	[branch] if (size > 0)
	{
		float2 q = f.at / size; cell = floor(q); id = Hash(cell); second = Param(2).w > 0 && fmod(abs(cell.x + cell.y), 2) > 0.5;
		float2 edge = (0.5 - abs(q - cell - 0.5)) * size; float w = max(0.0016, PixelSize());
		up = lerp(1, smoothstep(0, w, min(edge.x, edge.y) - 0.0006), saturate(0.003 / w)); tilt = (Hash2(cell + 7) - 0.5) * 0.004;
	}
	// Every slab shows another part of the block, turned as the mason liked
	float3 p = s.local + id * float3(31, 17, 23); if (id > 0.5) p = p.zyx;
	float3 bend = FbmD(p, 0.9, 3).xyz * 0.35;
	float broad = Vein(p * 1.1 + bend, 5), fine = Vein(p * 3.3 + bend * 2 + 9, 9), cloud = Fbm(p * 1.7 + bend, 4);
	float3 stone = second ? Param(2).rgb : s.color, vein = any(Param(1).rgb) ? Param(1).rgb : lerp(stone * 0.35, 0.22, 0.3);
	float light = dot(stone, 0.33); if (second && !any(Param(1).rgb)) vein = light < 0.12 ? 0.55 : stone * 0.4; // white veins in dark stone
	else if (light < 0.12 && !any(Param(1).rgb)) vein = 0.55;
	float3 color = stone * (0.86 + 0.28 * cloud); color = lerp(color, vein, saturate(broad * 0.75 + fine * 0.3) * veins);
	color *= 0.94 + 0.12 * id;
	float dull = saturate(Fbm(s.local * 2.3 + 3, 4) * 1.6 - 0.5) * wear;
	s.color = lerp(float3(0.10, 0.095, 0.085), color, up) * (1 - dull * 0.12);
	s.roughness = lerp(0.85, lerp(0.75, 0.05, polish) + dull * 0.28 + broad * 0.03, up);
	s.reflectance = 0.045;
	s.occlusion *= lerp(0.7, 1, up);
	s.normal = ToWorld(Bump(s.local_up, f, tilt));
	s.porous = 0.1; s.puddle = (1 - up) * 0.3;
}
