// Straw on roofs and stacks: stalks that run down the slope, laid in courses that end in a ragged edge.
// Param 0: x height of a course in metres (0.001 for loose hay)
void Surface(inout AraSurface s)
{
	float course = Or(Param(0).x, 0.34);
	AraFace f = Face(s.local, s.local_up);
	float2 at = f.at + 0.03 * float2(Noise(f.at * 3), Noise(f.at * 3 + 40));
	float stalk = Fbm(at * float2(120, 5), 3) * Detail(0.012) + 0.5 * (1 - Detail(0.012)), tuft = Noise(at * float2(16, 2.2)), old = Fbm(s.local * 0.8, 3);
	float3 color = lerp(float3(0.11, 0.07, 0.03), float3(0.40, 0.29, 0.13), saturate((stalk - 0.5) * 1.8 + 0.25 + tuft * 0.5));
	color = lerp(color, dot(color, 0.33) * float3(1, 0.98, 0.93), smoothstep(0.35, 0.7, old) * 0.6);   // weathered grey in places
	float shade = 1, lip = 0;
	[branch] if (course > 0.01)
	{
		float up = s.local.y / course + (tuft - 0.5) * 0.35 + (Noise(float2(at.x * 55, 3)) - 0.5) * 0.12, t = frac(up);
		lip = 1 - smoothstep(0, 0.16, t); shade = lerp(0.42, 1, smoothstep(0, 0.3, 1 - t)) * (1 + 0.12 * (Hash(floor(up)) - 0.5));
	}
	s.color *= color * shade;
	s.roughness = 0.95; s.porous = 0.9; s.occlusion *= lerp(0.55, 1, saturate(shade)) * lerp(0.75, 1, stalk);
	s.normal = ToWorld(Bump(s.local_up, f, float2((stalk - 0.5) * 0.9 + (tuft - 0.5) * 0.35, lip * 0.35)));
}
