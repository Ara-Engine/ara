// A gull far away: its wings beat, and glide now and then. uv.x is metres along the wing, uv.y differs from bird to bird.
void Vertex(inout AraVertex v)
{
	float t = v.time * 7 + v.uv.y * 40, beat = saturate(sin(v.time * 0.6 + v.uv.y * 23) * 2 + 0.7);
	v.position.y += (sin(t - v.uv.x * 1.6) * 0.5 * beat + 0.18) * v.uv.x * v.uv.x * 1.3;
}
void Surface(inout AraSurface s) { s.color = lerp(float3(0.62, 0.63, 0.64), float3(0.06, 0.06, 0.07), smoothstep(0.55, 0.62, s.uv.x)); s.roughness = 0.8; }
