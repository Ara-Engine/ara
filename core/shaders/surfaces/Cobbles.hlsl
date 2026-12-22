// Rounded paving stones.
// Param 0: x stone size, y roundness 0..1. Param 1: joint colour
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 0.16), round = lerp(0.15, 0.6, Or(Param(0).y, 0.5));
	AraFace f = Face(s.local, s.local_up);
	float4 stone = Pebbles(f.at / size, round), grain = s.secondary ? float4(0, 0, 0, 0.5) : FbmD(s.local, 28, 4);
	float show = Detail(size * 0.6);
	float3 color = lerp(float3(0.19, 0.185, 0.18), float3(0.36, 0.34, 0.31), stone.w) * (0.7 + 0.6 * grain.w);
	color = lerp(color, color * float3(1.2, 0.95, 0.75), step(0.8, frac(stone.w * 7.3)));
	float3 joint = any(Param(1).rgb) ? Param(1).rgb : float3(0.09, 0.08, 0.06);
	float up = smoothstep(0.02, 0.4, stone.z);
	s.color = lerp(joint * (0.5 + grain.w), s.color * color, up);
	s.roughness = lerp(0.95, 0.62 + 0.3 * grain.w, up);
	s.occlusion *= lerp(0.4, 1, up);
	s.normal = ToWorld(Bump(Bump(s.local_up, grain.xyz * 0.003), f, -stone.xy * 0.75 * Bumps(size * 0.6, 0.3)));
	s.porous = 0.6;
	s.puddle = (1 - up) * 0.9 - 0.15;
}
