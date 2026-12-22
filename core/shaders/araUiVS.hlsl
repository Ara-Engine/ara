#include "araUi.hlsli"

AraUiVertex main(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
{
	AraQuad q = load_quad(instance);
	float2 corner = float2(vertex & 1, vertex >> 1) * 2 - 1;
	float2 centre = q.rect.xy + q.rect.zw * 0.5;
	float2 half_size = abs(q.rect.zw) * 0.5;
	float angle = q.angle;
	if (q.kind == 4)
	{
		// A line stores its two ends in rect
		float2 d = q.rect.zw - q.rect.xy;
		centre = (q.rect.xy + q.rect.zw) * 0.5;
		half_size = float2(length(d) * 0.5 + q.border * 0.5, q.border * 0.5);
		angle = atan2(d.y, d.x);
	}
	half_size += q.kind == 1 ? 0 : q.kind == 2 ? q.soft : q.soft + 1;
	float2 local = corner * half_size;
	float lean = q.kind == 2 ? q.border : 0; // slanted letters
	float s, c;
	sincos(angle, s, c);
	float2 p = centre + float2(local.x * c - local.y * s, local.x * s + local.y * c);
	p.x -= local.y * lean;
	AraUiVertex o;
	o.pos = float4(p * push.size_rcp * float2(2, -2) + float2(-1, 1), 0, 1);
	o.local = local;
	o.index = instance;
	return o;
}
