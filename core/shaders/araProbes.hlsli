// Bounced light from probes, in place of the lookup in ShaderInterop_DDGI.h. The renderer spreads one grid over the whole world, which leaves many metres
// between two probes, more than a room is wide. Here three grids ("shells") lie around the camera, each four times as wide as the one before. They move along in
// whole cells. A probe's number is its cell in the world, counted round, so it stays the same while the camera moves and only what enters at the edge begins anew.
// The upper half of DDGIProbe.offset.y tells which of the cells with that number a probe holds and how often it was updated. Written after the original (MIT) and RTXGI's ideas.
#include "araTogether.hlsli"
#define ARA_SHELLS 3 // see also probe_shells in renderer.py
static uint ara_shell = 0;   // the grid that the functions below speak of
static half ara_beyond = 0;  // after ddgi_sample_irradiance: how much of the light is missing, because the place lies outside of all grids
static float3 ara_light[4];  // and the light itself, as spherical harmonics
static float3 ara_seen = 0;  // which way a place is seen from, set before by whoever follows a ray. Otherwise it is the camera

inline float ara_wide() { return float(1u << (2 * ara_shell)); }
inline float3 ddgi_cellsize() { return GetScene().ddgi.cell_size * ara_wide(); }
inline float3 ddgi_cellsize_rcp() { return GetScene().ddgi.cell_size_rcp / ara_wide(); }
inline float ddgi_max_distance() { return GetScene().ddgi.max_distance * ara_wide(); }
inline uint3 ara_dimensions() { return GetScene().ddgi.grid_dimensions; } // powers of two
inline uint ara_shell_size() { return GetScene().ddgi.probe_count / ARA_SHELLS; }
// The first cell of the grid. Probes sit in the middle of their cells. grid_min is where the camera is.
inline int3 ara_first() { return int3(floor(GetScene().ddgi.grid_min * ddgi_cellsize_rcp() + 0.5)) - int3(ara_dimensions() / 2); }

inline uint3 ddgi_base_probe_coord(float3 P) { return clamp(int3(floor(P * ddgi_cellsize_rcp() - 0.5)) - ara_first(), 0, int3(ara_dimensions()) - 1); }
inline uint3 ddgi_probe_coord(uint probeIndex)
{
	ara_shell = probeIndex / ara_shell_size();
	return uint3(int3(unflatten3D(probeIndex % ara_shell_size(), ara_dimensions())) - ara_first()) & (ara_dimensions() - 1);
}
inline uint3 ara_place(uint3 probeCoord) { return uint3(ara_first() + int3(probeCoord)) & (ara_dimensions() - 1); }
inline uint ddgi_probe_index(uint3 probeCoord) { return ara_shell * ara_shell_size() + flatten3D(ara_place(probeCoord), ara_dimensions()); }
inline float3 ddgi_probe_position_rest(uint3 probeCoord) { return (ara_first() + int3(probeCoord) + 0.5) * ddgi_cellsize(); }

// What a probe remembers about itself: bits 16-21 which cell, 22 inside of something solid, 23-30 how often it was updated, 31 that nobody needs it
inline uint ara_cell_mark(uint3 probeCoord)
{
	const uint3 round = (uint3(ara_first() + int3(probeCoord)) >> firstbithigh(ara_dimensions())) & 3;
	return round.x | (round.y << 2) | (round.z << 4);
}
inline uint ara_age(DDGIProbe probe, uint3 probeCoord) { return ((probe.offset.y >> 16) & 63) == ara_cell_mark(probeCoord) ? (probe.offset.y >> 23) & 255 : 0; }
inline bool ara_buried(DDGIProbe probe) { return (probe.offset.y >> 22) & 1; }
// In the open air or deep in the ground there is no surface that would ask the probe. In a landscape that is most of them
inline bool ara_idle(DDGIProbe probe) { return probe.offset.y >> 31; }
inline float ara_reach() { return 2.3 * max3(ddgi_cellsize()); }
inline uint2 ara_remember(half3 offset, uint3 probeCoord, uint age, bool buried, bool idle)
{
	uint2 data = pack_half3(offset);
	data.y |= (ara_cell_mark(probeCoord) << 16) | (buried ? 1u << 22 : 0) | (min(age, 255) << 23) | (idle ? 1u << 31 : 0);
	return data;
}
// Every probe looks around with all rays now and then, to find its place again when something moved
inline bool ara_full_look(uint age) { return age < 4 || (age & 63) == 0; }

inline float3 ara_probe_position(DDGIProbe probe, uint3 probeCoord)
{
	return ddgi_probe_position_rest(probeCoord) + (ara_age(probe, probeCoord) > 0 ? (float3)unpack_half3(probe.offset) * ddgi_cellsize() * 0.5 : 0);
}
inline float3 ddgi_probe_position(uint3 probeCoord)
{
	StructuredBuffer<DDGIProbe> probe_buffer = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)];
	return ara_probe_position(probe_buffer[ddgi_probe_index(probeCoord)], probeCoord);
}
inline uint2 ddgi_probe_depth_pixel(uint3 probeCoord)
{
	const uint3 place = ara_place(probeCoord), size = ara_dimensions();
	return uint2(place.x + place.y * size.x, place.z + ara_shell * size.z) * DDGI_DEPTH_TEXELS + 1;
}
inline float2 ddgi_probe_depth_uv(uint3 probeCoord, half3 direction)
{
	return (ddgi_probe_depth_pixel(probeCoord) + (encode_oct(normalize(direction)) * 0.5 + 0.5) * DDGI_DEPTH_RESOLUTION) * GetScene().ddgi.depth_texture_resolution_rcp;
}
// 1 in the middle of the grid, 0 at its outermost probes
inline half ara_inside(float3 P)
{
	const float3 q = P * ddgi_cellsize_rcp() - 0.5 - ara_first(), edge = min(q, ara_dimensions() - 1 - q);
	return saturate(min(edge.y, min(edge.x, edge.z) / 3));
}

// A probe has its turn in one frame out of this many. The number of rays tells the quality.
inline uint ara_turns(uint rays, bool idle) { return (ara_shell == 0 ? 2 : 8) * (rays < 64 ? 2 : 1) * (idle ? 4 : 1); }
// The light a probe has seen so far, with what its rays brought this time.
// A long average keeps a still room still. It gets shorter while lamps change (hurry, see lamps_changed in view.cpp). Other changes, like a door that opens, show in
// a short average beside it: where the two disagree by more than chance, the long one follows at once.
void ara_settle(float3 seen, inout DDGIVarianceData data, uint age, float hurry, uint turns)
{
	const half3 grey = half3(0.299, 0.587, 0.114);
	const float brightness = dot(data.shortMean, grey), stray = sqrt(max(0, data.variance.x));
	seen *= min(1, (0.1 + brightness + 6 * stray + (age < 8 ? 1000 : 1000 * hurry)) / max(0.0001, dot(seen, grey))); // no single ray may flash
	const float off = dot(seen, grey) - brightness;
	const float since = min(0.1, GetFrame().delta_time) * turns; // the last turn
	const float slow = 1 - exp(-since * lerp(0.25, 4, hurry));
	const float quick = max(0.1, rcp(age + 1.0));
	data.shortMean = lerp(data.shortMean, seen, quick);
	data.variance = lerp(data.variance, off * off * (1 - quick), max(0.04, rcp(age + 1.0)));
	const float now = dot(data.shortMean, grey), before = dot(data.mean, grey), gap = abs(now - before);
	const float changed = age < 16 ? 0 : smoothstep(2.5, 5, gap / max(0.0001, 0.23 * sqrt(data.variance.x))) * smoothstep(0.06, 0.25, gap / max(0.0001, max(now, before)));
	data.mean = lerp(lerp(data.mean, seen, max(slow, rcp(age + 1.0))), data.shortMean, 0.4 * changed);
	data.inconsistency = lerp(data.inconsistency, changed, 0.3);
}

// Any turn in space with the same chance, from three numbers between 0 and 1 (Shoemake 1992)
float3x3 ara_turned(float a, float b, float c)
{
	const float4 q = float4(sqrt(1 - a) * sin(2 * PI * b), sqrt(1 - a) * cos(2 * PI * b), sqrt(a) * sin(2 * PI * c), sqrt(a) * cos(2 * PI * c));
	return float3x3(
		1 - 2 * (q.y * q.y + q.z * q.z), 2 * (q.x * q.y - q.z * q.w), 2 * (q.x * q.z + q.y * q.w),
		2 * (q.x * q.y + q.z * q.w), 1 - 2 * (q.x * q.x + q.z * q.z), 2 * (q.y * q.z - q.x * q.w),
		2 * (q.x * q.z - q.y * q.w), 2 * (q.y * q.z + q.x * q.w), 1 - 2 * (q.x * q.x + q.y * q.y));
}

// The light at a place from the eight probes around it in one grid, and the sum of their weights: 0 where none of them has seen anything yet
void ara_gather(float3 P, half3 N, out float3 light[4], out float total)
{
	light[0] = light[1] = light[2] = light[3] = 0;
	total = 0;
	StructuredBuffer<DDGIProbe> probe_buffer = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)];
	Texture2D<half4> depths = bindless_textures_half4[descriptor_index(GetScene().ddgi.depth_texture)];
	const float3 surface = P;
	// Away from the surface, which would hide the probes to the side of the place. Mostly towards the eye: nothing can be in between there, while the normal of a groove
	// under the ceiling leads into the roof, and lines of daylight ran along the edges of rooms.
	const float3 eye = any(ara_seen) ? ara_seen : GetCamera().position - P;
	P += (N * 0.2 + eye * 0.8 * rcp(max(0.001, length(eye)))) * min(0.75, 0.3 * ddgi_cellsize().y);
	const uint3 base = ddgi_base_probe_coord(P);
	const float3 alpha = saturate((P - ddgi_probe_position_rest(base)) * ddgi_cellsize_rcp());
	[unroll] for (uint asked = 0; asked < 8 / ARA_STEP; ++asked)
	{
		const uint i = asked == 0 ? AraFirst() : ARA_STEP == 4 ? 7 - AraFirst() : asked; // sharing the work, each pixel takes two probes across from each other
		const uint3 offset = uint3(i, i >> 1, i >> 2) & 1, coord = min(base + offset, ara_dimensions() - 1);
		const DDGIProbe probe = probe_buffer[ddgi_probe_index(coord)];
		if (ara_age(probe, coord) == 0)
			continue;
		const float3 way = P - ara_probe_position(probe, coord);
		const float far = max(0.0001, length(way));
		const half3 dir = way / far;
		// Probes behind the surface say little about its light
		float weight = sqr(dot(normalize(ara_probe_position(probe, coord) - surface), N) * 0.5 + 0.5) + 0.05;
		// Neither do those which something hides, see http://www.punkuser.net/vsm/vsm_paper.pdf, equation 5
		const float2 seen = depths.SampleLevel(sampler_linear_clamp, ddgi_probe_depth_uv(coord, dir), 0).xy;
		const float variance = abs(seen.x * seen.x - seen.y);
		if (far > seen.x)
			weight *= pow(variance / max(0.00001, variance + sqr(far - seen.x)), 3);
		weight = max(0.01, weight);
		if (ara_buried(probe))
			weight *= 0.02;
		// Light is noticed in the dark, so the smallest weights shrink further
		if (weight < 0.2)
			weight *= weight * weight / 0.04;
		const float3 near = max(0.04, lerp(1 - alpha, alpha, offset)); // in a corner the only probe on this side of the walls may be the farthest
		weight *= near.x * near.y * near.z;
		const SH::L1_RGB radiance = probe.radiance.Unpack();
		for (uint k = 0; k < 4; ++k)
			light[k] += radiance.C[k] * weight;
		total += weight;
	}
}
// The same from all grids that have the place, from the finest to the coarsest, into ara_light and ara_beyond
void ara_gather_all(float3 P, half3 N)
{
	for (uint k = 0; k < 4; ++k)
		ara_light[k] = 0;
	float beyond = 1;
	for (uint shell = 0; shell < ARA_SHELLS; ++shell)
	{
		if (AraAll(beyond <= 0.004)) break;
		ara_shell = shell;
		const float share = ara_inside(P) * beyond;
		float3 light[4] = { (float3)0, (float3)0, (float3)0, (float3)0 };
		float total = 0;
		[branch] if (share > 0 && beyond > 0.004)
			ara_gather(P, N, light, total);
#ifdef ARA_TOGETHER
		total = AraSum(total, ara_near).x;
		for (uint j = 0; j < 4; ++j)
			light[j] = AraSum(float4(light[j], 0), ara_near).rgb;
#endif
		if (share <= 0 || total <= 0)
			continue;
		for (uint k = 0; k < 4; ++k)
			ara_light[k] += light[k] * share / total;
		beyond -= share;
	}
	ara_shell = 0;
	ara_beyond = beyond;
}

// What arrives at a surface with this normal, divided by PI: SH::CalculateIrradiance in full precision. Bright probes would overflow to infinity, and that would spread
inline float3 ara_irradiance(float3 N)
{
	// Read plainly, the four numbers give less than nothing on the side away from a strong light: a black hole in the ceiling over a lamp. So the curve gets
	// narrower the more the light comes from one side, and what is left over comes from everywhere (Geomerics, Reconstructing Diffuse Lighting from Spherical Harmonic Data)
	const float3 all = max(0.000001, 0.28209479 * ara_light[0]);
	const float3 y = 0.32573501 * ara_light[1], z = 0.32573501 * ara_light[2], x = 0.32573501 * ara_light[3];
	const float3 main = max(0.000001, sqrt(x * x + y * y + z * z)), sided = min(0.98, main / (2 * all));
	const float3 towards = saturate(0.5 + 0.5 * (N.x * x + N.y * y + N.z * z) / main), rest = (1 - sided) / (1 + sided), narrow = 1 + 2 * sided;
	return all * (rest + (1 - rest) * (narrow + 1) * pow(max(0.000001, towards), narrow));
}

// A house without this would mirror the open sky in its floors and walls. The probes tell how much light really comes from there, for a place ddgi_sample_irradiance was asked about
// Each colour on its own: a room lit by a lamp at night has light enough, but none of the blue outside.
inline half3 ara_sees_sky(half3 R, half3 sky)
{
	return (half3)lerp(saturate(ara_irradiance(R) / max(0.00001, sky)), 1, ara_beyond);
}

// The light that arrives at a surface from everywhere, divided by PI, and the direction most of it comes from
half3 ddgi_sample_irradiance(in float3 P, in half3 N, inout half3 out_dominant_lightdir, inout half3 out_dominant_lightcolor)
{
	ara_gather_all(P, N);
	if (ara_beyond < 1)
	{
		SH::L1_RGB light;
		for (uint i = 0; i < 4; ++i)
			light.C[i] = clamp(ara_light[i], -40000.0, 40000.0);
		SH::ApproximateDirectionalLight(light, out_dominant_lightdir, out_dominant_lightcolor);
		out_dominant_lightdir = normalize(out_dominant_lightdir + N * 0.8); // light can't come from behind the surface
	}
	return (half3)min(ara_irradiance(N), MEDIUMP_FLT_MAX);
}

// The light that comes along a ray from beyond its end, where it has met nothing. P: the end of the ray. ara_beyond tells how much of it is missing
half3 ara_far_light(float3 P, half3 way)
{
	ara_seen = -way;
	ara_gather_all(P, way);
	ara_seen = 0;
	const float3 light = max(0, 0.28209479 * ara_light[0] + 0.48860251 * (ara_light[1] * way.y + ara_light[2] * way.z + ara_light[3] * way.x));
	return (half3)min(light, MEDIUMP_FLT_MAX);
}
