// A building front with rows of windows and rooms behind them. One box becomes a tower.
// Param 0: x window width, y floor height, z share of lit rooms 0..1, w glass share of a cell 0..1. Param 1: rgb light colour, w brightness
void Surface(inout AraSurface s)
{
	float2 cell_size = float2(Or(Param(0).x, 2.4), Or(Param(0).y, 3.2));
	float lit = Param(0).z, share = Or(Param(0).w, 0.68);
	float3 p = s.local;
	float seed = ObjectRandom() * 91;
	float4 grain = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(p, 9, 4);
	float streak = Fbm(float3(p.x * 1.3, p.y * 0.12, p.z * 1.3), 3);
	float3 wall = s.color * float3(0.46, 0.44, 0.41) * (0.75 + 0.3 * grain.w) * lerp(1.1, 0.7, streak);
	s.porous = 0.85; s.roughness = 0.86;
	[branch] if (abs(s.local_up.y) > 0.5) { s.color = wall * 0.6; s.normal = ToWorld(Bump(s.local_up, grain.xyz * 0.006)); return; }
	AraFace f = Face(p, s.local_up);
	float2 q = f.at / cell_size, cell = floor(q), at = (q - cell - 0.5) * cell_size;
	float2 opening = cell_size * float2(share * 0.5, share * 0.44), edge = opening - abs(at);
	float d = min(edge.x, edge.y), w = max(0.01, PixelSize());
	float in_window = smoothstep(-w * 0.5, w * 0.5, d), frame = in_window * (1 - smoothstep(0.05, 0.05 + w, d));
	float bar = in_window * (1 - smoothstep(0.02, 0.02 + w, abs(at.x)));
	frame = max(frame, bar);
	float ledge = smoothstep(0.02, 0.05, -(at.y + opening.y)) * (1 - smoothstep(0.09, 0.12, -(at.y + opening.y))) * step(abs(at.x), opening.x + 0.08);
	s.normal = ToWorld(Bump(s.local_up, grain.xyz * 0.004));
	s.color = lerp(wall, wall * 1.35, ledge) * lerp(0.6, 1, smoothstep(0, 0.12, abs(d)));
	s.occlusion *= lerp(0.7, 1, smoothstep(0, 0.2, -d + step(0, d)));
	[branch] if (in_window > 0.001)
	{
		// Follow the view through the glass into a box-shaped room
		float side = Hash(cell + seed), other = Hash(cell + seed + 33);
		float3 v = ToLocal(-s.view);
		float3 dir = float3(dot(v, f.right), dot(v, f.up), max(0.08, -dot(v, s.local_up)));
		float3 room = float3(cell_size, 4.5), from = float3(at + cell_size * 0.5, 0);
		float3 far = max(sign(dir) * room, 0), t3 = (far - from) / (dir + (abs(dir) < 1e-4) * 1e-4);
		float t = min(t3.x, min(t3.y, t3.z));
		float3 hit = from + dir * t;
		float3 inside = lerp(float3(0.5, 0.46, 0.40), float3(0.36, 0.42, 0.46), other) * (t == t3.y ? (dir.y < 0 ? 0.35 : 0.9) : 0.62);
		inside *= 0.7 + 0.3 * step(0.5, frac(hit.x * 0.8 + side)) * step(hit.y, 1.1 + side); // furniture
		bool on = side < lit;
		float curtain = step(0.6, other) * step(abs(at.x) * 2, opening.x * 2) * step(opening.x * (1.25 - other), abs(at.x));
		inside = lerp(inside, float3(0.6, 0.57, 0.5), curtain * 0.8);
		float3 lamp = (any(Param(1).rgb) ? Param(1).rgb : lerp(float3(1, 0.72, 0.42), float3(0.8, 0.9, 1), step(0.8, other))) * Or(Param(1).w, 1.6);
		float3 seen = inside * (on ? lamp * (0.45 + 0.9 * side / max(lit, 0.01)) * lerp(1, 0.35, saturate(t / 7)) : 0.02);
		float glass = in_window * (1 - frame);
		s.color = lerp(lerp(s.color, float3(0.07, 0.075, 0.08), in_window), 0.015, glass);
		s.emissive += seen * glass;
		s.roughness = lerp(lerp(s.roughness, 0.4, frame), 0.03, glass);
		s.reflectance = lerp(s.reflectance, 0.09, glass);
		s.porous *= 1 - in_window;
		s.normal = normalize(lerp(s.normal, s.up + ToWorld(f.right * (side - 0.5) + f.up * (other - 0.5)) * 0.012, glass));
	}
}
