// Window, input, frame loop, scene objects, weather and picture settings.
#include <iostream>
#include "ara.hpp"
#include "once.hpp"
#include "fluid.hpp"
#include <thread>
#include "Utility/stb_image.h"
#include "Utility/stb_image_write.h"
#include "wiGraphicsDevice_Vulkan.h"
#include <SDL.h>
#ifdef _WIN32
#include <SDL_syswm.h>
#endif
#include <SDL_vulkan.h>
#include <chrono>
#include <clocale>
#include <filesystem>
#include <memory>
#ifndef _WIN32
#include <malloc.h>
#endif
namespace wi::renderer {extern int ara_look,ara_seed; extern uint64_t ara_pictures;}
using namespace wi::graphics;
using namespace wi::scene;
using namespace wi::enums;

namespace ara {
void forget_material(Entity id);
void forget_shape(Entity id);
std::string profile_text(float* gpu_ms);

std::string error_text;
static std::string log_text;
static std::mutex log_lock;
void log_line(const std::string& text,wi::backlog::LogLevel level) {wi::backlog::post(text,level);}
void fail(const std::string& text) {error_text=text;wi::backlog::post(text,wi::backlog::LogLevel::Error);}

Scene* scene;
CameraComponent camera;
int out_width,out_height;
Rect frame;                     // where the 3D picture sits in the output
static bool docked=false;       // the editor placed it, otherwise it fills the output
float frame_dt=1/60.f;

struct View final : wi::RenderPath3D {
    bool cut=false;
    float exposure_rate=1.2f;
    int retake=0;           // frames until the probes look again, as they looked before everything had arrived
    int settle=0;           // frames in which the exposure follows at once: after a cut, and while the light of a new level gathers
    AraPicture picture{};   // the settings it has
    bool set=false;
    CameraComponent drawn;  // the game has already moved the camera, so the last picture's is kept here
    XMFLOAT3 last{},moving{}; // where the eye was, and how fast it goes, for the rain
    double travel=0;
    gpu::Texture hidden;    // what is seen through things that stand in front of it
    mutable Room room;      // what its reflections find off the screen
    mutable Once once;      // what its pixels are made of
    mutable Wet wet;        // the liquids it sees
    void ResizeBuffers() override {RenderPath3D::ResizeBuffers();cut=true;}
};

// Interop with the SDL window is the only platform code here.
static wi::platform::window_type native_window(SDL_Window* w) {
#ifdef _WIN32
    SDL_SysWMinfo info;
    SDL_VERSION(&info.version);
    return SDL_GetWindowWMInfo(w,&info)?info.info.win.window:nullptr;
#else
    return w;
#endif
}

static std::unique_ptr<GraphicsDevice_Vulkan> device;
static std::unique_ptr<View> view;
static SDL_Window* window;

// The frame Windows draws around the window goes with a dark interface.
static void dark_frame() {
#ifdef _WIN32
    auto set=(HRESULT(WINAPI*)(HWND,DWORD,const void*,DWORD))(void*)GetProcAddress(LoadLibraryA("dwmapi.dll"),"DwmSetWindowAttribute");
    if (!set) return;
    const BOOL dark=TRUE;const COLORREF color=RGB(11,12,14);
    set(native_window(window),20,&dark,sizeof dark);set(native_window(window),35,&color,sizeof color); // the second one since Windows 11
#endif
}
static SwapChain swap;
static gpu::Texture final_image;
static std::string dropped;
static AraInput input;
static SDL_GameController* pads[4];
static AraPicture wanted{};  // as the game asked, for views that come later
static AraCamera lens{};
static Entity weather_entity;
static std::vector<std::unique_ptr<wi::TrailRenderer>> ribbons,ribbons_drawn;
static wi::Resource grading; // a cube of colours
static uint32_t panorama_id=~0u;
static AraStats stats{};
static Sampler default_sampler;
static double elapsed_time;
static struct {XMFLOAT2 wind;double x,z,far;} clouds; // metres per second, and how far that has carried them
static size_t log_read;
static std::vector<Entity> highlighted;
static gpu::Texture highlight_mask;     // white where a highlighted object is visible
constexpr uint8_t highlight_stencil=15,behind_stencil=14;
static std::unordered_map<Entity,uint32_t> behind; // these show in a colour where something hides them
static void mark(Entity id) {
    auto* o=scene->objects.GetComponent(id);
    if (o) o->SetUserStencilRef(std::find(highlighted.begin(),highlighted.end(),id)!=highlighted.end()?highlight_stencil:behind.count(id)?behind_stencil:0);
}

bool ray_tracing() {return device->CheckCapability(GraphicsDeviceCapability::RAYTRACING);}

static void make_final() {
    TextureDesc desc;
    desc.width=uint32_t(out_width);desc.height=uint32_t(out_height);
    desc.format=Format::R8G8B8A8_UNORM;
    desc.bind_flags=BindFlag::RENDER_TARGET|BindFlag::SHADER_RESOURCE;
    desc.layout=ResourceState::SHADER_RESOURCE;
    device->CreateTexture(&desc,nullptr,&final_image);
    device->SetName(&final_image,"ara_final");
}

static void make_swapchain(int w,int h,bool vsync) {
    SwapChainDesc desc;
    desc.allow_hdr=false;
    desc.width=uint32_t(w);desc.height=uint32_t(h);
    desc.buffer_count=3;
    desc.vsync=vsync;
    if (!device->CreateSwapChain(&desc,native_window(window),&swap)) fail("Cannot create the swapchain");
}

// ---- several people at one window. Everything in this file means the view of one of them, and sit() makes it that of another.
struct Seat {std::unique_ptr<View> view; CameraComponent camera; AraCamera lens{}; Rect frame{0,0,0,0};};
static std::vector<std::unique_ptr<Seat>> others;   // all but the first
static int taken=0;                                 // whose view it is now
static vec4 parts[4]{{0,0,1,1}};                    // of the area, for each of them
static Rect area{0,0,0,0};                          // where all of their pictures together sit in the output
int viewer=0;                                       // whose picture is being drawn, see seats in renderer.py
std::vector<const CameraComponent*> other_eyes;     // things are as fine as the nearest of them needs
static void sit(int n) {
    auto change=[](Seat& s) {std::swap(view,s.view);std::swap(camera,s.camera);std::swap(lens,s.lens);std::swap(frame,s.frame);};
    if (n==taken) return;
    if (taken) change(*others[size_t(taken-1)]);
    if (n) change(*others[size_t(n-1)]);
    taken=n;
}
static int seats() {return int(others.size())+1;}

static void dock(int x,int y,int w,int h) {
    w=std::max(16,w);h=std::max(16,h);
    area={x,y,x+w,y+h};
    bool waited=false;
    for (int i=0;i<seats();++i) {
        sit(i);
        auto& p=parts[i];
        Rect to{x+int(std::lround(p.x*w)),y+int(std::lround(p.y*h)),x+int(std::lround((p.x+p.z)*w)),y+int(std::lround((p.y+p.w)*h))};
        bool changed=to.right-to.left!=frame.right-frame.left || to.bottom-to.top!=frame.bottom-frame.top;
        frame=to;
        if (!changed) continue;
        if (!waited) {device->WaitForGPU();waited=true;}
        view->init(uint32_t(to.right-to.left),uint32_t(to.bottom-to.top));
    }
    sit(0);
}
static float frame_width() {return float(frame.right-frame.left);}
static float frame_height() {return float(frame.bottom-frame.top);}

static void resize(int w,int h) {
    if (w<=0 || h<=0 || (w==out_width && h==out_height)) return;
    device->WaitForGPU();
    out_width=w;out_height=h;
    make_final();
    if (!docked) dock(0,0,w,h);
}

static void open_pads() {
    for (auto& p:pads) if (p && !SDL_GameControllerGetAttached(p)) {SDL_GameControllerClose(p);p=nullptr;}
    for (int i=0;i<SDL_NumJoysticks();++i) {
        if (!SDL_IsGameController(i)) continue;
        auto id=SDL_JoystickGetDeviceInstanceID(i);
        bool open=false;
        for (auto* p:pads) open|=p && SDL_JoystickInstanceID(SDL_GameControllerGetJoystick(p))==id;
        if (open) continue;
        for (auto& p:pads) if (!p) {p=SDL_GameControllerOpen(i);break;}
    }
}
} // namespace ara
namespace wi::scene {extern bool loading; extern uint32_t new_turns;}
namespace wi::renderer {int WorkWaiting();}
namespace wi::graphics {bool LightRaysArrived();extern std::string& pipeline_file;void KeepPipelines(bool wait);}
using namespace ara;

// ---- application
ARA void ara_message(const char* title,const char* text) {SDL_ShowSimpleMessageBox(SDL_MESSAGEBOX_ERROR,title,text,window);}
ARA float ara_density() {
    if (window) {
        int w=0,h=0,dw=0,dh=0;
        SDL_GetWindowSize(window,&w,&h);SDL_Vulkan_GetDrawableSize(window,&dw,&dh);
        if (w>0 && dw>w) return float(dw)/w;
    }
#ifdef _WIN32
    float dpi=96;
    if (SDL_GetDisplayDPI(window?SDL_GetWindowDisplayIndex(window):0,&dpi,nullptr,nullptr)==0 && dpi>96) return dpi/96;
#endif
    return 1;
}
ARA int ara_init(const AraInit* init) {
#ifdef _WIN32
    std::setlocale(LC_CTYPE,".UTF8"); // for paths with letters from all over the world, such as the user's name
#endif
    // Warnings and errors reach the game's log through ara_log_drain. The rest is only for the file.
    std::cout.rdbuf(nullptr);std::clog.rdbuf(nullptr);std::cerr.rdbuf(nullptr);
    wi::backlog::SetLogFile(init->log);
    SDL_SetHint(SDL_HINT_GAMECONTROLLER_USE_BUTTON_LABELS,"0");
    SDL_SetHint(SDL_HINT_WINDOWS_DPI_AWARENESS,"permonitorv2");
    uint32_t systems=SDL_INIT_EVENTS;
    if (init->window) systems|=SDL_INIT_VIDEO|SDL_INIT_GAMECONTROLLER;
    if (SDL_Init(systems)) {fail(std::string("SDL: ")+SDL_GetError());return 1;}
    out_width=init->width;out_height=init->height;
    if (init->window && init->tool) {out_width=int(out_width*ara_density());out_height=int(out_height*ara_density());}
    if (init->window) {
        uint32_t flags=SDL_WINDOW_VULKAN|SDL_WINDOW_RESIZABLE|SDL_WINDOW_ALLOW_HIGHDPI;
        if (init->fullscreen) flags|=SDL_WINDOW_FULLSCREEN_DESKTOP;
        window=SDL_CreateWindow(init->title,SDL_WINDOWPOS_CENTERED,SDL_WINDOWPOS_CENTERED,out_width,out_height,flags);
        if (!window) {fail(std::string("Window: ")+SDL_GetError());return 1;}
        if (init->tool) SDL_SetWindowMinimumSize(window,out_width*7/10,out_height*7/10);
        dark_frame();
        SDL_Vulkan_GetDrawableSize(window,&out_width,&out_height);
        open_pads();
    }
    pipeline_file=init->pipelines;
    device=std::make_unique<GraphicsDevice_Vulkan>(window?native_window(window):wi::platform::window_type{},
        init->validate?ValidationMode::Enabled:ValidationMode::Disabled);
    GetDevice()=device.get();
    if (window) make_swapchain(out_width,out_height,init->vsync);
    std::string shaders=init->shaders;
    wi::renderer::SetShaderSourcePath(shaders+"/shaders/");
    wi::renderer::SetShaderPath(shaders+"/spirv/");

    wi::jobsystem::Initialize(~0u);
    auto* clusters=getenv("ARA_CLUSTERS"); // 0 to compare, or when a driver has them wrong
    const bool made=wi::helper::FileExists(shaders+"/shaders/objectHF.hlsli") || wi::helper::FileExists(shaders+"/spirv/objectMS.cso"); // a game packed on a computer whose card cannot draw them lacks the shaders
    wi::renderer::SetMeshShaderAllowed(made && (!clusters || std::strcmp(clusters,"0")));
    wi::physics::SetEnabled(false);
    {
        wi::jobsystem::context work;
        wi::jobsystem::Execute(work,[](wi::jobsystem::JobArgs) {wi::renderer::Initialize();});
        wi::texturehelper::Initialize();
        wi::image::Initialize();
        wi::gpusortlib::Initialize();
        wi::GPUBVH::Initialize();
        wi::jobsystem::Execute(work,[](wi::jobsystem::JobArgs) {wi::EmittedParticleSystem::Initialize();});
        wi::jobsystem::Execute(work,[](wi::jobsystem::JobArgs) {wi::HairParticleSystem::Initialize();});
        wi::jobsystem::Execute(work,[](wi::jobsystem::JobArgs) {wi::Ocean::Initialize();});
        wi::jobsystem::Execute(work,[](wi::jobsystem::JobArgs) {wi::TrailRenderer::Initialize();});
        wi::jobsystem::Wait(work);
    }
    init_ui();
    scene=&wi::scene::GetScene();
    init_materials();
    view=std::make_unique<View>();
    view->camera=&camera;
    view->scene=scene;
    default_sampler=*wi::renderer::GetSampler(SAMPLER_OBJECTSHADER);
    init_once();
    make_final();
    area=frame={0,0,out_width,out_height};
    view->init(uint32_t(out_width),uint32_t(out_height));
    view->Load();
    view->Start();
    weather_entity=wi::ecs::CreateEntity();
    scene->weathers.Create(weather_entity);
    make_plain_look();
    wi::profiler::SetEnabled(true);
    init_physics();
    init_audio(init->audio);
    while (wi::renderer::IsPipelineCreationActive() || once_pending()) std::this_thread::sleep_for(std::chrono::milliseconds(2));
    // The ray shaders load in the background. A frame drawn without them would leave wrong light behind in every history buffer.
    while (wi::renderer::IsPipelineCreationActive()) std::this_thread::sleep_for(std::chrono::milliseconds(2));
    if (wi::renderer::GetShaderErrorCount()) {fail("Some shaders failed to compile");return 2;}
    return 0;
}

ARA const char* ara_error() {return error_text.c_str();}

ARA void ara_shutdown() {
    if (!device) return;
    if (window) SDL_HideWindow(window); // what follows takes a moment, and nobody waits for it
    shutdown_audio();
    device->WaitForGPU();
    KeepPipelines(true);
    shutdown_physics();
    shutdown_models();
    end_once();
    clear_fluids();
    sit(0);
    others.clear();
    view->Stop();
    scene->Clear();
    view.reset();
    wi::jobsystem::ShutDown();
    for (auto& p:pads) if (p) SDL_GameControllerClose(p);
    if (window) SDL_DestroyWindow(window);
    SDL_Quit();
    // Process exit releases the device. Global engine objects still refer to it.
    device.release();
}

ARA const AraInput* ara_poll() {
    std::memset(input.taps,0,sizeof input.taps);
    input.mouse_taps=0;input.closed=0;
    input.mouse_delta=input.wheel={};
    input.text[0]=0;
    input.width=out_width;input.height=out_height;
    if (!window) {input.focused=1;return &input;}
    static SDL_Event next;
    static bool waiting=false; // the event that ended the last poll
    SDL_Event e;
    size_t typed=0;
    auto take=[&] {
        if (waiting) {e=next;waiting=false;return true;}
        if (!SDL_PollEvent(&e)) return false;
        // With a pointer, a click that comes with a move or right after another waits for the next frame, so that controls see each step.
        bool button=e.type==SDL_MOUSEBUTTONDOWN || e.type==SDL_MOUSEBUTTONUP;
        if (button && !SDL_GetRelativeMouseMode() && (input.mouse_taps || input.mouse_delta.x!=0 || input.mouse_delta.y!=0)) {next=e;waiting=true;return false;}
        return true;
    };
    while (take()) switch (e.type) {
    case SDL_QUIT: input.closed=1;break;
    case SDL_KEYDOWN:
        input.keys[e.key.keysym.scancode]=1;
        if (!e.key.repeat) ++input.taps[e.key.keysym.scancode];
        else if (e.key.keysym.scancode==SDL_SCANCODE_BACKSPACE || (e.key.keysym.scancode>=SDL_SCANCODE_RIGHT && e.key.keysym.scancode<=SDL_SCANCODE_UP))
            ++input.taps[e.key.keysym.scancode];
        break;
    case SDL_KEYUP: input.keys[e.key.keysym.scancode]=0;break;
    case SDL_TEXTINPUT: {
        size_t n=std::strlen(e.text.text);
        if (typed+n<sizeof input.text) {std::memcpy(input.text+typed,e.text.text,n+1);typed+=n;}
        input.composing[0]=0;
        break;
    }
    case SDL_TEXTEDITING: std::snprintf(input.composing,sizeof input.composing,"%s",e.edit.text);break;
    case SDL_MOUSEMOTION: {
        int w,h;
        SDL_GetWindowSize(window,&w,&h);
        float sx=float(out_width)/std::max(1,w),sy=float(out_height)/std::max(1,h);
        input.mouse={e.motion.x*sx,e.motion.y*sy};
        input.mouse_delta.x+=e.motion.xrel;input.mouse_delta.y+=e.motion.yrel;
        break;
    }
    case SDL_MOUSEBUTTONDOWN: case SDL_MOUSEBUTTONUP: {
        static constexpr int order[]={0,0,2,1,3,4};
        if (e.button.button>5) break;
        uint32_t bit=1u<<order[e.button.button];
        if (e.type==SDL_MOUSEBUTTONDOWN) {input.mouse_buttons|=bit;input.mouse_taps|=bit;}
        else input.mouse_buttons&=~bit;
        break;
    }
    case SDL_MOUSEWHEEL: input.wheel.x+=e.wheel.preciseX;input.wheel.y+=e.wheel.preciseY;break;
    case SDL_DROPFILE: dropped+=std::string(e.drop.file)+"\n";SDL_free(e.drop.file);break;
    case SDL_CONTROLLERDEVICEADDED: case SDL_CONTROLLERDEVICEREMOVED: open_pads();break;
    case SDL_WINDOWEVENT:
        if (e.window.event==SDL_WINDOWEVENT_FOCUS_LOST) {
            std::memset(input.keys,0,sizeof input.keys);
            input.mouse_buttons=0;
        }
        break;
    default: break;
    }
    input.focused=(SDL_GetWindowFlags(window)&SDL_WINDOW_INPUT_FOCUS)!=0;
    for (int i=0;i<4;++i) {
        auto& out=input.pads[i];
        out={};
        auto* p=pads[i];
        if (!p) continue;
        out.connected=1;
        for (int b=0;b<SDL_CONTROLLER_BUTTON_MAX;++b)
            if (SDL_GameControllerGetButton(p,SDL_GameControllerButton(b))) out.buttons|=1u<<b;
        auto axis=[&](SDL_GameControllerAxis a) {return std::clamp(SDL_GameControllerGetAxis(p,a)/32767.f,-1.f,1.f);};
        out.left={axis(SDL_CONTROLLER_AXIS_LEFTX),-axis(SDL_CONTROLLER_AXIS_LEFTY)};
        out.right={axis(SDL_CONTROLLER_AXIS_RIGHTX),-axis(SDL_CONTROLLER_AXIS_RIGHTY)};
        out.triggers={axis(SDL_CONTROLLER_AXIS_TRIGGERLEFT),axis(SDL_CONTROLLER_AXIS_TRIGGERRIGHT)};
    }
    int w,h;
    SDL_Vulkan_GetDrawableSize(window,&w,&h);
    if (w>0 && h>0 && (w!=out_width || h!=out_height)) {
        device->WaitForGPU();
        make_swapchain(w,h,swap.desc.vsync);
        resize(w,h);
    }
    input.width=out_width;input.height=out_height;
    return &input;
}

ARA void ara_window(int width,int height,int fullscreen,int vsync) {
    if (!window) {resize(width,height);return;}
    SDL_SetWindowFullscreen(window,fullscreen?SDL_WINDOW_FULLSCREEN_DESKTOP:0);
    if (!fullscreen && width>0) SDL_SetWindowSize(window,width,height);
    if (bool(vsync)!=swap.desc.vsync) {device->WaitForGPU();make_swapchain(out_width,out_height,vsync);}
}
ARA void ara_viewport(int x,int y,int width,int height) {
    docked=width>0 && height>0;
    if (docked) dock(x,y,width,height); else dock(0,0,out_width,out_height);
}
ARA void ara_title(const char* title) {if (window) SDL_SetWindowTitle(window,title);}
ARA void ara_icon(const uint8_t* rgba,int side) {
    if (!window) return;
    auto* s=SDL_CreateRGBSurfaceWithFormatFrom((void*)rgba,side,side,32,side*4,SDL_PIXELFORMAT_RGBA32);
    SDL_SetWindowIcon(window,s);
    SDL_FreeSurface(s);
}
ARA void ara_cursor(int captured,int visible) {
    if (!window) return;
    SDL_SetRelativeMouseMode(captured?SDL_TRUE:SDL_FALSE);
    SDL_ShowCursor(visible && !captured?SDL_ENABLE:SDL_DISABLE);
}
ARA void ara_type_at(vec4 r) {
    if (!window) return;
    int w,h;
    SDL_GetWindowSize(window,&w,&h);
    float sx=float(w)/std::max(1,out_width),sy=float(h)/std::max(1,out_height);
    SDL_Rect rect{int(r.x*sx),int(r.y*sy),std::max(1,int(r.z*sx)),std::max(1,int(r.w*sy))};
    SDL_SetTextInputRect(&rect);
}

ARA void ara_cursor_shape(int shape) {
    static SDL_Cursor* made[7]={};
    static constexpr SDL_SystemCursor kinds[7]={SDL_SYSTEM_CURSOR_ARROW,SDL_SYSTEM_CURSOR_IBEAM,SDL_SYSTEM_CURSOR_HAND,SDL_SYSTEM_CURSOR_SIZEWE,
        SDL_SYSTEM_CURSOR_SIZENS,SDL_SYSTEM_CURSOR_SIZEALL,SDL_SYSTEM_CURSOR_CROSSHAIR};
    if (!window) return;
    shape=std::clamp(shape,0,6);
    if (!made[shape]) made[shape]=SDL_CreateSystemCursor(kinds[shape]);
    SDL_SetCursor(made[shape]);
}
ARA const char* ara_clipboard() {
    static std::string text;
    if (!window) return text.c_str();
    char* t=SDL_GetClipboardText();
    text=t?t:"";
    SDL_free(t);
    return text.c_str();
}
ARA void ara_clipboard_set(const char* text) {if (window) SDL_SetClipboardText(text);}
ARA const char* ara_dropped() {
    static std::string text;
    text.swap(dropped);
    dropped.clear();
    return text.c_str();
}
ARA void ara_rumble(int pad,float low,float high,float seconds) {
    if (pad>=0 && pad<4 && pads[pad])
        SDL_GameControllerRumble(pads[pad],uint16_t(std::clamp(low,0.f,1.f)*65535),uint16_t(std::clamp(high,0.f,1.f)*65535),uint32_t(seconds*1000));
}

// ---- frame
static void place_camera() {
    auto r=XMLoadFloat4((const XMFLOAT4*)&lens.rotation);
    if (XMVectorGetX(XMQuaternionLengthSq(r))<.5f) r=XMQuaternionIdentity();
    camera.Eye=xm(lens.position);
    XMStoreFloat3(&camera.At,XMVector3Rotate(XMVectorSet(0,0,1,0),r));
    XMStoreFloat3(&camera.Up,XMVector3Rotate(XMVectorSet(0,1,0,0),r));
    float w=frame_width(),h=frame_height();
    float near_plane=std::max(.005f,lens.near_plane),far_plane=std::max(near_plane+1,lens.far_plane);
    if (lens.ortho>0) camera.CreateOrtho(w,h,near_plane,far_plane,lens.ortho);
    else camera.CreatePerspective(w,h,near_plane,far_plane,lens.fov>0?lens.fov:1.f);
    camera.focal_length=std::max(.1f,lens.focus);
    camera.aperture_size=lens.aperture;
    if (view->getDepthOfFieldEnabled()!=(lens.aperture>0)) view->setDepthOfFieldEnabled(lens.aperture>0);
    view->setDepthOfFieldStrength(lens.aperture>0?10.f:0.f);
    camera.UpdateCamera();
}

// ---- cameras that draw into images
static std::unordered_map<uint64_t,AraEye> eyes;
ARA uint64_t ara_eye_create() {
    auto e=wi::ecs::CreateEntity();
    scene->cameras.Create(e);
    return e;
}
ARA void ara_eye_set(uint64_t id,const AraEye* v) {
    auto* c=scene->cameras.GetComponent(id);
    auto* t=v->canvas?texture(v->canvas):nullptr;
    if (!c) return;
    eyes[id]=*v;
    if (!t) {c->render_to_texture.resolution={0,0};return;}
    auto r=XMLoadFloat4((const XMFLOAT4*)&v->rotation);
    if (XMVectorGetX(XMQuaternionLengthSq(r))<.5f) r=XMQuaternionIdentity();
    c->Eye=xm(v->position);
    XMStoreFloat3(&c->At,XMVector3Rotate(XMVectorSet(0,0,1,0),r));
    XMStoreFloat3(&c->Up,XMVector3Rotate(XMVectorSet(0,1,0,0),r));
    float w=float(t->width),h=float(t->height),n=std::max(.005f,v->near_plane),f=std::max(n+1,v->far_plane);
    c->SetCustomProjectionEnabled(false);
    if (v->ortho>0) c->CreateOrtho(w,h,n,f,v->ortho);
    else c->CreatePerspective(w,h,n,f,v->fov>0?v->fov:1.f);
    if (v->window.y>v->window.x) {
        c->SetCustomProjectionEnabled(true);
        // Reverse depth: the near plane is at 1. Swapping the planes scales the window, so it is given at the far one.
        float k=f/n;
        XMStoreFloat4x4(&c->Projection,XMMatrixPerspectiveOffCenterLH(v->window.x*k,v->window.y*k,v->window.z*k,v->window.w*k,f,n));
    }
    c->UpdateCamera();
    c->render_to_texture.resolution={uint32_t(t->width),uint32_t(t->height)};
    c->render_to_texture.sample_count=4;
    c->render_to_texture.update_interval=v->every;
}
// Keep what the extra cameras drew in images with a fixed name, which materials can hold on to.
static void keep_eyes(CommandList cmd) {
    for (auto& [id,eye]:eyes) {
        auto* c=scene->cameras.GetComponent(id);
        auto* t=texture(eye.canvas);
        if (!c || !t || c->render_to_texture.time_accumulator!=0 || !c->render_to_texture.rendertarget_render.IsValid()) continue;
        auto& from=c->render_to_texture.rendertarget_render;
        auto& to=t->resource.GetTexture();
        if (from.desc.width!=to.desc.width || from.desc.height!=to.desc.height || from.desc.mip_levels!=to.desc.mip_levels || from.desc.format!=to.desc.format) continue;
        GPUBarrier before[]={GPUBarrier::Image(&from,from.desc.layout,ResourceState::COPY_SRC),GPUBarrier::Image(&to,to.desc.layout,ResourceState::COPY_DST)};
        GPUBarrier after[]={GPUBarrier::Image(&from,ResourceState::COPY_SRC,from.desc.layout),GPUBarrier::Image(&to,ResourceState::COPY_DST,to.desc.layout)};
        device->Barrier(before,2,cmd);
        device->CopyResource(&to,&from,cmd);
        device->Barrier(after,2,cmd);
    }
}

// Defined in the engine's version of wiRenderer.cpp, see core/renderer.py
namespace wi::renderer {
void SetSurfaceFunction(int id,const char* name,const char* file,bool moves,bool keeps,bool glows);
void ReloadSurfaceFunction(int id);
int CookSurfaceFunctions();
void SetSkyBeat(int beat);
}
ARA int ara_pending() {return wi::renderer::IsPipelineCreationActive() || room_pending() || once_pending() || fluids_pending();}
ARA void ara_keep_shaders() {KeepPipelines(false);}
ARA void ara_tidy() {
#ifdef _WIN32
    HeapCompact(GetProcessHeap(),0);
#else
    malloc_trim(0);
#endif
}
ARA int ara_loading(int on) {
    wi::scene::loading=on!=0;
    return wi::renderer::WorkWaiting();
}
ARA void ara_settle() {
    view->cut=true;view->settle=40;scene->ddgi.ray_buffer={};
    view->retake=30;
}
ARA void ara_surface(int id,const char* name,const char* file,int traits) {wi::renderer::SetSurfaceFunction(id,name,file,traits&1,traits&2,traits&4);}
ARA int ara_compile(const char* source,const char* define_a,const char* define_b,int pixel,int model,const char* target) {
    namespace compiler=wi::shadercompiler;
    compiler::CompilerInput in; in.format=ShaderFormat::SPIRV; in.stage=pixel?ShaderStage::PS:ShaderStage::CS; in.minshadermodel=model>=65?ShaderModel::SM_6_5:model>=60?ShaderModel::SM_6_0:ShaderModel::SM_5_0;
    in.shadersourcefilename=source; in.include_directories.push_back(wi::helper::GetDirectoryFromPath(source));
    for (const char* d:{define_a,define_b}) if (*d) in.defines.push_back(d);
    compiler::CompilerOutput out; compiler::Compile(in,out);
    return out.IsValid() && compiler::SaveShaderAndMetadata(target,out);
}
ARA int ara_cook() {return wi::renderer::CookSurfaceFunctions()+(cook_flat()?0:1)+(cook_fluids()?0:1);}
ARA void ara_surface_reload(int id) {wi::renderer::ReloadSurfaceFunction(id);once_again(id);keep_again(id);}

// Whatever has a colour for it is drawn once more in that colour, where the depth of the picture says that something else is in front.
// The stencil leaves out the places where it is seen itself, or its far arm would shine through its chest.
static bool draw_behind(CommandList cmd) {
    auto* depth=view->GetDepthStencil();
    auto& size=depth->GetDesc();
    if (behind.empty() || size.sample_count>1) return false;
    static Shader vs,ps;
    static PipelineState pso;
    if (!pso.IsValid()) {
        wi::renderer::LoadShader(ShaderStage::VS,vs,"araBehindVS.cso");
        wi::renderer::LoadShader(ShaderStage::PS,ps,"araBehindPS.cso");
        static BlendState solid;
        static RasterizerState raster;
        raster.cull_mode=CullMode::NONE;
        static DepthStencilState hidden;
        hidden.depth_enable=true;
        hidden.depth_write_mask=DepthWriteMask::ZERO;
        hidden.depth_func=ComparisonFunc::LESS; // near is 1
        hidden.stencil_enable=true;
        hidden.stencil_read_mask=behind_stencil<<4; // highlighted ones have these bits too
        hidden.stencil_write_mask=0;
        hidden.front_face.stencil_func=hidden.back_face.stencil_func=ComparisonFunc::NOT_EQUAL;
        PipelineStateDesc desc;
        desc.vs=&vs;desc.ps=&ps;desc.bs=&solid;desc.rs=&raster;desc.dss=&hidden;
        desc.pt=PrimitiveTopology::TRIANGLELIST;
        device->CreatePipelineState(&desc,&pso);
        if (!pso.IsValid()) return false;
    }
    auto& mask=view->hidden;
    if (!mask.IsValid() || mask.desc.width!=size.width || mask.desc.height!=size.height) {
        TextureDesc desc;
        desc.width=size.width;desc.height=size.height;
        desc.format=Format::R8G8B8A8_UNORM;
        desc.bind_flags=BindFlag::RENDER_TARGET|BindFlag::SHADER_RESOURCE;
        desc.layout=ResourceState::SHADER_RESOURCE;
        device->CreateTexture(&desc,nullptr,&mask);
        device->SetName(&mask,"ara_behind");
    }
    RenderPassImage targets[]={RenderPassImage::RenderTarget(&mask,RenderPassImage::LoadOp::CLEAR),RenderPassImage::DepthStencil(depth)};
    device->RenderPassBegin(targets,arraysize(targets),cmd);
    Viewport port;
    port.width=float(size.width);port.height=float(size.height);
    device->BindViewports(1,&port,cmd);
    Rect all{0,0,int(size.width),int(size.height)};
    device->BindScissorRects(1,&all,cmd);
    device->BindPipelineState(&pso,cmd);
    device->BindStencilRef(behind_stencil<<4,cmd);
    auto eye=camera; // held still, or its edges would tremble
    eye.jitter={};
    eye.UpdateCamera();
    const auto to_screen=eye.GetViewProjection();
    for (auto [id,color]:behind) {
        const size_t i=scene->objects.GetIndex(id);
        if (i==~size_t(0) || i>=scene->matrix_objects.size()) continue;
        auto& o=scene->objects[i];
        auto* mesh=scene->meshes.GetComponent(o.meshID);
        if (!mesh || !o.IsRenderable() || !eye.frustum.CheckBoxFast(scene->aabb_objects[i])) continue;
        const bool moved=mesh->so_pos.IsValid();
        XMMATRIX world=XMLoadFloat4x4(&scene->matrix_objects[i]);
        if (!moved && IsFormatUnorm(mesh->position_format)) mesh->aabb.unormRemap(world);
        struct {XMFLOAT4X4 to_screen; int positions; uint32_t color;} push;
        XMStoreFloat4x4(&push.to_screen,world*to_screen);
        push.positions=moved?mesh->so_pos.descriptor_srv:mesh->vb_pos_wind.descriptor_srv;
        push.color=color;
        device->PushConstants(&push,sizeof(push),cmd);
        device->BindIndexBuffer(&mesh->generalBuffer,mesh->GetIndexFormat(),mesh->ib.offset,cmd);
        uint32_t first,last;
        mesh->GetLODSubsetRange(o.lod,first,last);
        for (uint32_t s=first;s<last;++s) if (mesh->subsets[s].indexCount) device->DrawIndexed(mesh->subsets[s].indexCount,mesh->subsets[s].indexOffset,0,cmd);
    }
    device->RenderPassEnd(cmd);
    return true;
}

static struct {uint32_t map,color; vec2 middle,size;} shroud;
ARA void ara_shroud(uint32_t map,vec2 middle,vec2 size,uint32_t color) {shroud={map,color,middle,size};}
// Over the picture that is bound, in the viewport that is set.
static void draw_shroud(CommandList cmd) {
    auto* map=shroud.map?texture(shroud.map):nullptr;
    auto& depth=view->depthBuffer_Copy;
    if (!map || !map->resource.IsValid() || !depth.IsValid()) return;
    static Shader vs,ps;
    static PipelineState pso;
    if (!pso.IsValid()) {
        wi::renderer::LoadShader(ShaderStage::VS,vs,"araShroudVS.cso");
        wi::renderer::LoadShader(ShaderStage::PS,ps,"araShroudPS.cso");
        static BlendState over;
        auto& b=over.render_target[0];
        b.blend_enable=true;
        b.src_blend=Blend::SRC_ALPHA;b.dest_blend=Blend::INV_SRC_ALPHA;b.blend_op=BlendOp::ADD;
        b.src_blend_alpha=Blend::ZERO;b.dest_blend_alpha=Blend::ONE;b.blend_op_alpha=BlendOp::ADD;
        static RasterizerState raster;
        raster.cull_mode=CullMode::NONE;
        static DepthStencilState none;
        none.depth_enable=false;
        PipelineStateDesc desc;
        desc.vs=&vs;desc.ps=&ps;desc.bs=&over;desc.rs=&raster;desc.dss=&none;
        desc.pt=PrimitiveTopology::TRIANGLELIST;
        device->CreatePipelineState(&desc,&pso);
        if (!pso.IsValid()) return;
    }
    struct {XMFLOAT4X4 to_world; XMFLOAT4 area; int depth,map; uint32_t color;} push;
    push.to_world=camera.InvVP;
    push.area={shroud.middle.x-shroud.size.x/2,shroud.middle.y-shroud.size.y/2,1/shroud.size.x,1/shroud.size.y};
    push.depth=device->GetDescriptorIndex(&depth,SubresourceType::SRV);
    push.map=device->GetDescriptorIndex(&map->resource.GetTexture(),SubresourceType::SRV);
    push.color=shroud.color;
    device->BindPipelineState(&pso,cmd);
    device->PushConstants(&push,sizeof(push),cmd);
    device->Draw(3,0,cmd);
}

static void draw_highlight(CommandList cmd) {
    auto* depth=view->GetDepthStencil();
    auto& size=depth->GetDesc();
    if (size.sample_count>1) return;
    if (!highlight_mask.IsValid() || highlight_mask.desc.width!=size.width || highlight_mask.desc.height!=size.height) {
        TextureDesc desc;
        desc.width=size.width;desc.height=size.height;
        desc.format=Format::R8_UNORM;
        desc.bind_flags=BindFlag::RENDER_TARGET|BindFlag::SHADER_RESOURCE;
        desc.layout=ResourceState::SHADER_RESOURCE;
        device->CreateTexture(&desc,nullptr,&highlight_mask);
        device->SetName(&highlight_mask,"ara_highlight");
    }
    RenderPassImage targets[]={RenderPassImage::RenderTarget(&highlight_mask,RenderPassImage::LoadOp::CLEAR),RenderPassImage::DepthStencil(depth)};
    device->RenderPassBegin(targets,arraysize(targets),cmd);
    Viewport port;
    port.width=float(size.width);port.height=float(size.height);
    device->BindViewports(1,&port,cmd);
    Rect all{0,0,int(size.width),int(size.height)};
    device->BindScissorRects(1,&all,cmd);
    wi::image::Params fx;
    fx.enableFullScreen();
    fx.stencilRefMode=wi::image::STENCILREFMODE_USER;
    fx.stencilComp=wi::image::STENCILMODE_EQUAL;
    fx.stencilRef=highlight_stencil;
    wi::image::Draw(wi::texturehelper::getWhite(),fx,cmd);
    device->RenderPassEnd(cmd);
}

struct Rain {float amount=0; vec3 speed{0,-8.5f,0}; uint32_t color=0;};
static Rain rain;

// Drops fall relative to the camera, so driving through rain makes it come at you.
static void rain_pass(float dt,bool jumped) {
    auto &last=view->last,&moving=view->moving;
    auto& travel=view->travel;
    auto eye=camera.Eye;
    if (jumped) moving={};
    else if (dt>0) {
        XMVECTOR v=XMVector3ClampLength((XMLoadFloat3(&eye)-XMLoadFloat3(&last))/dt,0,150);
        XMStoreFloat3(&moving,XMVectorLerp(XMLoadFloat3(&moving),v,1-std::exp(-dt*20)));
    }
    last=eye;
    auto& passes=view->custom_post_processes;
    static Shader shader;
    if (rain.amount<=0) {passes.clear();return;}
    if (!shader.IsValid() && !wi::renderer::LoadShader(ShaderStage::CS,shader,"araRainCS.cso")) return;
    if (passes.empty()) {
        passes.resize(1);
        passes[0].name="Rain";
        passes[0].stage=wi::RenderPath3D::CustomPostprocess::Stage::BeforeTonemap;
        passes[0].computeshader=shader;
    }
    XMFLOAT3 fall{rain.speed.x-moving.x,rain.speed.y-moving.y,rain.speed.z-moving.z};
    travel=std::fmod(travel+dt*XMVectorGetX(XMVector3Length(XMLoadFloat3(&fall))),1126.4);
    passes[0].params0={fall.x,fall.y,fall.z,float(travel)};
    float color;
    std::memcpy(&color,&rain.color,sizeof color);
    passes[0].params1={rain.amount,float(std::fmod(elapsed_time,600.)),color,0};
}

// One in how many young light probes looks around in this picture. All of them would trace millions of rays while the camera races along or after it jumped, for each is young until it has looked 32 times. A probe comes with its
// cell at the edge of its grid, so the three coordinates of the cell tell when that was. See araProbes.hlsli and probe_pace in stage.py.
static uint32_t probe_turns(const XMFLOAT3& eye) {
    constexpr int count[3]={32,8,32}, looks=16; constexpr float metres[3]={1.25f,1,1.25f};
    static struct {int cell; float since;} rows[3][3][32]; static float clock[3]={},before=0; static uint32_t turns=1; static int jumped=0;
    const bool anew=scene->ddgi.frame_index==0; const float at[3]={eye.x,eye.y,eye.z}; float young=0;
    for (int s=0;s<3;++s) {
        float settled=1; clock[s]+=1.f/(turns<<s);
        for (int a=0;a<3;++a) {
            const int first=int(std::floor(at[a]/(metres[a]*(1<<2*s))+.5f))-count[a]/2; int old=0;
            for (int c=first;c<first+count[a];++c) {auto& r=rows[s][a][c&(count[a]-1)]; if (anew || r.cell!=c) r={c,clock[s]}; old+=clock[s]-r.since>=looks;}
            settled*=float(old)/count[a];
        }
        young+=(1-settled)/(1<<s);
    }
    if (anew || young-before>.6f) jumped=ray_tracing() ? 60 : 120; else if (jumped) --jumped; // a whole grid at once. Nobody notices a slow picture right after that, but everybody sees light that is not there yet
    before=young;
    const float rays=young*(32*8*32)*44,most=(!ray_tracing() ? 40000.f : wi::renderer::GetDDGIRayCount()<64 ? 40000.f : 80000.f)*(jumped ? 4 : 1);
    return turns=uint32_t(std::clamp(std::ceil(rays/most),1.f,16.f));
}
// How much the lamps around the viewer changed since the last picture, 0..1. Bounced light follows at once then, and keeps still otherwise, see ara_settle in araProbes.hlsli.
static float lamps_changed(float dt) {
    struct Lamp {float power;XMFLOAT3 at,way;bool sun;};
    static wi::unordered_map<Entity,Lamp> before;
    static float hurry=0; // above 1 it lasts for a while
    wi::unordered_map<Entity,Lamp> now;
    float all[2]={},other[2]={};
    auto gap=[](const XMFLOAT3& a,const XMFLOAT3& b) {return XMVectorGetX(XMVector3Length(XMLoadFloat3(&a)-XMLoadFloat3(&b)));};
    for (size_t i=0;i<scene->lights.GetCount();++i) {
        const auto& l=scene->lights[i];
        const bool sun=l.type==LightComponent::DIRECTIONAL;
        const float away=sun ? 0 : gap(l.position,camera.Eye)/8;
        const Lamp lamp={l.intensity*std::max({l.color.x,l.color.y,l.color.z})/(1+away*away),l.position,l.direction,sun};
        const auto it=before.find(scene->lights.GetEntity(i));
        const float was=it==before.end() ? 0 : it->second.power;
        all[sun]+=std::max(lamp.power,was);
        other[sun]+=std::abs(lamp.power-was);
        if (was>0) other[sun]+=std::min(lamp.power,was)*std::min(1.f,(sun ? 0 : gap(lamp.at,it->second.at)/2)+gap(lamp.way,it->second.way));
        now[scene->lights.GetEntity(i)]=lamp;
    }
    for (const auto& [id,lamp]:before) if (!now.count(id)) {all[lamp.sun]+=lamp.power;other[lamp.sun]+=lamp.power;}
    before=std::move(now);
    float most=0;
    for (int k=0;k<2;++k) if (all[k]>0) most=std::max(most,other[k]/all[k]);
    hurry=std::max(hurry*std::exp(-2.5f*dt),std::clamp(4*(1.5f*most-.03f),0.f,4.f));
    return std::min(hurry,1.f);
}

// Clouds keep what the wind did to them when it turns or drops. What repeats in araClouds.hlsli repeats every 48 km and 3200 seconds.
static void carry_clouds(float dt) {
    clouds.x=std::fmod(clouds.x+clouds.wind.x*dt,48000.);clouds.z=std::fmod(clouds.z+clouds.wind.y*dt,48000.);
    clouds.far+=std::hypot(clouds.wind.x,clouds.wind.y)*dt;
    if (auto* w=scene->weathers.GetComponent(weather_entity))
        w->volumetricCloudParameters.layerFirst.gradientSmall={float(clouds.x),float(clouds.z),float(clouds.far),float(std::fmod(elapsed_time,3200.))};
}

// Everything one view needs before it is drawn. True while its light has to follow at once.
static bool look_ahead(float dt) {
    place_camera();
    view->PreUpdate();
    if (!lens.cut && !view->cut) view->camera_previous=view->drawn;
    globals.time=float(std::fmod(elapsed_time,3600.));
    globals.dt=dt;
    globals.eye=lv(camera.Eye);
    globals.pixel=2*std::tan(camera.fov*.5f)/frame_height()/std::max(.1f,view->resolutionScale);
    view->room.again|=lens.cut || view->cut;
    view->room.tell();
    rain_pass(dt,lens.cut || view->cut);
    view->setEyeAdaptionRate(ara::painting_truth() ? 0.f : view->settle>0 ? 1000.f : view->exposure_rate);
    auto& flash=scene->weather.rain_color;
    bool now=view->settle>0 || lens.cut || view->cut || flash.x+flash.y+flash.z>0;
    if (view->settle>0) --view->settle;
    if (lens.cut || view->cut) {
        view->temporalAAResources.frame=0;
        view->volumetriccloudResources.frame=0;
        view->fsr2Resources.fsr2_constants.frameIndex=0;
        view->cut=false;
        lens.cut=0;
        view->settle=std::max(view->settle,3);
    }
    return now;
}

// Called while the frame is recorded, see surroundings in renderer.py. The probes of the bounced light must be there, for the rays read them and need the same scene.
Once& ara::once_of(const wi::RenderPath3D& path) {return static_cast<const View&>(path).once;}
Wet& ara::wet_of(const wi::RenderPath3D& path) {return static_cast<const View&>(path).wet;}
void ara::trace_room(const wi::RenderPath3D& path,CommandList cmd) {
    auto& own=static_cast<const View&>(path); // there are no others
    if (wi::renderer::GetDDGIEnabled()) own.room.trace(*own.scene,own.camera->Eye,cmd);
}
bool ara::mirrors_fast(const wi::RenderPath3D& path) {return static_cast<const View&>(path).picture.reflections==3;}

// Lit once per pixel, unless the picture shows its lines
static void choose_way() {
    static const bool off=[] {auto* s=getenv("ARA_ONCE");return s && !std::strcmp(s,"0");}(); // to compare
    view->setVisibilityComputeShadingEnabled(!off && !wi::renderer::IsWireRender());
}

static bool veiled=false;
ARA void ara_veil(int on) {veiled=on!=0;}
// Where the particles of an emitter can be: around every place that has put some out for as long as these live, as far as they fly
struct Plume { wi::primitive::AABB now,before; float age=0; };
static std::unordered_map<Entity,Plume> plumes;
static void spread_plume(Entity id,const wi::EmittedParticleSystem& p,const XMFLOAT4X4& world) {
    using wi::primitive::AABB;
    const auto* mesh=scene->meshes.GetComponent(p.meshID);
    bool body=mesh || p.IsVolumeEnabled();
    auto m=XMLoadFloat4x4(&world);
    AABB box=body?(mesh?mesh->aabb:AABB(XMFLOAT3(-1,-1,-1),XMFLOAT3(1,1,1))).transform(m):AABB(XMFLOAT3(world._41,world._42,world._43),XMFLOAT3(world._41,world._42,world._43));
    float scale=std::max(1.f,XMVectorGetX(XMVector3Length(m.r[0]))), life=p.life*(1+p.random_life*.5f), speed=wi::math::Length(p.velocity)+std::abs(p.normal_factor)*(1+p.random_factor);
    float far=(speed*life+p.size*(1+p.random_factor)*std::max(1.f,p.scaleX))*(body?1:scale)+wi::math::Length(p.gravity)*life*life*.5f;
    auto& now=plumes[id].now;
    XMFLOAT3 low(box._min.x-far,box._min.y-far,box._min.z-far), high(box._max.x+far,box._max.y+far,box._max.z+far);
    now=AABB::Merge(now,AABB(low,high));
}
static void follow_plumes(float dt) {
    for (auto it=plumes.begin();it!=plumes.end();) if (scene->emitters.Contains(it->first)) ++it; else it=plumes.erase(it);
    for (size_t i=0;i<scene->emitters.GetCount();++i) {
        const auto& p=scene->emitters[i];
        if (p.IsPaused() || p.IsInactive()) continue;
        auto& plume=plumes[scene->emitters.GetEntity(i)];
        if ((plume.age+=dt)>p.life*(1+p.random_life*.5f)+.1f) { plume.before=plume.now; plume.now={}; plume.age=0; }
        if (p.count>0) spread_plume(scene->emitters.GetEntity(i),p,p.worldMatrix);
    }
}
// The shadow maps ask: smoke is only drawn into those it can reach, see coloured_maps in renderer.py
bool ara::plume_box(uint64_t id,wi::primitive::AABB& box) {
    auto it=plumes.find(id);
    if (it==plumes.end()) return false;
    box=wi::primitive::AABB::Merge(it->second.now,it->second.before);
    return box._min.x<=box._max.x;
}
static bool again=false;
ARA void ara_again() {again=true;}
ARA void ara_render(float dt) {
    using Clock=std::chrono::steady_clock;
    auto start=Clock::now();
    auto since=[&] {return std::chrono::duration<float,std::milli>(Clock::now()-start).count();};
    frame_dt=dt;
    elapsed_time+=dt;
    carry_clouds(dt);
    wi::renderer::SetGameSpeed(1);
    wi::profiler::BeginFrame();
    wi::eventhandler::FireEvent(wi::eventhandler::EVENT_THREAD_SAFE_POINT,0);
    if (LightRaysArrived()) {ara_settle();KeepPipelines(false);} // what was gathered without them is darkness
    flush_meshes();
    update_instances();
    sit(0);
    bool flashing=look_ahead(dt);
    {
        static int beat=0;
        wi::renderer::SetSkyBeat(flashing || view->retake>0 ? -1 : ++beat&0xffff);
    }
    if (view->retake>0 && --view->retake==0) for (size_t i=0;i<scene->probes.GetCount();++i) scene->probes[i].SetDirty();
    take_apart_now();
    {
        auto cmd=device->BeginCommandList();
        upload_textures(cmd);
        clear_canvases(cmd);
        draw_videos(cmd);
        upload_materials(cmd);
        draw_canvases(cmd);
        step_fluids(cmd);
        step_gases(cmd);
    }
    ribbons_drawn=std::move(ribbons);
    ribbons.clear();
    bool flat=flat_on();
    if (!flat) {
        for (auto& r:ribbons_drawn) wi::renderer::DrawTrail(r.get());
        if (!again) ++wi::renderer::ara_pictures;
        again=false;
        wi::renderer::SetDDGIBlendSpeed(lamps_changed(dt));
        wi::scene::new_turns=probe_turns(camera.Eye);
        scene->ddgi.grid_min=camera.Eye; // the probes of the bounced light lie around it, see araProbes.hlsli
        choose_way();
        view->Update(std::max(dt,1e-6f)); // the renderer takes no notice of new objects when no time passes at all
        view->PostUpdate();
        follow_plumes(dt);
        stats.update_ms=since();
        view->PreRender();
        view->Render();
        view->PostRender();
        view->drawn=camera;
        // The world has moved on once by now. The others only look at it, at the same moment.
        const float now[]={view->frameCB.time,view->frameCB.time_previous,view->frameCB.delta_time};
        for (viewer=1;viewer<seats();++viewer) {
            sit(viewer);
            look_ahead(dt);
            upload_globals(device->BeginCommandList());
            for (auto& r:ribbons_drawn) wi::renderer::DrawTrail(r.get());
            choose_way();
            view->Update(dt);
            view->PostUpdate();
            view->PreRender();
            view->frameCB.time=now[0];view->frameCB.time_previous=now[1];view->frameCB.delta_time=now[2];
            view->Render();
            view->PostRender();
            view->drawn=camera;
        }
        viewer=0;
        sit(0);
    } else stats.update_ms=since();

    auto cmd=device->BeginCommandList();
    wi::renderer::ProcessDeferredTextureRequests(cmd);
    if (flat) draw_flat(cmd); else keep_eyes(cmd);
    wi::image::SetCanvas(*view);
    auto blit=[&](const gpu::Texture& image,Rect to,wi::image::QUALITY quality,BLENDMODE mode=BLENDMODE_OPAQUE) {
        Viewport port;
        port.top_left_x=float(to.left);port.top_left_y=float(to.top);
        port.width=float(to.right-to.left);port.height=float(to.bottom-to.top);
        device->BindViewports(1,&port,cmd);
        device->BindScissorRects(1,&to,cmd);
        wi::image::Params fx;
        fx.blendFlag=mode;
        fx.quality=quality;
        fx.enableFullScreen();
        wi::image::Draw(&image,fx,cmd);
    };
    {
        auto range=wi::profiler::BeginRangeGPU("Interface",cmd);
        bool lines=!flat && !highlighted.empty();
        if (lines) draw_highlight(cmd);
        bool through=false;
        if (!flat) for (int i=0;i<seats();++i) {sit(i);through=draw_behind(cmd);}
        device->EventBegin("To the window",cmd);
        GetDevice()->RenderPassBegin(&final_image,cmd);
        if (flat) finish_flat(cmd);
        else {
            for (int i=0;i<seats();++i) {
                sit(i);
                blit(view->GetRenderResult3D(),frame,wi::image::QUALITY_LINEAR);
                if (!veiled) draw_shroud(cmd);
                if (through) blit(view->hidden,frame,wi::image::QUALITY_LINEAR,BLENDMODE_ALPHA);
            }
            sit(0);
        }
        device->RenderPassEnd(cmd);
        device->EventEnd(cmd);
        device->EventBegin("Interface",cmd);
        if (!veiled) draw_ui(cmd,flat || seats()>1?nullptr:view->GetGUIBlurredBackground(),lines?&highlight_mask:nullptr);
        device->EventEnd(cmd);
        wi::profiler::EndRange(range);
    }
    if (window && !veiled) {
        device->RenderPassBegin(&swap,cmd);
        blit(final_image,{0,0,out_width,out_height},wi::image::QUALITY_NEAREST);
        device->RenderPassEnd(cmd);
    }
    wi::profiler::EndFrame(cmd);
    device->SubmitCommandLists();
    taken_apart();
    wi::renderer::UpdateGPUSuballocator();
    wi::resourcemanager::UpdateStreamingResources(dt);
    clear_ui();
    stats.render_ms=since()-stats.update_ms;
    stats.cpu_ms=since();
}

ARA void ara_render_ui() {
    auto cmd=device->BeginCommandList();
    if (wi::renderer::GetShader(wi::enums::CSTYPE_GENERATEMIPCHAIN2D_FLOAT4)->IsValid()) wi::renderer::ProcessDeferredTextureRequests(cmd); // the smaller levels of loaded images
    upload_textures(cmd);
    wi::image::SetCanvas(*view);
    draw_ui(cmd,nullptr,nullptr);
    if (window) {
        Viewport port;
        port.width=float(out_width);port.height=float(out_height);
        Rect all={0,0,out_width,out_height};
        device->RenderPassBegin(&swap,cmd);
        device->BindViewports(1,&port,cmd);
        device->BindScissorRects(1,&all,cmd);
        wi::image::Params fx;
        fx.blendFlag=BLENDMODE_OPAQUE;
        fx.enableFullScreen();
        wi::image::Draw(&final_image,fx,cmd);
        device->RenderPassEnd(cmd);
    }
    device->SubmitCommandLists();
    clear_ui();
}

namespace ara {const gpu::Texture& target_image() {return final_image;}}

// A small RGBA copy of an image file for previews. Safe on any thread.
namespace ara {
bool small_image(const uint8_t* file,size_t size,int side,bool fit,uint8_t* rgba,int* width,int* height) {
    int w,h,n;
    auto* pixels=stbi_load_from_memory(file,int(size),&w,&h,&n,4);
    if (!pixels) return false;
    *width=w;*height=h;
    float sx=w/float(side),sy=h/float(side);
    if (fit) sx=sy=std::max(sx,sy);
    for (int y=0;y<side;++y) for (int x=0;x<side;++x) {
        // Centred, average of the covered pixels
        float left=(x-(side-w/sx)*.5f)*sx,top=(y-(side-h/sy)*.5f)*sy;
        int x0=int(std::floor(left)),y0=int(std::floor(top)),x1=std::max(x0+1,int(left+sx)),y1=std::max(y0+1,int(top+sy));
        uint32_t sum[4]={},count=0;
        int skip=std::max(1,int(std::min(sx,sy)/4));
        for (int j=std::max(0,y0);j<std::min(h,y1);j+=skip) for (int i=std::max(0,x0);i<std::min(w,x1);i+=skip,++count)
            for (int c=0;c<4;++c) sum[c]+=pixels[(size_t(j)*w+i)*4+c];
        for (int c=0;c<4;++c) rgba[(y*side+x)*4+c]=uint8_t(count?sum[c]/count:0);
    }
    stbi_image_free(pixels);
    return true;
}
}
ARA void ara_grade(const uint32_t* cube,int side) {
    grading={};
    if (cube) {
        gpu::TextureDesc desc;
        desc.type=gpu::TextureDesc::Type::TEXTURE_3D;
        desc.width=desc.height=desc.depth=uint32_t(side);
        desc.format=gpu::Format::R10G10B10A2_UNORM;
        desc.bind_flags=gpu::BindFlag::SHADER_RESOURCE;
        gpu::SubresourceData data;
        data.data_ptr=cube;data.row_pitch=uint32_t(side*4);data.slice_pitch=uint32_t(side*side*4);
        gpu::Texture t;
        if (device->CreateTexture(&desc,&data,&t)) grading.SetTexture(t);
    }
    scene->weather.colorGradingMap=grading;
}
ARA int ara_image(const char* path,uint8_t* rgba,int* width,int* height) {
    wi::vector<uint8_t> file;
    int parts=0;
    if (!wi::helper::FileRead(path,file)) return 0;
    if (!rgba) return stbi_info_from_memory(file.data(),int(file.size()),width,height,&parts);
    auto* data=stbi_load_from_memory(file.data(),int(file.size()),width,height,&parts,4);
    if (!data) return 0;
    std::memcpy(rgba,data,size_t(*width)*size_t(*height)*4);
    stbi_image_free(data);
    return 1;
}
ARA int ara_image_small(const char* path,int side,uint8_t* rgba,int* width,int* height) {
    wi::vector<uint8_t> file;
    return wi::helper::FileRead(path,file) && small_image(file.data(),file.size(),side,true,rgba,width,height);
}

ARA const uint8_t* ara_image_read(const char* path,int* width,int* height) {
    static uint8_t* last=nullptr;
    if (last) stbi_image_free(last);
    last=nullptr;
    wi::vector<uint8_t> file;
    int n;
    if (wi::helper::FileRead(path,file)) last=stbi_load_from_memory(file.data(),int(file.size()),width,height,&n,4);
    return last;
}

ARA void ara_highlight(const uint64_t* objects,int count) {
    auto before=std::move(highlighted);
    highlighted.assign(objects,objects+count);
    for (auto id:before) mark(id);
    for (auto id:highlighted) mark(id);
}
namespace wi {extern bool ara_keep_light;extern gpu::Texture ara_light;}
ARA void ara_keep_light(int on) {wi::ara_keep_light=on!=0;}
ARA void ara_look(int what) {wi::renderer::ara_look=std::clamp(what,0,5);}
ARA void ara_seed(int which) {wi::renderer::ara_seed=which&1023;}
ARA void ara_wireframe(int on) {wi::renderer::SetWireframeMode(on?wi::renderer::WIREFRAME_OVERLAY:wi::renderer::WIREFRAME_DISABLED);}

// The renderer writes JPEG at quality 100, which is five times as much for an agent to receive as what the eye can tell apart.
static int save_picture(const wi::vector<uint8_t>& data,const gpu::TextureDesc& desc,const char* path) {
    std::string name=path;
    if (name.size()<4 || name.compare(name.size()-4,4,".jpg") || desc.format!=gpu::Format::R8G8B8A8_UNORM) return wi::helper::saveTextureToFile(data,desc,path)?1:0;
    wi::vector<uint8_t> file;
    stbi_write_jpg_to_func([](void* to,void* bytes,int size) {auto& all=*static_cast<wi::vector<uint8_t>*>(to);auto* from=static_cast<uint8_t*>(bytes);all.insert(all.end(),from,from+size);},&file,int(desc.width),int(desc.height),4,data.data(),92);
    return wi::helper::FileWrite(path,file.data(),file.size())?1:0;
}

ARA int ara_capture(const char* path) {
    device->WaitForGPU();
    wi::vector<uint8_t> data;
    if (!wi::helper::saveTextureToMemory(final_image,data)) return 0;
    auto format=final_image.desc.format;
    if (format==gpu::Format::R8G8B8A8_UNORM || format==gpu::Format::B8G8R8A8_UNORM) for (size_t i=3;i<data.size();i+=4) data[i]=255;
    return save_picture(data,final_image.desc,path);
}

ARA int ara_image_save(const char* path,const uint8_t* rgba,int width,int height) {
    gpu::TextureDesc d;d.width=uint32_t(width);d.height=uint32_t(height);d.format=gpu::Format::R8G8B8A8_UNORM;
    wi::vector<uint8_t> data(rgba,rgba+size_t(width)*size_t(height)*4);
    return save_picture(data,d,path);
}

ARA int ara_capture_buffer(const char* name,const char* path) {
    std::string n=name;
    const gpu::Texture* t=nullptr;
    if (n=="hdr") t=&wi::ara_light;
    else if (n=="depth") t=&view->depthBuffer_Copy;
    else if (n=="ao") t=&view->rtAO;
    else if (n=="velocity") t=&view->rtVelocity;
    else if (n=="gi") t=view->getRaytracedDiffuseEnabled()?&view->rtRaytracedDiffuse:&view->rtSSGI;
    else if (n=="shadow") t=&view->rtShadow;
    else if (n=="reflections") t=&view->rtSSR;
    if (!t || !t->IsValid()) {fail("No such buffer in this frame: "+n);return 0;}
    device->WaitForGPU();
    if (n!="velocity") return wi::helper::saveTextureToFile(*t,path)?1:0;
    // Grey is still. Red is movement to the right and green downwards, 8 steps of 255 for each pixel.
    wi::vector<uint8_t> data;
    if (!wi::helper::saveTextureToMemory(*t,data)) return 0;
    auto* half=reinterpret_cast<const XMHALF2*>(data.data());
    std::vector<uint8_t> picture(size_t(t->desc.width)*t->desc.height*4);
    for (size_t i=0;i<picture.size()/4;++i) {
        XMFLOAT2 v;XMStoreFloat2(&v,XMLoadHalf2(&half[i]));
        const float step[2]={-v.x*float(t->desc.width)*8+128,-v.y*float(t->desc.height)*8+128};
        for (int c=0;c<4;++c) picture[i*4+size_t(c)]=c<2?uint8_t(std::clamp(step[c],0.f,255.f)):c==2?128:255;
    }
    wi::vector<uint8_t> file;
    gpu::TextureDesc desc;
    desc.width=t->desc.width;desc.height=t->desc.height;desc.format=gpu::Format::R8G8B8A8_UNORM;
    data.assign(picture.begin(),picture.end());
    return wi::helper::saveTextureToMemoryFile(data,desc,"PNG",file) && wi::helper::FileWrite(path,file.data(),file.size())?1:0;
}

ARA int ara_flaws(int* x,int* y) {
    const auto& t=flat_on()?flat_picture():view->rtMain;
    *x=*y=-1;
    if (!t.IsValid() || t.desc.format!=gpu::Format::R16G16B16A16_FLOAT) return 0;
    wi::vector<uint8_t> data;
    device->WaitForGPU();
    if (!wi::helper::saveTextureToMemory(t,data)) return 0;
    auto* p=reinterpret_cast<const uint16_t*>(data.data());
    int bad=0;
    for (size_t i=0,n=size_t(t.desc.width)*t.desc.height;i<n;++i)
        if (((p[i*4]&0x7c00)==0x7c00 || (p[i*4+1]&0x7c00)==0x7c00 || (p[i*4+2]&0x7c00)==0x7c00) && ++bad==1) {*x=int(i%t.desc.width);*y=int(i/t.desc.width);}
    return bad;
}

ARA const uint8_t* ara_pixels(int* width,int* height) {
    static wi::vector<uint8_t> data;
    data.clear();
    device->WaitForGPU();
    *width=out_width;*height=out_height;
    return wi::helper::saveTextureToMemory(final_image,data)?data.data():nullptr;
}

ARA void ara_stats(AraStats* out) {
    stats.gpu_ms=0;
    profile_text(&stats.gpu_ms);
    stats.objects=int(view->visibility_main.visibleObjects.size());
    stats.lights=int(view->visibility_main.visibleLights.size());
    stats.bodies=active_bodies();
    stats.voices=active_voices();
    auto memory=device->GetMemoryUsage();
    stats.vram=memory.usage;stats.vram_budget=memory.budget;
    *out=stats;
}
ARA const char* ara_profile() {static std::string text;text=profile_text(nullptr);return text.c_str();}
ARA int ara_adapter_shared() {return device->GetAdapterType()==AdapterType::IntegratedGpu;}
ARA const char* ara_adapter() {static std::string n;n=device->GetAdapterName();return n.c_str();}
ARA void ara_wait_gpu() {device->WaitForGPU();}
ARA int ara_shader_errors() {return int(wi::renderer::GetShaderErrorCount());}
ARA const char* ara_log_drain() {
    std::scoped_lock hold(log_lock);
    auto all=wi::backlog::getText();
    log_text=all.size()>log_read?all.substr(log_read):std::string{};
    log_read=all.size();
    return log_text.c_str();
}

// ---- objects
static Entity make_entity() {
    auto e=wi::ecs::CreateEntity();
    scene->transforms.Create(e);
    scene->layers.Create(e);
    return e;
}

static std::unordered_map<uint64_t,uint64_t> inverted; // things of negative size, and the mesh they would show otherwise
ARA void ara_mesh_tidy() {sweep_meshes(inverted);}
ARA uint64_t ara_object_create(uint64_t mesh) {
    auto e=make_entity();
    scene->objects.Create(e).meshID=mesh;
    return e;
}
// What has a negative size shows its mesh turned round, see turned_round. This remembers the mesh it was given.
void ara::set_mesh(uint64_t id,uint64_t mesh) {
    auto* o=scene->objects.GetComponent(id);
    if (!o) return;
    if (auto it=inverted.find(id);it!=inverted.end()) {it->second=mesh;mesh=turned_round(mesh);}
    o->meshID=mesh;o->lod=0;
}
void ara::face(uint64_t id,const XMFLOAT4X4& w) {
    bool negative=w._11*(w._22*w._33-w._23*w._32)-w._12*(w._21*w._33-w._23*w._31)+w._13*(w._21*w._32-w._22*w._31)<0;
    auto it=inverted.find(id);
    if (negative==(it!=inverted.end())) return;
    auto* o=scene->objects.GetComponent(id);
    if (!o) return;
    if (negative) {inverted[id]=o->meshID;o->meshID=turned_round(o->meshID);}
    else {o->meshID=it->second;inverted.erase(it);}
    o->lod=0;
}
ARA void ara_object_mesh(uint64_t id,uint64_t mesh) {set_mesh(id,mesh);}
static float lod_shift;
ARA void ara_object_set(uint64_t id,const AraObject* v) {
    auto* o=scene->objects.GetComponent(id);
    if (!o) return;
    o->color=xm(v->color);
    o->color.w*=1-std::clamp(v->fade,0.f,1.f);
    o->emissiveColor=xm(v->emissive);
    o->rimHighlightColor={v->rim.x,v->rim.y,v->rim.z,1};
    o->rimHighlightFalloff=v->rim.w>0?v->rim.w:8;
    o->draw_distance=v->draw_distance>0?v->draw_distance:std::numeric_limits<float>::max();
    o->lod_bias=v->lod_bias+lod_shift;
    o->SetRenderable(!(v->flags&1));
    o->SetCastShadow(!(v->flags&2));
    o->SetForeground(v->flags&4);
    o->SetNotVisibleInReflections(v->flags&8);
    o->SetWetmapEnabled(false); // AraWeather wets surfaces
    o->SetNotVisibleInMainCamera(v->flags&32);
    o->_flags=(o->_flags&~(7u<<29))|(v->flags&64?1u<<29:0)|(v->flags>>8&3)<<30; // see sky_probe and seats in renderer.py
    if (v->behind>>24) behind[id]=v->behind; else behind.erase(id);
    mark(id);
}

ARA void ara_remove(uint64_t id) {
    if (!id) return;
    if (scene->objects.Contains(id)) {inverted.erase(id);behind.erase(id);scene->Entity_Remove(id,false,false);return;} // order only matters for lights
    forget_twin(id);
    release_instance(id);
    forget_material(id);
    forget_shape(id);
    eyes.erase(id);
    scene->Entity_Remove(id,true,true);
}
ARA void ara_remove_many(int count,const uint64_t* ids) {
    for (int i=0;i<count;++i) {inverted.erase(ids[i]);scene->objects.Remove(ids[i]);scene->transforms.Remove(ids[i]);scene->layers.Remove(ids[i]);}
}
ARA void ara_scatter(uint64_t mesh,int count,const mat4* world,const AraObject* look,uint64_t* out) {
    for (int i=0;i<count;++i) {
        out[i]=ara_object_create(mesh);
        ara_object_set(out[i],look);
        auto* t=scene->transforms.GetComponent(out[i]);
        t->world=xm(world[i]);
        t->SetDirty(false);
        face(out[i],t->world);
    }
}

// The renderer's panels shine along -Z, unlike its other lights. This turns one into the other and back.
static void turn_panel(XMFLOAT4X4& w) {
    XMFLOAT4X4 m=w;
    w._11=-m._11;w._12=-m._12;w._13=-m._13;
    w._21=m._31;w._22=m._32;w._23=m._33;
    w._31=m._21;w._32=m._22;w._33=m._23;
}
ARA void ara_transforms(int count,const uint64_t* ids,const mat4* world) {
    for (int i=0;i<count;++i) if (auto* t=scene->transforms.GetComponent(ids[i])) {
        auto& w=t->world;
        w=xm(world[i]);
        t->SetDirty(false);
        face(ids[i],w);
        // The renderer's decals reach one unit to each side, ours are unit boxes
        if (scene->decals.Contains(ids[i])) for (int r=0;r<3;++r) for (int c=0;c<3;++c) w.m[r][c]*=.5f;
        if (auto* l=scene->lights.GetComponent(ids[i])) { // the renderer's lights shine along -Y, everything here faces +Z
            XMFLOAT4X4 m=w;
            w._21=-m._31;w._22=-m._32;w._23=-m._33;
            w._31=m._21;w._32=m._22;w._33=m._23;
            if (l->type==LightComponent::RECTANGLE) turn_panel(w);
        }
    }
}
ARA void ara_transform_get(uint64_t id,mat4* world) {
    if (auto* t=scene->transforms.GetComponent(id)) std::memcpy(world,&t->world,sizeof *world);
}

// Clouds dim the sun and take its colour: what it is on a clear day, and the share that comes through now.
struct Sun {float power;XMFLOAT3 color;};
static std::unordered_map<uint64_t,Sun> suns;
static float sun_share=1;
static void veil(LightComponent& l,const Sun& sun) {
    float grey=sun.color.x*.3f+sun.color.y*.55f+sun.color.z*.15f,k=(1-sun_share)*.9f;
    l.color={wi::math::Lerp(sun.color.x,grey,k),wi::math::Lerp(sun.color.y,grey,k),wi::math::Lerp(sun.color.z,grey,k)};
    l.intensity=sun.power*sun_share;
}
static void dim_suns(float share) {
    sun_share=share;
    for (auto& [id,sun]:suns) if (auto* l=scene->lights.GetComponent(id)) veil(*l,sun);
}
ARA uint64_t ara_light_create() {
    auto e=make_entity();
    scene->lights.Create(e);
    return e;
}
ARA void ara_light_set(uint64_t id,const AraLight* v) {
    auto* l=scene->lights.GetComponent(id);
    if (!l) return;
    static constexpr LightComponent::LightType types[]={LightComponent::DIRECTIONAL,LightComponent::POINT,LightComponent::SPOT,LightComponent::RECTANGLE};
    const auto type=types[std::clamp(v->type,0,3)];
    if ((type==LightComponent::RECTANGLE)!=(l->type==LightComponent::RECTANGLE)) if (auto* at=scene->transforms.GetComponent(id)) turn_panel(at->world);
    l->type=type;
    l->color=xm(v->color);l->intensity=v->intensity;l->range=v->range;
    l->innerConeAngle=v->inner;l->outerConeAngle=v->outer;
    l->radius=v->radius;l->length=v->width;l->height=v->height;
    l->volumetric_boost=v->volumetric;
    l->SetCastShadow(v->flags&1);l->SetVolumetricsEnabled(v->flags&2);l->SetVisualizerEnabled(v->flags&4);l->SetVolumetricCloudsEnabled(v->flags&8);
    if (l->type==LightComponent::DIRECTIONAL) { l->cascade_distances={4,11,33,130,700};veil(*l,suns[id]={v->intensity,l->color}); }
    else suns.erase(id);
    auto* m=scene->materials.GetComponent(id);
    if (v->mask) {
        if (!m) m=&scene->materials.Create(id);
        if (auto* t=texture(v->mask)) m->textures[MaterialComponent::BASECOLORMAP].resource=t->resource;
        m->SetDirty();
    } else if (m) scene->materials.Remove(id);
}

ARA uint64_t ara_decal_create() {
    auto e=make_entity();
    scene->decals.Create(e);
    scene->materials.Create(e);
    return e;
}
ARA void ara_decal_set(uint64_t id,const AraDecal* v) {
    auto* d=scene->decals.GetComponent(id);
    auto* m=scene->materials.GetComponent(id);
    if (!d || !m) return;
    d->SetBaseColorOnlyAlpha(v->flags&1);
    d->slopeBlendPower=v->slope;
    m->baseColor=xm(v->color);
    m->emissiveColor={v->color.x,v->color.y,v->color.z,v->emissive};
    m->texMulAdd=xm(v->uv);
    m->normalMapStrength=v->normal;
    m->displacementMapping=v->parallax;
    static constexpr int slot[]={MaterialComponent::BASECOLORMAP,MaterialComponent::NORMALMAP,MaterialComponent::SURFACEMAP,MaterialComponent::DISPLACEMENTMAP};
    for (int i=0;i<4;++i) {auto* t=texture(v->maps[i]);m->textures[slot[i]].resource=t?t->resource:wi::Resource{};}
    m->SetDirty();
}

// ---- particles and grass
ARA uint64_t ara_emitter_create(const AraEmitter* v) {
    auto e=make_entity();
    auto& p=scene->emitters.Create(e);
    p.SetMaxParticleCount(uint32_t(std::max(1,v->max)));
    p.count=0;
    scene->materials.Create(e);
    ara_emitter_set(e,v);
    return e;
}
ARA void ara_emitter_set(uint64_t id,const AraEmitter* v) {
    auto* p=scene->emitters.GetComponent(id);
    if (!p) return;
    if (p->GetMaxParticleCount()!=uint32_t(v->max)) p->SetMaxParticleCount(uint32_t(std::max(1,v->max)));
    p->count=v->rate;p->life=v->life;p->random_life=v->life_random;
    p->size=v->size;p->random_factor=v->random;
    p->scaleX=v->stretch_x;p->scaleY=v->stretch_y;p->rotation=v->spin;p->motionBlurAmount=v->motion_blur;
    p->mass=v->mass;p->drag=v->drag;p->restitution=v->bounce;p->random_color=v->color_random;
    if (p->opacityCurveControlPeakStart!=v->fade_in || p->opacityCurveControlPeakEnd!=v->fade_out) p->SetOpacityCurveControl(v->fade_in,v->fade_out);
    p->velocity=xm(v->velocity);p->gravity=xm(v->gravity);p->normal_factor=v->normal_speed;
    static constexpr wi::EmittedParticleSystem::PARTICLESHADERTYPE types[]={wi::EmittedParticleSystem::SOFT,wi::EmittedParticleSystem::SOFT_DISTORTION,
        wi::EmittedParticleSystem::SIMPLE,wi::EmittedParticleSystem::SOFT_LIGHTING};
    p->shaderType=types[std::clamp(v->shader,0,3)];
    p->SetDepthCollisionEnabled(v->flags&1);p->SetSorted(v->flags&2);p->SetSPHEnabled(v->flags&4);
    p->SetVolumeEnabled(v->flags&8);p->SetFrameBlendingEnabled(v->flags&16);p->SetPaused(v->flags&32);
    p->framesX=uint32_t(std::max(1,v->columns));p->framesY=uint32_t(std::max(1,v->rows));
    p->frameCount=uint32_t(std::max(1,v->frames));p->frameRate=v->frame_rate;
    p->meshID=v->mesh;
    if (auto* m=scene->materials.GetComponent(id)) {
        copy_material(v->material,*m);
        // Lit pictures without a relief are haze and get their light at the corners, see araHaze.hlsli.
        bool haze=v->shader==3 && !(v->flags&64) && !m->textures[MaterialComponent::NORMALMAP].resource.IsValid();
        m->userdata.w=(v->flags>>6&3)|(haze?4u:0)|uint32_t(std::clamp(v->turn,0.f,1.f)*255)<<8; // read by the particle shaders
        m->shadingRate=haze || (v->flags&64) ? ShadingRate::RATE_2X2 : ShadingRate::RATE_1X1; // both are soft: nobody can see that four pixels share their light
    }
}
ARA void ara_emitter_burst(uint64_t id,int count,const mat4* world,vec4 color) {
    if (auto* p=scene->emitters.GetComponent(id)) { p->Burst(count,xm(*world),wi::Color::fromFloat4(xm(color))); if (count>0) spread_plume(id,*p,xm(*world)); }
}

static void apply_grass(Entity e,const AraGrass* v,const float* lengths,int count) {
    auto* h=scene->hairs.GetComponent(e);
    if (!h) return;
    bool rebuild=h->strandCount!=uint32_t(v->strands) || h->segmentCount!=uint32_t(v->segments) || h->billboardCount!=uint32_t(v->billboards);
    h->strandCount=uint32_t(v->strands);h->segmentCount=uint32_t(std::max(1,v->segments));h->billboardCount=uint32_t(std::max(1,v->billboards));
    h->randomSeed=uint32_t(v->seed);h->length=v->length;h->width=v->width;h->stiffness=v->stiffness;h->drag=v->drag;
    h->gravityPower=v->gravity;h->randomness=v->random;h->uniformity=v->uniformity;h->viewDistance=v->distance;h->meshID=v->mesh;
    h->SetCameraBendEnabled(v->flags&1);
    if (lengths) {h->vertex_lengths.assign(lengths,lengths+count);rebuild=true;}
    h->atlas_rects.clear();
    int columns=std::max(1,v->atlas_columns),rows=std::max(1,v->atlas_rows);
    if (columns*rows>1) for (int y=0;y<rows;++y) for (int x=0;x<columns;++x) {
        auto& r=h->atlas_rects.emplace_back();
        r.texMulAdd={1.f/columns,1.f/rows,float(x)/columns,float(y)/rows};
    }
    if (rebuild) h->SetDirty();
    if (auto* m=scene->materials.GetComponent(e)) copy_material(v->material,*m);
}
ARA uint64_t ara_grass_create(const AraGrass* v,const float* lengths,int count) {
    flush_meshes();
    auto e=make_entity();
    scene->hairs.Create(e);
    scene->materials.Create(e);
    apply_grass(e,v,lengths,count);
    return e;
}
ARA void ara_grass_set(uint64_t id,const AraGrass* v,const float* lengths,int count) {apply_grass(id,v,lengths,count);}

ARA uint64_t ara_probe_create(vec3 position,vec3 extent,int resolution,int realtime) {
    auto e=make_entity();
    auto& t=*scene->transforms.GetComponent(e);
    t.translation_local=xm(position);
    t.scale_local=xm(extent); // half of the size
    t.UpdateTransform();
    auto& p=scene->probes.Create(e);
    p.resolution=uint32_t(resolution);
    p.SetRealTime(realtime);
    p.SetMSAA(!realtime);
    p.CreateRenderData();
    return e;
}
ARA void ara_probe_refresh(uint64_t id) {if (auto* p=scene->probes.GetComponent(id)) p->SetDirty();}
ARA uint64_t ara_force_create(int kind,float strength,float range) {
    auto e=make_entity();
    auto& f=scene->forces.Create(e);
    f.type=kind?ForceFieldComponent::Type::Plane:ForceFieldComponent::Type::Point;
    f.gravity=strength;f.range=range;
    return e;
}
ARA uint64_t ara_collider_create(int shape,float radius,vec3 offset,vec3 tail) {
    auto e=make_entity();
    auto& c=scene->colliders.Create(e);
    static constexpr ColliderComponent::Shape shapes[]={ColliderComponent::Shape::Sphere,ColliderComponent::Shape::Capsule,ColliderComponent::Shape::Plane};
    c.shape=shapes[std::clamp(shape,0,2)];
    c.radius=radius;c.offset=xm(offset);c.tail=xm(tail);
    c.SetGPUEnabled(true);c.SetCPUEnabled(true);
    return e;
}

ARA void ara_ribbon(const AraRibbonPoint* points,int count,uint32_t image,int additive,float soften,vec4 uv) {
    if (count<2) return;
    auto r=std::make_unique<wi::TrailRenderer>();
    r->points.reserve(size_t(count));
    // The curve through the points falls apart where two of them share a place, so the later one stands for both
    for (int i=0;i<count;++i) {
        const auto& p=points[i];
        if (!r->points.empty()) {
            const auto& q=r->points.back().position;
            const float x=p.position.x-q.x,y=p.position.y-q.y,z=p.position.z-q.z,near_by=std::max(.002f,p.width*.02f);
            if (x*x+y*y+z*z<near_by*near_by) {if (i==count-1&&r->points.size()>1) r->points.pop_back(); else continue;}
        }
        r->AddPoint(xm(p.position),p.width,xm(p.color));
    }
    if (r->points.size()<2) return;
    r->subdivision=count>100?2:4;
    r->blendMode=additive?BLENDMODE_ADDITIVE:BLENDMODE_ALPHA;
    r->depth_soften=soften;
    r->texMulAdd=xm(uv);
    if (auto* t=texture(image)) r->texture=t->resource.GetTexture();
    ribbons.push_back(std::move(r));
}
ARA void ara_line(vec3 a,vec3 b,vec4 color,int depth) {
    if (flat_on()) {flat_line(a,b,color);return;}
    wi::renderer::RenderableLine l;
    l.start=xm(a);l.end=xm(b);l.color_start=l.color_end=xm(color);
    wi::renderer::DrawLine(l,depth);
}

// ---- camera
ARA void ara_camera(const AraCamera* v) {
    int cut=lens.cut|v->cut;
    lens=*v;
    lens.cut=cut;
    place_camera();
}
ARA void ara_seat(int index) {sit(std::clamp(index,0,seats()-1));}
// The picture shakes by less than a pixel for smooth edges. What is drawn over it must not shake along.
ARA void ara_project(int count,const vec3* world,vec3* screen) {
    auto matrix=camera.GetViewProjection();
    auto flat=camera.GetView();
    for (int i=0;i<count;++i) {
        auto p=XMVectorSet(world[i].x,world[i].y,world[i].z,1);
        auto c=XMVector4Transform(p,matrix);
        float w=XMVectorGetW(c),depth=XMVectorGetZ(XMVector4Transform(p,flat));
        float d=std::abs(w)>1e-6f?1/w:0;
        screen[i]={frame.left+((XMVectorGetX(c)*d-camera.jitter.x)*.5f+.5f)*frame_width(),frame.top+(.5f-(XMVectorGetY(c)*d-camera.jitter.y)*.5f)*frame_height(),depth};
    }
}
ARA void ara_unproject(vec2 pixel,vec3* origin,vec3* direction) {
    float x=(pixel.x-frame.left)/frame_width()*2-1+camera.jitter.x,y=1-(pixel.y-frame.top)/frame_height()*2+camera.jitter.y;
    auto inverse=camera.GetInvViewProjection();
    auto a=XMVector3TransformCoord(XMVectorSet(x,y,1,1),inverse),b=XMVector3TransformCoord(XMVectorSet(x,y,.0001f,1),inverse);
    XMFLOAT3 o,d;
    XMStoreFloat3(&o,a);
    XMStoreFloat3(&d,XMVector3Normalize(b-a));
    *origin=lv(o);*direction=lv(d);
}

// ---- weather
ARA void ara_weather(const AraWeather* v) {
    auto& w=*scene->weathers.GetComponent(weather_entity);
    w.SetRealisticSky(v->sky==1);
    w.SetRealisticSkyAerialPerspective(v->sky==1);
    w.SetRealisticSkyHighQuality(v->sky==1);
    w.SetRealisticSkyReceiveShadow(false);
    if (panorama_id!=(v->sky==2?v->panorama:0)) {
        panorama_id=v->sky==2?v->panorama:0;
        auto* t=texture(panorama_id);
        w.skyMap=t?t->resource:wi::Resource{};
        w.skyMapName=t?"panorama":"";
    }
    w.sky_rotation=v->panorama_angle;
    w.horizon=xm(v->horizon);w.zenith=xm(v->zenith);w.ambient=xm(v->ambient);
    w.skyExposure=v->exposure;w.stars=v->stars;
    w.SetOverrideFogColor(v->fog_tinted>=1);
    w.rain_splash_scale=v->fog_tinted; // for fogHF: how much of its own colour the fog has already
    if (v->fog_tinted>0) w.horizon=xm(v->fog_color);
    w.fogStart=v->fog_start;w.fogDensity=v->fog_density;
    w.SetHeightFog(v->fog_height);
    w.fogHeightStart=v->fog_bottom;w.fogHeightEnd=v->fog_top;
    AtmosphereParameters air;
    float haze=std::max(0.f,v->haze);
    for (auto* c:{&air.mieScattering,&air.mieExtinction,&air.mieAbsorption}) *c={c->x*haze,c->y*haze,c->z*haze};
    // Under a closed cover the air below the clouds gets no sun, so it shines neither blue nor white.
    float cover=v->clouds?std::clamp((v->cloud_cover-.78f)/.12f,0.f,1.f):0,lit=1-cover*.86f;cover=cover*cover*(3-2*cover);
    w.rain_length=cover;w.rain_speed=v->cloud_density;w.rain_color=xm(v->flash); // for araDeck.hlsli, which draws the closed cover; the volumetric clouds dissolve into it
    dim_suns(1-.7f*cover);
    air.rayleighScattering={air.rayleighScattering.x*lit,air.rayleighScattering.y*(1-cover+cover*lit*.75f),air.rayleighScattering.z*(1-cover+cover*lit*.45f)};
    air.mieScattering={air.mieScattering.x*lit,air.mieScattering.y*lit,air.mieScattering.z*lit};
    w.atmosphereParameters=air;
    w.windDirection=xm(v->wind);
    w.windSpeed=std::max(.01f,std::sqrt(v->wind.x*v->wind.x+v->wind.y*v->wind.y+v->wind.z*v->wind.z));
    w.windRandomness=v->gust;w.windWaveSize=v->gust_size;
    bool shapes=v->clouds && cover<.999f;
    w.SetVolumetricClouds(shapes);
    w.SetVolumetricCloudsCastShadow(shapes && v->cloud_shadows);
    w.SetVolumetricCloudsReceiveShadow(shapes && v->cloud_shadows);
    if (v->clouds) {
        VolumetricCloudParameters c;
        c.cloudStartHeight=v->cloud_height;c.cloudThickness=v->cloud_thickness;
        auto& l=c.layerFirst;
        // What araClouds.hlsli reads
        l.coverageAmount=v->cloud_cover;l.typeMinimum=v->cloud_type;l.weatherScale=std::max(.05f,v->cloud_scale);
        l.windAngle=std::atan2(v->wind.z,v->wind.x);
        clouds.wind={v->cloud_speed*std::cos(l.windAngle),v->cloud_speed*std::sin(l.windAngle)};
        l.extinctionCoefficient={.08f*v->cloud_density*(1-cover),v->cloud_ice*(1-cover),0};
        w.volumetricCloudParameters=c;
        carry_clouds(0);
    }
    else w.volumetricCloudParameters={};
    w.rain_amount=v->rain; // keeps the map of what is under a roof; the drops are drawn by araRainCS
    rain={v->rain,{v->wind.x*.55f,-8.5f,v->wind.z*.55f},wi::Color::fromFloat4(xm(v->rain_color)).rgba};
    auto old=w.oceanParameters;
    auto& o=w.oceanParameters;
    bool was=w.IsOceanEnabled();
    w.SetOceanEnabled(v->ocean);
    o.waterHeight=v->sea_level;
    o.wave_amplitude=v->wave_height;o.patch_length=v->wave_length;o.choppy_scale=v->wave_chop;o.time_scale=v->wave_speed;
    float speed=std::hypot(v->wind.x,v->wind.z);
    o.wind_dir=speed>.01f?XMFLOAT2(v->wind.x/speed,v->wind.z/speed):XMFLOAT2(.8f,.6f);
    o.waterColor=xm(v->water_color);
    o.extinctionColor={1-v->water_extinction.x,1-v->water_extinction.y,1-v->water_extinction.z,1}; // the renderer takes what is left
    // Only another length of waves or a wind from elsewhere needs a new sea. A wind that merely shifts leaves the waves as they run.
    if (old.wind_dir.x*o.wind_dir.x+old.wind_dir.y*o.wind_dir.y>.94f && was) o.wind_dir=old.wind_dir;
    bool changed=old.patch_length!=o.patch_length || old.wind_dir.x!=o.wind_dir.x || old.wind_dir.y!=o.wind_dir.y;
    if (v->ocean && was && changed && scene->ocean.IsValid()) scene->ocean.Create(o);
    w.colorGradingMap=grading;
    w.colorGradingMapName=grading.IsValid()?"grade":"";
    w.rain_scale=float(surface_blocks()+1); // for araDry.hlsli
    scene->weather=w;
    globals.wetness=v->wetness;globals.puddles=v->puddles;globals.snow=v->snow;
    globals.ripples=v->ripples;globals.rain=v->rain;globals.sea_level=v->sea_level;
    globals.wind={v->wind.x,v->wind.y,v->wind.z,v->gust};
}
ARA void ara_globals(const vec4* values,int count) {std::memcpy(globals.user,values,sizeof(vec4)*size_t(std::clamp(count,0,32)));}
ARA void ara_dry(const vec4* boxes,int count) {
    count=std::clamp(count,0,12);uint32_t n=uint32_t(count);
    std::memcpy(&globals.dry_count,&n,4);std::memcpy(globals.dry,boxes,sizeof(vec4)*4*size_t(count));
}
static gpu::Texture open_map,open_next;
ARA void ara_open_fill(const uint8_t* cells) { // takes a few ms, because it waits for the copy
    gpu::TextureDesc desc;
    desc.type=gpu::TextureDesc::Type::TEXTURE_3D;desc.width=128;desc.height=64;desc.depth=128;
    desc.format=gpu::Format::R8_UNORM;desc.bind_flags=gpu::BindFlag::SHADER_RESOURCE;
    gpu::SubresourceData data{cells,128,128*64};
    gpu::Texture made;
    open_next=wi::graphics::GetDevice()->CreateTexture(&desc,&data,&made)?std::move(made):gpu::Texture{};
}
ARA void ara_open_sky(int on,int x,int y,int z) {
    int32_t say[3]{};
    open_map=on?std::move(open_next):gpu::Texture{};open_next={};
    if (open_map.IsValid()) {
        say[0]=wi::graphics::GetDevice()->GetDescriptorIndex(&open_map,gpu::SubresourceType::SRV)+1;
        say[1]=int32_t(uint32_t(x&0xffff)|uint32_t(z)<<16);say[2]=y;
    }
    std::memcpy(globals.spare,say,12);
}
ARA void ara_shallows(const vec4* water) {
    if (water) std::memcpy(globals.water,water,sizeof(vec4)*2);else globals.water[1]={};
}
ARA int ara_ocean_height(int count,const vec3* at,vec3* surface) {
    if (!scene->weather.IsOceanEnabled() || !scene->ocean.IsValid()) return 0;
    for (int i=0;i<count;++i) surface[i]=lv(scene->GetOceanPosAt(xm(at[i])));
    return 1;
}

// ---- picture
ARA int ara_ray_tracing() {return ray_tracing();}
static void set_picture(AraPicture v) {
    bool rt=ray_tracing();
    view->setRaytracedDiffuseRange(std::clamp(1.1f/std::max(frame_dt,.001f),20.f,96.f)); // pictures that go into the mean of the gathered light
    if (!rt) { // compute shaders trace the rays of mirrors and of bounced light then, see tree.inl
        if (v.reflections==2) v.reflections=3;
        if (v.shadows==2) v.shadows=1;
        if (v.ao==2) v.ao=1;
    }
    auto& picture=view->picture;
    const bool picture_set=view->set;
    if (picture_set && !std::memcmp(&picture,&v,sizeof v)) return;
    // Each switch below recreates render targets, so touch only what differs.
    auto changed=[&](auto AraPicture::* field) {return !picture_set || picture.*field!=v.*field;};
    auto toggled=[&](auto AraPicture::* field) {return !picture_set || (picture.*field>0)!=(v.*field>0);};
    bool resolution=changed(&AraPicture::scale) || changed(&AraPicture::upscale);
    bool rebuild=resolution || changed(&AraPicture::aa) || changed(&AraPicture::ao) || changed(&AraPicture::reflections)
        || changed(&AraPicture::bounce) || changed(&AraPicture::shadows) || changed(&AraPicture::shadow_size);
    if (rebuild) device->WaitForGPU();
    if (resolution) {
        view->init(0,0);
        view->setFSREnabled(false);
        if (view->getFSR2Enabled() && v.upscale!=2) {view->setFSR2Enabled(false);wi::renderer::ModifyObjectSampler(default_sampler.desc);}
        view->resolutionScale=std::clamp(v.scale,.25f,1.f);
        if (v.upscale==1) view->setFSREnabled(true);
        if (v.upscale==2) {
            view->setFSR2Enabled(true);
            SamplerDesc sampler=default_sampler.desc;
            sampler.mip_lod_bias=std::log2(std::max(.25f,v.scale))-1;
            wi::renderer::ModifyObjectSampler(sampler);
        }
        view->init(uint32_t(frame_width()),uint32_t(frame_height()));
    }
    if (changed(&AraPicture::aa)) {
        wi::renderer::SetTemporalAAEnabled(v.aa==2 && v.upscale!=2);
        view->setFXAAEnabled(v.aa==1);
    }
    const bool gathers=v.bounce==2 || v.bounce==6;
    if (changed(&AraPicture::ao) || changed(&AraPicture::bounce)) {
        // The renderer's MSAO is not among them: beside a path-traced picture it takes half of the light out of every room
        static constexpr wi::RenderPath3D::AO modes[]={wi::RenderPath3D::AO_DISABLED,wi::RenderPath3D::AO_HBAO,wi::RenderPath3D::AO_RTAO};
        view->setAO(modes[gathers ? 0 : std::clamp(v.ao,0,2)]); // rays for each pixel know what is near
    }
    view->setAOPower(v.ao==2 && v.bounce>=4 ? v.ao_strength*.6f : v.ao_strength); // rays see farther, and the probes darken wide corners themselves
    view->setAORange(v.ao_range);
    if (changed(&AraPicture::reflections)) {
        view->setRaytracedReflectionsEnabled(v.reflections>=2);
        view->setSSREnabled(v.reflections==1);
        view->setReflectionRoughnessCutoff(.6f); // beyond it, the blurred picture of the surroundings is as good, see traced_first in stage.py
    }
    if (changed(&AraPicture::bounce)) {
        view->setSSGIEnabled(v.bounce==1);
        view->setRaytracedDiffuseEnabled(false);
        view->setRaytracedDiffuseQuality(v.bounce==2 ? wi::renderer::PostProcessQuality::High : wi::renderer::PostProcessQuality::Medium); // how many rays, see gather in renderer.py
        view->setRaytracedDiffuseEnabled(gathers);
        wi::renderer::SetSurfelGIEnabled(v.bounce==3);
        wi::renderer::SetDDGIEnabled(gathers || v.bounce>=4);
        wi::renderer::SetDDGIRayCount(v.bounce==5 ? 32 : 64); // at most, for a probe that has settled. With 32 they also have their turn half as often. New ones have twice as many, see probe_pace in stage.py
    }
    wi::renderer::SetGIBoost(v.gi_boost>0?v.gi_boost:1);
    if (changed(&AraPicture::shadows) || changed(&AraPicture::shadow_size)) {
        view->setShadowsEnabled(v.shadows>0);
        wi::renderer::SetShadowsEnabled(v.shadows>0);
        wi::renderer::SetRaytracedShadowsEnabled(v.shadows==2);
        wi::renderer::SetShadowProps2D(std::max(256,v.shadow_size));
        wi::renderer::SetShadowPropsCube(std::max(128,v.shadow_size/4));
    }
    wi::renderer::SetScreenSpaceShadowsEnabled(v.contact_shadows);
    view->setScreenSpaceShadowRange(.45f); // farther up the maps know better, and a picture does not say how thick things are
    static constexpr wi::renderer::Tonemap tones[]={wi::renderer::Tonemap::Reinhard,wi::renderer::Tonemap::ACES,
        wi::renderer::Tonemap::Uchimura,wi::renderer::Tonemap::Clamp};
    view->setTonemap(tones[std::clamp(v.tonemap,0,3)]);
    view->setExposure(v.exposure);
    view->setBrightness(v.brightness);
    view->setContrast(v.contrast);
    view->setSaturation(v.saturation);
    if (toggled(&AraPicture::auto_exposure)) view->setEyeAdaptionEnabled(v.auto_exposure);
    view->setEyeAdaptionKey(v.exposure_key);
    view->exposure_rate=v.exposure_rate;
    if (toggled(&AraPicture::bloom)) view->setBloomEnabled(v.bloom>0);
    view->setBloomThreshold(v.bloom);
    if (toggled(&AraPicture::motion_blur)) view->setMotionBlurEnabled(v.motion_blur>0);
    view->setMotionBlurStrength(v.motion_blur);
    view->setSharpenFilterEnabled(v.sharpen>0 && v.upscale==0); // both upscalers sharpen by themselves
    view->setSharpenFilterAmount(v.sharpen);
    view->setFSRSharpness(std::max(0.f,2-v.sharpen*4));
    view->setFSR2Sharpness(std::clamp(v.sharpen,0.f,1.f));
    if (toggled(&AraPicture::aberration)) view->setChromaticAberrationEnabled(v.aberration>0);
    view->setChromaticAberrationAmount(v.aberration);
    if (toggled(&AraPicture::light_shafts)) view->setLightShaftsEnabled(v.light_shafts);
    view->setLightShaftsStrength(v.shafts_strength);
    if (toggled(&AraPicture::volumetric)) view->setVolumeLightsEnabled(v.volumetric);
    if (toggled(&AraPicture::lens_flare)) view->setLensFlareEnabled(v.lens_flare);
    view->setDitherEnabled(v.dither && !view->getSharpenFilterEnabled()); // sharpening would turn it into a grid, so it dithers by itself afterwards
    view->setColorGradingEnabled(true);
    if (!picture_set || (picture.outline.w>0)!=(v.outline.w>0)) view->setOutlineEnabled(v.outline.w>0);
    view->setOutlineThickness(v.outline.w);
    view->setOutlineColor({v.outline.x,v.outline.y,v.outline.z,1});
    // What one of them does not see may be right in front of another.
    v.occlusion=v.occlusion && seats()==1;
    view->setOcclusionCullingEnabled(v.occlusion);
    wi::renderer::SetOcclusionCullingEnabled(v.occlusion);
    wi::renderer::SetVariableRateShadingClassification(v.vrs);
    wi::renderer::SetClusterLODErrorThreshold(v.lod>0?1/v.lod:1);
    float shift=-std::log2(std::max(.1f,v.lod)*std::max(.3f,frame_height()/1080));
    if (shift!=lod_shift) {
        for (size_t i=0;i<scene->objects.GetCount();++i) scene->objects[i].lod_bias+=shift-lod_shift;
        lod_shift=shift;
    }
    if (rebuild) view->cut=true;
    picture=v;
    view->set=true;
}
ARA void ara_picture(const AraPicture* p) {
    wanted=*p;
    for (int i=0;i<seats();++i) {sit(i);set_picture(wanted);}
    sit(0);
}
ARA void ara_seats(int count,const vec4* of) {
    count=std::clamp(count,1,4);
    if (count==seats() && !std::memcmp(parts,of,sizeof(vec4)*size_t(count))) return;
    sit(0);
    device->WaitForGPU();
    std::memcpy(parts,of,sizeof(vec4)*size_t(count));
    others.resize(std::min(others.size(),size_t(count-1)));
    while (seats()<count) {
        auto s=std::make_unique<Seat>();
        s->view=std::make_unique<View>();
        s->view->camera=&camera; // sit() puts this one's there
        s->view->scene=scene;
        s->view->setSceneUpdateEnabled(false);
        s->view->init(16,16);
        s->view->Load();
        s->view->Start();
        others.push_back(std::move(s));
    }
    other_eyes.clear();
    for (auto& s:others) other_eyes.push_back(&s->camera);
    dock(area.left,area.top,area.right-area.left,area.bottom-area.top);
    ara_picture(&wanted);
}

ARA uint64_t ara_pick(vec3 origin,vec3 direction,float distance,vec3* point,vec3* normal,float* hit) {
    // The renderer also finds what is hidden: go on behind it
    for (float from=0;from<distance;) {
        auto r=wi::scene::Pick(wi::primitive::Ray(xm(origin),xm(direction),from,distance),FILTER_OPAQUE|FILTER_TRANSPARENT,~0u,*scene);
        if (r.entity==wi::ecs::INVALID_ENTITY) return 0;
        auto* o=scene->objects.GetComponent(r.entity);
        if (o && (!o->IsRenderable() || o->IsNotVisibleInMainCamera())) {from=r.distance+1e-4f*std::max(1.f,r.distance);continue;}
        *point=lv(r.position);*normal=lv(r.normal);*hit=r.distance;
        return r.entity;
    }
    return 0;
}
