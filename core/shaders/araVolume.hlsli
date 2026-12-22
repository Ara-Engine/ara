#ifndef ARA_VOLUME_HLSLI
#define ARA_VOLUME_HLSLI
// Smoke, dust and fire sprites baked from a gas simulation (core/tools/fluid.cpp). The sheet knows how the gas looks when lit from
// the right, above, in front, the left, below and behind, so every light in the scene shades it like the volume it was.

static bool ara_volume = false;
static half3 ara_plus = 0, ara_minus = 0;   // brightness when lit from the right, above, front / left, below, behind
static float3x3 ara_sprite = 0;             // rows are the sprite's right, up and towards the camera

inline half AraVolumeLight(float3 L)
{
	half3 d = mul(ara_sprite, L);
	half3 w = d * d;
	half lit = dot(w, half3(d.x > 0 ? ara_plus.x : ara_minus.x, d.y > 0 ? ara_plus.y : ara_minus.y, d.z > 0 ? ara_plus.z : ara_minus.z));
	// Small particles send most light onwards, which is the bright rim of smoke against the sun.
	half ahead = saturate(-d.z);
	return lit * (0.8 + 1.4 * ahead * ahead * ahead);
}
#endif
