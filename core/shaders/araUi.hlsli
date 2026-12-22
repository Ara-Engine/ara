#ifndef ARA_UI_HLSLI
#define ARA_UI_HLSLI
#include "globals.hlsli"

struct AraQuad
{
	float4 rect, color, color2, uv, radius, clip;
	float border, soft, angle;
	uint kind;
	int image;
	uint additive;
	float2 pad;
};
struct AraUiPush { int buffer; uint offset; float2 size_rcp; float4 scene; int blur; float time; int mask; float pad; };
PUSHCONSTANT(push, AraUiPush);

struct AraUiVertex
{
	float4 pos : SV_Position;
	float2 local : LOCAL;            // pixels from the shape's centre, before rotation
	nointerpolation uint index : INDEX;
};

inline AraQuad load_quad(uint index)
{
	return bindless_buffers[descriptor_index(push.buffer)].Load<AraQuad>(push.offset + index * 128);
}
#endif
