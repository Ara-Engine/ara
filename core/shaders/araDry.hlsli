#ifndef ARA_DRY_HLSLI
#define ARA_DRY_HLSLI
// Spaces the sea stays out of: the inside of a boat, a dock, a diving bell. They come from the Dry component.
// Each one is three rows that turn a point in the world into -1..1 inside, and a row with how much it narrows ahead and behind.

inline bool AraDry(float3 p)
{
	int id = int(GetWeather().rain_scale + 0.5) - 1; // the renderer's own rain is off, so its size carries the buffer
	[branch] if (id < 0) return false;
	ByteAddressBuffer data = bindless_buffers[descriptor_index(id)];
	const uint count = data.Load(576);
	for (uint i = 0; i < count; ++i)
	{
		const uint at = 640 + i * 64;
		float3 q = float3(dot(data.Load<float4>(at), float4(p, 1)), dot(data.Load<float4>(at + 16), float4(p, 1)), dot(data.Load<float4>(at + 32), float4(p, 1)));
		float2 narrow = data.Load<float2>(at + 48);
		float wide = 1 - q.z * q.z * (q.z > 0 ? narrow.x : narrow.y);
		[branch] if (abs(q.y) < 1 && abs(q.z) < 1 && abs(q.x) < wide) return true;
	}
	return false;
}
#endif
