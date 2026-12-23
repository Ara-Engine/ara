#ifndef ARA_OPEN_HLSLI
#define ARA_OPEN_HLSLI
// How much of the sky a place sees, 0..1. The light of the sky, its reflections and the haze use it, so that it is dark in a cave.
// It comes from a map of the ground around the camera with one value for every cubic metre, see Skylight.cs. There is none where nobody dug.
static half ara_open = 1;
inline half AraOpen(float3 p, float3 n)
{
	int id = int(GetWeather().rain_scale + 0.5) - 1; // see araDry.hlsli
	[branch] if (id < 0) return 1;
	const uint3 map = bindless_buffers[descriptor_index(id)].Load3(580);
	[branch] if (map.x == 0) return 1;
	const float3 from = float3(int(map.y << 16) >> 16, int(map.z), int(map.y) >> 16), size = float3(128, 64, 128), q = p + n * 0.8 - from, edge = min(q, size - q);
	const float inside = saturate(min(edge.x, min(edge.y, edge.z)) / 6);
	[branch] if (inside <= 0) return 1;
	return lerp(1, bindless_textures3D[descriptor_index(int(map.x) - 1)].SampleLevel(sampler_linear_clamp, q / size, 0).r, inside);
}
// The same on the way from the camera to a place
inline half AraOpenWay(float3 from, float3 way, float far)
{
	far = min(far, 60);
	return (AraOpen(from, 0) + AraOpen(from + way * far * 0.33, 0) + AraOpen(from + way * far * 0.66, 0) + AraOpen(from + way * far, -way * 0.6)) / 4;
}
#endif
