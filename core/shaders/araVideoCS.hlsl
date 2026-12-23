// One picture of a video, from planes of light and colour to red, green and blue. The colour has half as many points each way and is blended in between.
#include "globals.hlsli"
struct Push { uint start, width, height, row, row2; int turn, colours, whole; };
PUSHCONSTANT(push, Push);
ByteAddressBuffer planes : register(t0);
RWTexture2D<unorm float4> output : register(u0);

inline float At(uint base, uint row, int2 size, int2 p)
{
	p = clamp(p, 0, size - 1);
	uint at = base + p.y * row + p.x;
	return ((planes.Load(at & ~3u) >> ((at & 3u) * 8)) & 0xff) / 255.0;
}
inline float Blend(uint base, uint row, int2 size, float2 p)
{
	int2 i = floor(p); float2 f = p - i;
	return lerp(lerp(At(base, row, size, i), At(base, row, size, i + int2(1, 0)), f.x), lerp(At(base, row, size, i + int2(0, 1)), At(base, row, size, i + 1), f.x), f.y);
}

[numthreads(8, 8, 1)]
void main(uint2 id : SV_DispatchThreadID)
{
	const int2 size = int2(push.width, push.height), size2 = (size + 1) / 2;
	int2 p = id;
	if (push.turn == 1) p = int2(id.y, size.y - 1 - id.x);
	else if (push.turn == 2) p = size - 1 - int2(id);
	else if (push.turn == 3) p = int2(size.x - 1 - id.y, id.x);
	if (any(p < 0) || any(p >= size)) return;
	const uint u = push.start + push.row * push.height, v = u + push.row2 * size2.y;
	const float2 q = float2(p.x * 0.5, p.y * 0.5 - 0.25); // colour lies on every second column and between the rows
	float3 c = float3(At(push.start, push.row, size, p), Blend(u, push.row2, size2, q), Blend(v, push.row2, size2, q));
	c = push.whole ? c - float3(0, 0.50196, 0.50196) : (c * 255 - float3(16, 128, 128)) / float3(219, 224, 224);
	const float4 k = push.colours == 0 ? float4(1.402, 0.344136, 0.714136, 1.772) : push.colours == 2 ? float4(1.4746, 0.164553, 0.571353, 1.8814) : float4(1.5748, 0.187324, 0.468124, 1.8556);
	output[id] = float4(saturate(float3(c.x + k.x * c.z, c.x - k.y * c.y - k.z * c.z, c.x + k.w * c.y)), 1);
}
