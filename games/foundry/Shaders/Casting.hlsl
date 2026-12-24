// Iron fresh from the mould. Param 0: x how hot it still is, 1 to 0. Corners and flakes of scale go dark first
void Surface(inout AraSurface s)
{
	const float3 q = s.local + ObjectRandom() * 40;
	const float grain = Fbm(q * 26, 3), flake = Fbm(q * 7 + 5, 4), scale = smoothstep(.5, .62, flake);
	const float heat = saturate(Param(0).x * lerp(1.05, .6, scale) + (grain - .5) * .14);
	s.color *= lerp(1.25, .55, scale) * (.6 + grain * .8);
	s.roughness = lerp(.42, .85, scale) + (grain - .5) * .2;
	s.emissive += float3(1, lerp(.06, .42, heat * heat), .10 * heat * heat * heat) * pow(heat, 4) * 4;
	s.normal = NoiseNormal(s.normal, s.position, 40, .25);
}
