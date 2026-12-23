// Landscape that chooses its own cover: rock on slopes, sand near water, snow up high, grass and soil between.
// Param 0: x steepness where rock begins (0..1), y sand below this height, z snow above this height, w dryness 0..1
// Param 1: grass colour, Param 2: soil colour, Param 3: rock colour, Param 4: sand colour. They replace the scan's average colour, black keeps it.
// Param 5, 6, 7: the ores that show where the ground was dug, w brightness of their light, or how metallic they are when it is less than 0
// Vertex colour: red falls from 1 on living ground over 0.5 in soil to 0 in rock, the others from 1 to 0 where there is ore
// Tex 0: painted cover (red path, green grass, blue rock, alpha dry). Scans: 0 grass, 1 bare soil, 2 path, 3 rock, 4 sand, 5 snow
#include "araEarth.hlsli"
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
	[branch] if (bare > 0.001) { AraScan q = Cut(p, s.up, ara_px, ara_py, cut, broad, s); float over = lerp(bare, ScanOver(bare, q.height, r.height), Detail(0.08)); r = ScanMix(r, q, over); path *= 1 - over; soil = lerp(soil, 0.4, over); rock = max(rock, over * 0.6); }
	// The same ground is never equally light everywhere
	s.color *= r.color * lerp(0.86, 1.12, lerp(broad, wide, 0.5)); s.roughness = r.roughness; s.occlusion *= r.occlusion; s.normal = normalize(s.up + r.tilt);
	// Soaked by the water beside it
	float wet = saturate((1 - painted.a) * 1.6 - r.height * 0.6 * Detail(0.05));
	s.color *= lerp(1, 0.38, wet); s.roughness = lerp(s.roughness, 0.3, wet);
	s.porous = 0.9 - rock * 0.3; s.soak = soak * (1 - path * 0.3);
	s.puddle = (max(soil, path) * 1.1 - 0.5) * (1 - rock) - rock + (0.5 - r.height) * 0.7 * Detail(0.05);
}
