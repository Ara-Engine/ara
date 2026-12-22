// Dark columns, wet and overgrown where the sea reaches them.
void Surface(inout AraSurface s)
{
	float3 p = s.position; float around = atan2(s.local.z, s.local.x);
	float bands = Noise(float2(p.y * 2.6 + Noise(float2(around * 3, p.y)) * .6, ObjectRandom() * 40));
	float grain = Fbm(float3(s.local.x * 5, p.y * 2.2, s.local.z * 5), 4);
	s.color *= .72 + .5 * grain; s.color = lerp(s.color, s.color * float3(.72, .70, .72), smoothstep(.45, .6, bands));
	s.normal = NoiseNormal(s.normal, p, 5, .35 * Detail(.1));
	float reach = p.y - (Noise(p.xz * 1.7 + around) - .5) * .5;
	float wet = 1 - smoothstep(.35, .75, reach), weed = (1 - smoothstep(-.1, .45, reach)) * smoothstep(.35, .6, grain + .1);
	s.color = lerp(s.color, float3(.035, .06, .022), weed * .85); s.color *= lerp(1, .5, wet); s.roughness = lerp(.88, .24, wet);
	s.puddle = -1;
}
