// Runs the Keep function of one surface for every direction and stores it as an unfolded octahedron, which Kept(way) reads
#include "globals.hlsli"
struct AraKeep { uint block, size; int buffer, grid; };
PUSHCONSTANT(push, AraKeep);
#define ARA_GRID bindless_textures[descriptor_index(push.grid)] // this runs before the frame has its numbers
#include "araSurface.hlsli"
RWTexture2D<float4> output : register(u0);

[numthreads(8, 8, 1)]
void main(uint2 at : SV_DispatchThreadID)
{
	ara_buffer = push.buffer;
	ara_block = ARA_GLOBALS + push.block * ARA_BLOCK;
	float2 p = float2(at) / (push.size - 1) * 2 - 1;
	float3 n = float3(p, 1 - abs(p.x) - abs(p.y));
	if (n.z < 0) n.xy = (1 - abs(n.yx)) * float2(n.x >= 0 ? 1 : -1, n.y >= 0 ? 1 : -1);
	output[at] = ara_own::Keep(normalize(n.xzy));
}
