// Painted race track kerb: blocks along v in metres, worn by tyres. Param 0: x block length. Params 1 and 2: the two colours.
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 1.0), broad = Fbm(s.position.xz * 0.8, 3), fine = Fbm(s.position.xz * 14, 3);
	float w = max(0.004, length(ara_ux) + length(ara_uy)), t = frac(s.uv.y / (size * 2));
	float red = smoothstep(0, w, t) * smoothstep(0, w, 0.5 - t);
	float3 a = any(Param(1).rgb) ? Param(1).rgb : float3(0.42, 0.022, 0.02), b = any(Param(2).rgb) ? Param(2).rgb : float3(0.62, 0.61, 0.58);
	float worn = smoothstep(0.55, 0.85, fine * 0.6 + broad * 0.5);
	float joint = 1 - smoothstep(0.008, 0.02, abs(frac(s.uv.y / size + 0.5) - 0.5) * size);
	s.color *= lerp(lerp(b, a, red) * (0.8 + 0.3 * broad), float3(0.2, 0.2, 0.195), worn * 0.6) * (1 - joint * 0.6);
	s.roughness = lerp(0.55, 0.85, worn);
	s.porous = 0.5;
}
