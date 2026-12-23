// Which of the flat pictures are in view, how they turn and which side they show: 12 directions around at 3 heights, so forests look right from the air.
#include "globals.hlsli"
static const uint THREADCOUNT = 64;
static const float2 CORNER[] = { float2(-1, -1), float2(1, -1), float2(-1, 1), float2(1, 1) };

RWBuffer<uint> output_indices : register(u0);
RWBuffer<float4> output_vertices_pos : register(u1);
RWBuffer<float4> output_vertices_nor : register(u2);
RWByteAddressBuffer output_impostor_data : register(u3);
RWStructuredBuffer<IndirectDrawArgsIndexedInstanced> output_indirect : register(u4);
PUSHCONSTANT(push, ImpostorPreparePush);

inline float Rough(float2 p) { p = frac(p * float2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
inline float Patch(float2 p)
{
	float2 i = floor(p), f = p - i; f = f * f * (3 - 2 * f);
	return lerp(lerp(Rough(i), Rough(i + float2(1, 0)), f.x), lerp(Rough(i + float2(0, 1)), Rough(i + 1), f.x), f.y);
}

[numthreads(THREADCOUNT, 1, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	[branch] if (DTid.x >= push.count) return;
	float3 center; float radius, turn, near; int slices; float4 color = 1;
	[branch]
	if (push.static_impostors >= 0)
	{
		const uint4 data = bindless_buffers[descriptor_index(push.static_impostors)].Load4(DTid.x * 16);
		const float3 at = asfloat(data.xyz);
		turn = f16tof32(data.w); float size = f16tof32(data.w >> 16u), s, c; sincos(turn, s, c);
		const float3 offset = push.center * size;
		center = at + float3(offset.x * c + offset.z * s, offset.y, -offset.x * s + offset.z * c);
		radius = push.radius * size; slices = push.slice_offset; near = asfloat(push.padding);
		float dry = Patch(at.xz * 0.013);
		color.rgb = lerp(0.55, 0.95, Patch(at.xz * 0.13)) * lerp(0.85, 1.1, Rough(at.xz)) * lerp(1, float3(1.15, 1.05, 0.82), dry * dry); // darker than up close, where branches shade each other
	}
	else
	{
		ShaderMeshInstance instance = load_instance(DTid.x);
		center = instance.center; radius = instance.radius;
		turn = atan2(-instance.transformRaw.mat2.x, instance.transformRaw.mat0.x);
		slices = load_geometry(instance.geometryOffset).impostorSliceOffset; near = instance.fadeDistance; color = instance.GetColor();
	}
	const float2 shape = slices < 0 ? 1 : float2(uint(slices) >> 12u & 255u, uint(slices) >> 20u & 255u) / 255; // how wide it is around its middle, and how tall, as shares of the radius
	const float3 to = center - GetCamera().position;
	const float dist = length(to);
	ShaderSphere sphere; sphere.center = center; sphere.radius = radius;
	const bool visible = slices >= 0 && dist > near - radius && dist < 65000 && GetCamera().frustum.intersects(sphere);

	const uint count = WaveActiveCountBits(visible);
	uint first;
	if (WaveIsFirstLane() && count > 0) InterlockedAdd(output_indirect[0].IndexCountPerInstance, count * 6u, first);
	first = WaveReadLaneFirst(first);
	[branch] if (!visible) return;
	const uint index = first + WavePrefixSum(6u), id = index / 6u, vertex = id * 4u;
	static const uint ORDER[] = { 0, 1, 2, 3, 2, 1 };
	for (uint i = 0; i < 6; ++i) output_indices[index + i] = vertex + ORDER[i];

	// The picture faces the camera, but stands upright when seen from below and never lies flat when seen from above.
	float across = length(to.xz), pitch = clamp(atan2(-to.y, max(0.001, across)), 0, 1.2), yaw = atan2(to.x, to.z);
	float ps, pc, ys, yc; sincos(pitch, ps, pc); sincos(yaw, ys, yc);
	const float3 ahead = float3(ys * pc, -ps, yc * pc), right = float3(yc, 0, -ys), up = cross(ahead, right);
	const uint side = uint(frac((yaw - turn) / (2 * PI) + 1.0 / 24 + 2) * 12) % 12, height = min(2, uint(pitch / 0.4363 + 0.5));
	const float dither = saturate((near - dist) / radius);
	const uint spin = uint(frac(turn / (2 * PI) + 2) * 4096) & 4095;
	output_impostor_data.Store2(id * 8, uint2(((uint(slices) & 0xFFF) + (height * 12 + side) * 3) | spin << 12u | uint(dither * 255) << 24u, pack_rgba(color * 0.5)));
	float hs, hc; sincos(height * 0.4363, hs, hc);
	const float2 share = min(1, float2(shape.x, shape.y * hc + shape.x * hs) + 0.012); // no more than the picture has: air costs as much as leaves
	for (uint k = 0; k < 4; ++k)
	{
		output_vertices_pos[vertex + k] = float4(center + (CORNER[k].x * share.x * right + CORNER[k].y * share.y * up) * radius, k == 0 ? share.x : k == 3 ? share.y : 0);
		output_vertices_nor[vertex + k] = float4(-ahead, 0);
	}
}
