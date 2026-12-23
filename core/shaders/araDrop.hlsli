#include "araLiquid.hlsli"
// The drops of a liquid on the screen: first how far away the nearest are, then how much there is one behind the other
struct AraDropPush { uint wide; float2 pixel; };
PUSHCONSTANT(push, AraDropPush);
struct AraSeenDrop
{
	float4 at : SV_Position; float3 world : WORLD;
	nointerpolation float3 middle : MIDDLE; nointerpolation float radius : RADIUS; nointerpolation float foam : FOAM; nointerpolation float mass : MASS; nointerpolation float4 along : ALONG;	// the way it flies, and how much longer than wide it is
};
