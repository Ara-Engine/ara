// The tree of triangles for cards that cannot trace rays, with four boxes in each knot instead of two: a ray needs half as many steps, and of memory a third.
// Built after bvh_propagateaabbCS, from its tree of pairs. Of a pair the larger box is opened, twice. AraKnot, in raytracingHF.hlsli, is how it is read.
#include "globals.hlsli"
#include "raytracingHF.hlsli"

StructuredBuffer<uint> primitiveCounter : register(t0);
ByteAddressBuffer pairs : register(t1);
RWByteAddressBuffer knots : register(u0);
struct Place { uint base; }; // where this tree begins among the knots
PUSHCONSTANT(push, Place);

[numthreads(BVH_BUILDER_GROUPSIZE, 1, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const uint count = primitiveCounter[0], leaves = count - 1;
	if (count == 0 || DTid.x >= max(1, leaves)) return;
	uint child[4]; BVHNode box[4]; uint many = 1;
	child[0] = DTid.x; box[0] = pairs.Load<BVHNode>(DTid.x * sizeof(BVHNode));
	const float3 low = box[0].min, high = box[0].max;
	for (uint turn = 0; turn < 3; ++turn)
	{
		int open = -1; float most = -1;
		for (uint i = 0; i < many; ++i)
		{
			const float3 size = box[i].max - box[i].min; const float area = size.x * size.y + size.y * size.z + size.z * size.x;
			if (child[i] < leaves && area > most) { most = area; open = i; }
		}
		if (open < 0) break;
		const uint left = box[open].LeftChildIndex, right = box[open].RightChildIndex;
		child[open] = left; box[open] = pairs.Load<BVHNode>(left * sizeof(BVHNode));
		child[many] = right; box[many++] = pairs.Load<BVHNode>(right * sizeof(BVHNode));
	}
	// The boxes in steps of a 255th of their common one, rounded outwards. The steps are powers of two, so that no rounding comes in when they are read
	AraKnot knot; knot.origin = low; knot.steps = 0; knot.low = 0; knot.high = 0; knot.spare = 0;
	const int3 power = clamp(int3(ceil(log2(max(high - low, 0.000001) * (1.001 / 255)))) + 127, 1, 254);
	knot.steps = power.x | power.y << 8 | power.z << 16;
	const float3 per = rcp(asfloat(power << 23));
	for (uint k = 0; k < 4; ++k)
	{
		knot.child[k] = ARA_NONE;
		if (k >= many) continue;
		knot.child[k] = child[k] < leaves ? push.base + child[k] : box[k].LeftChildIndex | ARA_LEAF;
		const uint3 a = clamp(floor((box[k].min - low) * per - 0.01), 0, 255), b = clamp(ceil((box[k].max - low) * per + 0.01), 0, 255);
		knot.low |= a << (k * 8); knot.high |= b << (k * 8);
	}
	knots.Store<AraKnot>((push.base + DTid.x) * sizeof(AraKnot), knot);
}
