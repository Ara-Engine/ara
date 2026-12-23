#include "globals.hlsli"

void main(uint vertex : SV_VertexID, out float4 at : SV_Position, out float2 uv : TEXCOORD) { vertexID_create_fullscreen_triangle(vertex, at); uv = clipspace_to_uv(at.xy); }
