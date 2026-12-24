#ifndef ARA_OPEN_HLSLI
#define ARA_OPEN_HLSLI
// How much of the sky a place sees, 0..1. The light of the sky, its reflections and the haze use it, so that it is dark in a cave.
// It comes from a map of the ground around the camera with one value for every cubic metre, see Skylight.cs. There is none where nobody dug.
static half ara_open = 1;
static bool ara_mapped = false; // there is such a map
static half4 ara_dim = 0; // the light the probes know of from the direction of the reflection, and how much of it they know
static half ara_rough = 0; // how much of a reflection comes from ara_dim whatever else there is
static half3 ara_sees = 1; // how much of the sky the reflection at a place really shows. The probes of the bounced light know, see araProbes.hlsli
inline half AraOpen(float3 p, float3 n, bool seen = false)
{
	int id = int(GetWeather().rain_scale + 0.5) - 1; // see araDry.hlsli
	[branch] if (id < 0) return 1;
	const uint3 map = bindless_buffers[descriptor_index(id)].Load3(580);
	[branch] if (map.x == 0) return 1;
	ara_mapped = true;
	Texture3D cells = bindless_textures3D[descriptor_index(int(map.x) - 1)];
	const float3 from = float3(int(map.y << 16) >> 16, int(map.z), int(map.y) >> 16), size = float3(128, 64, 128), q = p + n * 0.8 - from, edge = min(q, size - q);
	const float inside = saturate(min(edge.x, min(edge.y, edge.z)) / 6);
	half open = 1;
	[branch] if (seen && inside < 1)
	{
		// What the eye sees beyond the map is as open as the place where it looks out of the map: the far end of a hall is dark, and the land is not
		const float3 eye = GetCamera().position - from, way = q - eye, low = 7, high = size - 7;
		if (all(eye > low) && all(eye < high))
		{
			const float3 t = (select(way > 0, high, low) - eye) / select(abs(way) < 0.001, 0.001, way);
			open = max(0.03, cells.SampleLevel(sampler_linear_clamp, (eye + way * min(t.x, min(t.y, t.z))) / size, 0).r); // the sun has shadows of its own there
		}
	}
	[branch] if (inside <= 0) return open;
	return lerp(open, cells.SampleLevel(sampler_linear_clamp, q / size, 0).r, inside);
}
// The same on the way from the camera to a place
inline half AraOpenWay(float3 from, float3 way, float far)
{
	far = min(far, 60);
	return (AraOpen(from, 0) + AraOpen(from + way * far * 0.33, 0) + AraOpen(from + way * far * 0.66, 0) + AraOpen(from + way * far, -way * 0.6)) / 4;
}
#endif
