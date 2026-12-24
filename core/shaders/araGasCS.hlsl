#ifdef LIGHT
#define DISABLE_SOFT_SHADOWMAP
#include "volumetricLightHF.hlsli"
#include "volumetricCloudsHF.hlsli"
#include "ShaderInterop_DDGI.h"
#else
#include "globals.hlsli"
#endif
#include "araLiquid.hlsli"
#include "araGas.hlsli"
#include "araSmokeShadow.hlsli"
// The steps of a gas, one shader for each, in this order: LIST MOVE FACES PRESS APPLY WHIRL. LIGHT and SHADOW are for the picture. See araGas.hlsli
StructuredBuffer<AraGas> gases : register(t0);
#define gas gases[0]

inline uint Block(int3 b) { return (b.z * gas.blocks.y + b.y) * gas.blocks.x + b.x; }
inline int3 BlockAt(uint i) { return int3(i % gas.blocks.x, i / gas.blocks.x % gas.blocks.y, i / (gas.blocks.x * gas.blocks.y)); }

#ifdef LIST
// The blocks with gas and those beside them, where something streams in, and for two steps more those that had some, to be emptied
StructuredBuffer<AraVent> vents : register(t1);
RWStructuredBuffer<uint> seen : register(u0);
RWStructuredBuffer<uint> kept : register(u1);
RWStructuredBuffer<uint> list : register(u2);
RWByteAddressBuffer counts : register(u3);

[numthreads(64, 1, 1)]
void main(uint id : SV_DispatchThreadID)
{
	if (id >= gas.blocks.x * gas.blocks.y * gas.blocks.z) return;
	const int3 b = BlockAt(id);
	uint near = 0;
	for (int z = -1; z <= 1; ++z) for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		const int3 o = b + int3(x, y, z);
		if (all(o >= 0) && all(o < int3(gas.blocks))) near |= seen[Block(o)];
	}
	for (uint i = 0; i < gas.vents; ++i)
	{
		const float3 p = clamp(vents[i].at, b * 4.0 - 4, b * 4.0 + 8);
		if (distance(p, vents[i].at) < vents[i].radius) near = 1;
	}
	const uint left = near ? 3 : gas.flags & 4 ? 1 : max(1, kept[id]) - 1;
	if (left)
	{
		uint at;
		counts.InterlockedAdd(0, 1, at);
		list[at] = id | (near ? 0 : ARA_CLEAR);
	}
	kept[id] = left;
}
#endif

#if defined(MOVE) || defined(FACES) || defined(PRESS) || defined(APPLY) || defined(WHIRL)
StructuredBuffer<uint> list : register(t1);
#define CELL const uint named = list[group]; const bool clear = named & ARA_CLEAR; const int3 c = BlockAt(named & ~ARA_CLEAR) * 4 + int3(lane); if (any(c >= int3(gas.size))) return;
#endif

#ifdef MOVE
Texture3D<float4> speed : register(t2);
Texture3D<float4> matter : register(t3);
Texture3D<float4> whirl : register(t4);
Texture3D<float2> still : register(t5);
StructuredBuffer<AraSolid> solids : register(t6);
StructuredBuffer<AraVent> vents : register(t7);
RWTexture3D<float4> speed_out : register(u0);
RWTexture3D<float4> matter_out : register(u1);
RWTexture3D<float4> wall : register(u2);
RWStructuredBuffer<uint> seen : register(u3);

inline float3 Speed(float3 p)
{
	const float3 k = 1.0 / gas.size;
	return float3(speed.SampleLevel(sampler_linear_clamp, (p + float3(0.5, 0, 0)) * k, 0).x, speed.SampleLevel(sampler_linear_clamp, (p + float3(0, 0.5, 0)) * k, 0).y, speed.SampleLevel(sampler_linear_clamp, (p + float3(0, 0, 0.5)) * k, 0).z);
}
inline float3 Back(float3 p) { return p - Speed(p - Speed(p) * gas.dt * 0.5) * gas.dt; }
// Smooth but sharp, from eight samples between the cells. Never more than what is around it
float4 Matter(float3 p)
{
	const float3 q = p - 0.5, i = floor(q), f = q - i, k = 1.0 / gas.size;
	const float3 w0 = f * (-0.5 + f * (1 - 0.5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
	const float3 w12 = w1 + w2, a = (i + 0.5 + w2 / w12) * k, lo = (i - 0.5) * k, hi = (i + 2.5) * k;
	const float4 mid = matter.SampleLevel(sampler_linear_clamp, a, 0);
	float4 sum = mid * w12.x * w12.y * w12.z;
	sum += matter.SampleLevel(sampler_linear_clamp, float3(lo.x, a.yz), 0) * w0.x * w12.y * w12.z + matter.SampleLevel(sampler_linear_clamp, float3(hi.x, a.yz), 0) * w3.x * w12.y * w12.z;
	sum += matter.SampleLevel(sampler_linear_clamp, float3(a.x, lo.y, a.z), 0) * w12.x * w0.y * w12.z + matter.SampleLevel(sampler_linear_clamp, float3(a.x, hi.y, a.z), 0) * w12.x * w3.y * w12.z;
	sum += matter.SampleLevel(sampler_linear_clamp, float3(a.xy, lo.z), 0) * w12.x * w12.y * w0.z + matter.SampleLevel(sampler_linear_clamp, float3(a.xy, hi.z), 0) * w12.x * w12.y * w3.z;
	sum /= w12.x * w12.y * w12.z + (w0.x + w3.x) * w12.y * w12.z + w12.x * (w0.y + w3.y) * w12.z + w12.x * w12.y * (w0.z + w3.z);
	return clamp(sum, mid * 0.6, mid * 1.5 + 0.002);
}
// A field that turns every way without piling anything up, and never the same twice
inline float3 Stir(float3 p, float t)
{
	const float3 a = p + t * float3(0.9, 1.3, 1.1), b = p.yzx * 2.3 + t * float3(-1.9, 2.3, 1.7);
	return float3(sin(a.z) + cos(a.y), sin(a.x) + cos(a.z), sin(a.y) + cos(a.x)) * 0.5 + float3(sin(b.y) + cos(b.x), sin(b.z) + cos(b.y), sin(b.x) + cos(b.z)) * 0.35;
}
inline float2 Around(int3 c) { return matter[clamp(c, 0, int3(gas.size) - 1)].xy; }

[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	CELL
	const float3 p = c + 0.5;
	float4 solid = float4(0, 0, 0, (still[c].x - 0.5) * 8);
	if (gas.flags & 1) { const float3 rim = min(p, gas.size - p); solid.w = min(solid.w, min(rim.x, min(rim.y, rim.z))); }
	uint i;
	for (i = 0; i < gas.solids; ++i)
	{
		const AraSolid s = solids[i];
		if (s.kind == 3) continue;
		const float far = AraAway(s, p);
		if (far < 1.5 && far < solid.w + 0.5) solid.xyz = s.speed + cross(s.spin, p - s.at);
		solid.w = min(solid.w, far);
	}
	wall[c] = solid;
	if (clear) { speed_out[c] = 0; matter_out[c] = 0; return; }

	float4 m = max(0, Matter(Back(p)));
	float3 v = 0;
	for (i = 0; i < 3; ++i)
	{
		float3 f = p;
		f[i] -= 0.5;
		const float3 from = Back(f);
		float3 at = from;
		at[i] += 0.5;
		v[i] = speed.SampleLevel(sampler_linear_clamp, at / gas.size, 0)[i];
	}
	// Hot rises, smoke sinks if it is heavy. And small whirls keep turning that such a coarse grid would lose
	const float2 own = Around(c);
	for (i = 0; i < 3; ++i)
	{
		int3 o = c;
		o[i] -= 1;
		const float2 here = (own + Around(o)) * 0.5;
		v[i] += gas.up[i] * (min(here.y, 2) - gas.weight * here.x) * gas.dt;
	}
	const float3 spin = whirl[c].xyz;
	const float3 slope = float3(whirl[min(c + int3(1, 0, 0), int3(gas.size) - 1)].w - whirl[max(c - int3(1, 0, 0), 0)].w, whirl[min(c + int3(0, 1, 0), int3(gas.size) - 1)].w - whirl[max(c - int3(0, 1, 0), 0)].w, whirl[min(c + int3(0, 0, 1), int3(gas.size) - 1)].w - whirl[max(c - int3(0, 0, 1), 0)].w);
	v += cross(slope / (length(slope) + 0.001), spin) * gas.curl * gas.dt * saturate((own.x + own.y) * 4);
	v += Stir(p * 0.36, gas.time * 4) * (length(gas.up) * gas.curl * 0.12 * gas.dt * min(own.y + own.x * 0.15, 1.2));	// hot air never rises straight
	if (!(gas.flags & 1)) v = lerp(v, gas.wind, saturate(gas.dt * 0.35));	// still air slows it down, wind takes it along

	// Fire turns what burns into heat and smoke
	const float burnt = m.z * (1 - exp(-gas.burn * gas.dt * saturate(1.3 - m.z)));	// where there is nothing but fuel it lacks air, so flames are hollow
	m.z -= burnt;
	m.y = min(max(m.y, saturate(m.z * 4) * 0.5) + burnt * 2.5, 2);
	m.x += burnt * gas.soot;
	m.xz /= 1 + min(burnt * gas.swell, 25 * gas.dt);	// where it swells, it gets thinner
	m.y /= 1 + gas.dt * gas.cool * (0.1 + 1.25 * m.y * m.y);	// what is hot loses it by its glow, the rest keeps rising for a while
	m.x *= exp(-gas.fade * gas.dt);

	for (i = 0; i < gas.vents; ++i)
	{
		const AraVent s = vents[i];
		const float3 to = p - s.at;
		const float far = length(to);
		if (far > s.radius * 1.5 + 1) continue;
		const float3 stir = Stir(to / s.radius * 2.5 + i * 7, gas.time * 5);	// it never streams evenly
		const float inside = saturate(s.radius * (1 + stir.y * 0.3) + 0.5 - far);
		if (s.push > 0) { v += to / max(0.5, far) * s.push * sqr(saturate(1 - far / (s.radius + 1))); continue; }
		const float rough = saturate(1 + stir.x * 0.6);
		m.xyz = lerp(m.xyz, max(m.xyz, float3(s.smoke, s.heat, s.fuel) * rough), inside);
		v = lerp(v, s.speed + stir * (length(s.speed) * 0.7), inside * 0.5);
	}
	for (i = 0; i < gas.solids; ++i) if (solids[i].kind == 3) // a blast
	{
		const float3 to = p - solids[i].at;
		const float far = length(to) / solids[i].radius;
		if (far < 1) v += to / max(0.5, length(to)) * solids[i].push * sqr(1 - far);
	}
	if (solid.w < 0 || !(gas.flags & 1) && (any(c.xz == 0) || any(c == int3(gas.size) - 1))) m = 0;	// nothing comes back in from outside
	v *= min(1, 200 / max(1, length(v)));
	if (any(isnan(v)) || any(isnan(m))) { v = 0; m = 0; }
	if (m.x < 0.002) m.x = 0;
	if (m.y < 0.004) m.y = 0;
	if (m.z < 0.002) m.z = 0;
	speed_out[c] = float4(v, 0);
	matter_out[c] = float4(m.xyz, burnt / gas.dt);
	if (any(m.xyz > 0)) { const uint own_ = named & ~ARA_CLEAR; if (seen[own_] == 0) seen[own_] = 1; }
}
#endif

#ifdef FACES
// How open the lower faces of each cell are, whether gas can be in it, and how much more would flow out of it than in
Texture3D<float4> speed : register(t2);
Texture3D<float4> wall : register(t3);
Texture3D<float4> matter : register(t4);
StructuredBuffer<uint> kept : register(t5);
Texture3D<float2> still : register(t6);
RWTexture3D<unorm float4> open : register(u0);
RWTexture3D<float> rest : register(u1);

inline float3 Ways(int3 c, float4 own)
{
	const float edge = -1;
	const float3 low = float3(c.x > 0 ? wall[c - int3(1, 0, 0)].w : edge, c.y > 0 ? wall[c - int3(0, 1, 0)].w : edge, c.z > 0 ? wall[c - int3(0, 0, 1)].w : edge);
	const float3 k = AraWays(own.w, low) * select((uint3(1, 2, 4) & uint(still[c].y * 255 + 0.5)) != 0, 0.0, 1.0);
	return select(or(k < 0.06, c == 0), 0, k);
}
inline float3 Flows(int3 c, float3 k, float4 own)
{
	const float3 pushed = float3(c.x > 0 ? wall[c - int3(1, 0, 0)].x : 0, c.y > 0 ? wall[c - int3(0, 1, 0)].y : 0, c.z > 0 ? wall[c - int3(0, 0, 1)].z : 0);
	return speed[c].xyz * k + (pushed + own.xyz) * 0.5 * (1 - k);
}
[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	CELL
	const float4 own = wall[c];
	bool outside = !(gas.flags & 1) && (any(c == 0) || any(c == int3(gas.size) - 1));	// the outermost cells of an open box, where nothing holds it
	for (int a = 0; a < 3; ++a) if ((c[a] & 3) == 3 && c[a] + 1 < int(gas.size[a]))	// and the last before blocks where nothing happens, for the speeds between them belong to those
	{
		int3 b = c / 4;
		b[a] += 1;
		if (kept[Block(b)] < 3) outside = true;
	}
	const bool air = own.w > -0.5 && !clear && !outside;
	const float3 k = Ways(c, own);
	open[c] = float4(k, air);
	if (!air) { rest[c] = 0; return; }
	const float3 low = Flows(c, k, own);
	float3 high = 0;
	for (int i = 0; i < 3; ++i)
	{
		int3 o = c;
		o[i] += 1;
		if (o[i] >= int(gas.size[i])) continue;
		const float4 there = wall[o];
		high[i] = Flows(o, Ways(o, there), there)[i];
	}
	rest[c] = high.x - low.x + high.y - low.y + high.z - low.z - min(matter[c].w * gas.swell, 25);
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
	const uint named = list[group];
	int3 c = BlockAt(named & ~ARA_CLEAR) * 4 + int3(lane.x * 2, lane.yz);
	c.x += (c.y + c.z + push.odd) & 1;
	if (any(c >= int3(gas.size))) return;
	const float4 low = open[c];
	if (low.w == 0) { pressure[c] = 0; return; }
	const int3 x = int3(1, 0, 0), y = int3(0, 1, 0), z = int3(0, 0, 1);
	const bool3 last = c + 1 >= int3(gas.size);
	const float3 high = float3(last.x ? 0 : open[c + x].x, last.y ? 0 : open[c + y].y, last.z ? 0 : open[c + z].z);
	const float all = dot(low.xyz + high, 1);
	if (all < 0.01) return;
	const float3 below = float3(c.x > 0 ? pressure[c - x] : 0, c.y > 0 ? pressure[c - y] : 0, c.z > 0 ? pressure[c - z] : 0);
	const float3 above = float3(last.x ? 0 : pressure[c + x], last.y ? 0 : pressure[c + y], last.z ? 0 : pressure[c + z]);
	pressure[c] = lerp(pressure[c], (dot(low.xyz, below) + dot(high, above) - rest[c]) / all, 1.7);
}
#endif

#ifdef APPLY
Texture3D<float4> before : register(t2);
Texture3D<float4> wall : register(t3);
Texture3D<float4> open : register(t4);
Texture3D<float> pressure : register(t5);
RWTexture3D<float4> speed : register(u0);

[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	CELL
	if (clear) { speed[c] = float4(gas.flags & 1 ? 0 : gas.wind, 0); return; }
	const float4 own = wall[c];
	const float3 k = open[c].xyz;
	const float here = pressure[c];
	float3 v = before[c].xyz;
	for (int i = 0; i < 3; ++i)
	{
		int3 o = c;
		o[i] -= 1;
		const bool edge = o[i] < 0;
		if (edge) { if (gas.flags & 1) v[i] = 0; continue; }
		v[i] = k[i] > 0 ? v[i] - (here - pressure[o]) : (own[i] + wall[o][i]) * 0.5;
	}
	speed[c] = float4(v, 0);
}
#endif

#ifdef WHIRL
// How fast and around which way it turns in each cell
Texture3D<float4> speed : register(t2);
Texture3D<float4> matter : register(t3);
RWTexture3D<float4> whirl : register(u0);
RWByteAddressBuffer sums : register(u1);	// the light of the fire and its middle, for the lamp that goes with it
inline float3 At(int3 c) { return speed[clamp(c, 0, int3(gas.size) - 1)].xyz; }

[numthreads(4, 4, 4)]
void main(uint group : SV_GroupID, uint3 lane : SV_GroupThreadID)
{
	CELL
	if (clear) { whirl[c] = 0; return; }
	const float3 x = (At(c + int3(1, 0, 0)) - At(c - int3(1, 0, 0))) * 0.5, y = (At(c + int3(0, 1, 0)) - At(c - int3(0, 1, 0))) * 0.5, z = (At(c + int3(0, 0, 1)) - At(c - int3(0, 0, 1))) * 0.5;
	const float3 w = float3(y.z - z.y, z.x - x.z, x.y - y.x);
	whirl[c] = float4(w, length(w));

	if (any(c & 1)) return;
	const float light = dot(AraFlame(matter.SampleLevel(sampler_linear_clamp, (c + 1.0) / gas.size, 0).y, 1), 1);	// of eight cells
	if (light < 0.01) return;
	const uint much = uint(min(light, 20) * 64);
	sums.InterlockedAdd(0, much);
	sums.InterlockedAdd(4, uint(much * (c.x + 1) / 16));
	sums.InterlockedAdd(8, uint(much * (c.y + 1) / 16));
	sums.InterlockedAdd(12, uint(much * (c.z + 1) / 16));
}
#endif

#ifdef LIGHT
// The light that falls onto each place in the smoke, a cell for eight of the grid: sun and lamps through the smoke before them, the sky, and the fire itself
Texture3D<float4> matter : register(t1);
StructuredBuffer<uint> kept : register(t2);
RWTexture3D<float4> lit : register(u0);

inline float Smoke(float3 p) { return matter.SampleLevel(sampler_linear_clamp, p / gas.size, 0).x; }
// How much gets through from there, in cells.
inline float Through(float3 p, float3 way, float far)
{
	float sum = 0, t = 0, stride = 1.2;
	for (int i = 0; i < 7 && t < far; ++i)
	{
		const float3 q = p + way * (t + stride * 0.5);
		if (any(q < 0) || any(q > gas.size)) break;
		sum += Smoke(q) * stride;
		t += stride;
		stride *= 1.5;
	}
	const float deep = sum * gas.thick * gas.cell;
	return AraSmokeThrough(deep);
}
// What comes from everywhere on that side, once ara_gather_all was asked
inline float3 From(float3 way) { return GetAmbient(way) * ara_beyond + (ara_beyond < 1 ? min(ara_irradiance(way), 60000) : 0); }
[numthreads(4, 4, 4)]
void main(uint3 id : SV_DispatchThreadID)
{
	const float3 p = min(id * 2.0 + 1, gas.size - 0.5);
	if (any(id * 2 >= gas.size)) return;
	if (kept[Block(int3(id / 2))] < 3) { lit[id] = 0; return; }
	const float3 P = gas.origin + p * gas.cell;
	const float3 V = normalize(GetCamera().position - P);
	const float2 pixel = float2(id.x * 7 + id.z * 3, id.y * 5 + id.z);
	const half roof = saturate(AraOpen(P, 0) * 40);
	float3 sum = 0;
	const ShaderEntityIterator all = lights();
	if (!all.empty()) for (uint i = all.first_item(); i < all.first_item() + all.item_count(); ++i)
	{
		ShaderEntity light = load_entity(i);
		const uint type = light.GetType();
		float3 L, falls;
		float far = 1e5;
		[branch] if (type == ENTITY_TYPE_DIRECTIONALLIGHT)
		{
			L = light.GetDirection();
			falls = light.GetColor().rgb * roof;
			[branch] if (light.IsCastingShadow()) for (uint cascade = 0; cascade < light.GetShadowCascadeCount(); ++cascade)
			{
				const float3 at = mul(load_entitymatrix(light.GetMatrixIndex() + cascade), float4(P, 1)).xyz, uv = clipspace_to_uv(at);
				[branch] if (is_saturated(uv)) { falls *= shadow_2D(light, at.z, uv.xy, cascade, pixel); break; }
			}
			if (GetFrame().options & OPTION_BIT_VOLUMETRICCLOUDS_CAST_SHADOW) falls *= shadow_2D_volumetricclouds(P);
			if (GetFrame().options & OPTION_BIT_REALISTIC_SKY) falls *= GetAtmosphericLightTransmittance(GetWeather().atmosphere, P, L, texture_transmittancelut);
			falls *= 0.75 + 0.9 * pow(saturate(dot(-L, V)), 6);	// smoke before the sun has a bright edge
		}
		else
		{
			const float3 to = light.position - P;
			const float far2 = dot(to, to);
			const half range = light.GetRange();
			if (far2 > range * range || distance(light.position, gas.lamp) < 0.3 + 4 * gas.cell) continue;
			far = sqrt(far2);
			L = to / far;
			falls = light.GetColor().rgb * attenuation_pointlight(max(far2, 0.05), range, light.GetRange2Rcp());
			[branch] if (type == ENTITY_TYPE_SPOTLIGHT)
			{
				const half spot = dot(L, light.GetDirection());
				if (spot <= light.GetConeAngleCos()) continue;
				falls = light.GetColor().rgb * attenuation_spotlight(max(far2, 0.05), range, light.GetRange2Rcp(), spot, light.GetAngleScale(), light.GetAngleOffset());
				[branch] if (light.IsCastingShadow())
				{
					float4 at = mul(load_entitymatrix(light.GetMatrixIndex()), float4(P, 1));
					at.xyz /= at.w;
					const float2 uv = clipspace_to_uv(at.xy);
					[branch] if (is_saturated(uv)) falls *= shadow_2D(light, at.z, uv, 0, pixel);
				}
			}
			else [branch] if (type == ENTITY_TYPE_POINTLIGHT && light.IsCastingShadow()) falls *= shadow_cube(light, to, pixel);
			far /= gas.cell;
		}
		[branch] if (any(falls > 0.0005)) sum += falls / PI * Through(p, L, far);
	}
	const float3 up = normalize(gas.up + float3(0, 0.001, 0));
	const float sky = Through(p, up, 1e5), side = 0.5 * (Through(p, normalize(float3(0.8, 0.2, 0.55)), 1e5) + Through(p, normalize(float3(-0.75, 0.2, -0.6)), 1e5));
	ara_open = AraOpen(P, 0);
	ara_beyond = 1;
	[branch] if (GetScene().ddgi.probe_buffer >= 0) ara_gather_all(P, half3(up)); // in a house the walls light it, not the sky
	sum += From(up) * sky * 0.4 + (From(V) + From(-V)) * 0.22 * side + From(-up) * 0.16;

	// The glow of the flames around it
	float3 glow = 0;
	for (uint k = 0; k < 14; ++k)
	{
		const float3 way = k < 6 ? float3(k / 2 == 0, k / 2 == 1, k / 2 == 2) * (k & 1 ? 1 : -1) : float3(k & 1 ? 1 : -1, k & 2 ? 1 : -1, k & 4 ? 1 : -1) * 0.577;
		for (float r = 2; r < 20; r *= 2.1) glow += AraFlame(matter.SampleLevel(sampler_linear_clamp, (p + way * r) / gas.size, 0).y, gas.flame) * (r < 3 ? 1 : 1 / (1 + 0.02 * r * r));
	}
	sum += glow * gas.bright / 14 * 0.35;
	lit[id] = float4(sum, 1);
}
#endif

#ifdef SHADOW
// What is in the way of the sun, for araSmokeShadow.hlsli
struct Tile { float4 ball; float3 sun; uint number; };	// what it has to cover
PUSHCONSTANT(push, Tile);
Texture3D<float4> matter : register(t1);
StructuredBuffer<uint> kept : register(t2);
RWTexture2D<float4> shade : register(u0);

[numthreads(8, 8, 1)]
void main(uint2 id : SV_DispatchThreadID)
{
	float3 right, up;
	AraShadeAxes(push.sun, right, up);
	const float2 at = (id + 0.5) / ARA_SHADE_TILE * 2 - 1;
	const float3 o = (push.ball.xyz + (right * at.x + up * at.y) * push.ball.w - gas.origin) / gas.cell;	// in cells, and so on
	const float reach = push.ball.w / gas.cell;
	const float3 a = -o / push.sun, b = (gas.size - o) / push.sun, near = min(a, b), far = max(a, b);
	const float first = max(-reach, max(near.x, max(near.y, near.z))), last = min(reach, min(far.x, min(far.y, far.z)));
	const uint2 pixel = id + uint2(push.number % ARA_SHADE_ROW, push.number / ARA_SHADE_ROW) * ARA_SHADE_TILE;
	float sum = 0, middle = 0, square = 0;
	const float stride = max(1.5, (last - first) / 48);
	for (float t = first + stride * 0.5; t < last; t += stride)
	{
		const float3 p = o + push.sun * t;
		if (kept[Block(clamp(int3(p), 0, int3(gas.size) - 1) / 4)] < 3) continue;
		const float dense = matter.SampleLevel(sampler_linear_clamp, p / gas.size, 0).x * AraRim(gas, p) * stride;
		sum += dense;
		middle += dense * t;
		square += dense * t * t;
	}
	if (sum <= 0) { shade[pixel] = 0; return; }
	middle /= sum;
	shade[pixel] = float4(sum * gas.thick * gas.cell, middle * gas.cell, sqrt(max(0, square / sum - middle * middle)) * gas.cell * 1.7, 0);
}
#endif
