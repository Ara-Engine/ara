#ifndef ARA_WIDEN_HLSLI
#define ARA_WIDEN_HLSLI
// The light that araGather.hlsli keeps for every fourth pixel, brought to one of the full picture. The step that lights the picture does this itself (araShadeCS). Only where something is
// drawn the renderer's own way it happens before, for all pixels, see Postprocess_RTDiffuse in renderer.py. Whoever includes this has an AraSpot(pixel, ahead): the place that a pixel shows
// P is seen from the camera, which keeps more of its digits
struct Spot { float3 P, N; float far; bool any; };
// Whether two places lie on the same face, 0..1
inline float Same(Spot a, Spot b)
{
	const float off = max(abs(dot(a.N, b.P - a.P)), abs(dot(b.N, b.P - a.P))) / (0.002 * a.far + 0.003);
	return b.any ? exp(-off * off) * pow(saturate(dot(a.N, b.N)), 40) : 0;
}
// The light at a neighbour that faces another way, as if it faced ours: more if we turn towards the side it comes from. Without it a cloth of marble loses its folds. The mean of the
// ways counts slanting light less than turning towards it brings, by a half where it comes from everywhere
inline float Turned(float3 light, float3 way, float3 theirs, float3 ours) { return clamp(1 + 1.5 * dot(way, ours - theirs) / max(0.000001, dot(light, ara_bright)), 0.2, 2.5); }
// The place that a pixel of half the size shows
inline Spot Made(int2 at, uint2 face)
{
	Spot s; s.any = face.x != 0; s.P = AraSpot(at * 2, asfloat(face.x)); s.N = AraUnpackFace(face.y); s.far = length(s.P);
	return s;
}
// One of the four that lie around a pixel of the full picture, and what it counts there
struct AraCorner { float3 light, way, P, N; float share; bool any; };
inline AraCorner AraCornerAt(Texture2D<float4> light, Texture2D<float4> ways, Texture2D<uint2> faces, int2 at)
{
	int2 size; light.GetDimensions(size.x, size.y); at = min(at, size - 1);
	const float4 l = light[at]; const Spot o = Made(at, faces[at]);
	AraCorner c; c.light = l.rgb; c.way = ways[at].xyz; c.P = o.P; c.N = o.N; c.any = o.any && l.a > 0; c.share = 0;
	return c;
}
// How much the corner counts for a pixel, which is the first, second, third or fourth of a square of four. The first one lies right on its corner
inline float AraCornerShare(uint corner, uint lane) { return (lane & 1 ? 0.5 : corner & 1 ? 0 : 1) * (lane & 2 ? 0.5 : corner & 2 ? 0 : 1); }
// onto: what a place gets that has the fine normal N. back: what comes from where it mirrors, as blurred as it is rough. Whether anything is known
bool AraWiden(AraCorner corners[4], Spot s, float3 N, float3 V, float rough, out float3 onto, out float3 back)
{
	onto = back = 0;
	float4 sum = 0, best = 0; float3 way = 0, best_way = 0; float least = 1e9;
	[unroll]
	for (int i = 0; i < 4; ++i)
	{
		const AraCorner c = corners[i]; Spot o; o.P = c.P; o.N = c.N; o.any = c.any; o.far = 0;
		if (!c.any) continue;
		const float turned = Turned(c.light, c.way, c.N, s.N);
		const float3 from = c.way * turned;
		const float off = abs(dot(c.P - s.P, s.N)) + 0.1 * length(c.P - s.P) + 0.1 * (1 - dot(c.N, s.N));
		if (off < least) { least = off; best = float4(c.light * turned, 1); best_way = from; }
		const float w = Same(s, o) * c.share;
		sum += float4(c.light * turned, 1) * w; way += from * w;
	}
	if (sum.a <= 0.02) { sum = best; way = best_way; }
	if (sum.a <= 0) return false;
	sum.rgb /= sum.a; way /= sum.a;

	// As if one part of the light came evenly from everywhere and the rest from one way: the only split that gives this mean, as 2 / 3 of the first go along the normal
	const float bright = max(0.000001, dot(sum.rgb, ara_bright)), up = dot(way, s.N), half_b = bright - 2.0 / 3 * up;
	float even = (half_b - sqrt(max(0, half_b * half_b - 5.0 / 9 * max(0, bright * bright - dot(way, way))))) * 1.8;
	const float3 rest = way - s.N * (2.0 / 3 * even);
	float3 main = rest / max(0.000001, length(rest));
	const float share = (1 - saturate(even / bright)) * saturate(dot(main, s.N) * 4);
	even = 1 - share;

	const float a = max(0.02, rough * rough), slope = max(0.15, dot(main, s.N));
	onto = sum.rgb * clamp(even * (0.5 + 0.5 * dot(N, s.N)) + share * max(0, dot(main, N)) / slope, 0.1, 3);
	// Rough surfaces mirror more of what is above them. The even part looks the same everywhere, the other is a spot as wide as the surface is rough, and never a point:
	// the window it stands for has a size too
	const float3 R = normalize(lerp(N, reflect(-V, N), (1 - a) * (sqrt(1 - a) + a)));
	const float narrow = 1 / (a * a * 2 + 0.125);
	back = sum.rgb * (even + share / slope * narrow / (2 * (1 - exp(-2 * narrow))) * exp(narrow * (dot(main, R) - 1)));
	return true;
}
#endif
