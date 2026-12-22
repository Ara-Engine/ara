// Machine hull made of plates in many sizes, with seams, bolts, vents and strip lights. For ships, stations and factories.
// Param 0: x size of the largest plate, y wear 0..1, z share of lit strips 0..1. Param 1: rgb light colour, w brightness. Param 2: accent colour, w share
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 2), wear = Or(Param(0).y, 0.3), lit = Param(0).z;
	AraFace f = Face(s.local, s.local_up);
	float2 low = floor(f.at / size) * size, high = low + size;
	float id = Hash(low * 1.37 + 3);
	// Split again and again, each piece on its own terms
	for (int i = 0; i < 5; ++i)
	{
		float2 span = high - low;
		if (min(span.x, span.y) < size * 0.14 || Hash(low + i * 7.1 + id) < 0.16 * i) break;
		bool wide = span.x * (0.7 + 0.6 * id) > span.y;
		float cut = lerp(0.25, 0.75, round(Hash(low * 2.1 + i + id) * 4) / 4);
		if (wide) { float at = lerp(low.x, high.x, cut); if (f.at.x < at) high.x = at; else low.x = at; }
		else { float at = lerp(low.y, high.y, cut); if (f.at.y < at) high.y = at; else low.y = at; }
		id = Hash(low * 3.3 + high * 1.7 + i);
	}
	float2 span = high - low, mid = (low + high) * 0.5, at = f.at - mid, edge = span * 0.5 - abs(at);
	float d = min(edge.x, edge.y), w = max(0.004, PixelSize());
	float seam = 1 - smoothstep(w * 0.5, w, d), bevel = (1 - smoothstep(0.004, 0.018, d)) * Detail(0.012);
	float2 slope = (edge.x < edge.y ? float2(sign(at.x), 0) : float2(0, sign(at.y))) * bevel * 0.55;
	float3 p = s.local + 20;
	float grime = Fbm(p * 1.7, 4), run = Fbm(float3(p.x * 6, p.y * 0.6, p.z * 6), 3);
	float3 color = s.color * lerp(0.72, 1.12, frac(id * 5.7));
	if (frac(id * 13.7) < Param(2).w) color = Param(2).rgb;
	float rough = lerp(0.32, 0.6, frac(id * 9.1)), metal = 0.55;
	float3 glow = 0;
	// Bolts
	float2 bolt = edge - 0.035;
	float head = length(bolt);
	[branch] if (min(span.x, span.y) > 0.25 && Detail(0.012) > 0)
	{
		float b = 1 - smoothstep(0.008, 0.011, head);
		slope += normalize(bolt + 1e-5) * -sign(at) * smoothstep(0.004, 0.01, head) * b * 0.9 * Detail(0.012);
		color *= 1 - b * 0.25;
	}
	float kind = frac(id * 31.3);
	bool inner = all(edge > 0.05);
	if (kind < 0.12 && inner) // vent
	{
		float slot = frac((span.x > span.y ? f.at.x : f.at.y) * 22), open = smoothstep(0.35, 0.5, slot) * (1 - smoothstep(0.9, 1, slot));
		float k = Detail(0.03);
		color *= lerp(0.55, 1 - open * 0.92, k); rough = lerp(rough, 0.9, open);
	}
	else if (kind > 1 - lit) // strip light
	{
		float2 half_size = float2(span.x > span.y ? span.x * 0.38 : 0.012, span.x > span.y ? 0.012 : span.y * 0.38);
		float2 q = abs(at) - half_size;
		float on = 1 - smoothstep(0, max(0.004, w), max(q.x, q.y));
		glow = (any(Param(1).rgb) ? Param(1).rgb : float3(0.25, 0.75, 1)) * Or(Param(1).w, 9) * on;
		color = lerp(color, 0.02, on);
	}
	float bare = smoothstep(0.75, 0.9, bevel * 0.6 + Noise(p * 9) * 0.5 + Noise(p * 40) * 0.25) * wear;
	color = lerp(color, float3(0.55, 0.54, 0.52), bare);
	metal = lerp(metal, 1, bare);
	color *= lerp(1, 0.5, smoothstep(0.5, 0.85, max(grime, run)) * wear * 1.2) * (1 - seam * 0.85);
	s.color = color; s.metalness = metal * (1 - seam); s.emissive += glow;
	s.roughness = saturate(rough + (grime - 0.5) * 0.35 * wear + seam * 0.3);
	s.occlusion *= 1 - seam * 0.6;
	s.normal = ToWorld(Bump(s.local_up, f, slope));
	s.porous = 0.1;
}
