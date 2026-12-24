#include "globals.hlsli"
#include "araLiquid.hlsli"
// The steps of a liquid, one shader for each, in this order: SCATTER LIST TAKE FACES PRESS APPLY GATHER HEIGHTS. See araLiquid.hlsli
StructuredBuffer<AraPool> pools : register(t0);
#define pool pools[0]

inline uint Cell(int3 c) { return (c.z * pool.size.y + c.y) * pool.size.x + c.x; }
inline uint Block(int3 b) { return (b.z * pool.blocks.y + b.y) * pool.blocks.x + b.x; }
inline int3 BlockAt(uint i) { return int3(i % pool.blocks.x, i / pool.blocks.x % pool.blocks.y, i / (pool.blocks.x * pool.blocks.y)); }

#ifdef SCATTER
RWStructuredBuffer<AraDrop> drops : register(u0);
RWByteAddressBuffer sums : register(u1);
RWStructuredBuffer<uint> seen : register(u2);

inline void Add(int3 c, uint part, float v)
{
	if (any(c < 0) || any(c >= int3(pool.size))) return;
	sums.InterlockedAdd((Cell(c) * 7 + part) * 4, asuint(int(round(v * ARA_FINE))));
}
[numthreads(64, 1, 1)]
void main(uint id : SV_DispatchThreadID)
{
	if (id >= pool.drops) return;
	const AraDrop d = drops[id];
	if (d.life < 0) return;
	const uint block = Block(int3(d.at) / 4);
	if (seen[block] == 0) seen[block] = 1;
	for (uint part = 0; part < 4; ++part) // the three directions on the faces across them, and how full the cells are
	{
		float3 p = d.at - 0.5;
		if (part < 3) p[part] += 0.5;
		const int3 c = floor(p);
		const float3 f = p - c;
		for (uint i = 0; i < 8; ++i)
		{
			const int3 o = int3(i & 1, i >> 1 & 1, i >> 2);
			const float3 k = lerp(1 - f, f, float3(o));
			const float w = k.x * k.y * k.z;
			if (part < 3) { Add(c + o, part * 2, w * d.speed[part]); Add(c + o, part * 2 + 1, w); }
			else Add(c + o, 6, w);
		}
	}
}
#endif

#ifdef LIST
// The blocks with liquid and those beside them, and once more those that had some before, to be emptied
RWStructuredBuffer<uint> seen : register(u0);
RWStructuredBuffer<uint> kept : register(u1);
RWStructuredBuffer<uint> list : register(u2);
RWByteAddressBuffer counts : register(u3);

[numthreads(64, 1, 1)]
void main(uint id : SV_DispatchThreadID)
{
	if (id >= pool.blocks.x * pool.blocks.y * pool.blocks.z) return;
	const int3 b = BlockAt(id);
	uint near = 0;
	for (int z = -1; z <= 1; ++z) for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		const int3 o = b + int3(x, y, z);
		if (all(o >= 0) && all(o < int3(pool.blocks))) near |= seen[Block(o)];
	}
	if (near | kept[id])
	{
		uint at;
		counts.InterlockedAdd(0, 1, at);
		list[at] = id;
	}
	kept[id] = near;
}
#endif

#if defined(TAKE) || defined(FACES) || defined(PRESS) || defined(APPLY)
StructuredBuffer<uint> list : register(t1);
inline bool Inside(int3 c) { return all(c >= 0) && all(c < int3(pool.size)); }
#endif

#ifdef TAKE
// From sums to speeds, and what is solid. Leaves the sums empty for the next step
StructuredBuffer<AraSolid> solids : register(t2);
Texture3D<float2> still : register(t3);			// how far the world that does not move is, a quarter of it in a number from 0 to 1 around 0.5. And behind which faces something thin stands
RWByteAddressBuffer sums : register(u0);
RWTexture3D<float4> before : register(u1);		// speed as the drops bring it, how full the cell is
RWTexture3D<float4> wall : register(u2);		// speed of what is solid, and how far it is
RWTexture3D<float> pressure : register(u3);
[[vk::image_format("r8ui")]] RWTexture3D<uint> shut : register(u4);			// 1, 2 and 4: nothing gets through to the next cell down x, y and z

[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	const int3 c = BlockAt(list[group]) * 4 + int3(lane);
	if (any(c >= int3(pool.size))) return;
	const uint at = Cell(c) * 28;
	const int4 a = asint(sums.Load4(at));
	const int3 b = asint(sums.Load3(at + 16));
	sums.Store4(at, 0);
	sums.Store3(at + 16, 0);
	const float3 speed = float3(a.x, a.z, b.x), weight = float3(a.y, a.w, b.y);
	const float full = b.z / ARA_FINE;
	before[c] = float4(select(weight > ARA_FINE * 0.001, speed / max(weight, 1), 0), full);

	const float3 p = c + 0.5;
	float4 solid = float4(0, 0, 0, (still[c].x - 0.5) * 8);
	uint thin = uint(still[c].y * 255 + 0.5);
	if (!(pool.flags & 1)) { const float2 rim = min(p.xz, pool.size.xz - p.xz); solid.w = min(solid.w, min(rim.x, rim.y)); }
	solid.w = min(solid.w, p.y);
	for (uint i = 0; i < pool.solids; ++i)
	{
		const AraSolid s = solids[i];
		if (s.kind == 3) continue;
		const float far = AraAway(s, p);
		if (far < 1.5 && far < solid.w + 0.5) solid.xyz = s.speed + cross(s.spin, p - s.at);
		solid.w = min(solid.w, far);
		if (abs(far) < 1) for (uint a = 0; a < 3; ++a) if (AraBetween(s, p, float3(a == 0, a == 1, a == 2))) thin |= 1u << a;
	}
	wall[c] = solid;
	shut[c] = thin;
	if (full < ARA_WET || solid.w < 0) pressure[c] = 0;
}
#endif

#ifdef FACES
// How open the lower faces of each cell are, whether it is liquid, and how much more would flow out of it than in
Texture3D<float4> before : register(t2);
Texture3D<float4> wall : register(t3);
Texture3D<uint> shut : register(t4);
RWTexture3D<unorm float4> open : register(u0);	// and in w, 0 for air and for liquid how far above the middle of the cell its surface would be
RWTexture3D<float> rest : register(u1);

inline float3 Ways(int3 c, float4 own) // how open the lower faces are
{
	const float3 low = float3(c.x > 0 ? wall[c - int3(1, 0, 0)].w : -1, c.y > 0 ? wall[c - int3(0, 1, 0)].w : -1, c.z > 0 ? wall[c - int3(0, 0, 1)].w : -1);
	const float3 k = AraWays(own.w, low) * select((uint3(1, 2, 4) & shut[c]) != 0, 0.0, 1.0);
	return select(or(k < 0.06, c == int3(pool.flags & 1 ? -1 : 0, 0, pool.flags & 1 ? -1 : 0)), 0, k);
}
inline float3 Flows(int3 c, float3 k, float4 own) // through them, with what moves in the way
{
	const float3 free = before[c].xyz + pool.gravity * pool.dt;
	const float3 pushed = float3(c.x > 0 ? wall[c - int3(1, 0, 0)].x : 0, c.y > 0 ? wall[c - int3(0, 1, 0)].y : 0, c.z > 0 ? wall[c - int3(0, 0, 1)].z : 0);
	return free * k + (pushed + own.xyz) * 0.5 * (1 - k);
}
[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	const int3 c = BlockAt(list[group]) * 4 + int3(lane);
	if (any(c >= int3(pool.size))) return;
	const float4 own = wall[c];
	const float full = before[c].w;
	const bool liquid = full >= ARA_WET && own.w > -0.5;
	const float3 k = Ways(c, own);
	if (!liquid) { open[c] = float4(k, 0); rest[c] = 0; return; }
	const float3 low = Flows(c, k, own);
	float3 high = 0;
	for (int i = 0; i < 3; ++i)
	{
		int3 o = c; o[i] += 1;
		if (o[i] >= int(pool.size[i])) { high[i] = pool.flags & 1 ? low[i] : 0; continue; }
		const float4 there = wall[o];
		high[i] = Flows(o, Ways(o, there), there)[i];
	}
	const float out_ = high.x - low.x + high.y - low.y + high.z - low.z;
	// Drops come too close in time, for a step is not exact. What is too full flows out within a few steps
	// and what is too empty in the middle of it closes again
	const float dense = full / (ARA_REST * clamp(0.5 + 0.75 * own.w, 0.5, 1)); // beside a wall a part of what is counted would be in it
	const float above = c.y + 1 < int(pool.size.y) ? before[c + int3(0, 1, 0)].w / ARA_REST : 0;
	const bool middle = own.w > 0.4 && dense > 0.6 && above > 0.7;
	open[c] = float4(k, clamp(dense - 0.5 + above, 0.2, 1));
	rest[c] = out_ - (min(max(0, dense - 1.015) * 0.08, 0.015) - (middle ? min(max(0, 0.98 - dense) * 0.1, 0.02) : 0)) / pool.dt;
}
#endif

#ifdef PRESS
// Half of the cells at a time, each from its six neighbours, a little further than they ask for
struct Half { uint odd; };
PUSHCONSTANT(push, Half);
Texture3D<float4> open : register(t2);
Texture3D<float> rest : register(t3);
RWTexture3D<float> pressure : register(u0);

[numthreads(2, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	int3 c = BlockAt(list[group]) * 4 + int3(lane.x * 2, lane.yz);
	c.x += (c.y + c.z + push.odd) & 1;
	if (any(c >= int3(pool.size))) return;
	const float4 low = open[c];
	if (low.w == 0) return;
	const int3 x = int3(1, 0, 0), y = int3(0, 1, 0), z = int3(0, 0, 1);
	const float2 up = open[c + y].yw;
	const float3 high = float3(open[c + x].x, up.x, open[c + z].z);
	const float all = dot(low.xyz + high, 1) + (up.y == 0 ? high.y * (1 / low.w - 1) : 0); // the surface may be nearer than the next cell: only so it gets quite level
	if (all < 0.01) return;
	const float sum = low.x * pressure[c - x] + low.y * pressure[c - y] + low.z * pressure[c - z] + high.x * pressure[c + x] + high.y * pressure[c + y] + high.z * pressure[c + z];
	pressure[c] = max(0, lerp(pressure[c], (sum - rest[c]) / all, 1.6)); // never pulls: liquid comes off a wall by itself
}
#endif

#ifdef APPLY
Texture3D<float4> before : register(t2);
Texture3D<float4> wall : register(t3);
Texture3D<float4> open : register(t4);
Texture3D<float> pressure : register(t5);
RWTexture3D<float4> flow : register(u0);

inline float Push(int3 c, int3 o, int i, float here) // how much the pressure slows what comes from o to c
{
	const float2 far = i == 1 ? float2(open[c].w, open[o].w) : 1;
	return here - pressure[o] / (far.x == 0 && far.y > 0 ? far.y : 1);
}
[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	const int3 c = BlockAt(list[group]) * 4 + int3(lane);
	if (any(c >= int3(pool.size))) return;
	const float4 old = before[c], own = wall[c];
	const float3 k = open[c].xyz;
	const float here = pressure[c];
	float3 speed = old.xyz + pool.gravity * pool.dt;
	for (int i = 0; i < 3; ++i)
	{
		int3 o = c; o[i] -= 1;
		if (o[i] < 0) { speed[i] = pool.flags & 1 && i != 1 ? speed[i] : 0; continue; }
		if (k[i] > 0) speed[i] -= Push(c, o, i, here);
		else if (own.w >= 0 || wall[o].w >= 0) speed[i] = (own[i] + wall[o][i]) * 0.5;
		else
		{
			// Inside of what is solid. The drops beside it read this too, so it goes along with the liquid there, else every wall would hold them like glue
			float2 sum = 0;
			for (int j = 0; j < 6; ++j)
			{
				int3 q = c;
				q[j % 3] += j < 3 ? 1 : -1;
				if (j % 3 == i || q[j % 3] < 0 || q[j % 3] >= int(pool.size[j % 3]) || open[q][i] == 0) continue;
				int3 r = q;
				r[i] -= 1;
				sum += float2(pool.gravity[i] * pool.dt - Push(q, r, i, pressure[q]), 1);
			}
			speed[i] = old[i] + sum.x / max(1, sum.y);
		}
	}
	flow[c] = float4(speed, old.w);
}
#endif

#ifdef GATHER
Texture3D<float4> before : register(t1);
Texture3D<float4> flow : register(t2);
Texture3D<float4> wall : register(t3);
StructuredBuffer<float4> drains : register(t4);
StructuredBuffer<AraSolid> solids : register(t5);
Texture3D<uint> shut : register(t6);
RWStructuredBuffer<AraDrop> drops : register(u0);

inline float3 Speed(Texture3D<float4> from, float3 p)
{
	const float3 k = 1.0 / pool.size;
	return float3(from.SampleLevel(sampler_linear_clamp, (p + float3(0.5, 0, 0)) * k, 0).x, from.SampleLevel(sampler_linear_clamp, (p + float3(0, 0.5, 0)) * k, 0).y, from.SampleLevel(sampler_linear_clamp, (p + float3(0, 0, 0.5)) * k, 0).z);
}
[numthreads(64, 1, 1)]
void main(uint id : SV_DispatchThreadID)
{
	if (id >= pool.drops) return;
	AraDrop d = drops[id];
	if (d.life < 0) return;
	const float3 unit = 1.0 / pool.size;
	const float full = flow.SampleLevel(sampler_linear_clamp, d.at * unit, 0).w / ARA_REST;
	const float3 now = Speed(flow, d.at), then = Speed(before, d.at);
	const float3 own = d.speed + now - then;
	const float3 torn = d.speed - then;	// how much it moved against those around it
	d.speed = lerp(now, own, pool.lively);
	for (uint b = 0; b < pool.solids; ++b) if (solids[b].kind == 3) // a blast
	{
		const float3 away = d.at - solids[b].at;
		const float far = length(away) / solids[b].radius;
		if (far < 1) d.speed += (away / max(0.1, length(away)) + float3(0, 0.35, 0)) * solids[b].push * sqr(1 - far);
	}
	d.speed *= min(1, 110 / max(1, length(d.speed)));
	const bool buried = d.life > 1;
	d.life = lerp(buried ? d.life - 2 : d.life, saturate(full), 0.3); // the size it is drawn with

	// Water that is torn holds air, which makes it white for a while
	const float fast = length(d.speed) * pool.cell;
	const float falls = saturate(1 - full * 2.4) * saturate((fast - 2) * 0.3) * 0.2; // and so does a thin stream in the air
	const float wild = falls + saturate((length(torn) * pool.cell - 1.2) * 0.35) * saturate((fast - 1.5) * 0.4) * saturate(2.2 - full * 1.6);
	if (pool.crust > 0) // or it cools, where it lies in the open
		d.foam = saturate(d.foam + pool.dt * (buried ? -0.25 : 0.12 * pool.crust - 0.25 * saturate(length(torn) * pool.cell - 0.2)));
	else d.foam = saturate(d.foam + wild * pool.foam * pool.dt * 9 - (0.25 + 1.2 * saturate(full - 0.6)) * d.foam * pool.dt * 1.3);

	// Where they stand too close they spread, without getting faster from it
	float3 rise = 0;
	[branch] if (full > 1)
	{
		for (uint a = 0; a < 3; ++a)
		{
			float3 o = 0;
			o[a] = 0.5;
			rise[a] = flow.SampleLevel(sampler_linear_clamp, (d.at + o) * unit, 0).w - flow.SampleLevel(sampler_linear_clamp, (d.at - o) * unit, 0).w;
		}
		d.at -= rise / max(0.01, length(rise)) * min((full - 1) * 0.6, 0.12) * saturate(length(rise) * 4 / ARA_REST);
	}

	const float3 travel = lerp(d.speed, now, saturate(full * 3)) * pool.dt;
	const uint parts = clamp(uint(ceil(length(travel) / 0.7)), 1, 4);
	for (uint i = 0; i < parts; ++i)
	{
		int3 was = floor(d.at);
		d.at += travel / parts;
		if (!(pool.flags & 1)) // the glass around it
		{
			const float2 in_ = clamp(d.at.xz, 0.16, pool.size.xz - 0.16);
			d.speed.xz = select(in_ == d.at.xz, d.speed.xz, 0);
			d.at.xz = in_;
		}
		if (d.at.y < 0.16) { d.at.y = 0.16; d.speed.y = max(0, d.speed.y); }
		const float3 at = d.at * unit;
		const float4 solid = wall.SampleLevel(sampler_linear_clamp, at, 0);
		if (solid.w < -3.5) { d.life = -1; break; } // lost inside something
		[branch] if (solid.w < 0.15)
		{
			const float3 e = float3(0.5, 0, 0);
			float3 n = float3(wall.SampleLevel(sampler_linear_clamp, at + e.xyz * unit, 0).w - wall.SampleLevel(sampler_linear_clamp, at - e.xyz * unit, 0).w,
				wall.SampleLevel(sampler_linear_clamp, at + e.yxz * unit, 0).w - wall.SampleLevel(sampler_linear_clamp, at - e.yxz * unit, 0).w,
				wall.SampleLevel(sampler_linear_clamp, at + e.yzx * unit, 0).w - wall.SampleLevel(sampler_linear_clamp, at - e.yzx * unit, 0).w);
			const bool thin = dot(n, n) < 0.1 && solid.w > -0.6;	// in the middle of something thin, where both ways are out. The faces of the cells keep it on its side
			n = thin ? 0 : dot(n, n) > 1e-6 ? normalize(n) : float3(0, 1, 0);
			d.at += n * min(0.15 - solid.w, 0.7);
			const float into = dot(d.speed - solid.xyz, n);
			if (into < 0) d.speed -= n * into;
			d.speed = lerp(d.speed, solid.xyz, min(0.5, 0.002 + 0.012 * pool.dt * length(d.speed - solid.xyz) + 0.3 * pool.thick)); // a rough bed slows what is fast, and what is thick sticks
		}
		// And nothing gets through what is thin
		for (uint x = 0; x < 3; ++x)
		{
			const int next = int(floor(d.at[x]));
			if (next == was[x]) continue;
			int3 face = was;
			face[x] = max(next, was[x]);
			if (shut[face] >> x & 1) { d.at[x] = next > was[x] ? face[x] - 0.02 : face[x] + 0.02; d.speed[x] = wall[was][x]; }
			else was[x] = next;
		}
	}
	if (any(d.at < 0.02) || any(d.at.xz > pool.size.xz - 0.02) || any(isnan(d.at)) || any(isnan(d.speed))) d.life = -1;
	if (pool.flags & 1 && any(min(d.at.xz, pool.size.xz - d.at.xz) < 0.6)) d.life = -1;
	if (d.at.y > pool.size.y - 0.5) { d.at.y = pool.size.y - 0.5; d.speed.y = min(0, d.speed.y); }
	for (uint k = 0; k < pool.drains; ++k) if (distance(d.at, drains[k].xyz) < drains[k].w) d.life = -1;
	if (d.life >= 0 && full > 0.7)
	{
		float least = 1;
		for (uint s = 0; s < 6; ++s)
		{
			float3 o = 0;
			o[s % 3] = s < 3 ? 1.6 : -1.6;
			const float3 at = (d.at + o) * unit;
			if (wall.SampleLevel(sampler_linear_clamp, at, 0).w > 0.3) least = min(least, flow.SampleLevel(sampler_linear_clamp, at, 0).w / ARA_REST);
		}
		if (least > 0.65) d.life += 2;
	}
	drops[id] = d;
}
#endif

#ifdef HEIGHTS
// For the game: how high the liquid stands over each place, and which way it runs there. Below zero where something floats or swims on it.
// Behind that, for every column, how full each of its cells is: 4 bits, 32 cells to an element
Texture3D<float4> flow : register(t1);
Texture3D<float4> wall : register(t2);
Texture3D<float2> still : register(t3);
RWStructuredBuffer<uint4> columns : register(u0);

[numthreads(8, 8, 1)]
void main(uint2 id : SV_DispatchThreadID)
{
	if (any(id >= pool.size.xz)) return;
	float4 result = 0; // the top, the bottom, and the speed to the sides near the top
	float above = 0;
	uint gap = 0;	// cells of air under it. Then there is another liquid deeper down, or none
	bool covered = false, stands = false, ended = false, over[2] = { false, false };
	uint4 full = 0;
	const uint place = id.y * pool.size.x + id.x;
	for (int y = int(pool.size.y) - 1; y >= 0; --y)
	{
		const float4 f = flow[int3(id.x, y, id.y)];
		full[(y >> 3) & 3] |= uint(saturate(f.w / ARA_REST) * 15 + 0.5) << ((y & 7) * 4);
		if ((y & 31) == 0) { columns[pool.size.x * pool.size.z + place * ((pool.size.y + 31) / 32) + y / 32] = full; full = 0; }
		if (ended) continue;
		if (f.w >= ARA_REST * 0.4)
		{
			if (result.x == 0) covered = over[0] || over[1];
			if (result.x == 0) result = float4(y + saturate(f.w / ARA_REST) * 0.9 + saturate(above / ARA_REST), y, f.xz);
			result.y = y;
			gap = 0;
		}
		above = f.w;
		over[1] = over[0];
		stands = stands || over[0];
		over[0] = wall[int3(id.x, y, id.y)].w < 0.3 && (still[int3(id.x, y, id.y)].x - 0.5) * 8 > 0.5;
		if (result.x > 0 && f.w < ARA_REST * 0.4 && !over[0] && ++gap > 2) ended = true;
	}
	if (covered) result.x = -result.x;
	else if (result.x == 0 && stands) result.x = -0.001;
	columns[place] = asuint(result);
}
#endif
