#ifndef ARA_GAS_HLSLI
#define ARA_GAS_HLSLI
// Smoke, fire and steam: a grid that a gas moves through, see gas.cpp. Everything here counts in cells of that grid and cells per second.
// Speeds stand on the lower faces of the cells. matter is smoke, heat (1 is a flame), what still burns, and nothing.
struct AraGas
{
	float3 origin; float cell;		// metres
	uint3 size; uint solids;
	float3 up; float dt;			// against gravity, and how strong it is
	uint3 blocks; uint vents;		// blocks are 4x4x4 cells
	float3 wind; float weight;		// what blows through an open box; how much smoke sinks
	float cool, fade, burn, soot;	// per second: heat and smoke that get lost, how fast it burns. And how much smoke that makes
	float curl, swell; uint flags; float bright;	// how much it whirls and how much burning swells it; 1 walls at the sides and above, 2 not drawn, 4 the wind is new
	float3 color; float thick;		// of the smoke. How much light a metre of it takes away
	float3 flame; float time;
	float3 lamp; float spare;		// of its own fire
};
struct AraVent { float3 at; float radius; float3 speed; float smoke; float heat, fuel, push; int spare; };	// push: blows everything away from it
static const uint ARA_CLEAR = 0x80000000;

// The colour of something this hot, a dark red at .3 and nearly white above 1.2
inline float3 AraFlame(float heat, float3 tint)
{
	const float t = saturate((heat - 0.25) / 1.25);
	return tint * float3(1, saturate(t * 1.15 - 0.12), saturate(t * 1.1 - 0.42)) * sqr(sqr(t)) * 5;
}
// Nobody should see where an open box ends
inline float AraRim(AraGas gas, float3 at)
{
	if (gas.flags & 1) return 1;
	const float3 side = saturate(min(at, gas.size - at) / 5);
	return side.x * side.z * saturate((gas.size.y - at.y) / (gas.size.y * 0.2)) * (at.y < 5 ? saturate(at.y) : 1);
}
#endif
