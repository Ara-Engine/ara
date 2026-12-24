// Smoke, fire and steam that move by themselves. Each is a box with a grid, see araGas.hlsli for the way it works and araGasCS.hlsl for the steps. All of it happens on the card, and only where there is some gas.
#include "ara.hpp"
#include "fluid.hpp"
#include "shaders/ShaderInterop_Renderer.h"
#include <map>
using namespace wi::graphics;

namespace ara {
// As in araGas.hlsli
struct GasInfo {
    vec3 origin; float cell;
    uint32_t size[3],solids;
    vec3 up; float dt;
    uint32_t blocks[3],vents;
    vec3 wind; float weight;
    float cool,fade,burn,soot;
    float curl,swell; uint32_t flags; float bright;
    vec3 color; float thick;
    vec3 flame; float time;
    vec3 lamp; float spare;
};
constexpr int most_vents=32,turns=8;
constexpr uint32_t most_shades=8,shade_tile=128,shade_row=4; // as in araSmokeShadow.hlsli
struct Step {std::vector<AraBlocker> solids;std::vector<AraVent> vents;float seconds=0;};
struct Gas {
    AraGas set{};
    GasInfo info{};
    GPUBuffer about,solids,vents,seen,kept,list,counts,sums,back[3];
    gpu::Texture still,speed[2],matter[2],whirl,wall,open,rest,pressure,lit;
    Step due;                   // all that came since the last picture
    std::vector<uint16_t> away;
    bool look=true;             // the walls are new
    bool still_air=true;        // the wind is new, so the empty parts have to learn about it
    int now=0;                  // which of matter is the newest
    uint32_t asked=0;
    float time=0,moved=0;       // moved: seconds it went on for the picture named by "stepped"
    uint64_t stepped=~0ull;
    uint64_t lighted=~0ull;     // the picture for which the light in it was last found
};
static std::map<uint32_t,std::unique_ptr<Gas>> gases;
static uint32_t names=0;
static Shader listed,move_,faces,press,apply_,whirl,light_,shadow,march,put;
static gpu::Texture shade;
static GPUBuffer shades;
static bool shaded=false;
static wi::jobsystem::context loading;
constexpr auto read=ResourceState::SHADER_RESOURCE_COMPUTE,write=ResourceState::UNORDERED_ACCESS;

static void load_shaders() { // when a game has its first gas
    static bool asked=false;
    if (asked) return;
    asked=true;
    const std::tuple<Shader*,const char*,const char*> all[]={{&listed,"araGasCS.cso","LIST"},{&move_,"araGasCS.cso","MOVE"},{&faces,"araGasCS.cso","FACES"},{&press,"araGasCS.cso","PRESS"},{&apply_,"araGasCS.cso","APPLY"},
        {&whirl,"araGasCS.cso","WHIRL"},{&light_,"araGasCS.cso","LIGHT"},{&shadow,"araGasCS.cso","SHADOW"},{&march,"araSmokeCS.cso","MARCH"},{&put,"araSmokeCS.cso","PUT"}};
    for (auto [shader,file,define]:all) wi::jobsystem::Execute(loading,[shader,file,define](wi::jobsystem::JobArgs) {wi::renderer::LoadShader(ShaderStage::CS,*shader,file,ShaderModel::SM_6_0,{define});});
}
static bool works() { // the log says which shader does not compile
    for (auto* s:{&listed,&move_,&faces,&press,&apply_,&whirl,&light_,&shadow,&march,&put}) if (!s->IsValid()) return false;
    return true;
}
bool gases_pending() {return wi::jobsystem::IsBusy(loading);}
bool cook_gases() {load_shaders();wi::jobsystem::Wait(loading);return works();}
void clear_gases() {wi::jobsystem::Wait(loading);gases.clear();shade={};shades={};shaded=false;}
bool gases_due() {return !gases.empty();}

static Gas* find(uint32_t id) {auto it=gases.find(id);return it==gases.end()?nullptr:it->second.get();}
static vec3 over(vec3 v,float by) {return {v.x/by,v.y/by,v.z/by};}
static void tell(Gas& g) {
    auto& i=g.info;auto& s=g.set;
    i.origin=s.origin;i.cell=s.cell;
    i.size[0]=uint32_t(s.nx);i.size[1]=uint32_t(s.ny);i.size[2]=uint32_t(s.nz);
    for (int k=0;k<3;++k) i.blocks[k]=(i.size[k]+3)/4;
    i.up=over(s.up,s.cell);i.wind=over(s.wind,s.cell);i.weight=s.weight;
    i.cool=s.cool;i.fade=s.fade;i.burn=s.burn;i.soot=s.soot;i.curl=s.curl;i.swell=s.swell;
    i.flags=s.flags;i.bright=s.bright;i.color=s.color;i.thick=s.thick;i.flame=s.flame;i.lamp=s.lamp;
}
ARA uint32_t ara_gas_create(const AraGas* set) {
    load_shaders();
    auto g=std::make_unique<Gas>();
    auto& s=g->set;
    s=*set;
    s.nx=std::clamp(s.nx,8,256);s.ny=std::clamp(s.ny,8,256);s.nz=std::clamp(s.nz,8,256);
    tell(*g);
    const uint64_t blocks=uint64_t(g->info.blocks[0])*g->info.blocks[1]*g->info.blocks[2];
    g->about=buffer("ara_gas.about",1,sizeof(GasInfo));
    g->solids=buffer("ara_gas.solids",most_solids,sizeof(AraBlocker));
    g->vents=buffer("ara_gas.vents",most_vents,sizeof(AraVent));
    g->seen=buffer("ara_gas.seen",blocks,4);
    g->kept=buffer("ara_gas.kept",blocks,4);
    g->list=buffer("ara_gas.list",blocks,4);
    g->counts=buffer("ara_gas.counts",4,4,true,ResourceMiscFlag::INDIRECT_ARGS);
    g->sums=buffer("ara_gas.sums",4,4,true);
    for (auto& b:g->back) b=buffer("ara_gas.back",4,4,false,ResourceMiscFlag::NONE,Usage::READBACK);
    auto make=[&](const char* name,Format format) {return grid(name,s.nx,s.ny,s.nz,format);};
    for (auto& t:g->speed) t=make("ara_gas.speed",Format::R16G16B16A16_FLOAT);
    for (auto& t:g->matter) t=make("ara_gas.matter",Format::R16G16B16A16_FLOAT);
    g->whirl=make("ara_gas.whirl",Format::R16G16B16A16_FLOAT);
    g->wall=make("ara_gas.wall",Format::R16G16B16A16_FLOAT);
    g->open=make("ara_gas.open",Format::R8G8B8A8_UNORM);
    g->rest=make("ara_gas.rest",Format::R32_FLOAT);
    g->pressure=make("ara_gas.pressure",Format::R32_FLOAT);
    g->lit=grid("ara_gas.lit",(s.nx+1)/2,(s.ny+1)/2,(s.nz+1)/2,Format::R16G16B16A16_FLOAT);
    g->away.assign(size_t(s.nx)*size_t(s.ny)*size_t(s.nz),255);
    gases[++names]=std::move(g);
    return names;
}
ARA void ara_gas_set(uint32_t id,const AraGas* set) {
    if (auto* g=find(id)) {const auto old=g->set;g->set=*set;if (std::memcmp(&old.wind,&set->wind,sizeof(vec3)) || (old.flags^set->flags)&1) g->still_air=true;g->set.nx=old.nx;g->set.ny=old.ny;g->set.nz=old.nz;tell(*g);}
}
ARA void ara_gas_remove(uint32_t id) {gases.erase(id);if (gases.empty()) shaded=false;}
int smoke_shadows() {return shaded?GetDevice()->GetDescriptorIndex(&shades,SubresourceType::SRV)+1:0;}
ARA void ara_gas_size(uint32_t id,int* nx,int* ny,int* nz) {if (auto* g=find(id)) {*nx=g->set.nx;*ny=g->set.ny;*nz=g->set.nz;}}
ARA void ara_gas_walls(uint32_t id,const uint16_t* away) {if (auto* g=find(id)) {std::memcpy(g->away.data(),away,g->away.size()*2);g->look=g->still_air=true;}}
ARA void ara_gas_step(uint32_t id,const AraBlocker* solids,int count,const AraVent* vents,int holes,float seconds) {
    auto* g=find(id);
    if (!g) return;
    auto& s=g->due;
    s.seconds+=seconds;
    s.solids.assign(solids,solids+std::min(count,most_solids));
    const size_t old=s.vents.size();
    s.vents.insert(s.vents.end(),vents,vents+std::min(size_t(holes),most_vents-old));
    const float cell=g->set.cell;
    const vec3 o=g->set.origin;
    for (auto& b:s.solids) into_cells(b,o,cell);
    for (size_t i=old;i<s.vents.size();++i) {auto& v=s.vents[i];v.at=over({v.at.x-o.x,v.at.y-o.y,v.at.z-o.z},cell);v.speed=over(v.speed,cell);v.radius=std::max(.9f,v.radius/cell);v.push/=cell;}
}
ARA int ara_gas_look(uint32_t id,vec4* fire) {
    auto* g=find(id);
    if (!g || g->asked<3) return 0;
    uint32_t sum[4];
    std::memcpy(sum,g->back[g->asked%3].mapped_data,sizeof sum); // written three pictures ago
    if (!sum[0]) return 0;
    const float cell=g->set.cell,all=float(sum[0])/16;
    *fire={g->set.origin.x+float(sum[1])/all*cell,g->set.origin.y+float(sum[2])/all*cell,g->set.origin.z+float(sum[3])/all*cell,float(sum[0])/64*8*cell*cell*cell*g->set.bright*1.15f};
    return 1;
}

static void change(const GPUBuffer& b,ResourceState from,ResourceState to,CommandList cmd) {GetDevice()->Barrier(GPUBarrier::Buffer(&b,from,to),cmd);}
static void change(std::initializer_list<const gpu::Texture*> all,bool writable,CommandList cmd) {
    GPUBarrier b[8];
    uint32_t n=0;
    for (auto* t:all) b[n++]=writable?GPUBarrier::Image(t,read,write):GPUBarrier::Image(t,write,read);
    GetDevice()->Barrier(b,n,cmd);
}
static void step(Gas& g,const Step& s,float dt,CommandList cmd) {
    auto* card=GetDevice();
    g.info.solids=uint32_t(s.solids.size());g.info.vents=uint32_t(s.vents.size());
    g.info.flags=g.set.flags|(g.still_air?4u:0);g.still_air=false;
    g.info.dt=dt;g.info.time=std::fmod(g.time+=dt,600.f);
    auto upload=[&](GPUBuffer& b,const void* data,size_t size) {
        if (!size) return;
        change(b,read,ResourceState::COPY_DST,cmd);
        card->UpdateBuffer(&b,data,cmd,size);
        change(b,ResourceState::COPY_DST,read,cmd);
    };
    const uint32_t zero[]={0,1,1,0};
    upload(g.about,&g.info,sizeof g.info);
    upload(g.solids,s.solids.data(),s.solids.size()*sizeof(AraBlocker));
    upload(g.vents,s.vents.data(),s.vents.size()*sizeof(AraVent));
    upload(g.counts,zero,sizeof zero);

    card->BindResource(&g.about,0,cmd);
    for (auto* b:{&g.seen,&g.kept,&g.list,&g.counts}) change(*b,read,write,cmd);
    card->BindComputeShader(&listed,cmd);
    card->BindResource(&g.vents,1,cmd);
    card->BindUAV(&g.seen,0,cmd);card->BindUAV(&g.kept,1,cmd);card->BindUAV(&g.list,2,cmd);card->BindUAV(&g.counts,3,cmd);
    card->Dispatch((g.info.blocks[0]*g.info.blocks[1]*g.info.blocks[2]+63)/64,1,1,cmd);
    card->Barrier(GPUBarrier::Memory(&g.seen),cmd);
    card->ClearUAV(&g.seen,0,cmd);
    card->Barrier(GPUBarrier::Memory(&g.seen),cmd);
    change(g.kept,write,read,cmd);change(g.list,write,read,cmd);change(g.counts,write,ResourceState::INDIRECT_ARGUMENT|read,cmd);

    auto& old=g.matter[g.now];
    auto& fresh=g.matter[1-g.now];
    change({&g.speed[1],&fresh,&g.wall},true,cmd);
    card->BindComputeShader(&move_,cmd);
    const GPUResource* in[]={&g.list,&g.speed[0],&old,&g.whirl,&g.still,&g.solids,&g.vents};
    card->BindResources(in,1,arraysize(in),cmd);
    const GPUResource* out[]={&g.speed[1],&fresh,&g.wall,&g.seen};
    card->BindUAVs(out,0,arraysize(out),cmd);
    card->DispatchIndirect(&g.counts,0,cmd);
    change({&g.speed[1],&fresh,&g.wall},false,cmd);
    change(g.seen,write,read,cmd);
    g.now=1-g.now;

    change({&g.open,&g.rest},true,cmd);
    card->BindComputeShader(&faces,cmd);
    card->BindResource(&g.speed[1],2,cmd);card->BindResource(&g.wall,3,cmd);card->BindResource(&fresh,4,cmd);card->BindResource(&g.kept,5,cmd);card->BindResource(&g.still,6,cmd);
    card->BindUAV(&g.open,0,cmd);card->BindUAV(&g.rest,1,cmd);
    card->DispatchIndirect(&g.counts,0,cmd);
    change({&g.open,&g.rest},false,cmd);

    change({&g.pressure},true,cmd);
    card->BindComputeShader(&press,cmd);
    card->BindResource(&g.open,2,cmd);card->BindResource(&g.rest,3,cmd);
    card->BindUAV(&g.pressure,0,cmd);
    for (uint32_t i=0;i<turns*2;++i) {
        if (i) card->Barrier(GPUBarrier::Memory(&g.pressure),cmd);
        const uint32_t odd=i&1;
        card->PushConstants(&odd,sizeof odd,cmd);
        card->DispatchIndirect(&g.counts,0,cmd);
    }
    change({&g.pressure},false,cmd);

    change({&g.speed[0]},true,cmd);
    card->BindComputeShader(&apply_,cmd);
    card->BindResource(&g.speed[1],2,cmd);card->BindResource(&g.wall,3,cmd);card->BindResource(&g.open,4,cmd);card->BindResource(&g.pressure,5,cmd);
    card->BindUAV(&g.speed[0],0,cmd);
    card->DispatchIndirect(&g.counts,0,cmd);
    change({&g.speed[0]},false,cmd);

    change({&g.whirl},true,cmd);
    change(g.sums,read,write,cmd);
    card->ClearUAV(&g.sums,0,cmd);
    card->Barrier(GPUBarrier::Memory(&g.sums),cmd);
    card->BindComputeShader(&whirl,cmd);
    card->BindResource(&g.speed[0],2,cmd);card->BindResource(&fresh,3,cmd);
    card->BindUAV(&g.whirl,0,cmd);card->BindUAV(&g.sums,1,cmd);
    card->DispatchIndirect(&g.counts,0,cmd);
    change({&g.whirl},false,cmd);
    change(g.sums,write,ResourceState::COPY_SRC,cmd);
    card->CopyResource(&g.back[g.asked%3],&g.sums,cmd);
    change(g.sums,ResourceState::COPY_SRC,read,cmd);
    change(g.counts,ResourceState::INDIRECT_ARGUMENT|read,read,cmd);
}
void step_gases(CommandList cmd,bool measured) {
    if (gases.empty() || gases_pending() || !works()) return;
    auto* card=GetDevice();
    const auto range=measured?wi::profiler::BeginRangeGPU("Gases",cmd):0;
    card->EventBegin("Gases",cmd);
    for (auto& [id,g]:gases) {
        if (g->look) {g->still=grid("ara_gas.still",g->set.nx,g->set.ny,g->set.nz,Format::R8G8_UNORM,g->away.data());g->look=false;}
        if (g->due.seconds<=0) continue;
        // Nothing but the picture depends on it. So a slow card takes larger steps instead of more, which would make it slower still
        const float all=std::min(g->due.seconds,.1f);
        const int n=all>.035f?2:1;
        for (int i=0;i<n;++i) step(*g,g->due,all/float(n),cmd);
        ++g->asked;
        g->due.seconds=0;g->due.vents.clear();
        g->moved=all;g->stepped=card->GetFrameCount();
    }
    card->EventEnd(cmd);
    if (measured) wi::profiler::EndRange(range);
}

// What the smoke takes from the sun, for the next picture
static void cast_shadows(const wi::RenderPath3D& path,CommandList cmd) {
    auto* card=GetDevice();
    struct {uint32_t count,picture,spare[2];XMFLOAT3 sun;float spare2;XMFLOAT4 balls[most_shades];} list{};
    if (!shades.IsValid()) {
        shades=buffer("ara_smoke.shades",sizeof(list)/4,4,true);
        TextureDesc d;
        d.width=shade_tile*shade_row;d.height=shade_tile*most_shades/shade_row;
        d.layout=ResourceState::SHADER_RESOURCE;
        d.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
        d.format=Format::R16G16B16A16_FLOAT;card->CreateTexture(&d,nullptr,&shade);card->SetName(&shade,"ara_smoke.shade");
    }
    std::vector<std::pair<float,Gas*>> near;
    for (auto& [id,g]:gases) {
        const auto& s=g->set;
        const XMFLOAT3 middle{s.origin.x+s.nx*s.cell/2,s.origin.y+s.ny*s.cell/2,s.origin.z+s.nz*s.cell/2};
        if (g->time>0 && !(s.flags&2)) near.push_back({wi::math::DistanceSquared(middle,path.camera->Eye),g.get()});
    }
    std::sort(near.begin(),near.end(),[](auto& a,auto& b) {return a.first<b.first;});
    list.sun=path.scene->weather.sunDirection;
    list.picture=uint32_t(card->GetDescriptorIndex(&shade,SubresourceType::SRV));
    card->Barrier(GPUBarrier::Image(&shade,ResourceState::SHADER_RESOURCE,write),cmd);
    card->BindComputeShader(&shadow,cmd);
    card->BindUAV(&shade,0,cmd);
    for (auto& [far,g]:near) {
        if (list.count==most_shades) break;
        const auto& s=g->set;
        const float x=s.nx*s.cell/2,y=s.ny*s.cell/2,z=s.nz*s.cell/2;
        const struct {XMFLOAT4 ball;XMFLOAT3 sun;uint32_t number;} push{{s.origin.x+x,s.origin.y+y,s.origin.z+z,std::sqrt(x*x+y*y+z*z)},list.sun,list.count};
        card->BindResource(&g->about,0,cmd);card->BindResource(&g->matter[g->now],1,cmd);card->BindResource(&g->kept,2,cmd);
        card->PushConstants(&push,sizeof push,cmd);
        card->Dispatch(shade_tile/8,shade_tile/8,1,cmd);
        list.balls[list.count++]=push.ball;
    }
    card->Barrier(GPUBarrier::Image(&shade,write,ResourceState::SHADER_RESOURCE),cmd);
    change(shades,ResourceState::SHADER_RESOURCE,ResourceState::COPY_DST,cmd);
    card->UpdateBuffer(&shades,&list,cmd,sizeof list);
    change(shades,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE,cmd);
    shaded=true;
}
// Between what is solid and what is seen through, after the liquids. The far ones first.
void draw_gases(const wi::RenderPath3D& path,const gpu::Texture& light,const gpu::Texture& depth,const gpu::Texture& velocity,CommandList cmd) {
    if (gases.empty() || gases_pending() || depth.desc.sample_count>1 || !has_flag(light.desc.bind_flags,BindFlag::UNORDERED_ACCESS) || !works()) return;
    auto* card=GetDevice();
    auto& w=wet_of(path);
    const uint32_t wide=(depth.desc.width+1)/2,high=(depth.desc.height+1)/2;
    if (w.smoke.desc.width!=wide || w.smoke.desc.height!=high) {
        TextureDesc d;
        d.width=wide;d.height=high;
        d.layout=read;
        d.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
        d.format=Format::R16G16B16A16_FLOAT;card->CreateTexture(&d,nullptr,&w.smoke);card->SetName(&w.smoke,"ara_smoke");
        d.format=Format::R32_FLOAT;card->CreateTexture(&d,nullptr,&w.behind);card->SetName(&w.behind,"ara_smoke.behind");
        d.format=Format::R16G16_FLOAT;card->CreateTexture(&d,nullptr,&w.drift);card->SetName(&w.drift,"ara_smoke.drift");
    }
    auto range=wi::profiler::BeginRangeGPU("Gas in the picture",cmd);
    card->EventBegin("Gas",cmd);
    wi::renderer::BindCommonResources(cmd);
    static uint64_t cast=~0ull;
    if (cast!=card->GetFrameCount()) {cast=card->GetFrameCount();cast_shadows(path,cmd);}
    std::vector<std::pair<float,Gas*>> all;
    for (auto& [id,g]:gases) {
        if (g->time<=0) continue;
        if (g->lighted!=card->GetFrameCount()) {
            g->lighted=card->GetFrameCount();
            change({&g->lit},true,cmd);
            card->BindComputeShader(&light_,cmd);
            card->BindResource(&g->about,0,cmd);card->BindResource(&g->matter[g->now],1,cmd);card->BindResource(&g->kept,2,cmd);
            card->BindUAV(&g->lit,0,cmd);
            card->Dispatch((g->lit.desc.width+3)/4,(g->lit.desc.height+3)/4,(g->lit.desc.depth+3)/4,cmd);
            change({&g->lit},false,cmd);
        }
        const auto& s=g->set;
        const XMFLOAT3 lo=xm(s.origin),hi={lo.x+s.nx*s.cell,lo.y+s.ny*s.cell,lo.z+s.nz*s.cell};
        const wi::primitive::AABB box(lo,hi);
        if (s.flags&2 || !path.camera->frustum.CheckBoxFast(box)) continue;
        all.push_back({wi::math::DistanceSquared(box.getCenter(),path.camera->Eye),g.get()});
    }
    GPUResource nothing;
    const bool moves=velocity.IsValid() && has_flag(velocity.desc.bind_flags,BindFlag::UNORDERED_ACCESS);
    std::sort(all.begin(),all.end(),[](auto& a,auto& b) {return a.first>b.first;});
    for (auto& [far,g]:all) {
        const auto& s=g->set;
        const XMFLOAT3 lo=xm(s.origin),hi={lo.x+s.nx*s.cell,lo.y+s.ny*s.cell,lo.z+s.nz*s.cell};
        const auto part=part_of(path,lo,hi,wide,high,8);
        const struct {XMUINT2 from;XMFLOAT2 size;float moved;} push{part.from,{2.f/float(depth.desc.width),2.f/float(depth.desc.height)},g->stepped==card->GetFrameCount()?g->moved:0};
        change({&w.smoke,&w.behind,&w.drift},true,cmd);
        card->BindComputeShader(&march,cmd);
        card->BindResource(&g->about,0,cmd);card->BindResource(&g->matter[g->now],1,cmd);card->BindResource(&g->lit,2,cmd);card->BindResource(&g->kept,3,cmd);card->BindResource(&g->speed[0],4,cmd);
        card->BindUAV(&w.smoke,0,cmd);card->BindUAV(&w.behind,1,cmd);card->BindUAV(&w.drift,2,cmd);
        card->PushConstants(&push,sizeof push,cmd);
        card->Dispatch(part.groups.x,part.groups.y,1,cmd);
        change({&w.smoke,&w.behind,&w.drift},false,cmd);
        card->Barrier(GPUBarrier::Image(&light,light.desc.layout,write),cmd);
        if (moves) card->Barrier(GPUBarrier::Image(&velocity,velocity.desc.layout,write),cmd);
        card->BindComputeShader(&put,cmd);
        card->BindResource(&w.smoke,0,cmd);card->BindResource(&w.behind,1,cmd);card->BindResource(&w.drift,2,cmd);
        card->BindUAV(&light,0,cmd);card->BindUAV(moves?&velocity:&nothing,1,cmd);
        card->PushConstants(&push,sizeof push,cmd);
        card->Dispatch(part.groups.x*2,part.groups.y*2,1,cmd);
        card->Barrier(GPUBarrier::Image(&light,write,light.desc.layout),cmd);
        if (moves) card->Barrier(GPUBarrier::Image(&velocity,write,velocity.desc.layout),cmd);
    }
    card->EventEnd(cmd);
    wi::profiler::EndRange(range);
}
}
