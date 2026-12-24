#pragma once
// Shared state of the native half. Everything here runs on the thread that called ara_init,
// except mesh creation, texture creation and physics queries, which any thread may use.
#include "WickedEngine.h"
#include "api.h"
#include <atomic>
#include <memory>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>
// Names that the headers of Windows take for themselves
#undef near
#undef far
#undef small

struct SDL_Window;
namespace video {struct Pipe;}
namespace wi::scene {extern bool ara_rays_finest;} // see ara_truth

namespace ara {
using wi::ecs::Entity;
namespace gpu=wi::graphics;

inline XMFLOAT3 xm(vec3 v) {return {v.x,v.y,v.z};}
inline XMFLOAT4 xm(vec4 v) {return {v.x,v.y,v.z,v.w};}
inline XMFLOAT4 xm(quat v) {return {v.x,v.y,v.z,v.w};}
inline XMFLOAT2 xm(vec2 v) {return {v.x,v.y};}
inline XMFLOAT4X4 xm(const mat4& m) {XMFLOAT4X4 r;std::memcpy(&r,&m,sizeof r);return r;}
inline vec3 lv(const XMFLOAT3& v) {return {v.x,v.y,v.z};}
inline XMFLOAT3 rgb(vec4 v) {return {v.x,v.y,v.z};}

extern std::string error_text;
void fail(const std::string& text);
extern uint64_t plain_look; // material of everything that was not given one
void make_plain_look();
inline uint64_t look_or_plain(uint64_t material) {return material?material:plain_look;}
void log_line(const std::string& text,wi::backlog::LogLevel level=wi::backlog::LogLevel::Default);

// ---- resources.cpp
struct Texture {
    wi::Resource resource;
    int width=0,height=0;
    bool srgb=false,mips=false,used=false;
};
const Texture* texture(uint32_t id);
void clear_canvases(gpu::CommandList cmd); // new ones hold whatever was in that memory
void finish_canvas(const Texture& t,gpu::CommandList cmd); // the smaller sizes of a drawn image
int texture_descriptor(uint32_t id,bool srgb);  // -1 when missing
uint32_t adopt_texture(wi::Resource resource,bool srgb);
// Shrink an encoded image to a square. fit keeps its proportions.
bool small_image(const uint8_t* file,size_t size,int side,bool fit,uint8_t* rgba,int* width,int* height);
void upload_textures(gpu::CommandList cmd);

// The parameters a surface function reads. One block per material, plus shared values at the start.
constexpr int max_materials=16384;
struct SurfaceBlock {vec4 params[8]; int extra[8]; float weathering; float packed; float pad[2]; int scan[16]; float scan_scale[8];};
struct SurfaceGlobals {
    vec4 user[32];
    float time,wetness,puddles,snow;
    float ripples,rain,dt,sea_level;
    vec3 eye; float pixel;   // metres per pixel at a distance of one metre
    vec4 wind;
    float dry_count=0,spare[3];
    vec4 water[2]{};        // the nearest still water: height, how much it moves, sine and cosine of its turn; middle x and z, half its size
    vec4 room{};            // see araRoom.hlsli
    vec4 dry[48];           // see araDry.hlsli
};
extern SurfaceGlobals globals;
void init_materials();
int surface_blocks();       // the buffer with the globals and every material, for shaders
void upload_materials(gpu::CommandList cmd);
void upload_globals(gpu::CommandList cmd);
void copy_material(Entity from,wi::scene::MaterialComponent& to);
void keep_again(int surface); // its Keep function changed

void flush_meshes();        // publish meshes finished on other threads
Entity turned_round(Entity mesh); // for negative sizes
void forget_twin(Entity mesh);
void sweep_meshes(const std::unordered_map<uint64_t,uint64_t>& inverted); // see ara_mesh_unused
void set_mesh(uint64_t object,uint64_t mesh);
void face(uint64_t object,const XMFLOAT4X4& world); // call when an object moved: its size may have become negative
void queue_mesh(Entity entity,wi::scene::MeshComponent&& mesh,bool replace);
void build_lods(wi::scene::MeshComponent& mesh,bool keep_border=false);
std::vector<uint32_t> coarse_first(wi::scene::MeshComponent& mesh);
// See resources.cpp: what takes long to work out for a mesh is kept on disk.
uint64_t mix(uint64_t h,const void* data,size_t size);
uint64_t levels_key(const wi::scene::MeshComponent& mesh,bool keep_border);
bool worth_keeping(size_t indices);
bool take_kept(uint64_t key,std::vector<uint32_t>& block);
void add_kept(uint64_t key,std::vector<uint32_t> block);

// ---- view.cpp
extern wi::scene::Scene* scene;
extern wi::scene::CameraComponent camera;
extern int out_width,out_height;
extern gpu::Rect frame;    // where the 3D picture sits in the output
extern float frame_dt;
bool ray_tracing();

// ---- room.cpp
struct Room {
    gpu::Texture cube[2]; XMFLOAT3 at[2]{}; // light and distance from two places, the finished one and the next
    int shown=0; uint32_t part=0;
    bool full=false,again=true;             // there is a finished one; the next is taken at once instead of in parts
    void trace(const wi::scene::Scene& around,const XMFLOAT3& eye,gpu::CommandList cmd);
    void tell() const;
};
bool room_pending();
void trace_room(const wi::RenderPath3D& path,gpu::CommandList cmd); // called by the renderer
bool mirrors_fast(const wi::RenderPath3D& path); // too

// ---- ui.cpp
void init_ui();
void draw_ui(gpu::CommandList cmd,const gpu::Texture* blurred,const gpu::Texture* mask);
void clear_ui();
void draw_canvases(gpu::CommandList cmd);

// ---- flat.cpp
bool flat_on();             // draw sprites instead of the 3D scene
void draw_flat(gpu::CommandList cmd);
void finish_flat(gpu::CommandList cmd);
void flat_line(vec3 a,vec3 b,vec4 color);
bool cook_flat();
const gpu::Texture& flat_picture(); // before the lens effects

// ---- model.cpp
void release_instance(Entity entity);
void update_instances();    // write animated poses before the scene update
void shutdown_models();

// ---- physics.cpp and audio.cpp
void init_physics();
void shutdown_physics();
int active_bodies();
void init_audio(bool device);
void shutdown_audio();
int active_voices();
uint32_t play_pipe(const AraVoice* set,const std::shared_ptr<video::Pipe>& pipe);
double heard_from(uint32_t voice,video::Pipe& pipe);

// ---- video.cpp
void draw_videos(gpu::CommandList cmd);
}
