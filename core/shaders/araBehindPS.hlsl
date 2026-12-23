#include "globals.hlsli"
struct AraBehindPush { float4x4 to_screen; int positions; uint color; };
PUSHCONSTANT(push, AraBehindPush);

float4 main() : SV_Target { return unpack_rgba(push.color); }
