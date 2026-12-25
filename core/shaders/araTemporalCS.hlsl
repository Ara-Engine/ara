// Temporal anti-aliasing: every frame is drawn a little shifted, and the frames add up along the way each point moves.
// It replaces the renderer's own, which gives up on the past as soon as the camera moves a metre per frame.
#include "globals.hlsli"
#include "ShaderInterop_Postprocess.h"

PUSHCONSTANT(postprocess, PostProcess);

Texture2D<float3> input_current : register(t0);
Texture2D<float4> input_history : register(t1); // in the last number how many pictures are in it. -2 on a thing that passes by, -1 right beside one, where its past stands and not that of the place
RWTexture2D<float4> output : register(u0);

static const int BLOCK = POSTPROCESS_BLOCKSIZE, SIDE = BLOCK + 2;
groupshared uint2 near_by[SIDE * SIDE]; // colour ready for mixing, and depth

// Bright pixels would win over all others when averaged, so mixing happens in a compressed range, with brightness apart from colour.
inline half3 pack_colour(half3 c)
{
	c /= 1 + max3(c);
	return half3(dot(c, half3(0.25, 0.5, 0.25)), dot(c, half3(0.5, 0, -0.5)), dot(c, half3(-0.25, 0.5, -0.25)));
}
inline half3 unpack_colour(half3 c)
{
	half g = c.x + c.z, t = c.x - c.z;
	half3 r = max(0, half3(t + c.y, g, t - c.y));
	return r / max(0.002, 1 - max3(r));
}

// Five fetches that keep the past sharp, where plain filtering would blur it a little more in every frame
inline half4 past(float2 uv)
{
	float2 size = postprocess.resolution, p = uv * size, c = floor(p - 0.5) + 0.5, f = p - c;
	float2 w0 = f * (-0.5 + f * (1 - 0.5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f), w = w1 + w2;
	float2 a = (c - 1) * postprocess.resolution_rcp, b = (c + w2 / w) * postprocess.resolution_rcp, d = (c + 2) * postprocess.resolution_rcp;
	const half4 middle = input_history.SampleLevel(sampler_linear_clamp, b, 0);
	half3 sum = middle.rgb * w.x * w.y;
	sum += input_history.SampleLevel(sampler_linear_clamp, float2(b.x, a.y), 0).rgb * w.x * w0.y;
	sum += input_history.SampleLevel(sampler_linear_clamp, float2(a.x, b.y), 0).rgb * w0.x * w.y;
	sum += input_history.SampleLevel(sampler_linear_clamp, float2(d.x, b.y), 0).rgb * w3.x * w.y;
	sum += input_history.SampleLevel(sampler_linear_clamp, float2(b.x, d.y), 0).rgb * w.x * w3.y;
	return half4(max(0, sum / (w.x * w.y + w.x * w0.y + w0.x * w.y + w3.x * w.y + w.x * w3.y)), middle.a);
}

[numthreads(BLOCK, BLOCK, 1)]
void main(uint3 DTid : SV_DispatchThreadID, uint3 GTid : SV_GroupThreadID, uint3 Gid : SV_GroupID)
{
	const int2 corner = Gid.xy * BLOCK - 1;
	for (uint y = GTid.y * 2; y < (uint)SIDE; y += BLOCK * 2)
	for (uint x = GTid.x * 2; x < (uint)SIDE; x += BLOCK * 2)
	{
		const float2 at = (corner + int2(x, y) + 1.0) * postprocess.resolution_rcp;
		const half4 d = texture_lineardepth.GatherRed(sampler_linear_clamp, at), r = input_current.GatherRed(sampler_linear_clamp, at), g = input_current.GatherGreen(sampler_linear_clamp, at), b = input_current.GatherBlue(sampler_linear_clamp, at);
		const uint t = y * SIDE + x;
		near_by[t] = pack_half4(half4(pack_colour(half3(r.w, g.w, b.w)), d.w));
		near_by[t + 1] = pack_half4(half4(pack_colour(half3(r.z, g.z, b.z)), d.z));
		near_by[t + SIDE] = pack_half4(half4(pack_colour(half3(r.x, g.x, b.x)), d.x));
		near_by[t + SIDE + 1] = pack_half4(half4(pack_colour(half3(r.y, g.y, b.y)), d.y));
	}
	GroupMemoryBarrierWithGroupSync();

	const uint2 pixel = DTid.xy;
	const float2 uv = (pixel + 0.5) * postprocess.resolution_rcp;
	// What the neighbours look like now limits what the past may add, or moving things would leave ghosts.
	half3 low = 1000, high = -1000, mean = 0, square = 0, soft = 0, now = 0;
	half closest = 2, own = 2;
	int2 front = 0;
	for (int j = -1; j <= 1; ++j) for (int i = -1; i <= 1; ++i)
	{
		const half4 n = unpack_half4(near_by[(GTid.y + 1 + j) * SIDE + GTid.x + 1 + i]);
		if (i == 0 && j == 0) { now = n.xyz; own = n.w; }
		low = min(low, n.xyz); high = max(high, n.xyz); mean += n.xyz; square += n.xyz * n.xyz;
		soft += n.xyz * (i == 0 ? 0.5 : 0.25) * (j == 0 ? 0.5 : 0.25);
		if (n.w < closest) { closest = n.w; front = int2(i, j); }
	}
	mean /= 9; square /= 9;
	// Edges move with whatever is in front.
	const float2 velocity = texture_velocity[clamp(int2(pixel) + front, 0, int2(postprocess.resolution) - 1)].xy;
	const float2 before = uv + velocity;
	const float speed = length(velocity * postprocess.resolution);

	// Was this point hidden? Compare the depth it had then with what the last picture shows there. Things that travel along with the
	// camera were as far away then as now, so the nearer of the two guesses counts.
	float2 at = (pixel + front + 0.5) * postprocess.resolution_rcp;
	float raw = texture_depth[clamp(int2(pixel) + front, 0, int2(postprocess.resolution) - 1)];
	const float4 stood = mul(GetCamera().previous_view_projection, float4(reconstruct_position(at, raw), 1));
	float expected = min(stood.w, compute_lineardepth(raw));
	float4 seen = texture_depth_history.GatherRed(sampler_linear_clamp, before);
	float farthest = compute_lineardepth(min(min(seen.x, seen.y), min(seen.z, seen.w)));
	bool fresh = !is_saturated(before) || farthest < expected * 0.94 - 0.15;

	// Whether what is in front moves by itself, and not only because the camera does
	const float2 still = ((stood.xy / stood.w - GetCamera().temporalaa_jitter_prev) - (uv_to_clipspace(at) - GetCamera().temporalaa_jitter)) * float2(0.5, -0.5);
	const bool passes = stood.w <= 0 || any(abs((still - velocity) * postprocess.resolution) > postprocess.resolution.y / 720);
	const half4 was = past(before);
	const float nearest = compute_lineardepth(max(max(seen.x, seen.y), max(seen.z, seen.w)));
	const bool strange = !passes && was.a < 0 && (was.a > -1.5 || nearest < expected * 0.94 - 0.15); // what is kept there is that of a thing that has moved on

	half3 result; half many = 1;
	[branch]
	if (fresh)
		result = soft; // nothing to add up yet: smooth the steps instead of showing them
	else
	{
		half3 old = pack_colour(was.rgb), spread = sqrt(max(0, square - mean * mean)) * lerp(1.5, 1.1, saturate(speed * 0.1));
		half3 a = max(low, mean - spread), b = min(high, mean + spread), centre = (a + b) * 0.5, reach = max((b - a) * 0.5, 0.00003), off = old - centre;
		half outside = max3(abs(off / reach));
		if (outside > 1) old = centre + off / outside;
		// Fast motion needs newer frames, and a softer one hides what cannot be resolved. Where fine things stand against something of
		// another brightness, like leaves against the sky, one frame says little: more of them add up there, or the edges would flicker.
		const float fine = saturate(spread.x * 8) * saturate(1.5 - speed * 0.05);
		// Where something moved away a moment ago each of the first pictures counts as much as the others, or an edge would keep the steps of the very first
		many = strange ? 2 : passes || was.a < 0 ? 60 : min(max(1, was.a) + 1, 60);
		result = lerp(old, lerp(now, soft, saturate(speed * 0.02) * 0.5), max(lerp(lerp(0.07, 0.03, fine), 0.09, saturate(speed * 0.05)), 1 / many));
	}
	output[pixel] = float4(saturateMediump(unpack_colour(result)), passes ? own > closest * 1.02 + 0.0001 ? -1 : -2 : many);
}
