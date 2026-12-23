#include "globals.hlsli"
// A thing drawn once more, only where something hides it. See draw_behind in view.cpp.
struct AraBehindPush { float4x4 to_screen; int positions; uint color; };
PUSHCONSTANT(push, AraBehindPush);

float4 main(uint vertex : SV_VertexID) : SV_Position
{
	return mul(push.to_screen, float4(bindless_buffers_float4[descriptor_index(push.positions)][vertex].xyz, 1));
}
