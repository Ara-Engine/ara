#pragma once
// Liquids are in fluid.cpp, smoke and fire in gas.cpp
#include "WickedEngine.h"
#include "api.h"

namespace ara {
struct Wet {                    // what one view needs to draw them
    wi::graphics::Texture front,smooth[2],thick,wet,smoke,behind,drift;
};
Wet& wet_of(const wi::RenderPath3D& path);
bool cook_fluids();            // for a shipped game, gases too
bool fluids_pending();
void clear_fluids();
void step_fluids(wi::graphics::CommandList cmd,bool measured=true);
void draw_fluids(const wi::RenderPath3D& path,const wi::graphics::Texture& light,const wi::graphics::Texture& depth,const wi::graphics::Texture& velocity,wi::graphics::CommandList cmd); // called by the renderer
bool cook_gases();
bool gases_pending();
bool gases_due();
void clear_gases();
void step_gases(wi::graphics::CommandList cmd,bool measured=true);
void draw_gases(const wi::RenderPath3D& path,const wi::graphics::Texture& light,const wi::graphics::Texture& depth,const wi::graphics::Texture& velocity,wi::graphics::CommandList cmd); // called by the renderer

bool plume_box(uint64_t emitter,wi::primitive::AABB& box); // in view.cpp
int smoke_shadows();            // for the frame: where the list is that araSmokeShadow.hlsli reads, and 0 without one

// The frame debugger, in frame.cpp
void take_apart_now();
void taken_apart();

// For both
constexpr int most_solids=64;
void into_cells(AraBlocker& solid,vec3 origin,float cell);
wi::graphics::GPUBuffer buffer(const char* name,uint64_t count,uint32_t stride,bool raw=false,wi::graphics::ResourceMiscFlag more=wi::graphics::ResourceMiscFlag::NONE,wi::graphics::Usage usage=wi::graphics::Usage::DEFAULT);
wi::graphics::Texture grid(const char* name,int nx,int ny,int nz,wi::graphics::Format format,const void* data=nullptr); // empty and to be written to, or with this in it for good
struct ScreenPart {XMUINT2 from,groups;}; // groups of 8x8 pixels
ScreenPart part_of(const wi::RenderPath3D& path,XMFLOAT3 lo,XMFLOAT3 hi,uint32_t wide,uint32_t high,int more); // where a box is on a screen of that size, and this many pixels around it
}
