// Dark columns, wet and overgrown where the sea reaches them. Scan 0: the stone
void Surface(inout AraSurface s)
{
	float3 p = s.position, q = s.local + ObjectRandom() * 60, px = ToLocal(ara_px), py = ToLocal(ara_py);
	AraScan r = ScanSides(0, q, s.local_up, px, py), big = ScanSides(0, q + 7.7, s.local_up, px, py, 4.3);
	// They cooled in slices as high as an arm is long
	float slice = q.y * 1.4 + (Fbm(q * 1.3, 3) - .5) * .5, joint = abs(frac(slice) - .5) * 2, gap = smoothstep(.93, .985, joint) * smoothstep(.3, .5, Noise(q * float3(1.1, 0, 1.1) + floor(slice + .5) * 5.3));
	s.color = ScanTint(r, 0, s.color) * lerp(1, big.color / max(.02, ScanMean(0)), .6) * lerp(.8, 1.2, Hash(floor(slice) + ObjectRandom() * 40)) * lerp(1, .35, gap);
	s.normal = ToWorld(normalize(s.local_up + r.tilt * .9 + big.tilt * .6)); s.occlusion *= r.occlusion * big.occlusion * lerp(1, .5, gap); s.roughness = r.roughness;
	float reach = p.y - (Noise(p.xz * 1.7) - .5) * .5 - (r.height - .5) * .25;
	float wet = 1 - smoothstep(.35, .75, reach), weed = (1 - smoothstep(-.1, .5, reach)) * smoothstep(.3, .6, r.height + .15);
	s.color = lerp(s.color, float3(.035, .06, .022) * (.5 + r.height), weed * .85); s.color *= lerp(1, .5, wet); s.roughness = lerp(s.roughness, .24, wet);
	s.puddle = -1;
}
