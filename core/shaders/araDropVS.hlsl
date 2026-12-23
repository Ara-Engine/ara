#include "globals.hlsli"
#include "araDrop.hlsli"
// A square for each drop, right before it as seen from the eye, just as large as it looks
StructuredBuffer<AraPool> pools : register(t0);
StructuredBuffer<AraDrop> drops : register(t1);

AraSeenDrop main(uint corner : SV_VertexID, uint id : SV_InstanceID)
{
	const AraPool pool = pools[0];
	const AraDrop d = drops[id];
	AraSeenDrop o;
	o.foam = d.foam;
	const bool buried = d.life > 1;
	const float full = buried ? d.life - 2 : d.life;
	const uint each = full > 0.75 ? 6 : 1;	// where it is dense a sixth of them tells how thick it is
	o.radius = pool.cell * (push.wide ? lerp(0.35, 1.25, smoothstep(0.05, 0.6, full)) : lerp(0.16, 0.62, smoothstep(0.04, 0.55, full)) * lerp(0.75, 1.2, frac(id * 0.618034)));
	o.mass = pool.cell * pool.cell * pool.cell / ARA_REST * each;
	o.middle = pool.origin + (d.at + d.speed * pool.ahead) * pool.cell;
	const float3 eye = GetCamera().position, to = o.middle - eye;
	const float far = length(to);
	if (d.life < 0 || (push.wide ? id % each != 0 : buried) || far < o.radius * 5) { o.at = 0; o.world = 0; o.along = 0; return o; }
	// What flies fast through the air is drawn out
	const float fast = length(d.speed) * pool.cell;
	o.along = float4(d.speed * pool.cell / max(0.001, fast), 1);
	if (!push.wide) o.along.w += min(2.5, fast * 0.45) * smoothstep(1.1, 0.4, full) * smoothstep(1, 2.5, fast);
	o.radius /= sqrt(sqrt(o.along.w));
	const float3 way = to / far, over = o.along.w > 1.01 ? o.along.xyz : float3(0, 1, 0), side = cross(way, over);
	const float across = length(side);
	const float3 right = across > 0.01 ? side / across : normalize(cross(way, float3(0.8, 0.1, 0.6))), up = cross(right, way);
	const float reach = o.radius * o.along.w, wide = (far - reach) * o.radius / sqrt(far * far - reach * reach);
	const float2 k = float2(corner & 1 ? 1 : -1, corner & 2 ? 1 : -1) * wide * float2(1, sqrt(1 + (o.along.w * o.along.w - 1) * across * across));
	o.world = o.middle - way * reach + right * k.x + up * k.y;
	o.at = mul(GetCamera().view_projection, float4(o.world, 1));
	return o;
}
