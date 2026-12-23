// The 2D renderer. It stands in for the 3D one while a flat view is set, because sprites need none of what that one does for every picture:
// no depth, no history, no probes. All sprites are one instanced draw in the order they were given, whatever images they use, so ten thousand
// cost one draw call. Light is gathered once per cell of a grid as fine as the art, so its cost does not depend on how many sprites overlap.
#include "ara.hpp"
#include <algorithm>
#include <cmath>
using namespace wi::graphics;

namespace ara {
struct FlatFrame {
    float2 corner; float pixel,cell;
    float2 grid_corner,grid_size,target_size; float art,time;
    float4 ambient;
    float skin,bounce,bands,relief;
    int light,light_x,light_y,field;
    int stuff,glow,mask,behind;
    int lights; uint32_t lights_offset,lights_count; int direct;
};
struct FlatPush {int frame=-1; uint32_t frame_offset=0; int buffer=-1; uint32_t offset=0; int maps[4]={-1,-1,-1,-1}; int values[4]={};};
struct FlatLook {float bloom,exposure,contrast,saturation,brightness,vignette; float2 shift; float scale,pad[3];};
static_assert(sizeof(AraSprite)==96 && sizeof(AraFlatLight)==64 && sizeof(FlatFrame)==128);

static AraFlat look{};
static bool on=false;
static int zoom=1;                       // screen pixels per pixel of the target
static float2 shift;                     // screen pixels that the finished picture moves by
static int target_w,target_h,grid_w,grid_h;
static float cell;
static float2 grid_corner;
static std::vector<AraSprite> sprites,guides;
static std::vector<AraFlatLight> lights;

static Shader vs,ps,stuff_ps,out_vs,out_ps,field_cs,light_cs,bounce_cs,glow_cs;
static PipelineState pso,pso_stuff,pso_out;
static gpu::Texture picture,behind,stuff,glow,mask,field[2],direct[3],total[3],cascade[2];
static std::vector<gpu::Texture> down,up;

static void load_shaders() {
    if (pso_out.IsValid()) return;
    using wi::renderer::LoadShader;
    LoadShader(ShaderStage::VS,vs,"araFlatVS.cso");
    LoadShader(ShaderStage::PS,ps,"araFlatPS.cso");
    LoadShader(ShaderStage::PS,stuff_ps,"araFlatStuffPS.cso");
    LoadShader(ShaderStage::VS,out_vs,"araFlatOutVS.cso");
    LoadShader(ShaderStage::PS,out_ps,"araFlatOutPS.cso");
    LoadShader(ShaderStage::CS,field_cs,"araFlatFieldCS.cso");
    LoadShader(ShaderStage::CS,light_cs,"araFlatLightCS.cso");
    LoadShader(ShaderStage::CS,bounce_cs,"araFlatBounceCS.cso");
    LoadShader(ShaderStage::CS,glow_cs,"araFlatGlowCS.cso");
    static BlendState over,world,none;
    auto& o=over.render_target[0];
    o.blend_enable=true;
    o.src_blend=o.src_blend_alpha=Blend::ONE;
    o.dest_blend=o.dest_blend_alpha=Blend::INV_SRC_ALPHA;
    o.blend_op=o.blend_op_alpha=BlendOp::ADD;
    world=over;
    world.independent_blend_enable=true;
    world.render_target[1]=o;
    world.render_target[2]=o;
    world.render_target[2].dest_blend=world.render_target[2].dest_blend_alpha=Blend::ONE;
    world.render_target[2].blend_op=world.render_target[2].blend_op_alpha=BlendOp::MAX;
    static RasterizerState raster;
    raster.cull_mode=CullMode::NONE;
    static DepthStencilState depth;
    PipelineStateDesc desc;
    desc.vs=&vs;desc.ps=&ps;desc.bs=&over;desc.rs=&raster;desc.dss=&depth;
    desc.pt=PrimitiveTopology::TRIANGLESTRIP;
    GetDevice()->CreatePipelineState(&desc,&pso);
    desc.ps=&stuff_ps;desc.bs=&world;
    GetDevice()->CreatePipelineState(&desc,&pso_stuff);
    desc.vs=&out_vs;desc.ps=&out_ps;desc.bs=&none;desc.pt=PrimitiveTopology::TRIANGLELIST;
    GetDevice()->CreatePipelineState(&desc,&pso_out);
}
bool cook_flat() {load_shaders();return pso_out.IsValid();}

static void size_to(gpu::Texture& t,int w,int h,Format format,bool target,const char* name) {
    if (t.IsValid() && int(t.desc.width)==w && int(t.desc.height)==h && t.desc.format==format) return;
    TextureDesc desc;
    desc.width=uint32_t(w);desc.height=uint32_t(h);desc.format=format;
    desc.bind_flags=BindFlag::SHADER_RESOURCE|(target?BindFlag::RENDER_TARGET:BindFlag::UNORDERED_ACCESS);
    desc.layout=ResourceState::SHADER_RESOURCE;
    GetDevice()->CreateTexture(&desc,nullptr,&t);
    GetDevice()->SetName(&t,name);
}
static int srv(const gpu::Texture& t) {return t.IsValid()?GetDevice()->GetDescriptorIndex(&t,SubresourceType::SRV):-1;}
static int uav(const gpu::Texture& t) {return GetDevice()->GetDescriptorIndex(&t,SubresourceType::UAV);}

// Run a compute step that writes some images, which are readable again when it returns.
static void step(const Shader& shader,const FlatPush& push,int w,int h,std::initializer_list<const gpu::Texture*> output,CommandList cmd) {
    auto* device=GetDevice();
    GPUBarrier barriers[4];
    uint32_t n=0;
    for (auto* t:output) barriers[n++]=GPUBarrier::Image(t,t->desc.layout,ResourceState::UNORDERED_ACCESS);
    device->Barrier(barriers,n,cmd);
    device->BindComputeShader(&shader,cmd);
    device->PushConstants(&push,sizeof push,cmd);
    device->Dispatch(uint32_t(w+7)/8,uint32_t(h+7)/8,1,cmd);
    n=0;
    for (auto* t:output) barriers[n++]=GPUBarrier::Image(t,ResourceState::UNORDERED_ACCESS,t->desc.layout);
    device->Barrier(barriers,n,cmd);
}
static void port(int x,int y,int w,int h,CommandList cmd) {
    Viewport p;
    p.top_left_x=float(x);p.top_left_y=float(y);p.width=float(w);p.height=float(h);
    GetDevice()->BindViewports(1,&p,cmd);
    Rect r{x,y,x+w,y+h};
    GetDevice()->BindScissorRects(1,&r,cmd);
}

bool flat_on() {return on;}

static void gather_light(FlatFrame& f,FlatPush push,uint32_t count,CommandList cmd) {
    auto* device=GetDevice();
    auto range=wi::profiler::BeginRangeGPU("2D light",cmd);
    size_to(stuff,grid_w,grid_h,Format::R8G8B8A8_UNORM,true,"flat_stuff");
    size_to(glow,grid_w,grid_h,Format::R16G16B16A16_FLOAT,true,"flat_glow");
    size_to(mask,grid_w,grid_h,Format::R8G8_UNORM,true,"flat_mask");
    for (auto& t:field) size_to(t,grid_w,grid_h,Format::R16G16B16A16_FLOAT,false,"flat_field");
    for (auto& t:direct) size_to(t,grid_w,grid_h,Format::R16G16B16A16_FLOAT,false,"flat_direct");
    bool bounce=look.light>1;
    if (bounce) {
        for (auto& t:total) size_to(t,grid_w,grid_h,Format::R16G16B16A16_FLOAT,false,"flat_total");
        for (auto& t:cascade) size_to(t,grid_w,grid_h,Format::R16G16B16A16_FLOAT,false,"flat_cascade");
    }
    f.stuff=srv(stuff);f.glow=srv(glow);f.mask=srv(mask);f.direct=srv(direct[0]);
    // The passes only differ in the images they read, so all of them can share one copy of the frame.
    int jumps=0;
    for (int reach=128;reach>0;reach/=2) ++jumps;
    int last=jumps%2; // where the finished field is: start in 0, each jump goes to the other
    f.field=srv(field[1-last]);
    auto memory=device->AllocateGPU(sizeof f,cmd);
    std::memcpy(memory.data,&f,sizeof f);
    push.frame=device->GetDescriptorIndex(&memory.buffer,SubresourceType::SRV);
    push.frame_offset=uint32_t(memory.offset);

    RenderPassImage targets[]={RenderPassImage::RenderTarget(&stuff,RenderPassImage::LoadOp::CLEAR),RenderPassImage::RenderTarget(&glow,RenderPassImage::LoadOp::CLEAR),
        RenderPassImage::RenderTarget(&mask,RenderPassImage::LoadOp::CLEAR)};
    // Pictures that are drawn into the light grid: a list of their numbers behind the sprites
    device->RenderPassBegin(targets,arraysize(targets),cmd);
    if (count) {
        port(0,0,grid_w,grid_h,cmd);
        device->BindPipelineState(&pso_stuff,cmd);
        auto p=push;
        p.values[0]=1;p.values[1]=int(push.offset+sprites.size()*sizeof(AraSprite));
        device->PushConstants(&p,sizeof p,cmd);
        device->DrawInstanced(4,count,0,0,cmd);
    }
    device->RenderPassEnd(cmd);

    auto p=push;
    p.maps[1]=uav(field[0]);
    step(field_cs,p,grid_w,grid_h,{&field[0]},cmd);
    int from=0;
    for (int reach=128;reach>0;reach/=2,from=1-from) {
        p.values[0]=1;p.values[1]=reach;
        p.maps[0]=srv(field[from]);p.maps[1]=uav(field[1-from]);
        step(field_cs,p,grid_w,grid_h,{&field[1-from]},cmd);
    }
    p.values[0]=2;p.maps[0]=srv(field[from]);p.maps[1]=uav(field[1-from]);
    step(field_cs,p,grid_w,grid_h,{&field[1-from]},cmd);

    p=push;
    for (int i=0;i<3;++i) p.maps[i]=uav(direct[i]);
    step(light_cs,p,grid_w,grid_h,{&direct[0],&direct[1],&direct[2]},cmd);
    if (bounce) {
        constexpr int levels=5;
        int to=0;
        for (int level=levels-1;level>=0;--level,to=1-to) {
            p=push;
            p.values[0]=level;p.values[1]=levels;
            p.maps[0]=srv(cascade[1-to]);p.maps[1]=uav(cascade[to]);
            step(bounce_cs,p,grid_w,grid_h,{&cascade[to]},cmd);
        }
        p=push;
        p.values[0]=-1;p.values[2]=srv(direct[1]);p.values[3]=srv(direct[2]);
        p.maps[0]=srv(cascade[1-to]);
        for (int i=0;i<3;++i) p.maps[i+1]=uav(total[i]);
        step(bounce_cs,p,grid_w,grid_h,{&total[0],&total[1],&total[2]},cmd);
    }
    auto* result=bounce?total:direct;
    f.light=srv(result[0]);f.light_x=srv(result[1]);f.light_y=srv(result[2]);
    wi::profiler::EndRange(range);
}

static int glow_passes(const FlatPush& push,CommandList cmd) {
    auto range=wi::profiler::BeginRangeGPU("2D glow",cmd);
    int w=zoom>1?target_w:target_w/2,h=zoom>1?target_h:target_h/2,levels=0;
    for (int a=w,b=h;levels<7 && std::min(a,b)>=8;a/=2,b/=2) ++levels;
    levels=std::max(1,levels);
    down.resize(size_t(levels));up.resize(size_t(levels));
    for (int i=0;i<levels;++i) {
        size_to(down[i],std::max(1,w>>i),std::max(1,h>>i),Format::R11G11B10_FLOAT,false,"flat_down");
        size_to(up[i],std::max(1,w>>i),std::max(1,h>>i),Format::R11G11B10_FLOAT,false,"flat_up");
    }
    auto p=push;
    for (int i=0;i<levels;++i) {
        p.values[0]=i>0;p.values[1]=std::max(1,w>>i);p.values[2]=std::max(1,h>>i);
        p.maps[0]=srv(i?down[i-1]:picture);p.maps[1]=uav(down[i]);
        step(glow_cs,p,p.values[1],p.values[2],{&down[i]},cmd);
    }
    const gpu::Texture* smaller=&down[levels-1];
    for (int i=levels-2;i>=0;--i) {
        p.values[0]=2;p.values[1]=std::max(1,w>>i);p.values[2]=std::max(1,h>>i);
        p.maps[0]=srv(*smaller);p.maps[1]=uav(up[i]);p.maps[2]=srv(down[i]);
        step(glow_cs,p,p.values[1],p.values[2],{&up[i]},cmd);
        smaller=&up[i];
    }
    wi::profiler::EndRange(range);
    return srv(*smaller);
}

static FlatPush finish; // what the last step reads
void draw_flat(CommandList cmd) {
    load_shaders();
    auto* device=GetDevice();
    size_to(picture,target_w,target_h,Format::R16G16B16A16_FLOAT,true,"flat_picture");
    FlatFrame f{};
    f.corner={look.corner.x,look.corner.y};f.pixel=look.pixel*zoom;f.cell=cell;
    f.grid_corner=grid_corner;f.grid_size={float(grid_w),float(grid_h)};
    f.target_size={float(target_w),float(target_h)};f.art=look.art;f.time=look.time;
    f.ambient={look.ambient.x,look.ambient.y,look.ambient.z,look.ambient.w};
    f.skin=look.skin;f.bounce=look.bounce;f.bands=look.bands;f.relief=look.relief;
    f.light=f.light_x=f.light_y=f.field=f.stuff=f.glow=f.mask=f.behind=f.direct=-1;

    sprites.insert(sprites.end(),guides.begin(),guides.end());
    guides.clear();
    // Sprites with the images' places filled in, then the numbers of those that matter to light, then the lamps.
    size_t bytes=sprites.size()*sizeof(AraSprite);
    auto memory=device->AllocateGPU(std::max<size_t>(16,bytes+sprites.size()*4),cmd);
    auto* out=(AraSprite*)memory.data;
    auto* list=(uint32_t*)((uint8_t*)memory.data+bytes);
    uint32_t shaping=0,water=~0u;
    static std::vector<int> colour,plain; // by texture id, asked once per picture
    static std::vector<XMFLOAT2> sizes;
    colour.clear();plain.clear();sizes.clear();
    auto view_of=[](std::vector<int>& known,uint32_t id,bool srgb) {
        if (!id) return -1;
        if (id>=known.size()) known.resize(id+64,-2);
        if (known[id]==-2) known[id]=texture_descriptor(id,srgb);
        return known[id];
    };
    for (size_t i=0;i<sprites.size();++i) {
        AraSprite s=sprites[i];
        if (s.image) {
            if (s.image>=sizes.size()) sizes.resize(s.image+64,XMFLOAT2(0,0));
            auto& size=sizes[s.image];
            if (size.x==0) {auto* t=texture(s.image);size=t?XMFLOAT2(float(t->width),float(t->height)):XMFLOAT2(1,1);}
            s.size={size.x,size.y};
        }
        bool matters=((s.flags&(64|128)) || s.glow>0) && !(s.flags&512); // 512 is far away: a moon does not light the leaves before it
        s.image=uint32_t(view_of(colour,s.image,true));
        s.normal=uint32_t(view_of(plain,s.normal,false));
        s.glowmap=uint32_t(view_of(colour,s.glowmap,true));
        if ((s.flags&15)==3) {if (water==~0u) water=uint32_t(i);matters=false;}
        out[i]=s;
        if (matters) list[shaping++]=uint32_t(i);
    }
    FlatPush push;
    push.buffer=device->GetDescriptorIndex(&memory.buffer,SubresourceType::SRV);
    push.offset=uint32_t(memory.offset);
    if (!lights.empty()) {
        auto lamps=device->AllocateGPU(lights.size()*sizeof(AraFlatLight),cmd);
        std::memcpy(lamps.data,lights.data(),lights.size()*sizeof(AraFlatLight));
        f.lights=device->GetDescriptorIndex(&lamps.buffer,SubresourceType::SRV);
        f.lights_offset=uint32_t(lamps.offset);f.lights_count=uint32_t(lights.size());
    }
    if (look.light>0) gather_light(f,push,shaping,cmd);

    auto range=wi::profiler::BeginRangeGPU("2D sprites",cmd);
    if (water!=~0u) size_to(behind,target_w,target_h,Format::R16G16B16A16_FLOAT,true,"flat_behind");
    f.behind=water!=~0u?srv(behind):-1;
    auto constants=device->AllocateGPU(sizeof f,cmd);
    std::memcpy(constants.data,&f,sizeof f);
    push.frame=device->GetDescriptorIndex(&constants.buffer,SubresourceType::SRV);
    push.frame_offset=uint32_t(constants.offset);
    auto draw=[&](uint32_t first,uint32_t count,bool clear) {
        RenderPassImage target=RenderPassImage::RenderTarget(&picture,clear?RenderPassImage::LoadOp::CLEAR:RenderPassImage::LoadOp::LOAD);
        device->RenderPassBegin(&target,1,cmd);
        if (count) {
            port(0,0,target_w,target_h,cmd);
            device->BindPipelineState(&pso,cmd);
            push.values[2]=int(first);
            device->PushConstants(&push,sizeof push,cmd);
            device->DrawInstanced(4,count,0,0,cmd);
        }
        device->RenderPassEnd(cmd);
    };
    auto count=uint32_t(sprites.size());
    if (water==~0u) draw(0,count,true);
    else {
        // Water mirrors what was drawn before it. All of it sees the same copy, taken at the first one.
        draw(0,water,true);
        GPUBarrier before[]={GPUBarrier::Image(&picture,picture.desc.layout,ResourceState::COPY_SRC),GPUBarrier::Image(&behind,behind.desc.layout,ResourceState::COPY_DST)};
        GPUBarrier after[]={GPUBarrier::Image(&picture,ResourceState::COPY_SRC,picture.desc.layout),GPUBarrier::Image(&behind,ResourceState::COPY_DST,behind.desc.layout)};
        device->Barrier(before,2,cmd);
        device->CopyResource(&behind,&picture,cmd);
        device->Barrier(after,2,cmd);
        draw(water,count-water,false);
    }
    wi::profiler::EndRange(range);

    finish=push;
    finish.values[2]=0;
    finish.maps[0]=srv(picture);
    finish.maps[1]=look.bloom>0?glow_passes(push,cmd):-1;
}

// The last step, into the open render pass of the finished image.
void finish_flat(CommandList cmd) {
    auto* device=GetDevice();
    FlatLook l{look.bloom,look.exposure,look.contrast,look.saturation,look.brightness,look.vignette,shift,float(zoom)};
    auto memory=device->AllocateGPU(sizeof l,cmd);
    std::memcpy(memory.data,&l,sizeof l);
    finish.buffer=device->GetDescriptorIndex(&memory.buffer,SubresourceType::SRV);
    finish.offset=uint32_t(memory.offset);
    int w=frame.right-frame.left,h=frame.bottom-frame.top;
    finish.values[0]=frame.left;finish.values[1]=frame.top;finish.values[2]=w;finish.values[3]=h;
    port(frame.left,frame.top,w,h,cmd);
    device->BindPipelineState(&pso_out,cmd);
    device->PushConstants(&finish,sizeof finish,cmd);
    device->Draw(3,0,cmd);
}

const gpu::Texture& flat_picture() {return picture;}

// Guides of the editor and of Sketch: thin plain boxes over everything else.
void flat_line(vec3 a,vec3 b,vec4 color) {
    vec2 way{b.x-a.x,b.y-a.y};
    float length=std::sqrt(way.x*way.x+way.y*way.y),half=look.pixel*.75f;
    if (length<1e-5f || guides.size()>40000) return;
    AraSprite s{};
    s.position={(a.x+b.x)*.5f,(a.y+b.y)*.5f};
    s.right={way.x*.5f,way.y*.5f};
    s.up={-way.y/length*half,way.x/length*half};
    s.repeat={1,1};
    auto byte=[](float v) {v=v<.0031308f?v*12.92f:1.055f*std::pow(v,1/2.4f)-.055f;return uint32_t(std::clamp(v,0.f,1.f)*255+.5f);};
    s.color=s.mix=byte(color.x)|byte(color.y)<<8|byte(color.z)<<16|uint32_t(std::clamp(color.w,0.f,1.f)*255+.5f)<<24;
    s.flags=4;
    guides.push_back(s);
}
} // namespace ara
using namespace ara;

ARA void ara_flat(AraFlat* v) {
    on=v!=nullptr;
    if (!on) return;
    int w=frame.right-frame.left,h=frame.bottom-frame.top;
    // Metres per screen pixel. Pixel art takes the whole number of screen pixels that comes nearest to the height that was asked for.
    float pixel=std::max(.001f,v->height)/h;
    int whole=1;
    if (v->art>0 && v->whole) {whole=std::max(1,int(std::lround(v->art/pixel)));pixel=v->art/whole;}
    zoom=v->art>0 && v->whole && v->retro?whole:1;
    // The corner lies on the raster of screen pixels, which is one with that of the art.
    double left=std::round((double(v->eye.x)-w*.5*pixel)/pixel),top=std::round((double(v->eye.y)+h*.5*pixel)/pixel);
    if (zoom>1) {
        double a=std::floor(left/zoom),b=std::ceil(top/zoom);
        shift={float(left-a*zoom),float(b*zoom-top)};
        left=a*zoom;top=b*zoom;
        target_w=w/zoom+2;target_h=h/zoom+2;
    } else {shift={0,0};target_w=w;target_h=h;}
    v->pixel=pixel;
    v->corner={float(left*pixel),float(top*pixel)};
    v->size={w*pixel,h*pixel};
    v->eye={v->corner.x+(w*.5f+shift.x)*pixel,v->corner.y-(h*.5f+shift.y)*pixel};
    // The light grid follows the art, or a third of a full HD screen, and stays in place in the world when the view moves.
    int coarse=v->art>0 && v->whole?whole:std::max(1,int(std::lround(h/360.f)));
    while (h/coarse>420) coarse*=2;
    cell=pixel*coarse;
    v->margin=64*cell;
    double gx=std::floor(left*pixel/cell+.001)-64,gy=std::ceil(top*pixel/cell-.001)+64;
    grid_corner={float(gx*cell),float(gy*cell)};
    grid_w=(w/coarse+130+31)/32*32;grid_h=(h/coarse+130+31)/32*32;
    look=*v;
}
ARA void ara_sprites(const AraSprite* s,int count,const AraFlatLight* l,int lamps) {
    sprites.assign(s,s+count);
    lights.assign(l,l+lamps);
}
