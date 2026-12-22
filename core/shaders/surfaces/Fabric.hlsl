// Woven cloth. Param 0: x threads per metre, y fuzz 0..1. Param 1: second thread colour, w > 0 turns it on
void Surface(inout AraSurface s)
{
	float count = Or(Param(0).x, 450), fuzz = Or(Param(0).y, 0.4);
	AraFace f = Face(s.local, s.local_up);
	float2 q = (any(s.uv) ? s.uv : f.at) * count, c = floor(q), t = frac(q) - 0.5;
	bool over = fmod(abs(c.x + c.y), 2) < 0.5;
	float k = saturate(0.7 / max(1e-4, max(length(ara_ux), length(ara_uy)) * count) - 0.4);
	float height = over ? 1 - 4 * t.y * t.y : 1 - 4 * t.x * t.x;
	float2 slope = over ? float2(t.x, t.y * 2.4) : float2(t.x * 2.4, t.y);
	float3 color = Param(1).w > 0 && !over ? Param(1).rgb : s.color;
	if (Param(1).w > 0) color = lerp(lerp(s.color, Param(1).rgb, 0.5), color, k);
	s.color = color * lerp(0.85, lerp(0.45, 1.1, height), k) * (0.88 + 0.24 * Fbm(s.local * 6, 3));
	s.roughness = 0.92; s.reflectance = 0.03; s.porous = 1; s.soak = 0.9;
	s.normal = ToWorld(Bump(s.local_up, f, slope * 0.7 * k));
	s.emissive += s.color * pow(1 - saturate(dot(s.view, s.up)), 3) * 0.06 * fuzz;
}
