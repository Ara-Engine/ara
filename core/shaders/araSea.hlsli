#ifndef ARA_SEA_HLSLI
#define ARA_SEA_HLSLI
// What the engine adds to the renderer's description of the sea, see true_sea in renderer.py. Numbers of OceanCB that nothing else reads carry it.
#include "ShaderInterop_Ocean.h"

// Waves in one patch at the peak of the spectrum. Longer waves than that hardly exist. 0: a sea steeper than its longest wave allows.
inline float AraSeaPeak() { return xOcean_padding1; }
// How steep the water is, as the usual slope.
inline float AraSeaSteepness() { return asfloat(xOcean_padding2); }
// From trough to crest in metres.
inline float AraSeaHeight() { return xOceanMapHalfTexel; }
#endif
