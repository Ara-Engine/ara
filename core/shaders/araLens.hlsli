#ifndef ARA_LENS_HLSLI
#define ARA_LENS_HLSLI
// Where the pixels of this picture and of the last one lie, seen from where the camera is now, for steps that ask for a dozen places per pixel. What all pixels share is worked out once,
// on the processor (LensOf in renderer.py), and a place is then three products away
struct AraStep { float4 params0, params1, corner, right, down, old_corner, old_right, old_down; }; // in w: how the way of the camera adds to it
PUSHCONSTANT(postprocess, AraStep);

inline float3 AraSpotOf(float4 corner, float4 right, float4 down, int2 pixel, float ahead)
{
	const float3 way = corner.xyz + right.xyz * pixel.x + down.xyz * pixel.y, more = float3(corner.w, right.w, down.w);
	return GetCamera().IsOrtho() ? way + more * ahead : way * ahead + more;
}
inline float3 AraSpot(int2 pixel, float ahead) { return AraSpotOf(postprocess.corner, postprocess.right, postprocess.down, pixel, ahead); }
inline float3 AraSpotBefore(int2 pixel, float ahead) { return AraSpotOf(postprocess.old_corner, postprocess.old_right, postprocess.old_down, pixel, ahead); }
#endif
