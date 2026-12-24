// Liquids that move by themselves. Each is a box with a grid and a list of drops, see araLiquid.hlsli for the way it works and araLiquidCS.hlsl for the steps. All of it happens on the card;
// the game only pours, drains and says what stands or moves in it, and gets back how high the water stands over every place of the box.
#include "ara.hpp"
#include "fluid.hpp"
#include "shaders/ShaderInterop_Renderer.h"
#include <map>
using namespace wi::graphics;

namespace ara {
// As in araLiquid.hlsli
struct PoolInfo {
    vec3 origin; float cell;
    uint32_t size[3],drops;
    vec3 gravity; float dt;
    uint32_t blocks[3],solids;
    float lively,thick,foam; uint32_t flags;
    uint32_t drains; float ahead,crust,spare;
    vec4 color;
    vec3 loss; float glow;
};
constexpr int most_drains=16,turns=22;
struct Step {std::vector<AraBlocker> solids;std::vector<vec4> drains;};
struct Pool {
    AraPool set{};
    PoolInfo info{};
    GPUBuffer about,solids,drains,drops,sums,seen,kept,list,counts,columns,back[3];
    gpu::Texture still,before,wall,shut,open,rest,pressure,flow;
    std::vector<AraDrop> coming;
    std::vector<Step> due;
    std::vector<uint16_t> away;
    bool look=false,fresh=true;     // the walls are new; nothing has been drawn or moved yet
    uint32_t next=0,asked=0;        // where the next drop goes; how often the heights were read
};
static std::map<uint32_t,std::unique_ptr<Pool>> pools;
static uint32_t names=0;
static float ahead=0;
static Shader scatter,listed,take,faces,press,apply_,gather,heights,smooth,shade,put,drop_vs,front_ps,wide_ps;
static PipelineState front_pso,wide_pso;
static wi::jobsystem::context loading;
static bool pipelines();

static void load_shaders() { // when a game has its first liquid
    static bool asked=false;
    if (asked) return;
    asked=true;
    auto load=[](ShaderStage stage,Shader& shader,const char* file,wi::vector<std::string> defines={}) {
        wi::jobsystem::Execute(loading,[&shader,stage,file,defines](wi::jobsystem::JobArgs) {wi::renderer::LoadShader(stage,shader,file,ShaderModel::SM_6_0,defines);});
    };
    const std::pair<Shader*,const char*> steps[]={{&scatter,"SCATTER"},{&listed,"LIST"},{&take,"TAKE"},{&faces,"FACES"},{&press,"PRESS"},{&apply_,"APPLY"},{&gather,"GATHER"},{&heights,"HEIGHTS"}};
    for (auto [shader,name]:steps) load(ShaderStage::CS,*shader,"araLiquidCS.cso",{name});
    load(ShaderStage::CS,smooth,"araWetCS.cso",{"SMOOTH"});load(ShaderStage::CS,shade,"araWetCS.cso",{"SHADE"});load(ShaderStage::CS,put,"araWetCS.cso",{"PUT"});
    load(ShaderStage::VS,drop_vs,"araDropVS.cso");load(ShaderStage::PS,front_ps,"araDropPS.cso");load(ShaderStage::PS,wide_ps,"araDropPS.cso",{"WIDE"});
}
bool fluids_pending() {return wi::jobsystem::IsBusy(loading) || gases_pending();}
bool cook_fluids() {load_shaders();wi::jobsystem::Wait(loading);return cook_gases() && pipelines();}
void clear_fluids() {wi::jobsystem::Wait(loading);pools.clear();clear_gases();}

GPUBuffer buffer(const char* name,uint64_t count,uint32_t stride,bool raw,ResourceMiscFlag more,Usage usage) {
    GPUBufferDesc d;
    d.usage=usage;
    d.size=count*stride;
    if (usage==Usage::DEFAULT) {
        d.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
        d.misc_flags=(raw?ResourceMiscFlag::BUFFER_RAW:ResourceMiscFlag::BUFFER_STRUCTURED)|more;
        d.stride=raw?0:stride;
    }
    GPUBuffer b;
    GetDevice()->CreateBufferZeroed(&d,&b);
    GetDevice()->SetName(&b,name);
    return b;
}
gpu::Texture grid(const char* name,int nx,int ny,int nz,Format format,const void* data) {
    TextureDesc d;
    d.type=TextureDesc::Type::TEXTURE_3D;
    d.width=uint32_t(nx);d.height=uint32_t(ny);d.depth=uint32_t(nz);
    d.format=format;
    d.bind_flags=BindFlag::SHADER_RESOURCE|(data?BindFlag::NONE:BindFlag::UNORDERED_ACCESS);
    d.layout=ResourceState::SHADER_RESOURCE_COMPUTE;
    SubresourceData init;
    init.data_ptr=data;init.row_pitch=d.width*GetFormatStride(format);init.slice_pitch=init.row_pitch*d.height;
    gpu::Texture t;
    if (data) GetDevice()->CreateTexture(&d,&init,&t); else GetDevice()->CreateTextureZeroed(&d,&t);
    GetDevice()->SetName(&t,name);
    return t;
}

void into_cells(AraBlocker& b,vec3 origin,float cell) {
    auto in=[&](vec3 v) {return vec3{v.x/cell,v.y/cell,v.z/cell};};
    b.at=in({b.at.x-origin.x,b.at.y-origin.y,b.at.z-origin.z});
    b.half=in(b.half);b.radius/=cell;b.speed=in(b.speed);b.push/=cell;
}

static Pool* find(uint32_t id) {auto it=pools.find(id);return it==pools.end()?nullptr:it->second.get();}
static void tell(Pool& p) {
    auto& i=p.info;auto& s=p.set;
    i.origin=s.origin;i.cell=s.cell;
    i.size[0]=uint32_t(s.nx);i.size[1]=uint32_t(s.ny);i.size[2]=uint32_t(s.nz);
    for (int k=0;k<3;++k) i.blocks[k]=(i.size[k]+3)/4;
    i.gravity={s.gravity.x/s.cell,s.gravity.y/s.cell,s.gravity.z/s.cell};
    i.dt=1/60.f;
    i.thick=std::clamp(s.thick,0.f,1.f);
    i.lively=.97f*std::pow(1-i.thick,3.f);
    i.foam=s.foam;i.crust=s.crust;i.flags=s.flags;i.color=s.color;i.loss=s.loss;i.glow=s.glow;
}
ARA uint32_t ara_pool_create(const AraPool* set) {
    load_shaders();
    auto p=std::make_unique<Pool>();
    p->set=*set;
    auto& s=p->set;
    s.nx=std::clamp(s.nx,8,256);s.ny=std::clamp(s.ny,8,256);s.nz=std::clamp(s.nz,8,256);
    s.room=std::clamp(s.room,1000,2000000);
    tell(*p);
    const uint64_t cells=uint64_t(s.nx)*uint64_t(s.ny)*uint64_t(s.nz),blocks=uint64_t(p->info.blocks[0])*p->info.blocks[1]*p->info.blocks[2];
    p->about=buffer("ara_pool.about",1,sizeof(PoolInfo));
    p->solids=buffer("ara_pool.solids",most_solids,sizeof(AraBlocker));
    p->drains=buffer("ara_pool.drains",most_drains,sizeof(vec4));
    p->drops=buffer("ara_pool.drops",uint64_t(s.room),sizeof(AraDrop));
    p->sums=buffer("ara_pool.sums",cells*7,4,true);
    p->seen=buffer("ara_pool.seen",blocks,4);
    p->kept=buffer("ara_pool.kept",blocks,4);
    p->list=buffer("ara_pool.list",blocks,4);
    p->counts=buffer("ara_pool.counts",4,4,true,ResourceMiscFlag::INDIRECT_ARGS);
    const uint64_t told=uint64_t(s.nx)*uint64_t(s.nz)*uint64_t(1+(s.ny+31)/32); // the heights, then how full the cells are
    p->columns=buffer("ara_pool.columns",told,sizeof(vec4));
    for (auto& b:p->back) b=buffer("ara_pool.back",told,sizeof(vec4),false,ResourceMiscFlag::NONE,Usage::READBACK);
    p->before=grid("ara_pool.before",s.nx,s.ny,s.nz,Format::R16G16B16A16_FLOAT);
    p->wall=grid("ara_pool.wall",s.nx,s.ny,s.nz,Format::R16G16B16A16_FLOAT);
    p->shut=grid("ara_pool.shut",s.nx,s.ny,s.nz,Format::R8_UINT);
    p->flow=grid("ara_pool.flow",s.nx,s.ny,s.nz,Format::R16G16B16A16_FLOAT);
    p->open=grid("ara_pool.open",s.nx,s.ny,s.nz,Format::R8G8B8A8_UNORM);
    p->rest=grid("ara_pool.rest",s.nx,s.ny,s.nz,Format::R32_FLOAT);
    p->pressure=grid("ara_pool.pressure",s.nx,s.ny,s.nz,Format::R32_FLOAT);
    p->away.assign(cells,255);
    p->look=true;
    pools[++names]=std::move(p);
    return names;
}
ARA void ara_pool_set(uint32_t id,const AraPool* set) {
    if (auto* p=find(id)) {auto old=p->set;p->set=*set;p->set.nx=old.nx;p->set.ny=old.ny;p->set.nz=old.nz;p->set.room=old.room;tell(*p);}
}
ARA void ara_pool_remove(uint32_t id) {pools.erase(id);}
ARA void ara_pool_size(uint32_t id,int* nx,int* ny,int* nz) {if (auto* p=find(id)) {*nx=p->set.nx;*ny=p->set.ny;*nz=p->set.nz;}}
ARA void ara_pool_walls(uint32_t id,const uint16_t* away) {if (auto* p=find(id)) {std::memcpy(p->away.data(),away,p->away.size()*2);p->look=true;}}
ARA void ara_pool_pour(uint32_t id,const AraDrop* drops,int count) {if (auto* p=find(id)) p->coming.insert(p->coming.end(),drops,drops+count);}
ARA void ara_pool_step(uint32_t id,const AraBlocker* solids,int count,const vec4* drains,int holes) {
    auto* p=find(id);
    if (!p) return;
    if (p->due.size()>=40) p->due.erase(p->due.begin()); // nobody has looked for a while
    Step s;
    s.solids.assign(solids,solids+std::min(count,most_solids));
    s.drains.assign(drains,drains+std::min(holes,most_drains));
    for (auto& b:s.solids) into_cells(b,p->set.origin,p->set.cell);
    for (auto& d:s.drains) d={(d.x-p->set.origin.x)/p->set.cell,(d.y-p->set.origin.y)/p->set.cell,(d.z-p->set.origin.z)/p->set.cell,d.w/p->set.cell};
    p->due.push_back(std::move(s));
}
ARA void ara_pool_ahead(float seconds) {ahead=seconds;}
ARA int ara_pool_look(uint32_t id,vec4* columns) {
    auto* p=find(id);
    if (!p || p->asked<3) return 0;
    std::memcpy(columns,p->back[p->asked%3].mapped_data,size_t(p->set.nx)*size_t(p->set.nz)*sizeof(vec4)); // written three pictures ago
    return 1;
}
ARA float ara_pool_litres(uint32_t id,vec3 low,vec3 high) {
    auto* p=find(id);
    if (!p || p->asked<3) return 0;
    const auto& s=p->set;
    const int n[]={s.nx,s.ny,s.nz},deep=(s.ny+31)/32;
    const float a[]={(low.x-s.origin.x)/s.cell,(low.y-s.origin.y)/s.cell,(low.z-s.origin.z)/s.cell},b[]={(high.x-s.origin.x)/s.cell,(high.y-s.origin.y)/s.cell,(high.z-s.origin.z)/s.cell};
    int from[3],to[3];
    for (int k=0;k<3;++k) {from[k]=std::clamp(int(std::floor(a[k])),0,n[k]);to[k]=std::clamp(int(std::ceil(b[k])),0,n[k]);}
    auto part=[&](int k,int i) {return std::max(0.f,std::min(b[k],i+1.f)-std::max(a[k],float(i)));}; // of the cells at the edge only what lies inside counts
    const auto* full=static_cast<const uint32_t*>(p->back[p->asked%3].mapped_data)+size_t(s.nx)*size_t(s.nz)*4;
    float sum=0;
    for (int z=from[2];z<to[2];++z) for (int x=from[0];x<to[0];++x) {
        const auto* column=full+(size_t(z)*size_t(s.nx)+size_t(x))*size_t(deep)*4;
        float here=0;
        for (int y=from[1];y<to[1];++y) if (const uint32_t v=column[y>>3]>>((y&7)*4)&15) here+=float(v)*part(1,y);
        sum+=here*part(0,x)*part(2,z);
    }
    return sum/15*s.cell*s.cell*s.cell*1000;
}

static void step(Pool& p,const Step& s,CommandList cmd) {
    auto* card=GetDevice();
    p.info.solids=uint32_t(s.solids.size());p.info.drains=uint32_t(s.drains.size());
    const uint32_t zero[]={0,1,1,0};
    GPUBarrier uploads[4];
    uint32_t n=0;
    auto upload=[&](GPUBuffer& b,const void* data,size_t size) {
        if (!size) return;
        card->Barrier(GPUBarrier::Buffer(&b,ResourceState::SHADER_RESOURCE_COMPUTE,ResourceState::COPY_DST),cmd);
        card->UpdateBuffer(&b,data,cmd,size);
        uploads[n++]=GPUBarrier::Buffer(&b,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE_COMPUTE);
    };
    upload(p.about,&p.info,sizeof p.info);
    upload(p.solids,s.solids.data(),s.solids.size()*sizeof(AraBlocker));
    upload(p.drains,s.drains.data(),s.drains.size()*sizeof(vec4));
    upload(p.counts,zero,sizeof zero);
    card->Barrier(uploads,n,cmd);

    auto to=[&](std::initializer_list<const gpu::Texture*> all,bool write) {
        GPUBarrier b[8];uint32_t k=0;
        for (auto* t:all) b[k++]=write?GPUBarrier::Image(t,ResourceState::SHADER_RESOURCE_COMPUTE,ResourceState::UNORDERED_ACCESS):GPUBarrier::Image(t,ResourceState::UNORDERED_ACCESS,ResourceState::SHADER_RESOURCE_COMPUTE);
        card->Barrier(b,k,cmd);
    };
    auto change=[&](const GPUBuffer& b,ResourceState a,ResourceState z) {card->Barrier(GPUBarrier::Buffer(&b,a,z),cmd);};
    constexpr auto read=ResourceState::SHADER_RESOURCE_COMPUTE,write=ResourceState::UNORDERED_ACCESS;
    card->BindResource(&p.about,0,cmd);

    change(p.drops,read,write);change(p.sums,read,write);change(p.seen,read,write);
    card->ClearUAV(&p.seen,0,cmd);
    card->Barrier(GPUBarrier::Memory(&p.seen),cmd);
    card->BindComputeShader(&scatter,cmd);
    card->BindUAV(&p.drops,0,cmd);card->BindUAV(&p.sums,1,cmd);card->BindUAV(&p.seen,2,cmd);
    card->Dispatch((p.info.drops+63)/64,1,1,cmd);
    card->Barrier(GPUBarrier::Memory(&p.seen),cmd);card->Barrier(GPUBarrier::Memory(&p.sums),cmd);

    change(p.kept,read,write);change(p.list,read,write);change(p.counts,read,write);
    card->BindComputeShader(&listed,cmd);
    card->BindUAV(&p.seen,0,cmd);card->BindUAV(&p.kept,1,cmd);card->BindUAV(&p.list,2,cmd);card->BindUAV(&p.counts,3,cmd);
    card->Dispatch((p.info.blocks[0]*p.info.blocks[1]*p.info.blocks[2]+63)/64,1,1,cmd);
    change(p.kept,write,read);change(p.list,write,read);change(p.seen,write,read);
    change(p.counts,write,ResourceState::INDIRECT_ARGUMENT|read);
    card->BindResource(&p.list,1,cmd);

    to({&p.before,&p.wall,&p.pressure,&p.shut},true);
    card->BindComputeShader(&take,cmd);
    card->BindResource(&p.solids,2,cmd);card->BindResource(&p.still,3,cmd);
    card->BindUAV(&p.sums,0,cmd);card->BindUAV(&p.before,1,cmd);card->BindUAV(&p.wall,2,cmd);card->BindUAV(&p.pressure,3,cmd);card->BindUAV(&p.shut,4,cmd);
    card->DispatchIndirect(&p.counts,0,cmd);
    to({&p.before,&p.wall,&p.shut},false);
    change(p.sums,write,read);

    to({&p.open,&p.rest},true);
    card->BindComputeShader(&faces,cmd);
    card->BindResource(&p.before,2,cmd);card->BindResource(&p.wall,3,cmd);card->BindResource(&p.shut,4,cmd);
    card->BindUAV(&p.open,0,cmd);card->BindUAV(&p.rest,1,cmd);
    card->DispatchIndirect(&p.counts,0,cmd);
    to({&p.open,&p.rest},false);

    card->BindComputeShader(&press,cmd);
    card->BindResource(&p.open,2,cmd);card->BindResource(&p.rest,3,cmd);
    card->BindUAV(&p.pressure,0,cmd);
    for (uint32_t i=0;i<turns*2;++i) {
        card->Barrier(GPUBarrier::Memory(&p.pressure),cmd);
        const uint32_t odd=i&1;
        card->PushConstants(&odd,sizeof odd,cmd);
        card->DispatchIndirect(&p.counts,0,cmd);
    }
    to({&p.pressure},false);

    to({&p.flow},true);
    card->BindComputeShader(&apply_,cmd);
    card->BindResource(&p.before,2,cmd);card->BindResource(&p.wall,3,cmd);card->BindResource(&p.open,4,cmd);card->BindResource(&p.pressure,5,cmd);
    card->BindUAV(&p.flow,0,cmd);
    card->DispatchIndirect(&p.counts,0,cmd);
    to({&p.flow},false);

    card->BindComputeShader(&gather,cmd);
    card->BindResource(&p.before,1,cmd);card->BindResource(&p.flow,2,cmd);card->BindResource(&p.wall,3,cmd);card->BindResource(&p.drains,4,cmd);card->BindResource(&p.solids,5,cmd);card->BindResource(&p.shut,6,cmd);
    card->BindUAV(&p.drops,0,cmd);
    card->Dispatch((p.info.drops+63)/64,1,1,cmd);
    change(p.drops,write,read);
    change(p.counts,ResourceState::INDIRECT_ARGUMENT|read,read);
}

void step_fluids(CommandList cmd,bool measured) {
    if (pools.empty() || fluids_pending()) return;
    for (auto* s:{&scatter,&listed,&take,&faces,&press,&apply_,&gather,&heights}) if (!s->IsValid()) return; // a shader does not compile, the log says which
    auto* card=GetDevice();
    constexpr auto read=ResourceState::SHADER_RESOURCE_COMPUTE,write=ResourceState::UNORDERED_ACCESS;
    const auto range=measured?wi::profiler::BeginRangeGPU("Liquids",cmd):0; // only a whole picture gives the places for the times back
    card->EventBegin("Liquids",cmd);
    for (auto& [id,each]:pools) {
        auto& p=*each;
        if (p.look) {p.still=grid("ara_pool.still",p.set.nx,p.set.ny,p.set.nz,Format::R8G8_UNORM,p.away.data());p.look=false;}
        if (!p.coming.empty()) {
            const uint32_t room=uint32_t(p.set.room);
            if (p.coming.size()>room) p.coming.erase(p.coming.begin(),p.coming.end()-room);
            for (auto& d:p.coming) {
                d.at={(d.at.x-p.set.origin.x)/p.set.cell,(d.at.y-p.set.origin.y)/p.set.cell,(d.at.z-p.set.origin.z)/p.set.cell};
                d.speed={d.speed.x/p.set.cell,d.speed.y/p.set.cell,d.speed.z/p.set.cell};
            }
            card->Barrier(GPUBarrier::Buffer(&p.drops,read,ResourceState::COPY_DST),cmd);
            for (size_t from=0;from<p.coming.size();) {
                const size_t n=std::min(p.coming.size()-from,size_t(room-p.next));
                card->UpdateBuffer(&p.drops,p.coming.data()+from,cmd,n*sizeof(AraDrop),p.next*sizeof(AraDrop));
                from+=n;
                p.info.drops=std::max(p.info.drops,p.next+uint32_t(n));
                p.next=uint32_t((p.next+n)%room);
            }
            card->Barrier(GPUBarrier::Buffer(&p.drops,ResourceState::COPY_DST,read),cmd);
            p.coming.clear();
        }
        if (!p.info.drops) {p.due.clear();continue;}
        const bool moved=!p.due.empty();
        for (auto& s:p.due) step(p,s,cmd);
        p.due.clear();
        p.info.ahead=ahead;
        card->Barrier(GPUBarrier::Buffer(&p.about,read,ResourceState::COPY_DST),cmd);
        card->UpdateBuffer(&p.about,&p.info,cmd,sizeof p.info);
        card->Barrier(GPUBarrier::Buffer(&p.about,ResourceState::COPY_DST,read),cmd);
        if (moved) {
            card->Barrier(GPUBarrier::Buffer(&p.columns,read,write),cmd);
            card->BindComputeShader(&heights,cmd);
            card->BindResource(&p.about,0,cmd);card->BindResource(&p.flow,1,cmd);card->BindResource(&p.wall,2,cmd);card->BindResource(&p.still,3,cmd);
            card->BindUAV(&p.columns,0,cmd);
            card->Dispatch((p.info.size[0]+7)/8,(p.info.size[2]+7)/8,1,cmd);
            card->Barrier(GPUBarrier::Buffer(&p.columns,write,ResourceState::COPY_SRC),cmd);
            card->CopyResource(&p.back[p.asked++%3],&p.columns,cmd);
            card->Barrier(GPUBarrier::Buffer(&p.columns,ResourceState::COPY_SRC,read),cmd);
        }
    }
    card->EventEnd(cmd);
    if (measured) wi::profiler::EndRange(range);
}

ARA void ara_pools_run() {
    if (pools.empty() && !gases_due()) return;
    cook_fluids();
    auto cmd=GetDevice()->BeginCommandList();
    step_fluids(cmd,false);
    step_gases(cmd,false);
    GetDevice()->SubmitCommandLists();
}

static bool pipelines() {
    if (front_pso.IsValid() && wide_pso.IsValid()) return true;
    if (!drop_vs.IsValid() || !front_ps.IsValid() || !wide_ps.IsValid()) return false;
    static BlendState plain,sum;
    auto& b=sum.render_target[0];
    b.blend_enable=true;
    b.src_blend=b.dest_blend=b.src_blend_alpha=b.dest_blend_alpha=Blend::ONE;b.blend_op=b.blend_op_alpha=BlendOp::ADD;
    static RasterizerState raster;
    raster.cull_mode=CullMode::NONE;
    static DepthStencilState nearest,none;
    nearest.depth_enable=true;nearest.depth_write_mask=DepthWriteMask::ALL;nearest.depth_func=ComparisonFunc::GREATER;
    none.depth_enable=false;
    PipelineStateDesc d;
    d.vs=&drop_vs;d.rs=&raster;d.pt=PrimitiveTopology::TRIANGLESTRIP;
    d.ps=&front_ps;d.bs=&plain;d.dss=&nearest;
    GetDevice()->CreatePipelineState(&d,&front_pso);
    d.ps=&wide_ps;d.bs=&sum;d.dss=&none;
    GetDevice()->CreatePipelineState(&d,&wide_pso);
    return front_pso.IsValid() && wide_pso.IsValid();
}

ScreenPart part_of(const wi::RenderPath3D& path,XMFLOAT3 lo,XMFLOAT3 hi,uint32_t wide,uint32_t high,int more) {
    XMFLOAT2 first{1,1},last{0,0};
    for (int i=0;i<8;++i) {
        const auto c=XMVector4Transform(XMVectorSet(i&1?hi.x:lo.x,i&2?hi.y:lo.y,i&4?hi.z:lo.z,1),path.camera->GetViewProjection());
        const float far=XMVectorGetW(c);
        if (far<.05f) {first={0,0};last={1,1};break;} // a corner is behind the eye
        const float x=XMVectorGetX(c)/far*.5f+.5f,y=.5f-XMVectorGetY(c)/far*.5f;
        first={std::min(first.x,x),std::min(first.y,y)};last={std::max(last.x,x),std::max(last.y,y)};
    }
    const auto at=[](float part,uint32_t all,int more) {return uint32_t(std::clamp(int(std::clamp(part,-1.f,2.f)*float(all))+more,0,int(all)));};
    const XMUINT2 start{at(first.x,wide,-more)&~7u,at(first.y,high,-more)&~7u},end{at(last.x,wide,more+1),at(last.y,high,more+1)};
    return {start,{end.x>start.x?(end.x-start.x+7)/8:0,end.y>start.y?(end.y-start.y+7)/8:0}};
}

// Between what is solid and what is seen through. The nearest drops go into the depth, so whatever is drawn later knows them.
void draw_fluids(const wi::RenderPath3D& path,const gpu::Texture& light,const gpu::Texture& depth,const gpu::Texture& velocity,CommandList cmd) {
    if (pools.empty() || fluids_pending() || depth.desc.sample_count>1 || !has_flag(light.desc.bind_flags,BindFlag::UNORDERED_ACCESS) || !pipelines() || !smooth.IsValid() || !shade.IsValid() || !put.IsValid()) return;
    auto* card=GetDevice();
    auto& w=wet_of(path);
    const uint32_t wide=depth.desc.width,high=depth.desc.height;
    if (w.front.desc.width!=wide || w.front.desc.height!=high) {
        TextureDesc d;
        d.width=wide;d.height=high;
        d.layout=ResourceState::SHADER_RESOURCE_COMPUTE;
        auto make=[&](gpu::Texture& t,Format format,BindFlag bind,const char* name) {d.format=format;d.bind_flags=BindFlag::SHADER_RESOURCE|bind;card->CreateTexture(&d,nullptr,&t);card->SetName(&t,name);};
        make(w.front,Format::R32_FLOAT,BindFlag::RENDER_TARGET|BindFlag::UNORDERED_ACCESS,"ara_wet.front");
        make(w.smooth[0],Format::R32_FLOAT,BindFlag::UNORDERED_ACCESS,"ara_wet.smooth0");
        make(w.smooth[1],Format::R32_FLOAT,BindFlag::UNORDERED_ACCESS,"ara_wet.smooth1");
        make(w.wet,Format::R16G16B16A16_FLOAT,BindFlag::UNORDERED_ACCESS,"ara_wet.wet");
        d.width=(wide+1)/2;d.height=(high+1)/2;
        make(w.thick,Format::R16G16_FLOAT,BindFlag::RENDER_TARGET,"ara_wet.thick");
        w.front.desc.clear.color[0]=1e6f;
    }
    constexpr auto read=ResourceState::SHADER_RESOURCE_COMPUTE,write=ResourceState::UNORDERED_ACCESS;
    for (auto& [id,each]:pools) {
        auto& p=*each;
        if (!p.info.drops || p.info.flags&2) continue;
        const XMFLOAT3 lo=xm(p.set.origin),hi={lo.x+p.set.nx*p.set.cell,lo.y+p.set.ny*p.set.cell,lo.z+p.set.nz*p.set.cell};
        if (!path.camera->frustum.CheckBoxFast(wi::primitive::AABB(lo,hi))) continue;
        card->EventBegin("Liquid",cmd);
        auto range=wi::profiler::BeginRangeGPU("Liquid surface",cmd);
        wi::renderer::BindCommonResources(cmd);
        struct {uint32_t wide;XMFLOAT2 pixel;} seen{0,{1.f/wide,1.f/high}};
        GPUBarrier into[]={GPUBarrier::Buffer(&p.drops,read,ResourceState::SHADER_RESOURCE),GPUBarrier::Buffer(&p.about,read,ResourceState::SHADER_RESOURCE)};
        card->Barrier(into,arraysize(into),cmd);
        for (int pass=0;pass<2;++pass) {
            auto& target=pass?w.thick:w.front;
            if (pass) card->RenderPassBegin(std::array{RenderPassImage::RenderTarget(&target,RenderPassImage::LoadOp::CLEAR,RenderPassImage::StoreOp::STORE,ResourceState::UNDEFINED,read)}.data(),1,cmd);
            else {
                RenderPassImage both[]={RenderPassImage::RenderTarget(&target,RenderPassImage::LoadOp::CLEAR,RenderPassImage::StoreOp::STORE,ResourceState::UNDEFINED,read),
                    RenderPassImage::DepthStencil(&depth,RenderPassImage::LoadOp::LOAD,RenderPassImage::StoreOp::STORE,ResourceState::DEPTHSTENCIL,ResourceState::DEPTHSTENCIL,ResourceState::DEPTHSTENCIL)};
                card->RenderPassBegin(both,2,cmd);
            }
            Viewport port;
            port.width=float(target.desc.width);port.height=float(target.desc.height);
            card->BindViewports(1,&port,cmd);
            Rect all{0,0,int(target.desc.width),int(target.desc.height)};
            card->BindScissorRects(1,&all,cmd);
            card->BindPipelineState(pass?&wide_pso:&front_pso,cmd);
            card->BindResource(&p.about,0,cmd);card->BindResource(&p.drops,1,cmd);
            seen.wide=uint32_t(pass);
            if (pass) seen.pixel={1.f/w.thick.desc.width,1.f/w.thick.desc.height};
            card->PushConstants(&seen,sizeof seen,cmd);
            card->DrawInstanced(4,p.info.drops,0,0,cmd);
            card->RenderPassEnd(cmd);
        }
        GPUBarrier back[]={GPUBarrier::Buffer(&p.drops,ResourceState::SHADER_RESOURCE,read),GPUBarrier::Buffer(&p.about,ResourceState::SHADER_RESOURCE,read)};
        card->Barrier(back,arraysize(back),cmd);

        const auto part=part_of(path,lo,hi,wide,high,32); // smoothing reaches so far around it
        struct {XMINT2 way;float size,pixels;XMUINT2 from;} push{{1,0},p.set.cell*1.5f,path.camera->Projection._22*high*.5f,part.from};
        const gpu::Texture* from=&w.front;
        card->BindComputeShader(&smooth,cmd);
        for (int i=0;i<4;++i) {
            auto& to=w.smooth[i&1];
            push.way=i&1?XMINT2{0,1}:XMINT2{1,0};
            push.size=p.set.cell*(i<2?1.6f:.6f);
            card->Barrier(GPUBarrier::Image(&to,read,write),cmd);
            card->BindResource(from,0,cmd);card->BindUAV(&to,0,cmd);
            card->PushConstants(&push,sizeof push,cmd);
            card->Dispatch(part.groups.x,part.groups.y,1,cmd);
            card->Barrier(GPUBarrier::Image(&to,write,read),cmd);
            from=&to;
        }
        card->Barrier(GPUBarrier::Image(&w.wet,ResourceState::UNDEFINED,write),cmd);
        card->Barrier(GPUBarrier::Image(&light,light.desc.layout,read),cmd);
        card->BindComputeShader(&shade,cmd);
        card->BindResource(&p.about,0,cmd);card->BindResource(from,1,cmd);card->BindResource(&w.thick,2,cmd);card->BindResource(&light,3,cmd);card->BindResource(&p.flow,4,cmd);
        card->BindUAV(&w.wet,0,cmd);
        card->PushConstants(&push,sizeof push,cmd);
        card->Dispatch(part.groups.x,part.groups.y,1,cmd);
        card->Barrier(GPUBarrier::Image(&w.wet,write,read),cmd);
        card->Barrier(GPUBarrier::Image(&light,read,write),cmd);
        const bool moves=velocity.IsValid() && has_flag(velocity.desc.bind_flags,BindFlag::UNORDERED_ACCESS);
        if (moves) card->Barrier(GPUBarrier::Image(&velocity,velocity.desc.layout,write),cmd);
        card->BindComputeShader(&put,cmd);
        card->BindResource(from,0,cmd);card->BindResource(&w.wet,1,cmd);
        GPUResource nothing;
        card->BindUAV(&light,0,cmd);card->BindUAV(moves?&velocity:&nothing,1,cmd);
        card->PushConstants(&push,sizeof push,cmd);
        card->Dispatch(part.groups.x,part.groups.y,1,cmd);
        card->Barrier(GPUBarrier::Image(&light,write,light.desc.layout),cmd);
        if (moves) card->Barrier(GPUBarrier::Image(&velocity,write,velocity.desc.layout),cmd);
        wi::profiler::EndRange(range);
        card->EventEnd(cmd);
    }
}
}
