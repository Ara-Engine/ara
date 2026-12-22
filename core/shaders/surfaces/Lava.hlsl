// Slow lava under a broken crust. Param 0: x flow speed, y crust 0..1, z scale. Param 1: rgb colour, w brightness
void Surface(inout AraSurface s)
{
	float speed = Or(Param(0).x, 0.12), crust = Or(Param(0).y, 0.55), scale = Or(Param(0).z, 1);
	AraFace f = Face(s.position, s.up);
	float2 p = f.at / scale;
	float t = Time() * speed;
	float2 bend = float2(Fbm(p * 0.6 + t * 0.4, 3), Fbm(p * 0.6 + 19 - t * 0.3, 3)) - 0.5;
	float2 q = p + bend * 1.6 + float2(t, t * 0.35);
	float3 plate = Cells(q * 0.9);
	float seam = 1 - smoothstep(0.03, 0.34 - crust * 0.2, plate.y + (Fbm(q * 4, 3) - 0.5) * 0.14);
	float heat = saturate(seam + (Fbm(q * 1.7 + 3, 4) - 0.35 - crust * 0.45) * 0.9);
	heat *= 0.75 + 0.25 * sin(Time() * 1.3 + plate.z * 20);
	float3 hot = any(Param(1).rgb) ? Param(1).rgb : float3(1, 0.24, 0.03);
	s.emissive += (hot * heat * heat + hot.rgr * float3(1, 0.9, 0.35) * pow(heat, 6) * 0.8) * Or(Param(1).w, 14);
	s.color = lerp(float3(0.035, 0.03, 0.028), 0.01, heat) * (0.6 + Noise(q * 9));
	s.roughness = lerp(0.85, 0.5, heat); s.porous = 0; s.puddle = -1; s.metalness = 0;
	s.normal = Bump(s.up, f, (float2(Noise(q * 7), Noise(q * 7 + 9)) - 0.5) * 0.7 * (1 - heat));
}
