#define PRIMITIVEID_FROM_MESHLET_OPTIMIZED
#include "globals.hlsli"
#include "ShaderInterop_Renderer.h"
#include "raytracingHF.hlsli"
#include "araOnce.hlsli"
// Which list each pixel belongs to and how long the lists will be, see araOnce.hlsli. While at it, keep the depth in five sizes, note the clusters that are seen, and say how the sky and far trees move.
PUSHCONSTANT(push, AraOncePush);

Texture2D<float> drawn : register(t0);
StructuredBuffer<uint> list_of : register(t1);

RWByteAddressBuffer counts : register(u0);
RWStructuredBuffer<uint> squares : register(u1);
[[vk::image_format("rg16f")]] RWTexture2D<float2> velocity : register(u2);
RWTexture2D<float> depth0 : register(u3);
RWTexture2D<float> depth1 : register(u4);
RWTexture2D<float> depth2 : register(u5);
RWTexture2D<float> depth3 : register(u6);
RWTexture2D<float> depth4 : register(u7);
RWByteAddressBuffer ara_clusters : register(u8);
[[vk::image_format("rgba16f")]] RWTexture2D<float4> light : register(u9);
RWTexture2D<unorm float4> normal : register(u10);
[[vk::image_format("r8ui")]] RWTexture2D<uint> chosen : register(u11);

groupshared uint found;
groupshared float depths[4][4];

[numthreads(64, 1, 1)]
void main(uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
	if (lane == 0) found = 0;
	GroupMemoryBarrierWithGroupSync();

	ShaderCamera camera = GetCamera();
	const uint2 within = remap_lane_quads(lane), pixel = group.xy * 8 + within;
	const bool inside = all(pixel < camera.internal_resolution);
	const uint id = inside ? texture_primitiveID[pixel] : 0;
	uint list = 0, lit = 0;
	float depth = 0;
	[branch] if (id != 0)
	{
		const uint place = (id & 0x1FFFFFF) - 1, known = list_of[load_meshlet(place).materialIndex_shaderType & 0xFFFFFF];
		list = known & 0xFF;
		lit = list == 0 || known & ARA_LATER ? 0 : known & ARA_COATED ? 2 : 1;
		depth = drawn[pixel];
		if (push.front > 0 && depth >= 1 - push.front) depth = (depth - 1 + push.front) / push.front;
		const uint cluster = place - ARA_CLUSTERS;
		if (cluster < ARA_CLUSTER_ROOM)
		{
			const uint at = ARA_CLUSTER_ROOM * 16 + (cluster >> 5) * 4, bit = 1u << (cluster & 31);
			if (!(ara_clusters.Load(at) & bit)) ara_clusters.InterlockedOr(at, bit);
		}
	}
	[branch] if (inside && list == 0) // the sky, or the flat picture of a far tree, which moves with the view alone
	{
		const RayDesc ray = CreateCameraRay(pixel);
		const float far = id != 0 ? compute_lineardepth(drawn[pixel]) / dot(ray.Direction, camera.forward) : camera.z_far;
		const float4 before = mul(camera.previous_view_projection, float4(ray.Origin + ray.Direction * far, 1));
		const float2 now = uv_to_clipspace((pixel + 0.5) * camera.internal_resolution_rcp);
		velocity[pixel] = before.w > 0 ? clamp(((before.xy / before.w - camera.temporalaa_jitter_prev) - (now - camera.temporalaa_jitter)) * float2(0.5, -0.5), -1, 1) : 0;
		light[pixel] = 0;
		const float2 crown = encode_normal(normalize(float3(0, 0.5, 0) - ray.Direction));
		const uint2 smooth = uint2(round(saturate(crown) * 255));
		normal[pixel] = id != 0 ? float4(crown, 1, (smooth.x | smooth.y << 8) / 65535.0) : 0;
	}
	if (inside) chosen[pixel] = list;

	bool speaks = AraSpeaks(lane, list);
	while (speaks)
	{
		const uint now = WaveReadLaneFirst(list);
		[branch] if (list == now)
		{
			const uint many = WaveActiveCountBits(true);
			if (WaveIsFirstLane()) counts.InterlockedAdd(ARA_AT_COUNT + now * 4, many);
			speaks = false;
		}
	}

	const uint together = WaveActiveBitOr(lit);
	if (WaveIsFirstLane() && together) InterlockedOr(found, together);
	GroupMemoryBarrierWithGroupSync();
	if (lane < 2 && (found >> lane & 1))
	{
		uint at;
		counts.InterlockedAdd(ARA_AT_LIGHT + lane * 12, 1, at);
		squares[lane * push.tiles + at] = pack_pixel(group.xy);
	}

	// The farthest depth of ever larger squares
	if (inside) depth0[pixel] = depth;
	const float row = min(depth, QuadReadAcrossX(depth)), four = min(row, QuadReadAcrossY(row));
	if (all((within & 1) == 0))
	{
		depth1[pixel / 2] = four;
		depths[within.y / 2][within.x / 2] = four;
	}
	GroupMemoryBarrierWithGroupSync();
	if (all((within & 3) == 0))
	{
		const uint2 at = within / 2;
		depth2[pixel / 4] = depths[at.y][at.x] = min(min(depths[at.y][at.x], depths[at.y][at.x + 1]), min(depths[at.y + 1][at.x], depths[at.y + 1][at.x + 1]));
	}
	GroupMemoryBarrierWithGroupSync();
	if (lane == 0)
	{
		const float all_of_them = min(min(depths[0][0], depths[0][2]), min(depths[2][0], depths[2][2]));
		depth3[pixel / 8] = all_of_them;
		if (all((group.xy & 1) == 0)) depth4[pixel / 16] = all_of_them;
	}
}
