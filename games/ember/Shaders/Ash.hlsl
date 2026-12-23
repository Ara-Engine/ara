// Somebody burnt to coal who still walks: their own picture, black and dry, with the heat showing through a few long cracks. The glow comes from the figure's Glow, so it goes out when they do.
// Param 0: x cracks across the picture, y how much of the old colours is left
void Surface(inout AraSurface s)
{
	float many = Or(Param(0).x, 9), left = Or(Param(0).y, 0.35); float2 p = s.uv * many; float3 heat = s.emissive;
	float2 bent = p + (float2(Fbm(p * 1.3, 4), Fbm(p * 1.3 + 40, 4)) - 0.5) * 1.1; float3 big = Cells(bent), fine = Cells(bent * 3.1 + 4);
	float place = Fbm(p * 0.55 + 7, 3), open = smoothstep(0.42, 0.72, place); // where it burns under the skin
	float width = 0.012 + 0.05 * open * Fbm(p * 4, 2), crack = (1 - smoothstep(width * 0.4, width, big.y)) * smoothstep(0.1, 0.45, open), hair = (1 - smoothstep(0.015, 0.05, fine.y)) * smoothstep(0.45, 0.95, open);
	float breath = 0.75 + 0.25 * sin(Time() * 1.7 + place * 20), near_ = exp(-big.y * 14) * open;
	float grey = dot(s.color, float3(0.3, 0.55, 0.15)), flake = Fbm(p * 7, 4), ash = smoothstep(0.52, 0.7, Fbm(p * 2.6 + 3, 4) + 0.25 * saturate(s.up.y));
	s.color = lerp(grey.xxx * float3(0.40, 0.38, 0.37), s.color * 0.6, left) * lerp(0.35, 1.0, flake) + 0.008;
	s.color = lerp(s.color, float3(0.27, 0.265, 0.26) * lerp(0.6, 1.1, flake), ash * 0.6) * (1 - 0.7 * smoothstep(0.06, 0.0, big.y));
	s.emissive = heat * breath * (crack * float3(1, 1.15, 1.6) + hair * float3(0.5, 0.4, 0.3) + near_ * float3(0.05, 0.03, 0.02));
	s.roughness = lerp(max(s.roughness, 0.6), 0.95, ash); s.metalness *= 0.6;
	s.normal = normalize(s.normal + (Fbm(p * 9, 3) - 0.5) * 0.3 * Detail(0.006)); s.shelter = 0.6;
}
