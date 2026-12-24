// A road along its mesh coordinates: u across in metres from the left edge, v along in metres.
// Param 0: x width, y lanes, z wear, w shoulder width. Param 1: marking colour. Scans: 0 fresh asphalt, 1 old
#include "araTar.hlsli"
void Surface(inout AraSurface s)
{
	float width = Or(Param(0).x, 8), lanes = Or(Param(0).y, 2), wear = Or(Param(0).z, 0.35), shoulder = Or(Param(0).w, 0.45);
	float2 p = s.position.xz;
	float broad = Fbm(p * 0.23, 3), patchy = Fbm(p * 1.3 + 40, 3);
	// The old one's cracks run along the road, so it lies as the road does
	float turn = ara_ux.x * ara_uy.y - ara_uy.x * ara_ux.y; float3 right = float3(1, 0, 0), along = float3(0, 0, 1);
	[flatten] if (abs(turn) > 1e-12) { right = normalize((ara_px * ara_uy.y - ara_py * ara_ux.y) * sign(turn)); along = normalize((ara_py * ara_ux.x - ara_px * ara_uy.x) * sign(turn)); }
	AraScan r = Tar(ScanUV(0, s.uv, ara_ux, ara_uy), ScanUV(1, s.uv, ara_ux, ara_uy), right, along, wear, broad, patchy);
	float u = s.uv.x, v = s.uv.y, lane = (width - shoulder * 2) / lanes, across = (u - shoulder) / lane;
	// Tyres polish two lines in every lane
	float track = abs(abs(frac(across) - 0.5) - 0.25) * lane;
	float polish = (1 - smoothstep(0.12, 0.5, track)) * step(0, across) * step(across, lanes);
	float crack = Cracks(p * 0.5, 0.012, wear * 0.7), tar = Cracks(p * 0.15 + 50, 0.014, wear * 0.5);
	float3 color = lerp(r.color * lerp(1, 0.78, polish), 0.016, max(crack, tar) * 0.92);
	// Paint
	float w = max(0.004, length(ara_ux) + length(ara_uy)), mark = 0;
	float left = abs(u - shoulder), far = abs(u - (width - shoulder));
	mark = 1 - smoothstep(0.06, 0.06 + w, min(left, far));
	float k = round(across);
	if (k > 0.5 && k < lanes - 0.5)
	{
		bool middle = abs(k - lanes * 0.5) < 0.1;
		float d = abs(across - k) * lane, dash = smoothstep(0, w, frac(v / 9) * 9) * smoothstep(0, w, 3 - frac(v / 9) * 9);
		mark = max(mark, (1 - smoothstep(0.055, 0.055 + w, d)) * (middle && lanes > 2.5 ? 1 : dash));
	}
	// It wears off the stones that stand highest first
	float chipped = smoothstep(0.25, 0.6, Fbm(p * 7, 3) + (0.5 - r.height) * 0.7 * Detail(0.03) + 0.43 - wear * 0.4) * (1 - crack);
	mark *= chipped;
	s.color *= lerp(color, (any(Param(1).rgb) ? Param(1).rgb : float3(0.62, 0.61, 0.57)) * (0.75 + 0.25 * patchy), mark * 0.9);
	s.roughness = lerp(r.roughness - polish * 0.1, 0.55, max(tar, mark));
	s.occlusion *= r.occlusion;
	s.normal = normalize(s.up + r.tilt * (1 - max(tar, mark * 0.5)));
	s.porous = lerp(0.85, 0.3, mark);
	s.puddle = (broad - 0.5) * 0.7 + polish * 0.12 + (0.5 - r.height) * 0.25 * Detail(0.03);
}
