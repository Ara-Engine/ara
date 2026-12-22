float4 main(uint vertex : SV_VertexID) : SV_Position { return float4(float2(vertex & 1, vertex >> 1) * float2(4, -4) + float2(-1, 1), 0, 1); }
