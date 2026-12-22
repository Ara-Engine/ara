// The air of a planet, seen from outside: a ball a little larger than it, with an additive material.
// Param 0: x radius of the ground as a share of this ball, y density. Param 1: rgb colour, w brightness
void Surface(inout AraSurface s)
{
	float outer = length(s.local), inner = outer * Or(Param(0).x, 0.97), thick = outer - inner;
	float3 way = -s.view, center = s.position - ToWorld(s.local), from = s.position - center, sun = normalize((float3)GetSunDirection());
	float b = dot(from, way), c = dot(from, from), exit = -b + sqrt(max(0, b * b - c + outer * outer)), hit = b * b - c + inner * inner; if (hit > 0 && b < 0) exit = -b - sqrt(hit);
	float3 tint = any(Param(1).rgb) ? Param(1).rgb : float3(0.16, 0.4, 1); float3 light = 0; const int steps = 10; float jump = max(0, exit) / steps, deep = 0;
	for (int i = 0; i < steps; ++i)
	{
		float3 p = from + way * (jump * (i + 0.5)); float r = length(p), high = saturate((r - inner) / thick), air = exp(-high * 5) * (1 - high) * jump / thick; deep += air;
		float up = dot(p / r, sun), lit = smoothstep(-0.2, 0.22, up), dusk = exp(-pow(up * 7.5, 2));
		light += air * exp(-deep * 0.12) * lit * lerp(tint, float3(1, 0.34, 0.1) * dot(tint, 0.5), dusk * 0.75);
	}
	float along = dot(way, sun); light *= 0.75 * (1 + along * along) + 1.6 * pow(saturate(along), 24);
	s.color = 0; s.emissive = light * Or(Param(0).y, 1) * Or(Param(1).w, 0.55) * (float3)GetSunColor() * 0.12; s.alpha = 1; s.reflectance = 0; s.roughness = 1; s.porous = 0; s.puddle = -1; s.shelter = 1;
}
