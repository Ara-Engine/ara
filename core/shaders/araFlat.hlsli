#ifndef ARA_FLAT_HLSLI
#define ARA_FLAT_HLSLI
#include "globals.hlsli"
// The 2D renderer, see core/native/flat.cpp. Everything reads its input through descriptors in the frame and the push constants.

struct AraSprite
{
	float4 uv;                  // left, top, right, bottom
	float2 at, right, up;       // middle and half sides, metres in the plane of the game
	float2 repeat;
	float2 size;                // of the image in pixels
	uint color, mix, outline;   // sRGB. mix: its opacity is how much of the picture turns into it
	int image, normal, glowmap;
	float glow, lit;
	uint flags;                 // low four bits: the kind of shape
	float extra;
};
static const uint KIND_IMAGE = 0, KIND_DISC = 1, KIND_MIST = 2, KIND_WATER = 3, KIND_FILL = 4;
static const uint FLAG_CRISP = 16, FLAG_ADD = 32, FLAG_SOLID = 64, FLAG_CASTS = 128, FLAG_EDGES = 256;

struct AraFlatLight
{
	float2 at, way;
	float4 color;               // w unused
	float range, size, height, angle;
	float edge;
	uint kind;                  // 0 point, 1 cone, 2 the same everywhere
	uint shadows;
	float pad;
};

struct AraFlatFrame
{
	float2 corner;              // place of the target's top left corner, metres
	float pixel, cell;          // metres per pixel of the target, and per cell of the light grid
	float2 grid_corner;
	float2 grid_size;           // cells
	float2 target_size;
	float art, time;            // metres per pixel of the art, 0 for smooth art
	float4 ambient;
	float skin, bounce, bands, relief;
	int light, light_x, light_y, field;
	int stuff, glow, mask, behind;
	int lights; uint lights_offset, lights_count; int direct;
};
struct AraFlatPush { int frame; uint frame_offset; int buffer; uint offset; int4 maps; int4 values; };
PUSHCONSTANT(push, AraFlatPush);

inline AraFlatFrame load_frame() { return bindless_buffers[descriptor_index(push.frame)].Load<AraFlatFrame>(push.frame_offset); }
inline AraSprite load_sprite(uint index) { return bindless_buffers[descriptor_index(push.buffer)].Load<AraSprite>(push.offset + index * 96); }
inline Texture2D map(int index) { return bindless_textures[descriptor_index(index)]; }

struct AraFlatVertex
{
	float4 pos : SV_Position;
	float2 local : LOCAL;       // 0..1 across the shape, from the top left
	float2 world : WORLD;
	nointerpolation uint index : INDEX;
};
#endif
