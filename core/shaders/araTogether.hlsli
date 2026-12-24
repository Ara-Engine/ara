#ifndef ARA_TOGETHER_HLSLI
#define ARA_TOGETHER_HLSLI
// Four pixels in a square mostly see the same wall, and yet each would look for its shadows and its bounced light alone. Where the lanes of a compute shader lie in such squares
// (it defines ARA_TOGETHER, see araShadeCS.hlsl), each of the four takes every fourth sample, other ones in every frame, and they add up what they found. A pixel that has nothing
// in common with its neighbours makes do with its own few, which the next frames complete.
// The number of samples is always the same, so the card reads them all at once, and AraSum may only be used where all pixels of a wave come by.
#ifdef ARA_TOGETHER
static uint ara_corner = 0;	// which quarter of the samples this pixel takes
static bool3 ara_flat = false;	// whether the pixel beside, the one above or below and the one across lie on the same face, for shadows
static bool3 ara_near = false;	// whether they are near this one at all, which will do for the bounced light
#define ARA_STEP 4
#define ARA_TAPS 6
inline uint AraFirst() { return ara_corner; }
inline float4 AraSum(float4 v, bool3 with)
{
	const float4 x = QuadReadAcrossX(v), y = QuadReadAcrossY(v), d = QuadReadAcrossDiagonal(v);
	return v + (with.x ? x : 0) + (with.y ? y : 0) + (with.z ? d : 0);
}
inline float4 AraSum(float4 v) { return AraSum(v, ara_flat); }
// The same for the edges of shadows. The others looked around their own places, so where an edge is hardly wider than a pixel each goes by what it found itself. at: the place, wide: of the edge
inline float4 AraSum(float4 v, float3 at, float wide)
{
	const float4 x = QuadReadAcrossX(v), y = QuadReadAcrossY(v), d = QuadReadAcrossDiagonal(v);
	const float3 share = saturate(1 - 8 / wide * float3(distance(at, QuadReadAcrossX(at)), distance(at, QuadReadAcrossY(at)), distance(at, QuadReadAcrossDiagonal(at)))) * ara_flat;
	return v + x * share.x + y * share.y + d * share.z;
}
inline bool AraAll(bool b) { return WaveActiveAllTrue(b); }
#else
#define ARA_STEP 1
#define ARA_TAPS 12
inline uint AraFirst() { return 0; }
inline float4 AraSum(float4 v) { return v; }
inline float4 AraSum(float4 v, float3 at, float wide) { return v; }
inline bool AraAll(bool b) { return b; }
#endif
#endif
