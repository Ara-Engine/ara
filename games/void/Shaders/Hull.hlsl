// Hull of a ship: plates within plates, rows of lit windows, painted plates, soot around the seams.
// Param 0: x height of the big plates in metres, y share of them with windows, z soot 0..1, w seed
// Param 1: rgb paint, w share of painted plates. Param 2: rgb light behind the windows, w brightness

struct Plate { float id, other, edge; float2 way, at; };
// Rows of plates of uneven length
Plate Lay(float2 at, float size, float seed)
{
	Plate p; float row = floor(at.y / size), wide = size * lerp(1.1, 2.9, Hash(row * 3.7 + seed)), along = at.x / wide + Hash(row + seed * 1.3) * 7, column = floor(along);
	float2 cell = float2(column, row) + seed * 5.3; p.id = Hash(cell); p.other = Hash(cell + 31.7);
	p.at = float2(frac(along) * wide, at.y - row * size); float2 low = p.at, high = float2(wide, size) - p.at, e = min(low, high);
	p.edge = min(e.x, e.y); p.way = e.x < e.y ? float2(low.x < high.x ? -1 : 1, 0) : float2(0, low.y < high.y ? -1 : 1);
	return p;
}
float Seam(float edge, float width) { float w = max(width, PixelSize() * 0.75); return (1 - smoothstep(w * 0.4, w, edge)) * saturate(width * 1.6 / w); }

void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 12), soot = Param(0).z, seed = Param(0).w; AraFace f = Face(s.local, s.local_up);
	if (f.up.z > 0.5) { f.at = f.at.yx; f.right = float3(0, 0, 1); f.up = float3(1, 0, 0); }    // rows run along the ship on decks too
	float2 at = f.at + 400 * size;
	Plate big = Lay(at, size, seed), mid = Lay(at + big.id * 97, size * 0.31, seed + 3), small = Lay(at + mid.id * 53, size * 0.09, seed + 8);
	bool split = big.other < 0.8, fine = split && mid.other < 0.45;
	float fades = Detail(size * 0.05), fades2 = Detail(size * 0.014);
	float3 color = s.color * lerp(0.74, 1.12, big.id); float rough = lerp(0.38, 0.62, big.other);
	if (big.other * 7.7 % 1 < Param(1).w) color = Param(1).rgb * lerp(0.8, 1.1, mid.id);
	if (split) { color *= lerp(1, lerp(0.78, 1.16, mid.id), fades); rough += (mid.other - 0.5) * 0.18 * fades; }
	if (fine) color *= lerp(1, lerp(0.72, 1.15, small.id), fades2);
	float deep = Seam(big.edge, size * 0.012), groove = max(deep, max(split ? Seam(mid.edge, size * 0.006) * 0.75 : 0, fine ? Seam(small.edge, size * 0.003) * 0.6 : 0));
	float2 slope = big.way * (1 - smoothstep(size * 0.008, size * 0.03, big.edge)) * 0.5 * Detail(size * 0.02);
	if (split) slope += mid.way * (1 - smoothstep(size * 0.004, size * 0.014, mid.edge)) * 0.45 * Detail(size * 0.01);
	// Windows in rows, many of them dark
	float3 glow = 0;
	[branch] if (big.id > 1 - Param(0).y && big.edge > size * 0.06)
	{
		float2 cell = float2(size * 0.13, size * 0.17), q = big.at / cell, id = floor(q); q = abs(frac(q) - 0.5) * cell;
		float2 half_size = cell * float2(0.27, 0.17); float w = max(size * 0.002, PixelSize()), pane = 1 - smoothstep(-w * 0.5, w * 0.5, max(q.x - half_size.x, q.y - half_size.y));
		float lamp = Hash(id + big.id * 91), row = step(frac(id.y * 0.37 + big.other), 0.4), on = lamp > 0.42 ? 0.25 + lamp : 0.012; pane = lerp(0.18, pane, Detail(cell.y * 0.35)) * row; on = lerp(0.45, on, Detail(cell.y * 0.35));
		float3 light = any(Param(2).rgb) ? Param(2).rgb : float3(1, 0.78, 0.5); light = lerp(light, float3(0.7, 0.88, 1), step(0.86, lamp));
		glow = light * Or(Param(2).w, 3.2) * pane * on; color = lerp(color, 0.015, pane); rough = lerp(rough, 0.12, pane);
	}
	// Soot settles in the seams and runs back from them
	float3 p = s.local / size; float dirt = Fbm(p * float3(5, 5, 1.6) + seed, 5), run = Fbm(p * float3(17, 17, 2.1), 4);
	float dark = soot * saturate(smoothstep(0.42, 0.75, dirt) * 0.75 + smoothstep(0.5, 0.8, run) * 0.4 + exp(-big.edge / size * 26) * 0.35);
	color *= (1 - dark * 0.72) * (1 - groove * 0.86); float bare = smoothstep(0.62, 0.8, run) * soot * 0.35 * fades;
	s.color = lerp(color, 0.42, bare); s.metalness = lerp(s.metalness, 1, bare) * (1 - groove); s.roughness = saturate(rough + dark * 0.25 - bare * 0.1 + groove * 0.3); s.occlusion *= 1 - groove * 0.6;
	s.emissive += glow; s.normal = ToWorld(Bump(s.local_up, f, slope)); s.porous = 0;
}
