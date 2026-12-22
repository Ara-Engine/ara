// Weapons, seen from a hand's width away: a grain in the finish, edges rubbed bare, fine scratches and dust from the road.
// Param 0: x metal under the finish 0..1, y wear 0..1, z dust 0..1
void Surface(inout AraSurface s)
{
	float metal = Param(0).x, wear = Param(0).y, dust = Param(0).z;
	float3 p = s.local, a = abs(s.local_up);
	AraFace f = Face(p, s.local_up);
	float grain = Fbm(p * 700, 2) * Detail(0.0014), smudge = Fbm(p * 17, 4), patchy = Fbm(p * 38, 4);
	float2 q = mul(float2x2(0.86, 0.5, -0.5, 0.86), f.at) * float2(14, 420);
	float scratch = smoothstep(0.86, 0.98, Noise(q + Fbm(f.at * 30, 2) * 5)) * step(0.5, Noise(f.at * 34)) * Detail(0.002) * wear;
	// Rounded edges are where the normal is between two axes
	float edge = smoothstep(0.03, 0.20, 1 - max(a.x, max(a.y, a.z))) * smoothstep(0.42, 0.62, patchy + wear * 0.22 - 0.08) * wear;
	float bare = saturate(edge + scratch * 0.7);
	float settled = dust * saturate(Fbm(p * 9 + 3, 4) * 1.7 - 0.55 + s.local_up.y * 0.25) * (1 - edge);
	s.color = s.color * (0.78 + 0.34 * smudge + 0.16 * grain);
	s.color = lerp(s.color, lerp(s.color * 1.7 + 0.02, float3(0.33, 0.325, 0.32), metal), bare);
	s.color = lerp(s.color, float3(0.30, 0.215, 0.14), settled * 0.42);
	s.metalness = metal * lerp(0.35, 0.95, bare) * (1 - settled * 0.6);
	s.roughness = saturate(lerp(s.roughness + (smudge - 0.5) * 0.30 + grain * 0.08, 0.34, bare * metal) + settled * 0.3);
	s.normal = ToWorld(Bump(s.local_up, f, float2(Noise(p.xy * 900 + p.z * 700) - 0.5, Noise(p.zy * 900 + p.x * 700) - 0.5) * 0.10 * Detail(0.0012)));
}
