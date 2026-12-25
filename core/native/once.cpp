// The picture itself, each pixel once: first what it is made of, then the light on it, see araOnce.hlsli. The renderer's own way shades every triangle in squares of
// two by two pixels, so grass, leaves and dense models pay up to four times for each pixel, and works out the same materials twice more for reflections and movement.
// Every surface function has a shader of its own here, which is asked for when a material with it comes into the scene. Until it is ready the plain look stands in.
// A few kinds of material still go the old way on top of this: mirrors, brushed metal, cloth, water, drawings and what blends into the ground.
#include "once.hpp"
#include "api.h"
#include "shaders/ShaderInterop_Renderer.h"
#include <algorithm>
using namespace wi::graphics;
using wi::scene::MaterialComponent;

namespace wi::scene {extern bool ara_rays_finest;}
namespace wi::renderer {bool LoadSurfaceMatter(int id,bool coat,bool lean,Shader& shader);GPUBuffer& SeenClustersBuffer();int SurfaceFunctionCount();}

namespace ara {
constexpr uint32_t keys=2048,most_lists=256,at_light=most_lists*12,counts_size=at_light+24+most_lists*8;   // as in araOnce.hlsli
struct Push {uint32_t tiles,list,lists,material;float front;};

static Shader sort_pixels,starts,spread,plain_matter[4],shade[3][2],paint[2],clean;
static int painting=0;static uint32_t paths=0;   // see ara_truth
struct Matter {std::shared_ptr<Shader> shader;std::atomic<int> state{0};};  // 0 wanted, 1 on its way, 2 ready, 3 does not compile
static std::unique_ptr<Matter> matters[keys];
static wi::jobsystem::context built_in,own;
static std::mutex swap_lock;

void init_once() {
    auto load=[](Shader& shader,const char* file,wi::vector<std::string> defines={}) {
        wi::jobsystem::Execute(built_in,[&shader,file,defines](wi::jobsystem::JobArgs) {wi::renderer::LoadShader(ShaderStage::CS,shader,file,ShaderModel::SM_6_0,defines);});
    };
    load(sort_pixels,"araSortCS.cso");load(starts,"araSpreadCS.cso",{"STARTS"});load(spread,"araSpreadCS.cso");
    load(plain_matter[0],"araMatterCS.cso");load(plain_matter[1],"araMatterCS.cso",{"CLEARCOAT"});load(plain_matter[2],"araMatterCS.cso",{"ARA_LEAN"});load(plain_matter[3],"araMatterCS.cso",{"CLEARCOAT","ARA_LEAN"});
    // Where rays bring the bounced light and the reflections, the probes and the pictures of the surroundings are left out of the shader: unused, they still took a third of its time
    load(shade[0][0],"araShadeCS.cso");load(shade[0][1],"araShadeCS.cso",{"CLEARCOAT"});load(shade[1][0],"araShadeCS.cso",{"ARA_GATHERED"});load(shade[1][1],"araShadeCS.cso",{"CLEARCOAT","ARA_GATHERED"});
    load(shade[2][0],"araShadeCS.cso",{"ARA_GATHERED","ARA_WIDENS"});load(shade[2][1],"araShadeCS.cso",{"CLEARCOAT","ARA_GATHERED","ARA_WIDENS"});
    own.priority=wi::jobsystem::Priority::Low;
}
static bool filtered=false;
float contact=0;
bool painting_truth() {return painting>1;}
bool painting_paths() {return painting==2 || (painting==3 && !filtered);}
static void paint_truth() {
    for (int i=0;i<2;++i) if (!paint[i].IsValid()) wi::renderer::LoadShader(ShaderStage::CS,paint[i],"araTruthCS.cso",ShaderModel::SM_6_5,i?wi::vector<std::string>{"CLEARCOAT"}:wi::vector<std::string>{});
    if (!clean.IsValid()) wi::renderer::LoadShader(ShaderStage::CS,clean,"araTruthCS.cso",ShaderModel::SM_6_5,{"ARA_CLEAN"});
}
bool once_pending() {return wi::jobsystem::IsBusy(built_in) || wi::jobsystem::IsBusy(own);}
void end_once() {wi::jobsystem::Wait(built_in);wi::jobsystem::Wait(own);for (auto& m:matters) m.reset();}

// 1: with a clear coat. 2: lean, without the weather and the decals, which take a third of the time even where there are none. From 4 on: the surface function
static uint32_t key_of(const MaterialComponent& m,bool decals) {return std::min(m.userdata.x*4+(decals || weathered(m)?0:2)+(m.shaderType==MaterialComponent::SHADERTYPE_PBR_CLEARCOAT?1:0),keys-1);}
bool lit_once(const MaterialComponent& m) {
    return (m.shaderType==MaterialComponent::SHADERTYPE_PBR || m.shaderType==MaterialComponent::SHADERTYPE_PBR_CLEARCOAT || m.shaderType==MaterialComponent::SHADERTYPE_UNLIT)
        && !m.IsCoplanarBlending() && m.customShaderID<0;
}

static void ask(uint32_t key) {
    auto& m=matters[key];
    if (!m) m=std::make_unique<Matter>();
    if (m->state!=0) return;
    m->state=1;
    wi::jobsystem::Execute(own,[key](wi::jobsystem::JobArgs) {
        auto shader=std::make_shared<Shader>();
        const bool good=wi::renderer::LoadSurfaceMatter(int(key/4),key&1,key&2,*shader);
        std::scoped_lock hold(swap_lock);
        if (good) matters[key]->shader=shader;   // a function that no longer compiles keeps its last look
        matters[key]->state=good || matters[key]->shader ? 2 : 3;
    });
}
// The function changed on the disk
void once_again(int surface) {
    for (uint32_t key=uint32_t(surface)*4;key<uint32_t(surface)*4+4;++key) if (key<keys && matters[key] && matters[key]->state>1) {matters[key]->state=0;ask(key);}
}

// Which materials the scene has, and the list that the pixels of each go into. Every material has a list of its own, so that the card fetches it once for many pixels and not
// for each. With more materials than lists, some with the same function share one, which is then gone through for each of them.
void Once::look(const wi::scene::Scene& around) {
    constexpr uint32_t coated=1<<8,other=1<<9;   // as in araOnce.hlsli
    struct Use {uint32_t key,material;};
    static thread_local std::vector<Use> uses;
    uses.clear();
    list_of.assign(around.materials.GetCount()+2,0);   // the pictures of far trees and the rain have their own after these, and no list
    coats=later=false;
    const bool decals=around.decals.GetCount()>0;
    for (size_t i=0;i<around.materials.GetCount();++i) {
        auto& m=around.materials[i];
        if (!(m.GetFilterMask()&wi::enums::FILTER_OPAQUE)) continue;
        const uint32_t key=key_of(m,decals);
        coats|=key&1;
        later|=!lit_once(m);
        list_of[i]=(key&1?coated:0)|(lit_once(m)?0:other);
        uses.push_back({key,uint32_t(i)});
    }
    std::sort(uses.begin(),uses.end(),[](const Use& a,const Use& b) {return a.key!=b.key?a.key<b.key:a.material<b.material;});
    steps.clear();
    lists=1;
    constexpr size_t room=most_lists-1;
    for (size_t first=0,end;first<uses.size();first=end) {
        const uint32_t key=uses[first].key;
        for (end=first;end<uses.size() && uses[end].key==key;) ++end;
        Step step{&plain_matter[key&3],nullptr};
        if (key>3 && int(key/4)<=wi::renderer::SurfaceFunctionCount()) {
            ask(key);
            std::scoped_lock hold(swap_lock);
            for (uint32_t like:{key,key^2}) if (matters[like] && matters[like]->shader) {step={matters[like]->shader.get(),matters[like]->shader};break;}
        }
        const size_t many=end-first,own=uses.size()<=room?many:std::max<size_t>(many*room/uses.size(),1);
        for (size_t j=0;j<many;++j) {
            step.material=uses[first+j].material;
            step.list=uint32_t(std::min(lists+j*own/many,room));
            list_of[step.material]|=step.list;
            steps.push_back(step);
        }
        lists=uint32_t(std::min(lists+own,room));
    }
    ++lists;
}

void Once::make(const Texture& like) {
    auto* gpu=GetDevice();
    TextureDesc desc;
    desc.width=like.desc.width;desc.height=like.desc.height;
    desc.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
    desc.layout=ResourceState::SHADER_RESOURCE_COMPUTE;
    const bool resized=colour.desc.width!=desc.width || colour.desc.height!=desc.height;
    if (resized) {
        desc.format=Format::R8G8B8A8_UNORM;
        gpu->CreateTexture(&desc,nullptr,&colour);gpu->SetName(&colour,"ara_once.colour");
        gpu->CreateTexture(&desc,nullptr,&shine);gpu->SetName(&shine,"ara_once.shine");
        desc.format=Format::R8_UINT;
        gpu->CreateTexture(&desc,nullptr,&chosen);gpu->SetName(&chosen,"ara_once.chosen");
        TextureDesc half=desc;
        half.width=(desc.width+1)/2;half.height=(desc.height+1)/2;half.format=Format::R11G11B10_FLOAT;
        gpu->CreateTextureZeroed(&half,&left[0]);gpu->SetName(&left[0],"ara_once.left");
        half.format=Format::R16G16B16A16_FLOAT;
        gpu->CreateTextureZeroed(&half,&left[1]);gpu->SetName(&left[1],"ara_once.left_sun");
        left_some=false;
        under={};
        tiles={(desc.width+7)/8,(desc.height+7)/8};
        GPUBufferDesc b;
        b.usage=Usage::DEFAULT;b.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;b.misc_flags=ResourceMiscFlag::BUFFER_STRUCTURED;b.stride=sizeof(uint32_t);
        b.size=uint64_t(tiles.x*tiles.y)*64*b.stride;   // four materials in every four pixels, at worst
        gpu->CreateBuffer(&b,nullptr,&groups);gpu->SetName(&groups,"ara_once.groups");
        b.size=uint64_t(tiles.x*tiles.y)*2*b.stride;
        gpu->CreateBuffer(&b,nullptr,&squares);gpu->SetName(&squares,"ara_once.squares");
    }
    if (coats && !under.IsValid()) {
        desc.format=Format::R16G16B16A16_UNORM;
        gpu->CreateTexture(&desc,nullptr,&under);gpu->SetName(&under,"ara_once.under");
    }
    if (table.desc.size<list_of.size()*sizeof(uint32_t)) {
        GPUBufferDesc b;
        b.usage=Usage::DEFAULT;b.bind_flags=BindFlag::SHADER_RESOURCE;b.misc_flags=ResourceMiscFlag::BUFFER_STRUCTURED;b.stride=sizeof(uint32_t);
        b.size=(list_of.size()*3/2+64)*b.stride;
        gpu->CreateBuffer(&b,nullptr,&table);gpu->SetName(&table,"ara_once.table");
    }
    if (!counts.IsValid()) {
        GPUBufferDesc b;
        b.usage=Usage::DEFAULT;
        b.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;b.misc_flags=ResourceMiscFlag::BUFFER_RAW|ResourceMiscFlag::INDIRECT_ARGS;b.stride=0;b.size=counts_size;
        gpu->CreateBuffer(&b,nullptr,&counts);gpu->SetName(&counts,"ara_once.counts");
    }
}

// Before the steps, which are written down on several threads
void Once::prepare(const wi::scene::Scene& around,const Texture& light) {
    look(around);
    make(light);
    left_ready=left_some;left_some=false;
    half[0]=nullptr;
}

// After everything has been drawn into the depth, in the same list of commands
void Once::sort(const Frame& f,float front,CommandList cmd) {
    auto* gpu=GetDevice();
    gpu->EventBegin("Sort by material",cmd);
    auto range=wi::profiler::BeginRangeGPU("Sort by material",cmd);
    wi::renderer::BindCommonResources(cmd);
    static const auto none=[] {std::array<uint32_t,counts_size/4> all{};for (uint32_t i=0;i<most_lists+2;++i) all[i*3+1]=all[i*3+2]=1;return all;}();
    gpu->UpdateBuffer(&counts,none.data(),cmd,counts_size);
    gpu->UpdateBuffer(&table,list_of.data(),cmd,list_of.size()*sizeof(uint32_t));
    auto& seen=wi::renderer::SeenClustersBuffer();
    GPUBarrier before[]={
        GPUBarrier::Buffer(&counts,ResourceState::COPY_DST,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Buffer(&table,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE_COMPUTE),
        GPUBarrier::Buffer(&squares,ResourceState::SHADER_RESOURCE_COMPUTE,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Image(f.drawn,f.drawn->desc.layout,ResourceState::SHADER_RESOURCE_COMPUTE),
        GPUBarrier::Image(f.depth,f.depth->desc.layout,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Image(f.velocity,ResourceState::UNDEFINED,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Image(f.light,ResourceState::UNDEFINED,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Image(f.normal,ResourceState::UNDEFINED,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Image(&chosen,ResourceState::UNDEFINED,ResourceState::UNORDERED_ACCESS),
        GPUBarrier::Buffer(&groups,ResourceState::SHADER_RESOURCE_COMPUTE,ResourceState::UNORDERED_ACCESS),
    };
    gpu->Barrier(before,arraysize(before),cmd);
    if (seen.IsValid()) gpu->Barrier(GPUBarrier::Buffer(&seen,ResourceState::SHADER_RESOURCE_COMPUTE,ResourceState::UNORDERED_ACCESS),cmd);
    gpu->BindComputeShader(&sort_pixels,cmd);
    gpu->BindResource(f.drawn,0,cmd);
    gpu->BindResource(&table,1,cmd);
    gpu->BindUAV(&counts,0,cmd);
    gpu->BindUAV(&squares,1,cmd);
    gpu->BindUAV(f.velocity,2,cmd);
    for (int i=0;i<5;++i) gpu->BindUAV(f.depth,3+i,cmd,i);
    GPUResource nothing;
    gpu->BindUAV(seen.IsValid()?&seen:&nothing,8,cmd);
    gpu->BindUAV(f.light,9,cmd);
    gpu->BindUAV(f.normal,10,cmd);
    gpu->BindUAV(&chosen,11,cmd);
    const Push push{tiles.x*tiles.y,0,lists,0,front};
    gpu->PushConstants(&push,sizeof push,cmd);
    gpu->EventBegin("Count",cmd);
    gpu->Dispatch(tiles.x,tiles.y,1,cmd);
    gpu->EventEnd(cmd);

    gpu->EventBegin("Spread",cmd);
    gpu->Barrier(GPUBarrier::Memory(&counts),cmd);
    gpu->Barrier(GPUBarrier::Image(&chosen,ResourceState::UNORDERED_ACCESS,chosen.desc.layout),cmd);
    gpu->BindComputeShader(&starts,cmd);
    gpu->PushConstants(&push,sizeof push,cmd);
    gpu->Dispatch(1,1,1,cmd);
    gpu->Barrier(GPUBarrier::Memory(&counts),cmd);
    gpu->BindComputeShader(&spread,cmd);
    gpu->BindResource(&chosen,0,cmd);
    gpu->BindUAV(&groups,1,cmd);
    gpu->PushConstants(&push,sizeof push,cmd);
    gpu->Dispatch(tiles.x,tiles.y,1,cmd);
    gpu->EventEnd(cmd);
    GPUBarrier after[]={
        GPUBarrier::Buffer(&counts,ResourceState::UNORDERED_ACCESS,ResourceState::INDIRECT_ARGUMENT|ResourceState::SHADER_RESOURCE_COMPUTE),
        GPUBarrier::Buffer(&groups,ResourceState::UNORDERED_ACCESS,ResourceState::SHADER_RESOURCE_COMPUTE),
        GPUBarrier::Buffer(&squares,ResourceState::UNORDERED_ACCESS,ResourceState::SHADER_RESOURCE_COMPUTE),
        GPUBarrier::Image(f.drawn,ResourceState::SHADER_RESOURCE_COMPUTE,f.drawn->desc.layout),
        GPUBarrier::Image(f.depth,ResourceState::UNORDERED_ACCESS,f.depth->desc.layout),
    };
    gpu->Barrier(after,arraysize(after),cmd);
    if (seen.IsValid()) gpu->Barrier(GPUBarrier::Buffer(&seen,ResourceState::UNORDERED_ACCESS,ResourceState::SHADER_RESOURCE_COMPUTE),cmd);
    wi::profiler::EndRange(range);
    gpu->EventEnd(cmd);
}

// When it is known which decals lie where
void Once::matter(const Frame& f,CommandList cmd) {
    auto* gpu=GetDevice();
    gpu->EventBegin("Materials",cmd);
    auto range=wi::profiler::BeginRangeGPU("Materials",cmd);
    wi::renderer::BindCommonResources(cmd);
    gpu->Barrier(GPUBarrier::Image(&colour,colour.desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
    gpu->Barrier(GPUBarrier::Image(&shine,shine.desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
    if (coats) gpu->Barrier(GPUBarrier::Image(&under,under.desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
    gpu->BindResource(&groups,0,cmd);
    gpu->BindResource(&chosen,1,cmd);
    gpu->BindResource(&counts,2,cmd);
    gpu->BindUAV(f.normal,0,cmd);
    gpu->BindUAV(&colour,1,cmd);
    gpu->BindUAV(&shine,2,cmd);
    gpu->BindUAV(f.light,3,cmd);
    gpu->BindUAV(f.velocity,4,cmd);
    if (coats) gpu->BindUAV(&under,5,cmd);
    for (uint32_t i=0;i<steps.size();++i) {
        if (i==0 || steps[i].shader!=steps[i-1].shader) gpu->BindComputeShader(steps[i].shader,cmd);
        const Push push{tiles.x*tiles.y,steps[i].list,0,steps[i].material,0};
        gpu->PushConstants(&push,sizeof push,cmd);
        gpu->DispatchIndirect(&counts,push.list*sizeof(IndirectDispatchArgs),cmd);
    }
    gpu->Barrier(GPUBarrier::Image(&colour,ResourceState::UNORDERED_ACCESS,colour.desc.layout),cmd);
    gpu->Barrier(GPUBarrier::Image(&shine,ResourceState::UNORDERED_ACCESS,shine.desc.layout),cmd);
    if (coats) gpu->Barrier(GPUBarrier::Image(&under,ResourceState::UNORDERED_ACCESS,under.desc.layout),cmd);
    gpu->Barrier(GPUBarrier::Image(f.normal,ResourceState::UNORDERED_ACCESS,f.normal->desc.layout),cmd);
    gpu->Barrier(GPUBarrier::Image(f.velocity,ResourceState::UNORDERED_ACCESS,f.velocity->desc.layout),cmd);
    gpu->Barrier(GPUBarrier::Memory(f.light),cmd);
    wi::profiler::EndRange(range);
    gpu->EventEnd(cmd);
}

bool Once::widens(const Frame& f) const {return f.gathered && !later && !painting_truth();}

void Once::light(const Frame& f,CommandList cmd) {
    auto* gpu=GetDevice();
    gpu->EventBegin("Light",cmd);
    auto range=wi::profiler::BeginRangeGPU("Light",cmd);
    wi::renderer::BindCommonResources(cmd);
    gpu->BindResource(&squares,0,cmd);
    gpu->BindResource(f.normal,1,cmd);
    gpu->BindResource(&colour,2,cmd);
    gpu->BindResource(&shine,3,cmd);
    if (coats) gpu->BindResource(&under,4,cmd);
    gpu->BindUAV(f.light,0,cmd);
    const bool truth=painting_truth() && paint[0].IsValid() && paint[1].IsValid() && clean.IsValid(), done=truth && painting==3 && paths>0;
    if (truth) {
        if (total.desc.width!=f.light->desc.width || total.desc.height!=f.light->desc.height) {
            TextureDesc desc;
            desc.width=f.light->desc.width;desc.height=f.light->desc.height;desc.format=Format::R32G32B32A32_FLOAT;
            desc.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;desc.layout=ResourceState::SHADER_RESOURCE_COMPUTE;
            for (Texture* t:{&total,&smooth[0],&smooth[1]}) {gpu->CreateTexture(&desc,nullptr,t);gpu->SetName(t,"ara_once.total");}
            paths=0;
        }
        const auto written=[&](const Texture& t,bool on) {const auto a=t.desc.layout,b=ResourceState::UNORDERED_ACCESS;gpu->Barrier(GPUBarrier::Image(&t,on?a:b,on?b:a),cmd);};
        if (done && !filtered) {
            filtered=true;
            gpu->BindComputeShader(&clean,cmd);
            for (uint32_t i=0;i<6;++i) { // the last one keeps the places in the other texture
                const Push push{0,i,0,paths,0};
                gpu->PushConstants(&push,sizeof push,cmd);
                gpu->BindResource(i?&smooth[(i-1)%2]:&total,5,cmd);
                written(smooth[i%2],true);
                gpu->BindUAV(&smooth[i%2],2,cmd);
                gpu->Dispatch(tiles.x,tiles.y,1,cmd);
                written(smooth[i%2],false);
            }
        }
        gpu->BindResource(&smooth[0],5,cmd);
        written(total,true);
        gpu->BindUAV(&total,1,cmd);
        gpu->BindResource(&smooth[1],6,cmd);
    }
    left_some=f.gathered && !truth;
    if (left_some) {
        for (auto& t:left) gpu->Barrier(GPUBarrier::Image(&t,t.desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
        gpu->ClearUAV(&left[0],0,cmd);
        gpu->Barrier(GPUBarrier::Memory(&left[0]),cmd);
        gpu->BindUAV(&left[0],1,cmd);
        gpu->BindUAV(&left[1],2,cmd);
    }
    const bool widens=left_some && half[0];
    if (widens) {
        gpu->Barrier(GPUBarrier::Image(f.wide,f.wide->desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
        for (uint32_t i=0;i<3;++i) gpu->BindResource(half[i],5+i,cmd);
        gpu->BindUAV(f.wide,3,cmd);
    }
    for (uint32_t i=0;i<(coats?2u:1u);++i) {
        gpu->BindComputeShader(truth?&paint[i]:&shade[widens?2:f.gathered][i],cmd);
        const Push push{tiles.x*tiles.y,i,truth?uint32_t(wi::renderer::raytracing_inclusion_mask_diffuse):0,truth?paths:0,truth?(done?1.f:0.f):contact};
        gpu->PushConstants(&push,sizeof push,cmd);
        gpu->DispatchIndirect(&counts,at_light+i*sizeof(IndirectDispatchArgs),cmd);
    }
    if (left_some) for (auto& t:left) gpu->Barrier(GPUBarrier::Image(&t,ResourceState::UNORDERED_ACCESS,t.desc.layout),cmd);
    if (widens) gpu->Barrier(GPUBarrier::Image(f.wide,ResourceState::UNORDERED_ACCESS,f.wide->desc.layout),cmd);
    if (truth) gpu->Barrier(GPUBarrier::Image(&total,ResourceState::UNORDERED_ACCESS,total.desc.layout),cmd);
    if (truth && !done) ++paths;
    gpu->Barrier(GPUBarrier::Image(f.light,ResourceState::UNORDERED_ACCESS,f.light->desc.layout),cmd);
    wi::profiler::EndRange(range);
    gpu->EventEnd(cmd);
}
}

// What the light on everything would be, see araTruthCS.hlsl. 1 before a world is loaded: whatever is drawn is as fine as it was made, and the same for rays, or a lighter version
// would throw its shadow on the full one. 2: from now on every picture adds one path per pixel. 3: show what they found without its noise, the first time as it is and then with
// smooth edges after some pictures. 0: the usual picture again.
ARA int ara_truth(int mode) {
    if (!GetDevice()->CheckCapability(GraphicsDeviceCapability::RAYTRACING)) return -1;
    if (mode==1) {wi::scene::ara_rays_finest=true;wi::renderer::SetMeshShaderAllowed(false);}
    if (mode==2 && ara::painting!=2) {ara::paint_truth();ara::paths=0;}
    if (mode==3 && ara::painting!=3) ara::filtered=false;
    ara::painting=mode;
    return int(ara::paths);
}
