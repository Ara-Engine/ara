// Wooden shingles on roofs and walls: rows that hang over each other. For flat slopes and walls.
// Param 0: x width of a shingle, y height of a row, z weathering 0..1 (silver grey), w how round the ends are 0..1
struct Shake { float2 cell; float side, above, below; };
inline Shake ShakeAt(float2 q, float row, float round)
{
	Shake k;
	float x = q.x + fmod(abs(row), 2) * 0.5 + (Hash(float2(row, 7)) - 0.5) * 0.3, u = frac(x) - 0.5;
	k.cell = float2(floor(x), row); k.side = 0.5 - abs(u); k.above = 1 - (q.y - row);
	// Where its lower end runs, as a share of the row: rounded, and never quite in line
	float end = round * (1 - sqrt(saturate(1 - 3.9 * u * u))) + max(0, Hash(k.cell + 5) - 0.6) * 0.3;
	k.below = q.y - row - end;
	return k;
}
void Surface(inout AraSurface s)
{
	float2 size = float2(Or(Param(0).x, 0.12), Or(Param(0).y, 0.19));
	float old = Or(Param(0).z, 0.5), round = Or(Param(0).w, 0.35);
	// Along the slope, whatever its pitch
	float3 n = s.local_up; AraFace f;
	f.up = abs(n.y) > 0.98 ? float3(0, 0, 1) : normalize(float3(0, 1, 0) - n * n.y); f.right = cross(f.up, n);
	f.at = float2(dot(s.local, f.right), dot(s.local, f.up));
	float2 q = f.at / size; float row = floor(q.y);
	Shake k = ShakeAt(q, row, round); bool under = k.below < 0;
	float gapAbove = under ? -k.below : k.above;          // to the end that hangs over this place
	if (under) k = ShakeAt(q, row - 1, round);
	float id = Hash(k.cell), id2 = Hash(k.cell + 31), px = PixelSize();
	float gap = (1 - smoothstep(0.0012, max(0.004, px), k.side * size.x)) * saturate(0.005 / max(0.005, px));
	float dark = 1 - smoothstep(0, 0.16, gapAbove), lip = (1 - smoothstep(0, 0.1, k.below)) * (under ? 0 : 1);
	float grain = Fbm(float2(f.at.x * 190 + id * 50, f.at.y * 7), 2) * Detail(0.01) + 0.5 * (1 - Detail(0.01));
	float3 color = lerp(float3(0.20, 0.115, 0.06), float3(0.33, 0.20, 0.11), id) * lerp(0.7, 1.25, grain);
	color = lerp(color, dot(color, 0.4) * float3(1.02, 1.0, 0.96) * 0.95, saturate(old * lerp(0.6, 1.3, id2)));
	color = lerp(color, float3(0.07, 0.085, 0.03), smoothstep(0.6, 0.85, Fbm(s.local * 1.3, 3)) * old * 0.6 * lerp(0.4, 1, grain));   // moss in damp places
	s.color *= color * (1 - dark * 0.6) * (1 - gap * 0.75);
	s.roughness = lerp(0.8, 0.95, old); s.porous = 0.75; s.occlusion *= (1 - dark * 0.55) * (1 - gap * 0.6);
	s.normal = ToWorld(Bump(s.local_up, f, float2((id - 0.5) * 0.12 + (grain - 0.5) * 0.3 * Detail(0.01), lip * 0.55 - 0.05 + (id2 - 0.5) * 0.08)));
}
