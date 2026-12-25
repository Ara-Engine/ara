// Bounced light from probes, in place of the lookup in ShaderInterop_DDGI.h. The renderer spreads one grid over the whole world, which leaves many metres
// between two probes, more than a room is wide. Here three grids ("shells") lie around the camera, each four times as wide as the one before. They move along in
// whole cells. A probe's number is its cell in the world, counted round, so it stays the same while the camera moves and only what enters at the edge begins anew.
// The upper half of DDGIProbe.offset.y tells which of the cells with that number a probe holds and how often it was updated. Written after the original (MIT) and RTXGI's ideas.
#include "araTogether.hlsli"
#define ARA_SHELLS 3 // see also probe_shells in renderer.py
static uint ara_shell = 0;   // the grid that the functions below speak of
static half ara_beyond = 0;  // after ddgi_sample_irradiance: how much of the light is missing, because the place lies outside of all grids
// And the light itself. Few numbers: the shader that lights the picture has them all at hand, and with some more only six of eight groups of threads fit on a card at once.
struct AraLight
{
	float3 all;		// what comes from everywhere, the first number of spherical harmonics
	float3 x, y, z;	// which way each colour of it goes: the other three
	float3 given;	// what a surface that faces the way that was asked for gets
};
static AraLight ara_light;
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
// The same for the light: 8 x 8 directions, each with what a surface facing that way gets. The four harmonics alone would let the floor glow from the sun on itself
inline uint2 ara_light_pixel(uint3 probeCoord)
{
	const uint3 place = ara_place(probeCoord), size = ara_dimensions();
	return uint2(place.x + place.y * size.x, place.z + ara_shell * size.z) * (DDGI_COLOR_RESOLUTION + 2) + 1;
}
inline float2 ara_light_uv(uint3 probeCoord, float2 way)
{
	const uint3 size = ara_dimensions();
	return (ara_light_pixel(probeCoord) + way * DDGI_COLOR_RESOLUTION) / float2(uint2(size.x * size.y, size.z * ARA_SHELLS) * (DDGI_COLOR_RESOLUTION + 2));
}
// 1 in the middle of the grid, 0 at its outermost probes
inline half ara_inside(float3 P)
{
	const float3 q = P * ddgi_cellsize_rcp() - 0.5 - ara_first(), edge = min(q, ara_dimensions() - 1 - q);
	return saturate(min(edge.y, min(edge.x, edge.z) / 3));
}

// How many frames this picture stands for: a capture draws only every tenth on its way to the moment it is about, and the light must be as settled there as in the game
inline uint ara_beats() { const float dt = GetFrame().delta_time; return dt > 0.11 ? uint(dt * 60 + 0.5) : 1; }
// A probe has its turn in one frame out of this many. The number of rays tells the quality.
inline uint ara_turns(uint rays, bool idle) { return max(1, (ara_shell == 0 ? 2 : 8) * (rays < 32 ? 4 : rays < 64 ? 2 : 1) * (idle ? 4 : 1) / ara_beats()); }
// The same for one that may be new: those have their turn more often
inline uint ara_turns(uint rays, DDGIProbe probe, uint age, uint news) { return age >= (news > 1 ? 16 : 32) ? ara_turns(rays, ara_idle(probe)) : age >= 2 ? max(1, (news << ara_shell) / ara_beats()) : 1; }
// The light a probe has seen so far, with what its rays brought this time.
// A long average keeps a still room still. It gets shorter while lamps change (hurry, see lamps_changed in view.cpp). Other changes, like a door that opens, show in
// a short average beside it: where the two disagree by more than chance, the long one follows at once.
// share: how many of the rays this time went to the side that counts for this direction, 1 for as many as usual. A turn with few of them says little
void ara_settle(float3 seen, float share, inout DDGIVarianceData data, uint age, float hurry, uint turns)
{
	const half3 grey = half3(0.299, 0.587, 0.114);
	const float brightness = dot(data.shortMean, grey), stray = sqrt(max(0, data.variance.x));
	seen *= min(1, (0.1 + brightness + 6 * stray + (age < 8 ? 1000 : 1000 * hurry)) / max(0.0001, dot(seen, grey))); // no single ray may flash
	const float off = dot(seen, grey) - brightness;
	const float since = min(ara_beats() > 1 ? 1 : 0.1, GetFrame().delta_time) * turns; // the last turn
	const float slow = 1 - exp(-since * lerp(0.25, 4, hurry));
	const float quick = saturate(share * max(0.1, rcp(age + 1.0)));
	data.shortMean = lerp(data.shortMean, seen, quick);
	data.variance = lerp(data.variance, off * off * (1 - quick), max(0.04, rcp(age + 1.0)));
	const float gap = max3(abs(data.shortMean - data.mean)); // of any colour: a red wall that is gone makes a room hardly darker
	const float changed = age < 16 ? 0 : smoothstep(2.5, 5, gap / max(0.0001, 0.23 * sqrt(data.variance.x))) * smoothstep(0.06, 0.25, gap / max(0.0001, max3(max(data.shortMean, data.mean))));
	data.mean = lerp(lerp(data.mean, seen, saturate(share * max(slow, rcp(age + 1.0)))), data.shortMean, 0.4 * changed);
	data.inconsistency = lerp(data.inconsistency, changed, 0.3);
}

// The way of a probe's ray, by its number since the probe came into being. However many follow each other, they cover the whole sphere evenly (R2 sequence), so what the turns before
// left out comes next. With a new random turn of the whole star every time the same number of rays left great soft spots on the walls
float3 ara_probe_way(uint number, float2 start)
{
	const float2 at = frac(start + float2(number * 3242174889u, number * 2447445414u) * 2.3283064365386963e-10);
	const float up = 1 - 2 * at.x; float s, c; sincos(2 * PI * at.y, s, c);
	return float3(float2(c, s) * sqrt(max(0, 1 - up * up)), up);
}

// Away from the surface, which would hide the probes to the side of the place. Mostly towards the eye: nothing can be in between there, while the normal of a groove
// under the ceiling leads into the roof, and lines of daylight ran along the edges of rooms.
inline float3 ara_aside(float3 P, half3 N)
{
	const float3 eye = any(ara_seen) ? ara_seen : GetCamera().position - P;
	return P + (N * 0.2 + eye * 0.8 * rcp(max(0.001, length(eye)))) * min(0.75, 0.3 * ddgi_cellsize().y);
}

// Adds the light at a place from the eight probes around it in one grid to ara_light, times share. Gives the sum of their weights: 0 where none of them has seen anything yet.
// Sharing the work, a pixel takes two of them that lie across from each other: quarter says which
void ara_gather(float3 surface, half3 N, float share, uint3 base, uint quarter, out float total)
{
	total = 0;
	StructuredBuffer<DDGIProbe> probe_buffer = bindless_structured_ddgi_probes[descriptor_index(GetScene().ddgi.probe_buffer)];
	Texture2D<half4> depths = bindless_textures_half4[descriptor_index(GetScene().ddgi.depth_texture)];
	Texture2D<half4> probe_lights = bindless_textures_half4[descriptor_index(asint(GetScene().ddgi.padding))];
	const float2 facing = encode_oct(N) * 0.5 + 0.5;
	const float3 P = ara_aside(surface, N);
	const float3 alpha = saturate((P - ddgi_probe_position_rest(base)) * ddgi_cellsize_rcp());
	[unroll] for (uint asked = 0; asked < 8 / ARA_STEP; ++asked)
	{
		const uint i = asked == 0 ? quarter : ARA_STEP == 4 ? 7 - quarter : asked;
		const uint3 offset = uint3(i, i >> 1, i >> 2) & 1, coord = min(base + offset, ara_dimensions() - 1);
		const DDGIProbe probe = probe_buffer[ddgi_probe_index(coord)];
		if (ara_age(probe, coord) == 0)
			continue;
		const float3 way = P - ara_probe_position(probe, coord);
		const float far = max(0.0001, length(way));
		const half3 dir = way / far;
		// Probes behind the surface say little about its light
		float weight = sqr(dot(normalize(ara_probe_position(probe, coord) - surface), N) * 0.5 + 0.5) + 0.02;
		// Neither do those which something hides, see http://www.punkuser.net/vsm/vsm_paper.pdf, equation 5
		const float2 seen = depths.SampleLevel(sampler_linear_clamp, ddgi_probe_depth_uv(coord, dir), 0).xy;
		const float variance = 0.3 * abs(seen.x * seen.x - seen.y); // stricter than there, or the bright day above a roof shines along the edge under it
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
		total += weight;
		weight *= share;
		ara_light.all += radiance.C[0] * weight;
		ara_light.x += radiance.C[3] * weight;
		ara_light.y += radiance.C[1] * weight;
		ara_light.z += radiance.C[2] * weight;
		ara_light.given += probe_lights.SampleLevel(sampler_linear_clamp, ara_light_uv(coord, facing), 0).rgb * weight;
	}
}
// The same from all grids that have the place, from the finest to the coarsest, into ara_light and ara_beyond
void ara_gather_all(float3 P, half3 N)
{
	ara_light = (AraLight)0;
	float beyond = 1, sum = 0;
	for (uint shell = 0; shell < ARA_SHELLS; ++shell)
	{
		if (AraAll(beyond <= 0.004)) break;
		ara_shell = shell;
		const float share = beyond > 0.004 ? ara_inside(P) * beyond : 0;
		float total = 0;
		uint3 base = ddgi_base_probe_coord(ara_aside(P, N));
#ifdef ARA_TOGETHER
		// All four must mean the same eight probes: where one cell ends and the next begins there were lines along the walls
		const uint3 bx = QuadReadAcrossX(base), by = QuadReadAcrossY(base), bd = QuadReadAcrossDiagonal(base), corners = uint3(QuadReadAcrossX(ara_corner), QuadReadAcrossY(ara_corner), QuadReadAcrossDiagonal(ara_corner));
		base = min(base, min(ara_near.x ? bx : base, min(ara_near.y ? by : base, ara_near.z ? bd : base)));
#endif
		[branch] if (share > 0)
		{
			ara_gather(P, N, share, base, AraFirst(), total);
#ifdef ARA_TOGETHER
			// What a neighbour that shows something else cannot do for this one, at the edge of a wall, it does itself
			[loop] for (uint other = 0; other < 3; ++other)
				[branch] if (!ara_near[other]) { float more; ara_gather(P, N, share, base, corners[other], more); total += more; }
#endif
		}
		sum += total * share;
#ifdef ARA_TOGETHER
		total = AraSum(total, ara_near).x;
#endif
		if (total > 0)
			beyond -= share;
	}
#ifdef ARA_TOGETHER
	const float4 a = AraSum(float4(ara_light.all, sum), ara_near);
	ara_light.all = a.rgb; sum = a.a;
	ara_light.given = AraSum(float4(ara_light.given, 0), ara_near).rgb;
	ara_light.x = AraSum(float4(ara_light.x, 0), ara_near).rgb; ara_light.y = AraSum(float4(ara_light.y, 0), ara_near).rgb; ara_light.z = AraSum(float4(ara_light.z, 0), ara_near).rgb;
#endif
	const float part = sum > 0 ? (1 - beyond) / sum : 0;
	ara_light.all *= part; ara_light.x *= part; ara_light.y *= part; ara_light.z *= part; ara_light.given *= part;
	ara_shell = 0;
	ara_beyond = beyond;
}

// What arrives at a surface with this normal, divided by PI: SH::CalculateIrradiance in full precision. Bright probes would overflow to infinity, and that would spread
inline float3 ara_irradiance(float3 N)
{
	// Read plainly, the four numbers give less than nothing on the side away from a strong light: a black hole in the ceiling over a lamp. So the curve gets
	// narrower the more the light comes from one side, and what is left over comes from everywhere (Geomerics, Reconstructing Diffuse Lighting from Spherical Harmonic Data)
	const float3 all = max(0.000001, 0.28209479 * ara_light.all), x = 0.32573501 * ara_light.x, y = 0.32573501 * ara_light.y, z = 0.32573501 * ara_light.z;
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
		// One light that stands for most of it, see SH::ApproximateDirectionalLight
		const float3 way = float3(dot(ara_light.x, 1), dot(ara_light.y, 1), dot(ara_light.z, 1)), main = way / max(0.000001, length(way));
		out_dominant_lightcolor = (half3)min(0.42671 * (main.x * ara_light.x + main.y * ara_light.y + main.z * ara_light.z), 40000.0);
		out_dominant_lightdir = normalize(half3(main) + N * 0.8); // light can't come from behind the surface
	}
	return (half3)min(ara_light.given, MEDIUMP_FLT_MAX);
}

// The light that comes along a ray from beyond its end, where it has met nothing. P: the end of the ray. ara_beyond tells how much of it is missing
half3 ara_far_light(float3 P, half3 way)
{
	ara_seen = -way;
	ara_gather_all(P, way);
	ara_seen = 0;
	const float3 light = max(0, 0.28209479 * ara_light.all + 0.48860251 * (ara_light.x * way.x + ara_light.y * way.y + ara_light.z * way.z));
	return (half3)min(light, MEDIUMP_FLT_MAX);
}
