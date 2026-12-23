// Landscape that chooses its own cover: rock on slopes, sand near water, snow up high, grass and soil between.
// Param 0: x steepness where rock begins (0..1), y sand below this height, z snow above this height, w dryness 0..1
// Param 1: grass colour, Param 2: soil colour, Param 3: rock colour, Param 4: sand colour. They replace the scan's average colour, black keeps it.
// Param 5, 6, 7: the ores that show where the ground was dug, w brightness of their light, or how metallic they are when it is less than 0
// Vertex colour: red falls from 1 on living ground over 0.5 in soil to 0 in rock, the others from 1 to 0 where there is ore
// Tex 0: painted cover (red path, green grass, blue rock, alpha dry). Scans: 0 grass, 1 bare soil, 2 path, 3 rock, 4 sand, 5 snow
float3 Tinted(AraScan r, uint slot, float3 wanted) { return any(wanted) ? r.color / max(0.02, ScanMean(slot)) * wanted : r.color; }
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
AraScan Cut(float3 p, float4 cut, float broad, float near, inout AraSurface s)
{
	AraScan r; r.color = 0; r.height = 0; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1;
	float ragged = Fbm(p * 1.7, 3) - 0.5, rock = smoothstep(0.62, 0.88, cut.r + ragged * 0.35);
	[branch] if (rock < 0.999)
	{
		r = ScanWorld(1, s.up);
		float bands = Noise(float2(p.y * 3.1 + ragged * 1.5, 3.7 + Noise(p.xz * 0.07) * 4)); // it was laid down in layers
		r.color = Tinted(r, 1, any(Param(2).rgb) ? Param(2).rgb : float3(0.150, 0.112, 0.072)) * lerp(0.5, 0.92, bands * 0.6 + broad * 0.4);
		Stones(r, p, 0.62, 0.45 + cut.r * 0.3, 1 - rock, s.up); Stones(r, p + 17, 0.21, 0.55, 1 - rock, s.up);
	}
	[branch] if (rock > 0.001)
	{
		AraScan q = ScanWorld(3, s.up), big = ScanWorld(3, s.up, 4.3); float3 mean = ScanMean(3);
		[flatten] if (!any(Param(3).rgb)) q.color = lerp(dot(q.color, float3(0.3, 0.6, 0.1)), q.color, 0.6);
		q.color = Tinted(q, 3, Param(3).rgb) * lerp(1, big.color / max(0.02, mean), 0.7) * lerp(0.7, 0.95, broad);
		q.tilt = q.tilt * 0.8 + big.tilt * 1.2; q.occlusion *= big.occlusion; q.height = q.height * 0.5 + big.height * 0.5;
		r = ScanMix(r, q, ScanOver(rock, q.height, r.height));
	}
	[branch] if (cut.g > 0.01) r = Ore(r, p, cut.g, Param(5), s.up, s);
	[branch] if (cut.b > 0.01) r = Ore(r, p + 31, cut.b, Param(6), s.up, s);
	[branch] if (cut.a > 0.01) r = Ore(r, p + 67, cut.a, Param(7), s.up, s);
	return r;
}
void Surface(inout AraSurface s)
{
	float4 cut = 1 - VertexColor(s); s.color = ara_tint.rgb; s.alpha = 1;
	float3 p = s.position;
	float slope = 1 - s.up.y, start = Or(Param(0).x, 0.22), dry = Param(0).w;
	float wide = Fbm(p.xz * 0.012, 4), broad = Fbm(p.xz * 0.11 + 9, 4), near = lerp(0.5, Fbm(p.xz * 1.9, 3), Detail(0.25));
	float4 painted = float4(0, 0, 0, 1);
	[branch] if (HasTex(0)) painted = Tex(0, MeshUV());
	float rock = smoothstep(start, start + 0.12, slope + (broad - 0.5) * 0.22 + (near - 0.5) * 0.08);
	rock = max(rock, painted.b);
	float sand = Param(0).y != 0 ? 1 - smoothstep(Param(0).y - 0.6, Param(0).y + 0.9, p.y + (broad - 0.5) * 2.4) : 0;
	float snow = Param(0).z != 0 ? smoothstep(Param(0).z - 25, Param(0).z + 45, p.y + (broad - 0.5) * 50 + (wide - 0.5) * 130 - slope * 170) * smoothstep(0.52, 0.34, slope + (broad - 0.5) * 0.2) : 0;
	float bare = 0;
	[branch] if (any(cut > 0.004)) { bare = smoothstep(0.1, 0.24, max(cut.r, max(cut.g, max(cut.b, cut.a))) + (near - 0.5) * 0.22); rock *= 1 - bare; sand *= 1 - bare; snow *= 1 - bare; }
	float path = smoothstep(0.25, 0.75, painted.r * (1 - painted.g) + (near - 0.5) * 0.5 * saturate(painted.r * 4)), soil = saturate(smoothstep(0.5, 0.85, broad * 0.7 + near * 0.3 + dry * 0.3)) * (1 - painted.g);

	AraScan r; r.color = 0; r.height = 0; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1;
	float grass = (1 - soil) * (1 - path), top = max(rock, max(sand, snow));
	[branch] if (top < 0.999 && bare < 0.999)
	{
		[branch] if (grass > 0.001)
		{
			r = ScanGround(0);
			// Patches of different age
			float3 fresh = Tinted(r, 0, any(Param(1).rgb) ? Param(1).rgb : float3(0.085, 0.112, 0.034)), old = dot(fresh, float3(0.3, 0.6, 0.1)) * float3(1.5, 1.2, 0.5);
			r.color = lerp(fresh * lerp(0.75, 1.3, wide), old, saturate(smoothstep(0.45, 0.8, broad) * 0.5 + dry * 0.7));
		}
		[branch] if (soil > 0.001)
		{
			AraScan q = ScanGround(1); q.color = Tinted(q, 1, any(Param(2).rgb) ? Param(2).rgb : float3(0.150, 0.115, 0.075)) * lerp(0.8, 1.2, wide);
			r = ScanMix(r, q, lerp(soil * 0.8, ScanOver(soil, q.height, r.height), Detail(0.08)));
		}
		[branch] if (path > 0.001)
		{
			AraScan q = ScanGround(2); q.color = Tinted(q, 2, Param(2).rgb) * lerp(0.85, 1.15, broad);
			r = ScanMix(r, q, ScanOver(path, q.height, r.height));
		}
	}
	float soak = 1;
	[branch] if (sand > 0.001)
	{
		AraScan q = ScanGround(4); q.color = Tinted(q, 4, Param(4).rgb) * lerp(0.9, 1.1, broad);
		float wave = p.x * 14 + sin(p.z * 1.4) * 3 + Fbm(p.xz * 0.9, 2) * 9;
		q.tilt = q.tilt * 0.7 + float3(-cos(wave), 0, 0) * 0.12 * Detail(0.2) * smoothstep(0.4, 0.6, broad);
		r = ScanMix(r, q, ScanOver(sand, q.height, r.height));
	}
	[branch] if (rock > 0.001)
	{
		// The same rock at two sizes: slabs and ledges, with the scan's own detail on them
		AraScan q = ScanWorld(3, s.up), big = ScanWorld(3, s.up, 5.7);
		float3 mean = ScanMean(3), tone = big.color / max(0.02, mean);
		[flatten] if (!any(Param(3).rgb)) q.color = lerp(dot(q.color, float3(0.3, 0.6, 0.1)), q.color, 0.6); // greyer than the scan, to suit most places
		q.color = Tinted(q, 3, Param(3).rgb) * lerp(1, tone, 0.6) * lerp(0.8, 1.2, wide);
		q.tilt = q.tilt * 0.8 + big.tilt; q.occlusion *= big.occlusion; q.height = q.height * 0.5 + big.height * 0.5;
		// Moss and dust settle on what faces up
		float3 green = any(Param(1).rgb) ? Param(1).rgb : ScanMean(0);
		q.color = lerp(q.color, green * (0.6 + 0.8 * q.height), smoothstep(0.15, 0.5, normalize(s.up + q.tilt).y - 0.45 + (near - 0.5) * 0.7) * 0.35 * (1 - dry) * (1 - painted.b));
		float over = ScanOver(rock, q.height, r.height);
		r = ScanMix(r, q, over); soak = lerp(1, 0.4, over);
	}
	[branch] if (snow > 0.001)
	{
		AraScan q = ScanGround(5); float over = ScanOver(saturate(snow + (normalize(s.up + r.tilt).y - s.up.y) * 0.5), 0.5, r.height);
		q.color = lerp(float3(0.80, 0.85, 0.92), q.color, 0.35); r = ScanMix(r, q, over); soak = lerp(soak, 1, over); path *= 1 - over; soil *= 1 - over;
	}
	[branch] if (bare > 0.001) { AraScan q = Cut(p, cut, broad, near, s); float over = lerp(bare, ScanOver(bare, q.height, r.height), Detail(0.08)); r = ScanMix(r, q, over); path *= 1 - over; soil = lerp(soil, 0.4, over); rock = max(rock, over * 0.6); }
	// The same ground is never equally light everywhere
	s.color *= r.color * lerp(0.86, 1.12, lerp(broad, wide, 0.5)); s.roughness = r.roughness; s.occlusion *= r.occlusion; s.normal = normalize(s.up + r.tilt);
	// Soaked by the water beside it
	float wet = saturate((1 - painted.a) * 1.6 - r.height * 0.6 * Detail(0.05));
	s.color *= lerp(1, 0.38, wet); s.roughness = lerp(s.roughness, 0.3, wet);
	s.porous = 0.9 - rock * 0.3; s.soak = soak * (1 - path * 0.3);
	s.puddle = (max(soil, path) * 1.1 - 0.5) * (1 - rock) - rock + (0.5 - r.height) * 0.7 * Detail(0.05);
}
