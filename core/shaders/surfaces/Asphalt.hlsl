// Road surface with its stones, worn patches, cracks and sealed joints. Lies in world space, so pieces join up.
// Param 0: x wear 0..1, y stone size in metres. Scans: 0 fresh, 1 old
#include "araTar.hlsli"
void Surface(inout AraSurface s)
{
	float wear = Or(Param(0).x, 0.4), size = Or(Param(0).y, 0.011) / 0.011;
	AraFace f = Face(s.position, s.up), fx = Face(ara_px, s.up), fy = Face(ara_py, s.up); float2 p = f.at;
	float broad = Fbm(p * 0.23, 3), patchy = Fbm(p * 1.3 + 40, 3);
	AraScan r = Tar(ScanUV(0, p, fx.at, fy.at, size), ScanUV(1, p, fx.at, fy.at, size), f.right, f.up, wear, broad, patchy);
	float crack = 0, tar = 0;
	[branch] if (wear > 0)
	{
		crack = Cracks(p * 0.55, 0.012, wear * 0.7);
		tar = Cracks(p * 0.16 + 50, 0.014, wear * 0.55);
	}
	s.color *= lerp(r.color, 0.016, max(crack, tar) * 0.92);
	s.roughness = lerp(r.roughness, 0.42, tar);
	s.occlusion *= r.occlusion * (1 - crack * 0.5);
	float4 lumps = s.secondary ? 0 : FbmD(s.position, 3.1, 3);
	s.normal = normalize(s.up + r.tilt * (1 - tar) - (lumps.xyz - s.up * dot(lumps.xyz, s.up)) * 0.006);
	s.porous = 0.85;
	s.puddle = (broad - 0.5) * 0.8 + crack * 0.6 + (0.5 - r.height) * 0.25 * Detail(0.03);
}
