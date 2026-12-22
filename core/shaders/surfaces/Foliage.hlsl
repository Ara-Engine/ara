// Leaves and blades that move in the wind, as far as MeshBuilder.Wind lets each point.
// Param 0: x bend 0..1, y flutter 0..1, z colour variety 0..1, w 1 for blades: both sides are lit like the ground they stand on. Param 1: colour of the tips
void Vertex(inout AraVertex v)
{
	float3 wind = Wind().xyz;
	float strength = length(wind.xz), bend = Or(Param(0).x, 0.5), flutter = Or(Param(0).y, 0.5), give = v.sway, rhythm = Hash(floor(v.position.xz * 1.7)) * 6.28;
	if (give <= 0 || strength < 0.01) return;
	float2 along = wind.xz / strength;
	float gust = Noise(v.position.xz * 0.07 - along * v.time * strength * 0.11) * 1.3 + 0.25;
	float wave = sin(v.time * 1.7 + dot(v.position.xz, float2(0.31, 0.23)) + rhythm * 0.3) * 0.25;
	float push = min(strength * 0.055, 1.1) * (gust + wave) * bend * give;
	v.position.xz += along * push;
	v.position.y -= push * push * 0.45;
	v.position += float3(sin(v.time * 7.3 + rhythm * 7), sin(v.time * 8.9 + rhythm * 11) * 0.5, sin(v.time * 6.7 + rhythm * 4)) * give * flutter * 0.012 * min(strength, 6);
}
void Surface(inout AraSurface s)
{
	if (Param(0).w > 0 ? s.normal.y < 0 : dot(s.normal, s.view) < 0) s.normal = -s.normal;
	float vary = Or(Param(0).z, 0.4), patches = Fbm(s.position.xz * 0.13, 3), near = Hash(floor(s.position.xz * 3));
	s.color *= lerp(1, lerp(0.6, 1.45, patches) * lerp(0.85, 1.15, near), vary);
	s.color = lerp(s.color, s.color.g * float3(1.5, 1.2, 0.42), smoothstep(0.5, 0.85, patches) * vary * 0.6);
	// The sky is blue but the light between leaves has passed through others: it leaves them green, also in the shade.
	s.color *= float3(1, 1.02, 0.68); s.occlusion *= 0.8;
	if (any(Param(1).rgb)) s.color = lerp(s.color, Param(1).rgb, saturate(s.uv.y * s.uv.y) * 0.6);
	s.porous = 0.25; s.soak = 0.55; s.puddle = -1;
}
