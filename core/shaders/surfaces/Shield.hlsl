// Energy field of hexagons that glows at grazing angles and where Param 2 (xyz position, w seconds since) was hit. Use with a transparent, additive material.
// Param 0: x cell size, y edge power. Param 1: rgb colour, w brightness
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 0.35);
	AraFace f = Face(s.local, s.local_up);
	float2 p = f.at / size, r = float2(1, 1.7320508), a = fmod(abs(p) + 100 * r, r) - r * 0.5, b = fmod(abs(p) + 100 * r + r * 0.5, r) - r * 0.5;
	float2 g = dot(a, a) < dot(b, b) ? a : b, id = p - g;
	float2 h = abs(g);
	float edge = 0.5 - max(h.x, dot(h, r * 0.5)), mark = 1 - smoothstep(0.015, 0.06, edge);
	float rim = pow(1 - saturate(abs(dot(s.view, s.up))), Or(Param(0).y, 2.5));
	float wave = 0;
	[branch] if (Param(2).w > 0) { float ring = length(s.position - Param(2).xyz) / size - Param(2).w * 17; wave = exp(-ring * ring * 0.6) * exp(-Param(2).w * 2.2) * 2.5; }
	float pulse = 0.5 + 0.5 * sin(Time() * 1.7 + Hash(floor(id * 7)) * 6.28);
	float3 color = any(Param(1).rgb) ? Param(1).rgb : float3(0.15, 0.6, 1);
	float amount = rim * 0.9 + mark * (0.12 + 0.22 * pulse + rim + wave) + wave * 0.5;
	s.color = 0; s.emissive = color * amount * Or(Param(1).w, 5); s.alpha = saturate(amount); s.roughness = 1; s.reflectance = 0; s.porous = 0; s.puddle = -1; s.shelter = 1;
}
