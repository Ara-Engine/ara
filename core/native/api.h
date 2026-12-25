#pragma once
// The whole boundary between C# and the engine. core/bind.py turns this file into core/Ara/Native.g.cs,
// so keep to plain structs and functions. Left-handed, Y up, +Z forward, metres, seconds, radians, linear colour.
#include <cstdint>

#if defined(_WIN32)
#define ARA extern "C" __declspec(dllexport)
#else
#define ARA extern "C" __attribute__((visibility("default")))
#endif

struct vec2 {float x,y;};
struct vec3 {float x,y,z;};
struct vec4 {float x,y,z,w;};
struct quat {float x,y,z,w;};
struct mat4 {float m[16];};

// ---- application
struct AraInit {
    const char* title;
    const char* shaders;    // folder with this game's shaders/ and spirv/, the engine folder when it has none of its own
    int width,height;       // window size, or image size without a window
    int window;             // 0 renders offscreen for shots, tests and films
    int fullscreen;
    int vsync;
    int audio;              // open the output device
    int validate;           // Vulkan validation layers
    const char* log;        // file for the renderer's own messages
    const char* pipelines;  // file for the shaders that the driver has finished, which all games share
    int tool;               // the size is for a screen at 100 percent, and the window does not get much smaller
};
struct AraPad {
    int connected;
    uint32_t buttons;       // SDL_GameControllerButton bits
    vec2 left,right;        // -1..1, up is positive
    vec2 triggers;          // 0..1, left then right
};
struct AraInput {
    uint8_t keys[512];      // SDL scancodes. 1 = down
    uint8_t taps[512];      // presses since the previous poll, so a fast tap is never lost
    vec2 mouse,mouse_delta,wheel;
    uint32_t mouse_buttons; // bit 0 left, 1 right, 2 middle, 3 and 4 side buttons
    uint32_t mouse_taps;
    AraPad pads[4];
    char text[256];         // UTF-8 typed since the previous poll
    char composing[128];    // UTF-8 that an input method is still working on, for Chinese, Japanese and Korean
    int width,height;       // drawable size in pixels
    int focused,closed;
};
struct AraStats {
    float cpu_ms,gpu_ms,update_ms,render_ms;
    int objects,lights,draws,bodies,voices;
    uint64_t vram,vram_budget;
};
ARA int ara_init(const AraInit* init);          // 0 on success, otherwise see ara_error
ARA const char* ara_error();
ARA float ara_density();                        // pixels of the screen per point: 1.5 where Windows shows everything at 150 percent
ARA void ara_shutdown();
ARA const AraInput* ara_poll();
ARA void ara_icon(const uint8_t* rgba,int side);
ARA void ara_render_ui();                                                  // the interface alone, over the whole window: loading screens
ARA void ara_tidy();                                                       // give memory that loading used back to the system
ARA void ara_settle();                                                     // forget earlier frames and gather light and exposure anew
ARA void ara_shroud(uint32_t map,vec2 middle,vec2 size,uint32_t color);    // fog of war: an image of the land from above whose alpha darkens what stands there. 0 ends it
ARA void ara_veil(int on);                                                 // while on, ara_render leaves the window as it is, and draws neither interface nor fog of war
ARA void ara_render(float dt);                                             // update the scene, draw, composite the UI, present
ARA void ara_keep_shaders();                                                // write what the driver has finished to that file, in the background
ARA int ara_loading(int on);                                               // nobody watches: each frame makes only a share of what the level needs, so that none keeps the card for long. Returns how much is left
ARA void ara_again();                                                       // the next picture is the last one once more, now that its shaders are there: it does not count, so that all after it are the same as if nobody had waited
ARA int ara_pending();                                                     // shaders still being prepared for something that was drawn
ARA void ara_surface(int id,const char* name,const char* file,int traits); // one surface function. Ids start at 1. traits: 1 has a Vertex function, 2 a Keep function, 4 reflects no light
ARA void ara_surface_reload(int id);
ARA int ara_compile(const char* source,const char* define_a,const char* define_b,int pixel,int model,const char* target); // one shader file on any thread, without a device. model is 50, 60 or 65. 1 when it worked
ARA int ara_cook();                                                        // compile every surface function for a shipped game. Returns how many failed
ARA int ara_capture(const char* path);          // write the last frame as PNG, JPG or TGA
ARA int ara_capture_buffer(const char* name,const char* path);
ARA int ara_image_save(const char* path,const uint8_t* rgba,int width,int height); // the same for pixels of your own
ARA int ara_flaws(int* x,int* y);  // undefined or endless pixels in the last picture before the lens effects, and where the first one is
ARA const uint8_t* ara_pixels(int* width,int* height); // RGBA of the last frame, valid until the next call
ARA void ara_window(int width,int height,int fullscreen,int vsync);
ARA void ara_viewport(int x,int y,int width,int height); // part of the output that shows the 3D view, all zero fills it
ARA void ara_title(const char* title);
ARA void ara_cursor(int captured,int visible);
ARA void ara_type_at(vec4 rect); // where typed text goes, in pixels, so that the list of an input method opens beside it
ARA void ara_cursor_shape(int shape);           // 0 arrow, 1 text, 2 hand, 3 sideways, 4 up and down, 5 move, 6 crosshair
ARA const char* ara_clipboard();
ARA void ara_clipboard_set(const char* text);
ARA const char* ara_dropped();                 // files dropped on the window since the previous call, one per line
ARA void ara_rumble(int pad,float low,float high,float seconds);
ARA void ara_stats(AraStats* out);
ARA const char* ara_profile();                  // per-pass CPU and GPU times as text lines
ARA const char* ara_adapter();
ARA int ara_adapter_shared();                              // 1 for graphics that are part of the processor
ARA void ara_wait_gpu();
ARA int ara_shader_errors();
ARA const char* ara_log_drain();                // engine messages since the previous call

// ---- 2D, see flat.cpp. While a flat view is set, ara_render draws these sprites in place of the 3D scene.
struct AraSprite {
    vec4 uv;                // left, top, right, bottom in 0..1
    vec2 position,right,up; // middle and half sides in metres
    vec2 repeat;            // how often the image fits into the shape
    vec2 size;              // filled in
    uint32_t color,mix,outline; // sRGB bytes. mix: its opacity is how much of the picture turns into it
    uint32_t image,normal,glowmap; // textures, 0 for none
    float glow,lit;         // its own light, and how much of the light around it counts
    uint32_t flags;         // 0 image, 1 soft disc, 2 mist, 3 water, 4 plain, and 16 crisp, 32 additive, 64 solid ground, 128 casts a shadow, 256 meets its neighbours, 512 far away: gives and takes no shadows
    float extra;            // disc: how pointed. Mist: how much light it catches. Water: height of the waves
};
struct AraFlatLight {
    vec2 position,way;
    vec4 color;             // times its strength
    float range,size,height,angle,edge;
    int kind;               // 0 point, 1 cone, 2 the same everywhere
    int shadows;
    float pad;
};
struct AraFlat {
    vec2 eye;               // middle of the picture in metres. Comes back as it was rounded to pixels
    float height;           // metres to see from top to bottom
    float art;              // metres per pixel of the art, 0 for smooth art
    int whole;              // every pixel of the art covers a whole number of screen pixels
    int retro;              // draw at the size of the art and enlarge that
    int light;              // 0 everything as it is, 1 lamps and shadows, 2 also light from what glows
    float time;
    vec4 ambient;           // w is how much solid ground keeps it out
    float skin,bounce,bands,relief;
    float bloom,exposure,contrast,saturation,brightness,vignette;
    vec2 corner,size;       // comes back: the top left corner and the size of what is seen, metres
    float pixel,margin;     // comes back: metres per screen pixel, and how far outside the view things still matter to light
};
ARA void ara_flat(AraFlat* view);  // null goes back to 3D
ARA void ara_sprites(const AraSprite* sprites,int count,const AraFlatLight* lights,int lamps); // drawn in this order until the next call
ARA const uint8_t* ara_image_read(const char* path,int* width,int* height); // RGBA of an image file, valid until the next call. Any one thread at a time

// ---- textures
ARA uint32_t ara_texture_load(const char* path,int srgb,int stream);
ARA uint32_t ara_texture_create(int width,int height,const uint8_t* rgba,int srgb,int mips,int nearest);
ARA uint32_t ara_texture_canvas(int width,int height,int hdr); // an image that is drawn into: hdr by ara_eye, otherwise by ara_canvas
ARA void ara_texture_update(uint32_t texture,const uint8_t* rgba);
ARA void ara_texture_size(uint32_t texture,int* width,int* height);
ARA void ara_texture_free(uint32_t texture);
// Scanned materials. Cook packs five images (only colour is needed) into one file; size is the width of the scan in metres. Needs no window.
// cutout: height is the opacity of leaves, which stay as dense far away as they are up close.
ARA int ara_scan_cook(const char* color,const char* height,const char* normal,const char* rough,const char* occlusion,float size,int cutout,const char* path);
ARA int ara_scan_load(const char* path,int skip,uint32_t* color,uint32_t* detail,float* size); // skip leaves out the largest levels

// ---- materials
struct AraMaterial {
    vec4 color;             // rgb multiplies the base map, w is opacity
    vec4 emissive;          // rgb, w is strength
    vec4 uv;                // scale.xy, offset.zw
    vec4 subsurface;        // rgb, w is amount
    vec4 sheen;             // rgb, w is roughness
    float roughness,metalness,reflectance,normal;
    float cutoff;           // alpha test threshold, 0 disables
    float transmission,refraction,parallax;
    float clearcoat,clearcoat_roughness,anisotropy,anisotropy_angle;
    float saturation,terrain_blend,mesh_blend,cloak;
    float weathering;       // how much rain, puddles and snow affect it
    int type;               // 0 pbr, 1 planar reflection, 2 parallax, 3 anisotropic, 4 water, 5 cartoon, 6 unlit, 7 cloth, 8 clearcoat, 9 cloth+clearcoat, 10 terrain blended, 11 interior
    int blend;              // 0 opaque, 1 alpha, 2 premultiplied, 3 additive, 4 alpha without z, 5 multiply
    int surface;            // custom surface function, 0 = none
    uint32_t flags;         // 1 double sided, 2 no shadow cast, 4 no shadow received, 8 vertex colours, 16 wind, 32 outline, 64 packed occlusion
    uint32_t maps[8];       // base, normal, surface (o r m), emissive, height, occlusion, clearcoat normal, transparency
    uint32_t extra[8];      // textures for the surface function
    vec4 params[8];         // values for the surface function
    uint32_t scans[16];     // pairs from ara_scan_load for the surface function
    float scan_scale[8];    // repeats per metre
};
ARA uint64_t ara_material_create();
ARA void ara_material_set(uint64_t material,const AraMaterial* value);
ARA void ara_material_get(uint64_t material,AraMaterial* out);

// ---- meshes
struct AraMeshPart {int first,count; uint64_t material;};
struct AraMeshData {
    int vertices,indices,parts,levels; // parts of all levels in order, the most detailed first
    uint32_t flags;         // 1 dynamic, 2 double sided shadow, 4 generate levels of detail, 16 keep exact positions, 32 keep the border at every level
    const vec3* position;
    const vec3* normal;     // optional, smooth normals are computed when null
    const vec4* tangent;    // optional
    const vec2* uv;
    const vec2* uv2;
    const uint32_t* color;  // RGBA8, optional
    const uint8_t* wind;    // sway weight per vertex, optional
    const uint32_t* index;
    const AraMeshPart* part;
};
struct AraBounds {vec3 min,max;};
ARA uint64_t ara_mesh_create(const AraMeshData* data);
ARA void ara_kept(const char* ready,const char* fresh); // files with detail levels made earlier: one that came with the game or "", and one to write to
ARA void ara_kept_save(); // the game has started: write what was new, and from here on keep only large meshes
ARA void ara_mesh_replace(uint64_t mesh,const AraMeshData* data);
ARA void ara_mesh_material(uint64_t mesh,int part,uint64_t material);
ARA uint64_t ara_mesh_variant(uint64_t mesh,const uint64_t* swaps,int count); // the same triangles in other materials: pairs of old and new, old 0 for every part
ARA void ara_mesh_dress(uint64_t mesh,uint64_t from,uint64_t to); // the same in place, for everything that shows this mesh
// A copy whose surface can move. It shares the triangles, texture coordinates and levels of detail of the original.
ARA uint64_t ara_mesh_own(uint64_t mesh);
ARA void ara_mesh_shape(uint64_t mesh,const vec3* position,const vec3* normal); // as many as ara_mesh_read gives
ARA void ara_mesh_bounds(uint64_t mesh,AraBounds* out);
// Counts with null pointers first, then copy. Level 0 only.
ARA void ara_mesh_read(uint64_t mesh,int* vertices,int* indices,vec3* position,vec3* normal,vec2* uv,uint32_t* index);
ARA void ara_mesh_parts(uint64_t mesh,int* count,AraMeshPart* out);
ARA void ara_mesh_impostor(uint64_t mesh,float distance);
// A forest to the horizon: a copy of the mesh that keeps its own list of places, each x y z, turn in radians, size. Only flat pictures are drawn there,
// from the impostor distance on. Whoever puts real ones near the camera uses the returned mesh, so the two take turns.
struct AraPlace {vec3 at;float turn;float size;};
ARA uint64_t ara_crowd(uint64_t mesh,float distance);
ARA void ara_crowd_places(uint64_t crowd,int count,const AraPlace* places);
ARA void ara_mesh_remove(uint64_t mesh);
ARA void ara_mesh_unused(uint64_t mesh); // from any thread: remove it once nothing in the scene shows it, or a copy of it in other materials
ARA void ara_mesh_tidy(); // now and then: removes those

// ---- scene. Every id is an entity. World matrices are owned by the caller.
struct AraObject {
    vec4 color;             // multiplies the material
    vec4 emissive;
    vec4 rim;               // rgb strength, w falloff
    float draw_distance;    // 0 = unlimited
    float lod_bias;
    float fade;             // 0 solid, 1 invisible, dithered
    uint32_t flags;         // 1 hidden, 2 no shadow, 4 foreground (weapons), 8 hidden from reflections, 32 only shadows, 64 part of the sky, bits 8 and 9 the seat that 4 and 32 are about
    uint32_t behind;        // rgba in which it shows where something hides it, 0 for not at all
};
ARA uint64_t ara_object_create(uint64_t mesh);
ARA void ara_object_set(uint64_t object,const AraObject* value);
ARA void ara_object_mesh(uint64_t object,uint64_t mesh);
ARA void ara_remove(uint64_t entity);
// Many copies of one mesh at once, for forests and rubble. They never move.
ARA void ara_scatter(uint64_t mesh,int count,const mat4* world,const AraObject* look,uint64_t* out);
ARA void ara_remove_many(int count,const uint64_t* entities);
ARA void ara_transforms(int count,const uint64_t* ids,const mat4* world);
ARA void ara_transform_get(uint64_t entity,mat4* world);

struct AraLight {
    int type;               // 0 sun, 1 point, 2 spot, 3 rectangle
    vec3 color;
    float intensity,range;
    float inner,outer;      // cone half angles in radians
    float radius,width,height;
    float volumetric;       // extra glow in fog
    uint32_t flags;         // 1 shadows, 2 volumetric, 4 visible source, 8 lights clouds, 16 lens flare
    uint32_t mask;          // projected texture for spots and rectangles
};
ARA uint64_t ara_light_create();
ARA void ara_light_set(uint64_t light,const AraLight* value);

struct AraDecal {
    vec4 color;
    float emissive,normal,slope,parallax;
    vec4 uv;
    uint32_t maps[4];       // base, normal, surface, height
    uint32_t flags;         // 1 = the base map only supplies alpha
};
ARA uint64_t ara_decal_create();
ARA void ara_decal_set(uint64_t decal,const AraDecal* value); // unit box, projects along local Z

struct AraEmitter {
    int max;
    float rate,life,life_random,size,random;
    float stretch_x,stretch_y,spin,motion_blur;
    float mass,drag,bounce,color_random;
    float fade_in,fade_out; // opacity peak as a fraction of life
    vec3 velocity,gravity;
    float normal_speed;     // speed along the emitting surface or outwards from the point
    int shader;             // 0 soft, 1 distortion, 2 simple, 3 lit, 4 distortion lit
    uint32_t flags;         // 1 collide with depth, 2 sort, 4 fluid, 8 volume, 16 blend sheet frames, 32 paused, 64 baked gas, 128 mirror half of them
    float turn;             // random angle at birth, 1 = any
    int columns,rows,frames;
    float frame_rate;
    uint64_t mesh;          // emit from this mesh, or 0
    uint64_t material;
};
ARA uint64_t ara_emitter_create(const AraEmitter* value);
ARA void ara_emitter_set(uint64_t emitter,const AraEmitter* value);
ARA void ara_emitter_burst(uint64_t emitter,int count,const mat4* world,vec4 color);

struct AraGrass {
    int strands,segments,billboards,seed;
    float length,width,stiffness,drag,gravity,random,uniformity,distance;
    uint64_t mesh,material;
    int atlas_columns,atlas_rows;
    uint32_t flags;         // 1 = bend towards the camera
};
ARA uint64_t ara_grass_create(const AraGrass* value,const float* lengths,int count);
ARA void ara_grass_set(uint64_t grass,const AraGrass* value,const float* lengths,int count);

ARA uint64_t ara_probe_create(vec3 position,vec3 extent,int resolution,int realtime);
ARA void ara_probe_refresh(uint64_t probe);
ARA uint64_t ara_force_create(int kind,float strength,float range); // 0 point, 1 plane
ARA uint64_t ara_collider_create(int shape,float radius,vec3 offset,vec3 tail); // 0 sphere, 1 capsule, 2 plane. For particles, grass and soft shadows

struct AraRibbonPoint {vec3 position; float width; vec4 color;};
// Drawn once in the coming frame. Points of one ribbon are consecutive.
ARA void ara_ribbon(const AraRibbonPoint* points,int count,uint32_t texture,int additive,float soften,vec4 uv);
ARA void ara_line(vec3 a,vec3 b,vec4 color,int depth);

// ---- camera, sky and picture
struct AraCamera {
    vec3 position; quat rotation;
    float fov;              // vertical, radians
    float near_plane,far_plane;
    float ortho;            // vertical size in metres, 0 = perspective
    float focus,aperture;   // depth of field, aperture 0 disables
    int cut;                // forget the previous frame after a teleport
};
ARA void ara_camera(const AraCamera* value);
// Several people at one window. Every one of them has a part of it: x, y, width and height as shares of the whole. Count 1 is one picture.
ARA void ara_seats(int count,const vec4* parts);
ARA void ara_seat(int index);   // whose view ara_camera, ara_project and ara_unproject mean from here on, 0 the first
// A second camera that draws into an image: mirrors, monitors, maps, portals.
struct AraEye {
    uint32_t canvas;        // from ara_texture_canvas with hdr, 0 pauses it
    vec3 position; quat rotation;
    float fov,near_plane,far_plane,ortho;
    vec4 window;            // left, right, bottom, top of the view at the near plane. All zero uses fov
    float every;            // seconds between pictures, 0 draws one in every frame
};
ARA uint64_t ara_eye_create();
ARA void ara_eye_set(uint64_t id,const AraEye* value);
ARA void ara_project(int count,const vec3* world,vec3* screen); // pixels, z = distance ahead (negative behind)
ARA void ara_unproject(vec2 pixel,vec3* origin,vec3* direction);

struct AraWeather {
    int sky;                // 0 colours, 1 physical atmosphere, 2 panorama
    uint32_t panorama; float panorama_angle;
    vec3 horizon,zenith,ambient;
    float exposure,stars;
    vec3 fog_color; float fog_tinted; // 0 takes the colour of the sky
    float fog_start,fog_density,fog_bottom,fog_top; int fog_height;
    float haze;             // multiplies the aerosol part of the atmosphere
    vec3 wind; float gust,gust_size;
    int clouds;             // 0 none, 1 volumetric
    float cloud_cover,cloud_type,cloud_height,cloud_thickness,cloud_density,cloud_speed,cloud_scale,cloud_ice;
    int cloud_shadows;
    float rain; vec4 rain_color;
    int ocean;
    float sea_level,wave_height,wave_length,wave_chop,wave_speed;
    vec4 water_color; vec3 water_extinction;
    float wetness,puddles,snow,ripples; // surface weathering, 0..1
    vec4 flash;             // lightning in the clouds: direction from the camera, strength
};
ARA void ara_weather(const AraWeather* value);
ARA void ara_globals(const vec4* values,int count); // Global(0..31) in surface functions
ARA void ara_dry(const vec4* boxes,int count);       // spaces without sea, four rows each, up to 12
ARA void ara_open_fill(const uint8_t* cells); // the next map, on any thread, one at a time
ARA void ara_open_sky(int on,int x,int y,int z); // on: show the map that was filled last
ARA void ara_shallows(const vec4* water);             // the nearest water, two rows, see AraShallows in araSurface.hlsli. Null for none
ARA int ara_ocean_height(int count,const vec3* at,vec3* surface);

struct AraPicture {
    float scale;            // internal resolution, 0.5..1
    int upscale;            // 0 none, 1 FSR, 2 FSR2 temporal
    int aa;                 // 0 off, 1 FXAA, 2 TAA
    int ao;                 // 0 off, 1 HBAO, 2 ray traced
    float ao_strength,ao_range;
    int reflections;        // 0 probes, 1 screen, 2 ray traced, 3 the same with the light of the last picture where that shows what a ray met
    int bounce;             // 0 sky and probes, 1 screen, 2 rays from each pixel, 3 surfels, 4 DDGI, 5 DDGI with half the work, 6 rays from each fourth pixel
    int shadows;            // 0 off, 1 maps, 2 ray traced
    int shadow_size,contact_shadows;
    int tonemap;            // 0 film, 1 ACES, 2 Uchimura, 3 none
    float exposure,brightness,contrast,saturation;
    int auto_exposure; float exposure_key,exposure_rate;
    float bloom;            // strength, 0 disables
    float motion_blur,sharpen,aberration,vignette,grain;
    int light_shafts,volumetric,lens_flare,dither;
    float shafts_strength;
    float lod;              // cluster and mesh detail multiplier
    vec4 outline;           // rgb, thickness in w
    float gi_boost;
    int vrs,occlusion;
};
ARA void ara_picture(const AraPicture* value);
ARA int ara_ray_tracing();
ARA uint64_t ara_pick(vec3 origin,vec3 direction,float distance,vec3* point,vec3* normal,float* hit);

// ---- 2D. Pixels from the top left, colours are sRGB with straight alpha
struct AraQuad {
    vec4 rect;              // x, y, width, height
    vec4 color,color2;      // top and bottom of a gradient
    vec4 uv;                // image rectangle, or start angle, sweep, thickness for arcs
    vec4 radius;            // corner radii: top left, top right, bottom right, bottom left
    vec4 clip;              // x0, y0, x1, y1
    float border,soft,angle; // outline width, edge blur in pixels, rotation in radians
    uint32_t kind;          // 0 box, 1 image, 2 glyph, 3 arc, 4 line, 5 blurred scene behind the box, 6 outline of the highlighted objects
    uint32_t texture;
    uint32_t additive;
    float pad0,pad1;
};
ARA void ara_highlight(const uint64_t* objects,int count); // objects that a quad of kind 6 outlines, until the next call
ARA void ara_keep_light(int on); // the picture as light from now on, for ara_capture_buffer("hdr")
// ---- one picture taken apart, for the frame debugger. See frame.cpp
ARA void ara_frame_take(int pictures);          // the next ara_render is, only timed, or with copies of what its passes wrote
ARA const char* ara_frame_text();               // a line for each pass: number, the one it belongs to, list, 1 beside the others, ms, draws, dispatches, how many of them the card counts itself, triangles, pixels, name, shaders, what it wrote as number|name|width|height|format|kept
ARA int ara_frame_value(int target,vec2 at,vec4* value); // what stands at a place from 0,0 to 1,1 in something that was written, as it is
ARA int ara_frame_picture(int target,int wide,int high,vec4* out);
ARA void ara_frame_drop();                      // gives the memory back
ARA int ara_truth(int mode); // light followed path by path. 1 before anything is loaded: get ready, 2 add one path per pixel with every frame, 3 show them without noise, 0 the usual picture. How many there are, -1 without ray tracing
ARA void ara_look(int what); // 0 the picture, or of all surfaces only: 1 colours, 2 normals, 3 roughness, 4 metal, 5 light
ARA void ara_wireframe(int on);
ARA void ara_seed(int which); // other random numbers for every ray of light. Two pictures that differ only in this show how much noise there is
ARA void ara_grade(const uint32_t* cube,int side); // what becomes of each colour at the end, 10 bits each, red moves fastest. Null for as it is
ARA int ara_image(const char* path,uint8_t* rgba,int* width,int* height); // decode a file, or only ask for its size with null
ARA int ara_image_small(const char* path,int side,uint8_t* rgba,int* width,int* height); // square preview of an image file, any thread
ARA void ara_ui(const AraQuad* quads,int count);  // adds to this frame, null starts over
ARA void ara_canvas(uint32_t texture,vec4 clear,const AraQuad* quads,int count); // replace what is on a canvas, before the next picture
ARA void ara_message(const char* title,const char* text); // a window of the system, for when there is no other left
ARA uint32_t ara_font_load(const char* path);
struct AraGlyph {float x,y,w,h,advance; vec4 uv; uint32_t texture;}; // offsets from the pen on the baseline
ARA int ara_glyph(uint32_t font,float size,uint32_t codepoint,int phase,AraGlyph* out); // phase: quarters of a pixel right of a whole one. With the highest bit set the codepoint is the number of a glyph in the font, from ara_shape
ARA int ara_font_has(uint32_t font,uint32_t codepoint);
ARA int ara_letter_shape(uint32_t font,uint32_t codepoint,vec3* out,int capacity); // its rings of points, z says which ring, in heights of the font. Codepoint as in ara_glyph. Returns how many
ARA void ara_font_metrics(uint32_t font,float size,float* ascent,float* descent,float* line);
ARA float ara_kerning(uint32_t font,float size,uint32_t left,uint32_t right);
struct AraLetter {uint32_t font; int glyph; float x,y,advance; int start,right;}; // offsets from the pen, the first character it stands for, 1 when it runs right to left
// One line of text as glyphs from left to right, with the font of each character. direction 0 as the text says, 1 left to right, 2 right to left. Returns how many.
ARA int ara_shape(const uint32_t* text,int count,const uint32_t* fonts,float size,int direction,uint32_t language,AraLetter* out,int capacity,int* right);
ARA int ara_bidi(const uint32_t* text,int count,int direction,uint8_t* out); // only the levels that decide the order, even ones run left to right. Returns that of the line
// For each character: 1 a new line may start here, 2 a new letter starts here as readers count them, 4 a new word starts here.
ARA void ara_breaks(const uint32_t* text,int count,uint8_t* out);

// ---- models: glTF, GLB, FBX and OBJ
struct AraModelInfo {int nodes,meshes,materials,clips,bones,triangles; AraBounds bounds;};
struct AraNode {int parent,mesh,skinned; vec3 position; quat rotation; vec3 scale;};
// Reading a file runs on any thread, adding the result to the scene runs on the main thread.
ARA int ara_model_parse(const char* path,float scale,uint32_t flags); // <0 on failure. 1 generate detail levels, 4 keep full textures, 8 no textures and no clips, 16 clips after all
ARA int ara_model_picture(const char* path,int side,uint8_t* rgba); // a small lit picture, for file browsers; safe on any thread
ARA int ara_model_commit(int model); // 1 when it is ready to use
ARA int ara_model_scaled(int model,float scale); // the same model at another size. Shares meshes and materials
ARA void ara_model_info(int model,AraModelInfo* out);
ARA const char* ara_model_node(int model,int index,AraNode* out);
ARA const char* ara_model_material(int model,int index,uint64_t* material);
ARA const char* ara_model_clip(int model,int index,float* seconds);
ARA const char* ara_model_morph(int model,int index); // names of the shapes its meshes can take, "" after the last
ARA float ara_model_stride(int model,int clip); // ground speed in m/s at which the feet of a clip do not slide, 0 when they stay in place
ARA int ara_model_steps(int model,int clip,float* phase); // pairs of steps in a clip, 0 when it does not walk, and where in one it starts: 0 when the left foot is furthest ahead
ARA float ara_model_travel(int model,int clip,int loop,float from,float to,vec3* move); // how a clip carries the figure between two times, seen from where it stands at the first. Returns the turn in radians
ARA int ara_model_human(int model,int* bones,int max); // the bone in each place of a human body, -1 for missing ones. See Bone in Figure.cs. 0 for others
ARA int ara_model_legs(int model,int* bones,int max); // hip, knee, foot and toes of each leg, left first. Returns the number of legs
ARA uint64_t ara_model_mesh(int model,int index);
ARA int ara_model_append(int model,const char* path); // add the clips of another file, matched by bone name or, between two human figures, by what the bones are
ARA int ara_model_export(int model,const char* path); // write a parsed model as one GLB, without its images; needs no window with flags 8 | 16
ARA uint64_t ara_instance_create(int model);     // a root entity, removed with ara_remove
ARA uint64_t ara_instance_part(uint64_t instance,int node); // entity of a node
ARA int ara_instance_objects(uint64_t instance,uint64_t* out,int max);
ARA void ara_instance_dress(uint64_t instance,const uint64_t* swaps,int count); // the same for this copy of a model, replacing earlier calls
ARA void ara_instance_local(uint64_t instance,int node,vec3 position,quat rotation,vec3 scale);
ARA void ara_instance_node(uint64_t instance,int node,const mat4* root,mat4* model_space); // pose of a node relative to the root, with the root standing there now
ARA void ara_instance_morph(uint64_t instance,const char* name,float weight);
// mask: first bone of a layer, -1 = all. bones: or a weight for every node. steady: takes the rotations as they are in the model, so that a layer does not sway with what is below it.
// path: 1 a loop stays in place but keeps the sway of the body, 2 the root stays where it is at the start, 0 as it is in the clip
struct AraClipState {int clip; float time,weight; int additive; int mask; const float* bones; int steady,path;};
// Blend up to 16 clips in order into the instance's skeleton. Later non-additive entries replace earlier ones by weight. seconds: since the last call.
ARA void ara_instance_pose(uint64_t instance,const AraClipState* clips,int count,float seconds);
ARA void ara_instance_ease(uint64_t instance,float seconds,const float* bones); // the next pose is another one: get there softly, from the pose and the speed it has now. bones: 0 leaves a node out, null for all. 0 seconds only starts to watch the speed
ARA void ara_instance_nudge(uint64_t instance,int node,vec3 move,quat turn); // on top of every pose from now on, in the directions of the model at rest, carried by the parent of the node. Nothing removes it
ARA void ara_instance_bare(uint64_t instance,const int* nodes,int count,mat4* out); // nodes as the clips alone have them, before nudges and everything that reaches or looks
ARA void ara_instance_ik(uint64_t instance,int node,vec3 target,vec3 pole,vec4 turn,int exact,float weight); // target and pole in the world. Bends the two bones above the node, after the pose. The node itself is turned further by a quaternion, zero for none. exact: the quaternion is how it stands in the world
ARA void ara_instance_turn(uint64_t instance,const int* nodes,const quat* rotations,int count,float weight); // mixes local rotations into the pose of this frame, for fingers
ARA void ara_instance_look(uint64_t instance,int node,vec3 target,float weight,float limit);
ARA void ara_instance_hide(uint64_t instance,int node,int hidden); // shrinks a bone and all that hangs on it to nothing
struct AraHeld {int node; vec3 position; quat rotation;}; // relative to the root of the instance
ARA void ara_instance_hold(uint64_t instance,const AraHeld* nodes,int count,float weight); // puts bones in places after the pose, for bodies that carry them. 0 nodes lets go
struct AraSpring {int node,side; vec3 tail; float stiffness,damping,drag,gravity,radius,limit;}; // side: one of the list that it keeps its distance to, as in cloth, or -1. tail: its end in its own space. limit in radians, 0 for none
struct AraCapsule {int node; vec3 a,b; float radius;}; // in the space of the node
ARA void ara_instance_springs(uint64_t instance,const AraSpring* bones,int count,const AraCapsule* solid,int solids); // bones that hang, each after the one it hangs on. 0 bones ends it
ARA void ara_instance_sway(uint64_t instance,float seconds,vec3 wind); // let the time pass for them, once per frame
struct AraBone {vec3 min,max; int points;}; // what a bone moves, in its own space
ARA int ara_model_bones(int model,AraBone* out,int max);

// ---- liquids: water that pours, splashes and fills what it runs into. See fluid.cpp
struct AraPool {
    vec3 origin; float cell;    // the lowest corner of its box, and metres per cell of the grid
    int nx,ny,nz;               // cells
    int room;                   // drops at most. The oldest make way for new ones
    vec3 gravity;               // m/s²
    float thick;                // 0 water, 1 honey
    vec4 color;                 // what comes back out of it
    vec3 loss;                  // how fast red, green and blue get lost in it, per metre
    float glow,foam;
    float crust;                // 0 to 1, how dark a skin it gets where it lies still in the open
    uint32_t flags;             // 1 open at the sides: what gets there is gone, 2 not drawn
};
struct AraBlocker {vec3 at; int kind; quat turn; vec3 half; float radius; vec3 speed; float push; vec3 spin; int spare;}; // something solid that moves. 0 ball, 1 box with round edges, 2 capsule along its y. Or 3, a blast, which pushes everything away at that speed
struct AraDrop {vec3 at; float foam; vec3 speed; float life;};
ARA uint32_t ara_pool_create(const AraPool* pool);
ARA void ara_pool_size(uint32_t pool,int* nx,int* ny,int* nz); // at least 8 and at most 256
ARA void ara_pool_set(uint32_t pool,const AraPool* set); // all but its size and room
ARA void ara_pool_remove(uint32_t pool);
ARA void ara_pool_walls(uint32_t pool,const uint16_t* away); // see ara_solid_field
ARA void ara_pool_pour(uint32_t pool,const AraDrop* drops,int count); // in metres
ARA void ara_pool_step(uint32_t pool,const AraBlocker* solids,int count,const vec4* drains,int holes); // the next 1/60 s, with the next picture. drains: middle and radius
ARA void ara_pool_ahead(float seconds); // how long ago the last step was
ARA int ara_pool_look(uint32_t pool,vec4* columns); // for every x and z: its top in cells, 0 where it is dry, its bottom, and the speed to the sides in cells per second. A few pictures old
ARA float ara_pool_litres(uint32_t pool,vec3 low,vec3 high); // how much there is between two corners. As old as that

// ---- gases: smoke, fire and steam that rise, whirl and find their way around things. See gas.cpp
struct AraGas {
    vec3 origin; float cell;    // the lowest corner of its box, and metres per cell of the grid
    int nx,ny,nz;               // cells
    vec3 up;                    // m/s² with which something as hot as a flame rises
    vec3 wind;                  // m/s, in an open box
    float weight;               // how much smoke sinks
    float cool,fade,burn;       // how fast it loses heat and smoke, and how fast it burns
    float soot,curl,swell;      // smoke from burning, how much it whirls, how much burning swells it
    vec3 color; float thick;    // of the smoke, and how much light a metre of it takes away
    vec3 flame; float bright;
    uint32_t flags;             // 1 walls at the sides and above, 2 not drawn
    vec3 lamp;                  // where the lamp that goes with its fire is. It does not light this gas, which knows its own fire
};
struct AraVent {vec3 at; float radius; vec3 speed; float smoke,heat,fuel,push; int spare;}; // where it streams in. With push it only blows away
ARA uint32_t ara_gas_create(const AraGas* gas);
ARA void ara_gas_size(uint32_t gas,int* nx,int* ny,int* nz); // at least 8 and at most 256
ARA void ara_gas_set(uint32_t gas,const AraGas* set); // all but its size
ARA void ara_gas_remove(uint32_t gas);
ARA void ara_gas_walls(uint32_t gas,const uint16_t* away); // see ara_solid_field
ARA void ara_gas_step(uint32_t gas,const AraBlocker* solids,int count,const AraVent* vents,int holes,float seconds); // happens with the next picture, all that has come together until then at once
ARA int ara_gas_look(uint32_t gas,vec4* fire); // the middle of its flames and how strong a lamp in their place would be, a few pictures old
ARA void ara_pools_run(); // do the steps of liquids and gases that are due without drawing a picture
ARA int ara_solid_key(vec3 min,vec3 max,uint32_t mask); // another number when other things stand there
ARA void ara_solid_field(vec3 origin,float cell,int nx,int ny,int nz,uint32_t mask,uint16_t* away); // how far the nearest thing that does not move is from each cell: 128 at its surface, 32 more for each cell further away. And 256, 512 or 1024 more where something thin stands before the next cell down x, y or z
ARA int ara_blockers(vec3 min,vec3 max,uint32_t mask,AraBlocker* out,int max_count); // what moves there

// ---- physics
struct AraShape {
    int kind;               // 0 box, 1 sphere, 2 capsule, 3 cylinder, 4 convex hull, 5 triangles, 6 heightfield, 7 made before by ara_shape_bake, whose number is in mesh
    vec3 size;              // full box size, or x = radius and y = total height
    vec3 offset; quat rotation;
    uint64_t mesh;          // source for 4 and 5
    const vec3* points; int count;          // or explicit points, row-major heights in y for 6
    const uint32_t* index; int index_count;
    vec3 scale;             // mesh scale, or cell size for 6
    int material;           // returned by hits
};
struct AraBody {
    vec3 position; quat rotation;
    vec3 velocity,spin;
    float mass;             // 0 = from volume
    float friction,bounce,drag,spin_drag,gravity;
    int motion;             // 0 static, 1 kinematic, 2 dynamic
    int layer; uint32_t mask; // layer 0..31 collides where both masks allow it
    uint32_t flags;         // 1 sensor, 2 continuous, 4 lock rotation, 8 never sleep, 16 start asleep, 32 planar, 64 report contacts, 128 holds only what lands on it
    vec3 center;            // centre of mass offset
    vec3 inertia;           // multiplier, 0 = 1
    uint64_t user;
};
struct AraBodyState {uint32_t body; uint32_t asleep; uint64_t user; vec3 position; quat rotation; vec3 velocity,spin;};
struct AraHit {uint32_t body; int material; uint64_t user; vec3 point,normal; float distance;};
struct AraContact {uint32_t a,b; uint64_t user_a,user_b; vec3 point,normal; float speed,impulse; int phase,sensor;}; // 0 begin, 1 stay, 2 end. Normal points from a to b
ARA void ara_physics_world(vec3 gravity,int substeps);
ARA void ara_physics_step(float dt);
ARA void ara_physics_reset();
// The slow part of a triangle or height shape, done ahead on any thread. The offset stays free. Free it when no body will be made from it any more.
ARA uint64_t ara_shape_bake(const AraShape* shape);
ARA void ara_shape_free(uint64_t shape);
ARA uint32_t ara_body_create(const AraBody* body,const AraShape* shapes,int count);
ARA void ara_body_remove(uint32_t body);
ARA int ara_bodies_moved(const AraBodyState** out);  // awake movable bodies after the last step
ARA void ara_body_get(uint32_t body,AraBodyState* out);
ARA void ara_body_pose(uint32_t body,vec3 position,quat rotation,int wake);
ARA void ara_body_follow(uint32_t body,vec3 position,quat rotation,float dt); // kinematic target with velocity
ARA void ara_body_velocity(uint32_t body,vec3 velocity,vec3 spin);
ARA void ara_body_push(uint32_t body,int mode,vec3 value,vec3 point); // 0 force, 1 force at point, 2 impulse, 3 impulse at point, 4 torque, 5 spin impulse
ARA void ara_body_tune(uint32_t body,float friction,float bounce,float drag,float spin_drag,float gravity,float mass);
ARA void ara_body_motion(uint32_t body,int motion,int layer,uint32_t mask,int enabled);
ARA float ara_body_mass(uint32_t body,vec3* center,vec3* inverse_inertia);
ARA float ara_body_volume(uint32_t body,vec3* min,vec3* max); // cubic metres, and the box around it
ARA int ara_contacts(const AraContact** out);
ARA int ara_ray(vec3 origin,vec3 direction,float distance,uint32_t mask,uint32_t ignore,AraHit* out);
ARA int ara_rays(int count,const vec3* origin,const vec3* direction,float distance,uint32_t mask,uint32_t ignore,AraHit* out);
ARA int ara_ray_all(vec3 origin,vec3 direction,float distance,uint32_t mask,AraHit* out,int max);
ARA int ara_sweep(const AraShape* shape,vec3 position,quat rotation,vec3 travel,uint32_t mask,uint32_t ignore,AraHit* out);
ARA int ara_overlap(const AraShape* shape,vec3 position,quat rotation,uint32_t mask,uint32_t ignore,AraHit* out,int max);

struct AraJoint {
    int kind;               // 0 fixed, 1 ball, 2 hinge, 3 slider, 4 distance, 5 cone and twist
    uint32_t a,b;           // b = 0 joins to the world
    vec3 anchor,anchor_b;   // world space. anchor_b is used by 4
    vec3 axis,normal;
    float min,max;          // radians for 2, metres for 3 and 4
    float swing,twist;
    float frequency,damping; // soft limits
    float motor_force;
    float break_force;
    float friction;         // newton metres that resist turning
};
ARA void ara_bodies_group(const uint32_t* bodies,int count); // parts of one thing: joined ones, and those that touch now, never collide
ARA uint32_t ara_joint_create(const AraJoint* joint);
ARA void ara_joint_motor(uint32_t joint,int mode,float target); // 0 off, 1 velocity, 2 position
ARA float ara_joint_value(uint32_t joint);
ARA void ara_joint_remove(uint32_t joint);
ARA int ara_joints_broken(uint32_t* out,int max);

struct AraCharacter {float radius,height,slope,step,mass,push; int layer; uint32_t mask; uint64_t user;};
struct AraCharacterState {vec3 position,velocity,ground_normal,ground_velocity; int ground; uint32_t ground_body; uint64_t ground_user; int material;}; // ground: 0 air, 1 walkable, 2 too steep, 3 touching
ARA uint32_t ara_character_create(const AraCharacter* value,vec3 position);
ARA void ara_character_move(uint32_t character,vec3 velocity,float dt,AraCharacterState* out);
ARA void ara_character_place(uint32_t character,vec3 position);
ARA int ara_character_resize(uint32_t character,float height);
ARA void ara_character_remove(uint32_t character);

struct AraCloth {uint64_t mesh; mat4 world; const uint8_t* pinned; float mass,compliance,bend,damping,pressure,gravity; int layer; uint32_t mask; uint64_t user;};
ARA uint32_t ara_cloth_create(const AraCloth* cloth,uint64_t* mesh_out);
ARA void ara_cloth_pin(uint32_t cloth,int vertex,vec3 world);
ARA void ara_cloth_wind(uint32_t cloth,vec3 wind);  // air speed in m/s, for one tick
ARA void ara_cloth_sync();                      // copy simulated vertices into their meshes, once per frame

// ---- audio
struct AraVoice {
    uint32_t sound; int bus; int loop; int spatial;
    vec3 position,velocity;
    float gain,pitch,range,near_range;
    float lowpass;          // 0 open, 1 muffled
    float reverb;
    float pan;              // when not spatial
    float start;            // seconds
    float priority;         // each step counts like 6 dB when there are too many
    uint32_t ignore;        // the body that carries it does not muffle it
    uint64_t when;          // on the clock of the mixer, 0 for now
};
struct AraEffects {
    float gain;             // dB
    float low,high;         // the highest and the lowest tone that pass, in Hz
    float bass,middle,treble;// dB
    float squeeze,drive;    // 0 to 1
    float echo,echo_time,echo_repeat;
    float reverb;           // added to that of the voices
    float pitch;            // half tones, the speed stays
};
struct AraMeter {float peak,level,loudness,recent,whole,reduction,leveled,ducked; int voices,heard,rays;}; // dB and LUFS
ARA uint32_t ara_sound_load(const char* path);
ARA uint32_t ara_sound_create(const float* samples,int frames,int channels,int rate);
ARA float ara_sound_length(uint32_t sound);
ARA float ara_sound_loudness(uint32_t sound,float at,float span); // 0 to 1, in this many seconds around a moment

ARA void ara_sound_limit(uint32_t sound,int copies); // of it at once, loops do not count
ARA uint32_t ara_voice_play(const AraVoice* voice);
ARA void ara_voice_set(uint32_t id,const AraVoice* voice);
ARA void ara_voice_effects(uint32_t id,const AraEffects* effects);
ARA void ara_voice_stop(uint32_t id,float fade,uint64_t when); // 0 stops everything
ARA int ara_voice_active(uint32_t id);
ARA float ara_voice_loud(uint32_t id);          // how loud the recording is at this moment, 0 to 1, whatever its volume. For lips
ARA float ara_voice_wall(uint32_t id);          // 0 in the open, 1 behind something thick
ARA void ara_bus(int bus,float gain,float lowpass);
ARA void ara_bus_effects(int bus,const AraEffects* effects);
ARA void ara_duck(int bus,int under,float by,float above); // turn one group down by this many dB while another is louder than that
ARA void ara_listener(int index,int count,vec3 position,quat rotation,vec3 velocity); // of several listeners the nearest hears a sound
ARA void ara_walls(uint32_t mask);              // look for what stands between the ear and the voices, once per frame
ARA void ara_reverb(float seconds,float size,float damping,float wet);
ARA void ara_audio_comfort(int mode);           // 0 as it is, 1 never loud for long, 2 for the night
ARA void ara_audio_pause(int paused);
ARA void ara_audio_hold(uint32_t groups);       // their voices stop where they are, a bit for each
ARA uint64_t ara_audio_clock();                 // samples since the start
ARA void ara_audio_meter(int bus,AraMeter* meter);
ARA int ara_audio_render(float* stereo,int frames); // offscreen mix at 48 kHz for films and tests

// ---- videos: MP4 with H.264 and AAC, decoded on a thread of their own. Times go on through the loops
struct AraVideo {int width,height,turn; float aspect,rate; double length; int sound;}; // turn: quarters to the right it has to be turned to stand upright
ARA uint32_t ara_video_open(const char* path,int loop,int wait,AraVideo* about); // wait: ara_video_show gives the right picture however long it takes
ARA int ara_video_show(uint32_t video,double time,uint32_t canvas); // draw the picture of that moment. Returns its number, -1 while there is none
ARA void ara_video_seek(uint32_t video,double time);
ARA uint32_t ara_video_play(uint32_t video,const AraVoice* voice); // its sound, a voice like any other
ARA double ara_video_heard(uint32_t video,uint32_t voice);         // the time in the video that the sound has reached, -1 without a device
ARA void ara_video_close(uint32_t video);
