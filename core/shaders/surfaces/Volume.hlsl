// Ground without a world around it: asteroids, floating islands, small planets. Patterns lie in its own space, so it can turn.
// Param 0: x how much grows on it 0..1, y sand below this height, z snow above this height, w 1 when up is away from the middle
// The colours, the scans and the vertex colour are those of Terrain.hlsl
#include "araEarth.hlsli"
void Surface(inout AraSurface s)
{
	float4 cut = 1 - VertexColor(s); s.color = ara_tint.rgb; s.alpha = 1;
	float3 p = s.local, px = ToLocal(ara_px), py = ToLocal(ara_py), up = s.local_up, top = Param(0).w > 0 ? normalize(p + 1e-4) : float3(0, 1, 0);
	float height = Param(0).w > 0 ? length(p) : p.y, lean = 1 - dot(up, top), wide = Fbm(p * 0.03, 3), broad = Fbm(p * 0.13 + 9, 3), near = lerp(0.5, Fbm(p * 1.9, 3), Detail(0.25));
	float bare = smoothstep(0.1, 0.24, max(cut.r, max(cut.g, max(cut.b, cut.a))) + (near - 0.5) * 0.22);
	AraScan r; r.color = 0; r.height = 0; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1; float soak = 1, stone = bare;
	[branch] if (bare < 0.999)
	{
		float grows = Param(0).x, steep = smoothstep(0.2, 0.34, lean + (broad - 0.5) * 0.25 + (near - 0.5) * 0.08), grass = saturate(smoothstep(1.02 - grows, 1.2 - grows, broad * 0.7 + near * 0.3 + 0.3)) * (1 - steep);
		r = ScanSides(1, p, up, px, py); r.color = Tinted(r, 1, any(Param(2).rgb) ? Param(2).rgb : float3(0.150, 0.115, 0.075)) * lerp(0.75, 1.15, wide);
		[branch] if (grass > 0.001) { AraScan q = ScanSides(0, p, up, px, py); q.color = Tinted(q, 0, any(Param(1).rgb) ? Param(1).rgb : float3(0.085, 0.112, 0.034)) * lerp(0.75, 1.3, wide); r = ScanMix(r, q, lerp(grass, ScanOver(grass, q.height, r.height), Detail(0.08))); }
		[branch] if (steep > 0.001)
		{
			AraScan q = ScanSides(3, p, up, px, py), big = ScanSides(3, p, up, px, py, 5.7); q.color = Tinted(q, 3, Param(3).rgb) * lerp(1, big.color / max(0.02, ScanMean(3)), 0.6) * lerp(0.7, 1.1, wide); q.tilt = q.tilt * 0.8 + big.tilt; q.occlusion *= big.occlusion;
			r = ScanMix(r, q, ScanOver(steep, q.height, r.height)); stone = max(stone, steep);
		}
		float sand = Param(0).y != 0 ? 1 - smoothstep(Param(0).y - 0.4, Param(0).y + 0.6, height + (broad - 0.5) * 1.6) : 0, snow = Param(0).z != 0 ? smoothstep(Param(0).z - 1.5, Param(0).z + 1.5, height + (broad - 0.5) * 5) * smoothstep(0.52, 0.34, lean) : 0;
		[branch] if (sand > 0.001) { AraScan q = ScanSides(4, p, up, px, py); q.color = Tinted(q, 4, Param(4).rgb); r = ScanMix(r, q, ScanOver(sand, q.height, r.height)); }
		[branch] if (snow > 0.001) { AraScan q = ScanSides(5, p, up, px, py); q.color = lerp(float3(0.80, 0.85, 0.92), q.color, 0.35); r = ScanMix(r, q, ScanOver(snow, 0.5, r.height)); }
	}
	[branch] if (bare > 0.001) { AraScan q = Cut(p, up, px, py, cut, broad, s); r = ScanMix(r, q, lerp(bare, ScanOver(bare, q.height, r.height), Detail(0.08))); }
	s.color *= r.color * lerp(0.84, 1.12, lerp(broad, wide, 0.5)); s.roughness = r.roughness; s.occlusion *= r.occlusion; s.normal = ToWorld(normalize(up + r.tilt));
	s.porous = 0.9 - stone * 0.3; s.soak = lerp(1, 0.4, stone); s.puddle = -stone;
}
