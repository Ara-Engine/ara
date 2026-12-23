#include "globals.hlsli"
#include "araDrop.hlsli"
#ifdef WIDE
float2 main(AraSeenDrop i) : SV_Target
{
	ShaderCamera camera = GetCamera();
	const float3 eye = camera.position, way = normalize(i.world - eye), to = i.middle - eye;
	const float near2 = dot(to, to) - sqr(dot(to, way)), part = 1 - near2 / (i.radius * i.radius);
	if (part <= 0) discard;
	const float there = compute_lineardepth(texture_depth.SampleLevel(sampler_point_clamp, i.at.xy * push.pixel, 0));
	const float thick = 1.5 * i.mass / (PI * i.radius * i.radius) * sqrt(part) * saturate((there - dot(to, camera.forward)) / (0.4 * i.radius) + 0.8);
	return float2(thick, thick * i.foam);
}
#else
float main(AraSeenDrop i, out float depth : SV_DepthLessEqual) : SV_Target
{
	ShaderCamera camera = GetCamera();
	const float3 eye = camera.position, way = normalize(i.world - eye), to = i.middle - eye;
	// Squeezed along its way it is a ball
	const float thin = 1 / i.along.w - 1;
	const float3 a = way + i.along.xyz * (dot(way, i.along.xyz) * thin), b = to + i.along.xyz * (dot(to, i.along.xyz) * thin);
	const float aa = dot(a, a), ab = dot(a, b), under = ab * ab - aa * (dot(b, b) - i.radius * i.radius);
	if (under <= 0) discard;
	const float3 hit = way * ((ab - sqrt(under)) / aa);
	const float4 on = mul(camera.view_projection, float4(eye + hit, 1));
	depth = min(i.at.z, on.z / on.w);
	return dot(hit, camera.forward);
}
#endif
