#ifndef ARA_LIQUID_HLSLI
#define ARA_LIQUID_HLSLI
// Liquids: drops that move with a grid (FLIP), see fluid.cpp. Everything here counts in cells of that grid and cells per second.
// A drop brings its speed to the faces of the cells around it. There the liquid is made incompressible, and the drops take the change back with them.
struct AraPool
{
	float3 origin; float cell;		// metres
	uint3 size; uint drops;			// places in the list of drops that are in use
	float3 gravity; float dt;
	uint3 blocks; uint solids;		// blocks are 4x4x4 cells
	float lively, thick, foam; uint flags;
	uint drains; float ahead, crust, spare;	// seconds since the last step; how well it cools to a skin
	float4 color;
	float3 loss; float glow;
};
struct AraSolid { float3 at; uint kind; float4 turn; float3 half_; float radius; float3 speed; float push; float3 spin; int spare; };
struct AraDrop { float3 at; float foam; /* or skin, for what cools */ float3 speed; float life; };	// life: how full it is around the drop, 0 to 1, and 2 more where none of it can be seen from outside. Below 0: no drop
static const float ARA_REST = 8;		// drops in a cell of still liquid
static const float ARA_FINE = 65536;	// sums are whole numbers, so they do not depend on the order
static const float ARA_WET = ARA_REST * 0.11;	// so full is a cell of the liquid at least. What is thinner flies

inline float3 AraTurn(float4 q, float3 v) { return v + 2 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
// How far a place is from something that moves, in cells
inline float AraAway(AraSolid s, float3 p)
{
	p = AraTurn(float4(-s.turn.xyz, s.turn.w), p - s.at);
	if (s.kind == 0) return length(p) - s.radius;
	if (s.kind == 2) { p.y -= clamp(p.y, -s.half_.y, s.half_.y); return length(p) - s.radius; }
	const float3 q = abs(p) - s.half_;
	return length(max(q, 0)) + min(max(q.x, max(q.y, q.z)), 0) - s.radius;
}
// Whether a box so thin that the distances may not show it stands between a place and the one a cell further down an axis. It counts as the sheet in its middle
inline bool AraBetween(AraSolid s, float3 p, float3 axis)
{
	const float3 far = s.half_ + s.radius;
	const uint t = far.x <= min(far.y, far.z) ? 0 : far.y <= far.z ? 1 : 2;
	if (s.kind != 1 || far[t] > 0.75) return false;
	const float4 back = float4(-s.turn.xyz, s.turn.w);
	const float3 from = AraTurn(back, p - s.at), way = AraTurn(back, -axis);
	if ((from[t] >= 0) == (from[t] + way[t] >= 0)) return false;
	float3 through = abs(from - way * (from[t] / way[t]));
	through[t] = 0;
	return all(through <= far + 0.05);
}
// How open the face between two cells is, from how far their middles are from what is solid. Closed where it passes between them
inline float3 AraWays(float3 own, float3 low) { return saturate((own + low - abs(own - low)) * 0.5 + 0.5); }
#endif
