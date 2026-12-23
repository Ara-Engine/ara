#pragma once
// What the graphics device tells while one picture is taken apart, for the frame debugger. See frame.cpp. The calls are put in by "watched" in renderer.py.
#include "wiGraphicsDevice.h"

namespace ara {
extern bool watching;                                       // nothing of this is called otherwise, except for the names
enum class Work {Draw,Dispatch,Mesh,Rays};
void watch_name(const void* thing,const char* name);        // of textures and shaders
void watch_begin(const char* name,wi::graphics::CommandList cmd);
void watch_end(wi::graphics::CommandList cmd);
void watch_shader(const void* shader,wi::graphics::CommandList cmd);
void watch_work(Work kind,uint64_t corners,bool indirect,wi::graphics::CommandList cmd);
void watch_uav(const wi::graphics::GPUResource* resource,uint32_t slot,int part,wi::graphics::CommandList cmd);
void watch_barriers(const wi::graphics::GPUBarrier* all,uint32_t count,wi::graphics::CommandList cmd);
void watch_pass(const wi::graphics::RenderPassImage* images,uint32_t count,bool whole,wi::graphics::CommandList cmd);
void watch_query(bool begins,wi::graphics::CommandList cmd); // of the renderer itself: a pass cannot be interrupted meanwhile
void watch_pass_ends(wi::graphics::CommandList cmd);        // before it does
void watch_pass_ended(wi::graphics::CommandList cmd);

// What only the device can do, in wiGraphicsDevice_Vulkan.cpp
constexpr uint32_t most_stamps=8192,most_counts=2048;
bool raw_prepare();
uint32_t raw_list(wi::graphics::CommandList cmd,bool* compute); // which of the picture's lists it is
void raw_stamp(wi::graphics::CommandList cmd,uint32_t index);
void raw_count(wi::graphics::CommandList cmd,uint32_t index,bool begin); // triangles and pixels
void raw_pause(wi::graphics::CommandList cmd);              // the render pass
void raw_resume(wi::graphics::CommandList cmd);
void raw_results(uint32_t stamps,uint64_t* times,uint32_t counts,uint64_t* triangles_and_pixels);
}
