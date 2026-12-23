// What the inside of the ground looks like, for the surfaces Terrain and Volume. No guard: every surface that includes it has its own name space.
// Scans: 1 soil, 3 rock. Param 2 colour of the soil, 3 of the rock, 5, 6 and 7 of the ores, see Terrain.hlsl
float3 Tinted(AraScan r, uint slot, float3 wanted) { return any(wanted) ? r.color / max(0.02, ScanMean(slot)) * wanted : r.color; }
// A rock face: the scan's own detail on slabs and ledges. From further away the slabs are larger, from metres up to whole cliffs, so that a mountain
// shows its shape and never the pattern of a photo. Water leaves dark streaks where it is steep, and no two sides have quite the same colour
AraScan Face(uint slot, float3 p, float3 up, float3 px, float3 py, float3 wanted)
{
	const float metres = 1 / ScanScale(slot), dot_size = PixelSize(); const float3 mean = ScanMean(slot);
	AraScan q; q.color = mean; q.height = 0.5; q.tilt = 0; q.roughness = 0.9; q.occlusion = 1;
#ifdef ARA_ONLY_LIGHT
	q.color = Tinted(q, slot, wanted); return q;
#endif
	[branch] if (dot_size * 5 < metres) q = ScanSides(slot, p, up, px, py);
	const float far = max(0, log2(dot_size * 170 / (5.7 * metres)) * 0.5), step = floor(far), next = smoothstep(0.5, 1, far - step);
	AraScan big = ScanSides(slot, p, up, px, py, 5.7 * exp2(step * 2));
	[branch] if (next > 0) big = ScanMix(big, ScanSides(slot, p, up, px, py, 5.7 * exp2(step * 2 + 2)), next);
	[flatten] if (!any(wanted)) q.color = lerp(dot(q.color, float3(0.3, 0.6, 0.1)), q.color, 0.6); // greyer than the scan, to suit most places
	const float side = Fbm(p * 0.0045 + 3, 3), streak = smoothstep(0.5, 0.72, Fbm(p * float3(0.13, 0.009, 0.13), 3)) * smoothstep(0.45, 0.8, 1 - up.y);
	q.color = Tinted(q, slot, wanted) * lerp(1, lerp(dot(big.color, float3(0.3, 0.6, 0.1)) / max(0.02, dot(mean, float3(0.3, 0.6, 0.1))), big.color / max(0.02, mean), 0.6), lerp(0.6, 0.9, saturate(far))) * lerp(float3(1.08, 1.0, 0.91), float3(0.88, 0.95, 1.02), smoothstep(0.3, 0.7, side)) * (1 - 0.42 * streak);
	q.tilt = q.tilt * 0.8 + big.tilt * lerp(1, 1.5, saturate(far)); q.occlusion *= big.occlusion; q.height = q.height * 0.5 + big.height * 0.5;
	return q;
}
// Lumps of ore in the rock with broken faces, big and close together in the middle of a vein, small and rare at its edge
AraScan Ore(AraScan r, float3 p, float share, float4 look, float3 up, inout AraSurface s)
{
	float close = Detail(0.3), body = 0; float3 tilt = 0; float lit = 1; share = smoothstep(0.2, 0.85, share + (Fbm(p * 1.3, 3) - 0.5) * 0.9);
	p += (Fbm(p * 2.1, 2) - 0.5) * 0.35;
	for (int i = 0; i < 2; ++i)
	{
		float grid = i == 0 ? 0.34 : 0.15; float3 q = p / grid + i * 7.3, cell = floor(q); float4 own = float4(Hash2(cell.xy + cell.z * 17.3), Hash2(cell.zy * 1.7 + cell.x * 9.1));
		float seen = Detail(grid), size = lerp(0.2, 0.44, own.w) * smoothstep(own.x * 0.8 - 0.1, own.x * 0.8 + 0.35, share); if (size < 0.05) continue;
		float3 far = (q - cell - lerp(size, 1 - size, own.xyz)) / size, side = normalize(own.zxy - 0.5 + 0.001), across = normalize(cross(side, float3(0.31, 0.83, 0.47)));
		// Cut by planes in the lump's own directions
		float3 w = float3(dot(far, side), dot(far, across), dot(far, cross(side, across))), m = abs(w); float d = max(max(m.x, m.y), max(m.z, (m.x + m.y + m.z) * 0.62));
		float on = smoothstep(1, 0.88, d) * seen; [flatten] if (on > body) { body = on; float3 n = m.x >= d ? side * sign(w.x) : m.y >= d ? across * sign(w.y) : m.z >= d ? cross(side, across) * sign(w.z) : normalize(far); tilt = n - up * dot(n, up); lit = lerp(0.55, 1.25, own.y) * lerp(1, 0.6, smoothstep(0.6, 1, d)); }
	}
	// Threads between them, and from far away only how much there is
	float thread = smoothstep(0.045, 0.015, abs(Noise(p * 3.7) - 0.5)) * smoothstep(0.35, 0.7, share) * Detail(0.05); body = max(max(body, thread * 0.7), share * 0.3 * (1 - close));
	r.color = lerp(r.color, look.rgb * lit, body); r.roughness = lerp(r.roughness, look.w < 0 ? 0.38 : 0.45, body); r.tilt = lerp(r.tilt, tilt * 0.8 + r.tilt * 0.4, body * close);
	s.metalness = max(s.metalness, body * saturate(-look.w)); s.emissive += look.rgb * max(0, look.w) * body * lit * lit;
	return r;
}
// Stones that stick out of a cut: at most one in every cell of a grid, each with its own size, shape and shade
void Stones(inout AraScan r, float3 p, float grid, float share, float soil, float3 up)
{
	float seen = Detail(grid * 0.35); [branch] if (seen <= 0) return;
	float3 q = p / grid + (Fbm(p / grid * 1.3, 2) - 0.5) * 0.25, cell = floor(q); float4 own = float4(Hash2(cell.xy + cell.z * 17.3), Hash2(cell.zy * 1.7 + cell.x * 9.1));
	float size = lerp(0.12, 0.3, own.w * own.w); float3 far = (q - cell - lerp(size, 1 - size, own.xyz)) / (size * lerp(0.65, 1, own.yzx));
	float d = length(far) + (Noise(p / grid * 7) - 0.5) * 0.35, on = smoothstep(1, 0.86, d) * step(own.x * 0.61 + own.z * 0.39, share) * soil * seen;
	r.occlusion *= lerp(1, 0.55, smoothstep(1.35, 1, d) * step(own.x * 0.61 + own.z * 0.39, share) * soil * seen * (1 - on));
	float3 tone = lerp(float3(0.155, 0.145, 0.13), float3(0.25, 0.215, 0.17), own.y) * lerp(0.7, 1.25, own.z) * (0.75 + 0.5 * Noise(p * 23));
	r.color = lerp(r.color, lerp(tone, r.color, 0.25 + 0.4 * smoothstep(0.45, 1, d)), on);
	r.tilt = lerp(r.tilt, (far - up * dot(far, up)) * 0.75 + r.tilt * 0.35, on); r.roughness = lerp(r.roughness, 0.78, on);
}
// Where somebody dug: soil with stones in it, rock below, and the ores that run through them
AraScan Cut(float3 p, float3 up, float3 px, float3 py, float4 cut, float broad, inout AraSurface s)
{
	AraScan r; r.color = 0; r.height = 0; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1;
	float ragged = Fbm(p * 1.7, 3) - 0.5, rock = smoothstep(0.62, 0.88, cut.r + ragged * 0.35);
	[branch] if (rock < 0.999)
	{
		r = ScanSides(1, p, up, px, py);
		float bands = Noise(float2(p.y * 3.1 + ragged * 1.5, 3.7 + Noise(p.xz * 0.07) * 4)); // it was laid down in layers
		r.color = Tinted(r, 1, any(Param(2).rgb) ? Param(2).rgb : float3(0.150, 0.112, 0.072)) * lerp(0.5, 0.92, bands * 0.6 + broad * 0.4);
		Stones(r, p, 0.62, 0.45 + cut.r * 0.3, 1 - rock, up); Stones(r, p + 17, 0.21, 0.55, 1 - rock, up);
	}
	[branch] if (rock > 0.001)
	{
		AraScan q = ScanSides(3, p, up, px, py), big = ScanSides(3, p, up, px, py, 4.3); float3 mean = ScanMean(3);
		[flatten] if (!any(Param(3).rgb)) q.color = lerp(dot(q.color, float3(0.3, 0.6, 0.1)), q.color, 0.6);
		q.color = Tinted(q, 3, Param(3).rgb) * lerp(1, big.color / max(0.02, mean), 0.7) * lerp(0.7, 0.95, broad);
		q.tilt = q.tilt * 0.8 + big.tilt * 1.2; q.occlusion *= big.occlusion; q.height = q.height * 0.5 + big.height * 0.5;
		r = ScanMix(r, q, ScanOver(rock, q.height, r.height));
	}
	[branch] if (cut.g > 0.01) r = Ore(r, p, cut.g, Param(5), up, s);
	[branch] if (cut.b > 0.01) r = Ore(r, p + 31, cut.b, Param(6), up, s);
	[branch] if (cut.a > 0.01) r = Ore(r, p + 67, cut.a, Param(7), up, s);
	return r;
}
