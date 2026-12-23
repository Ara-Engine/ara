// Planks, or solid timber. Boards run along the first direction of each face.
// Param 0: x plank width (negative for one solid piece), y plank length (negative: boards and grain run up), z varnish 0..1, w weathering 0..1
void Surface(inout AraSurface s)
{
	float width = Or(Param(0).x, 0.145), len = abs(Or(Param(0).y, 2.2)), varnish = Param(0).z, old = Param(0).w;
	AraFace f = Face(s.local, s.local_up);
	float2 at = Param(0).y < 0 ? f.at.yx : f.at;
	float gap = 0, id = ObjectRandom();
	float2 slope = 0;
	[branch] if (width > 0)
	{
		float row = floor(at.y / width);
		float along = at.x / len + Hash(float2(row, 5));
		id = Hash(float2(row, floor(along)));
		float2 edge = float2((0.5 - abs(frac(along) - 0.5)) * len, (0.5 - abs(frac(at.y / width) - 0.5)) * width);
		float d = min(edge.x, edge.y), w = max(0.003, PixelSize());
		gap = (1 - smoothstep(w * 0.4, w, d)) * saturate(0.004 / w + 0.35);
		slope = (edge.x < edge.y ? float2(frac(along) < 0.5 ? -1 : 1, 0) : float2(0, frac(at.y / width) < 0.5 ? -1 : 1)) * (1 - smoothstep(0.001, 0.006, d)) * 0.5 * Detail(0.006);
	}
	// Growth rings cut lengthwise: long soft waves with sharp late wood
	float2 g = at * float2(0.55, 8.5) + id * 37;
	float warp = Fbm(g * float2(1, 0.35), 3) * 2.2, rings = frac(g.y * 0.9 + warp * 2.4 + id * 9);
	float late = smoothstep(0.35, 0.95, rings) * (1 - smoothstep(0.95, 1, rings));
	// Close by, the single years: fine lines that close into long pointed arches where the saw cut a ring twice
	float year = frac(at.y * 42 + Fbm(float2(at.x * 0.55, at.y * 4.5) + id * 53, 3) * 13);
	float years = (smoothstep(0.25, 0.9, year) * (1 - smoothstep(0.9, 1, year)) - 0.33) * Detail(0.02);
	float fibre = Fbm(at * float2(9, 260) + id * 11, 2) * Detail(0.01) + 0.5 * (1 - Detail(0.01));
	float2 k = at * float2(1.1, 6) + id * 71;
	float3 knot = Cells(k * 0.45);
	float eye = (1 - smoothstep(0.03, 0.12, knot.x)) * step(0.82, knot.z);
	float3 light = float3(0.46, 0.27, 0.13), dark = float3(0.21, 0.10, 0.045);
	float3 color = lerp(light, dark, late * 0.32 + years * 0.4 + 0.1 + (fibre - 0.5) * 0.35 + eye * 0.8) * lerp(0.68, 1.18, id);
	color = lerp(color, dot(color, 0.33) * float3(1.0, 0.97, 0.93) * 1.1, old * 0.8);
	s.color *= color * (1 - gap * 0.88);
	s.roughness = lerp(0.62 + late * 0.12 + (fibre - 0.5) * 0.2 + old * 0.2, 0.2 + fibre * 0.08 + years * 0.06, varnish);
	s.occlusion *= 1 - gap * 0.7;
	slope.y += (fibre - 0.5) * lerp(0.35, 0.03, varnish) + late * 0.05;
	s.normal = ToWorld(Bump(s.local_up, f, Param(0).y < 0 ? slope.yx : slope));
	s.porous = lerp(0.7, 0.05, varnish);
}
