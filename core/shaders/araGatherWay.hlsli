// What the rays of araGather.hlsli and the steps after them must agree on
#include "raytracingHF.hlsli"
#define ARA_GUIDED 0.7
static const float3 ara_bright = float3(0.2126, 0.7152, 0.0722);
// The place that a pixel shows. Not from the renderer, whose version is off by metres in the distance
inline float3 AraPlace(uint2 pixel, float depth)
{
	const ShaderCamera camera = GetCamera(); const RayDesc ray = CreateCameraRay(pixel); const float near = camera.z_near, far = camera.z_far;
	const float ahead = camera.IsOrtho() ? near + (1 - depth) * (far - near) : near * far / (near + depth * (far - near));
	return ray.Origin + ray.Direction * ((ahead - near) / max(0.0001, dot(ray.Direction, camera.forward)));
}
// How far ahead of the camera something with this depth is
inline float AraAhead(float depth)
{
	const float near = GetCamera().z_near, far = GetCamera().z_far;
	return GetCamera().IsOrtho() ? near + (1 - depth) * (far - near) : near * far / (near + depth * (far - near));
}
// The way its face looks, without the fine detail: araMatterCS keeps it in the last channel
inline float3 AraUnpackFace(uint smooth) { return normalize((float3)decode_normal(half2(smooth & 255, smooth >> 8) / 255)); }
inline float3 AraFace(uint2 pixel) { return AraUnpackFace(uint(round(bindless_textures[descriptor_index(GetCamera().texture_normal_roughness_index)][pixel].a * 65535))); } // half floats would round it
// The light that is kept from picture to picture carries in its last number how many pictures are in it, up to 63, and in steps of 64 which of 26 ways its face looks.
// At the edge of a window the wall and the frame lie in one place, and only this tells whose light it is
inline float AraKeep(float many, float3 face) { return clamp(round(many), 1, 63) + 64 * dot(step(-0.3846, face) + step(0.3846, face), float3(9, 3, 1)); } // written with whole numbers the compiler of NVIDIA's driver 617 breaks off
inline float AraMany(float kept) { return kept - 64 * floor(kept / 64); }
inline bool AraFacing(float kept, float3 face) { const int w = int(kept / 64); return dot(normalize(float3(w / 9, w / 3 % 3, w % 3) - 1), face) > 0.6; }
// Which pixel of a square of n x n sends its ray in this picture
inline int2 AraTurn(uint number, int n)
{
	static const int2 four[] = { int2(0, 0), int2(1, 1), int2(1, 0), int2(0, 1) };
	return n < 2 ? 0 : four[number & 3];
}
// The way of the ray that this cell of the rays sends in this picture, and what the light it brings counts. Most of them go to where most light came from in the pictures
// before (known: that light, the number of pictures, and the mean of its ways), in a lobe as narrow as that mean is long. A window at the far end of a room is then found
// by every other ray instead of every fiftieth. The others go anywhere, so nothing stays unseen, and what each counts makes up for the choice: the mean is the same.
inline float3 AraWay(uint2 cell, float3 face, float4 known, float3 way, out float counts)
{
	float2 chance = blue_noise(cell).xy;
	const float far = length(way), along = min(0.95, far / max(0.000001, dot(known.rgb, ara_bright))) * known.a / (known.a + 4), narrow = max(0.05, along * (3 - along * along) / (1 - along * along));
	const float3 main = way / max(0.000001, far);
	const float share = known.a > 0 && far > 0.00001 /* in the dark it is no way at all */ && dot(main, face) > 0.02 ? ARA_GUIDED : 0;
	float3 ray;
	if (chance.x < share)
	{
		const float up = max(-1, 1 + log(max(0.000001, chance.x / share + (1 - chance.x / share) * exp(-2 * narrow))) / narrow);
		float s, c; sincos(chance.y * 2 * PI, s, c);
		ray = normalize(mul(float3(float2(c, s) * sqrt(max(0, 1 - up * up)), up), get_tangentspace(main)));
	}
	else ray = normalize(mul(hemispherepoint_cos((chance.x - share) / (1 - share), chance.y), get_tangentspace(face)));
	const float even = saturate(dot(ray, face)) / PI, lobe = narrow / (2 * PI * (1 - exp(-2 * narrow))) * exp(narrow * (dot(ray, main) - 1));
	counts = even / max(0.000001, share > 0 ? lerp(even, lobe, share) : even);
	return ray;
}
