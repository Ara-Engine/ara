// The frame debugger: one picture, pass by pass. Every pass tells how long the card took, what it drew, how many triangles and pixels that was, with which shaders, and what it wrote.
// What it wrote is copied to where the processor can read it, exactly as it was, so that one can also ask what every pass did to one pixel.
#include "ara.hpp"
#include "watch.hpp"
#include <mutex>
#include <unordered_map>
using namespace wi::graphics;

namespace ara {
bool watching=false;
struct Target {std::string name;Format format;uint32_t wide=0,high=0;gpu::Texture copy;};
struct Written {gpu::Texture texture;int part=-1;ResourceState layout=ResourceState::UNDEFINED;bool depth=false;};
struct Event {
    std::string name;
    int parent=-1;
    uint32_t list=0,first=~0u,last=~0u,draws=0,dispatches=0,indirect=0;
    bool compute=false;
    uint64_t corners=0;
    std::vector<std::string> shaders;
    std::vector<uint32_t> counts;               // which counters belong to it
    std::vector<int> targets;
    std::vector<Written> written;
    std::vector<std::pair<uint32_t,uint32_t>> copying; // from one stamp to another nothing happened but copies for here
};
struct List {
    std::vector<int> open;
    std::unordered_map<const void*,ResourceState> layouts;
    std::vector<Written> pass;                  // what the render pass writes to, while there is one
    const void* shader=nullptr;
    int count=-1;
    bool whole=false;                           // the pass can be interrupted
    bool asks=false;                            // a query of the renderer is open
};
static std::recursive_mutex hold;
static thread_local bool own=false;             // what follows is for here
static std::unordered_map<const void*,std::string> names;
static std::unordered_map<const void*,List> lists;
static std::vector<Event> events;
static std::vector<Target> targets;
static uint32_t stamps=0,counts=0;
static size_t bytes=0;
static int wanted=0;                            // 1 the next picture is to be timed, 2 also what its passes wrote is kept
static bool pictures=false,done=false;
constexpr size_t most_bytes=size_t(3)<<30,large=size_t(100)<<20; // of anything larger, such as shadow maps, only the depth
struct Mine {Mine() {own=true;} ~Mine() {own=false;}};

static List& list_of(CommandList cmd) {return lists[cmd.internal_state];}
static uint32_t stamp(CommandList cmd) {
    if (stamps>=most_stamps) return ~0u;
    raw_stamp(cmd,stamps);
    return stamps++;
}
static void count_from(List& l,CommandList cmd) {if (counts<most_counts) {l.count=int(counts++);raw_count(cmd,uint32_t(l.count),true);if (!l.open.empty()) events[l.open.back()].counts.push_back(uint32_t(l.count));}}
static void count_to(List& l,CommandList cmd) {if (l.count>=0) raw_count(cmd,uint32_t(l.count),false);l.count=-1;}

void watch_name(const void* thing,const char* name) {std::scoped_lock _(hold);names[thing]=name;}
void watch_begin(const char* name,CommandList cmd) {
    if (own) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    if (l.count>=0) count_to(l,cmd);
    Event e;
    e.name=name;
    e.parent=l.open.empty()?-1:l.open.back();
    e.list=raw_list(cmd,&e.compute);
    e.first=stamp(cmd);
    l.open.push_back(int(events.size()));
    events.push_back(std::move(e));
    if (!l.pass.empty()) count_from(l,cmd);
}
static void keep(Event& e,const Written& w,ResourceState layout,CommandList cmd) {
    const auto& d=w.texture.desc;
    if (d.type!=TextureDesc::Type::TEXTURE_2D || has_flag(d.misc_flags,ResourceMiscFlag::TRANSIENT_ATTACHMENT) || d.sample_count>1 || GetFormatBlockSize(d.format)!=1 || GetFormatPlaneCount(d.format)>2 || (e.compute && w.depth)) return;
    const uint32_t mip=w.part>0 && uint32_t(w.part)<d.mip_levels?uint32_t(w.part):0;
    Target t;
    if (auto it=names.find(w.texture.internal_state.get());it!=names.end()) t.name=it->second;
    if (mip) t.name+=" mip "+std::to_string(mip);
    t.wide=std::max(1u,d.width>>mip);t.high=std::max(1u,d.height>>mip);
    t.format=w.depth?(d.format==Format::D16_UNORM?Format::R16_UNORM:Format::R32_FLOAT):d.format;
    const size_t size=size_t(t.wide)*t.high*GetFormatStride(t.format);
    if (bytes+size<=most_bytes) {
        TextureDesc c;
        c.width=t.wide;c.height=t.high;c.format=t.format;
        c.usage=Usage::READBACK;c.layout=ResourceState::COPY_DST;c.bind_flags=BindFlag::NONE;
        auto* card=GetDevice();
        if (card->CreateTexture(&c,nullptr,&t.copy)) {
            bytes+=size;
            const auto aspect=w.depth?ImageAspect::DEPTH:ImageAspect::COLOR;
            if (layout!=ResourceState::COPY_SRC) card->Barrier(GPUBarrier::Image(&w.texture,layout,ResourceState::COPY_SRC),cmd);
            wi::graphics::Box whole;whole.right=t.wide;whole.bottom=t.high;whole.back=1;
            card->CopyTexture(&t.copy,0,0,0,0,0,&w.texture,mip,0,cmd,&whole,ImageAspect::COLOR,aspect);
            if (layout!=ResourceState::COPY_SRC) card->Barrier(GPUBarrier::Image(&w.texture,ResourceState::COPY_SRC,layout),cmd);
        }
    }
    e.targets.push_back(int(targets.size()));
    targets.push_back(std::move(t));
}
void watch_end(CommandList cmd) {
    if (own) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    if (l.open.empty()) return;
    count_to(l,cmd);
    auto& e=events[l.open.back()];
    l.open.pop_back();
    e.last=stamp(cmd);
    const bool inside=!l.pass.empty();
    if (pictures && e.draws+e.dispatches && (!inside || (l.whole && !l.asks))) {
        Mine _own;
        const uint32_t from=stamp(cmd);
        if (inside) raw_pause(cmd);
        auto& all=inside?l.pass:e.written;
        for (size_t i=0;i<std::min<size_t>(all.size(),6);++i) {
            const auto& w=all[i];
            if (!w.depth && GetFormatStride(w.texture.desc.format)*size_t(w.texture.desc.width)*w.texture.desc.height>large) continue;
            auto known=l.layouts.find(w.texture.internal_state.get());
            keep(e,w,inside?w.layout:known!=l.layouts.end()?known->second:ResourceState::UNORDERED_ACCESS,cmd);
        }
        if (inside) raw_resume(cmd);
        const uint32_t to=stamp(cmd);
        for (int i=e.parent;i>=0;i=events[i].parent) events[i].copying.push_back({from,to});
    }
    e.written.clear();
    if (inside) count_from(l,cmd);
}
void watch_shader(const void* shader,CommandList cmd) {if (own) return;std::scoped_lock _(hold);list_of(cmd).shader=shader;}
void watch_work(Work kind,uint64_t corners,bool indirect,CommandList cmd) {
    if (own) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    if (l.open.empty()) return;
    auto& e=events[l.open.back()];
    ++(kind==Work::Dispatch||kind==Work::Rays?e.dispatches:e.draws);
    e.corners+=corners;
    e.indirect+=indirect;
    if (auto it=names.find(l.shader);it!=names.end() && std::find(e.shaders.begin(),e.shaders.end(),it->second)==e.shaders.end()) e.shaders.push_back(it->second);
}
static void wrote(Event& e,Written w) {
    e.written.erase(std::remove_if(e.written.begin(),e.written.end(),[&](auto& o) {return o.texture.internal_state==w.texture.internal_state && o.part==w.part;}),e.written.end());
    e.written.push_back(std::move(w));
}
void watch_uav(const GPUResource* resource,uint32_t slot,int part,CommandList cmd) {
    if (own || !resource || !resource->IsTexture()) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    if (!l.open.empty()) wrote(events[l.open.back()],{*static_cast<const gpu::Texture*>(resource),part});
}
void watch_barriers(const GPUBarrier* all,uint32_t count,CommandList cmd) {
    if (own) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    for (uint32_t i=0;i<count;++i) if (all[i].type==GPUBarrier::Type::IMAGE && all[i].image.texture) l.layouts[all[i].image.texture->internal_state.get()]=all[i].image.layout_after;
}
void watch_pass(const RenderPassImage* images,uint32_t count,bool whole,CommandList cmd) {
    if (own) return;
    std::scoped_lock _(hold);
    auto& l=list_of(cmd);
    l.pass.clear();
    l.whole=whole;
    for (uint32_t i=0;i<count;++i) {
        const auto& m=images[i];
        const bool depth=m.type==RenderPassImage::Type::DEPTH_STENCIL;
        if (!m.texture || !m.texture->IsValid()) continue;
        l.layouts[m.texture->internal_state.get()]=m.layout_after;
        if (m.type!=RenderPassImage::Type::RENDERTARGET && !depth && m.type!=RenderPassImage::Type::RESOLVE) continue;
        Written w{*m.texture,m.subresource,m.layout,depth};
        if (!l.open.empty()) wrote(events[l.open.back()],w);
        l.pass.push_back(std::move(w));
    }
    count_from(l,cmd);
}
void watch_query(bool begins,CommandList cmd) {if (own) return;std::scoped_lock _(hold);list_of(cmd).asks=begins;}
void watch_pass_ends(CommandList cmd) {if (own) return;std::scoped_lock _(hold);count_to(list_of(cmd),cmd);}
void watch_pass_ended(CommandList cmd) {if (own) return;std::scoped_lock _(hold);list_of(cmd).pass.clear();}

static std::string text;
void take_apart_now() { // at the start of a picture
    if (!wanted) return;
    ara_frame_drop();
    pictures=wanted==2;
    wanted=0;
    watching=raw_prepare();
}
void taken_apart() {done|=watching;watching=false;} // and at its end
static void add_up() {
    done=false;
    GetDevice()->WaitForGPU();
    std::vector<uint64_t> times(stamps+1),counted(size_t(counts)*2+1);
    raw_results(stamps,times.data(),counts,counted.data());
    const double tick=1000./double(GetDevice()->GetTimestampFrequency());
    auto span=[&](uint32_t a,uint32_t b) {return a<stamps && b<stamps && times[b]>times[a]?double(times[b]-times[a])*tick:0.;};
    // Several threads recorded at the same time: sorted by the order in which the card gets it
    std::vector<int> order(events.size()),place(events.size());
    for (size_t i=0;i<order.size();++i) order[i]=int(i);
    std::stable_sort(order.begin(),order.end(),[](int a,int b) {return events[a].list<events[b].list;});
    for (size_t i=0;i<order.size();++i) place[order[i]]=int(i);
    text.clear();
    for (size_t i=0;i<events.size();++i) {
        auto& e=events[order[i]];
        double ms=span(e.first,e.last);
        for (auto [a,b]:e.copying) ms-=span(a,b);
        uint64_t triangles=0,pixels=0;
        for (auto c:e.counts) {triangles+=counted[c*2];pixels+=counted[c*2+1];}
        text+=std::to_string(i)+'\t'+std::to_string(e.parent<0?-1:place[e.parent])+'\t'+std::to_string(e.list)+'\t'+(e.compute?"1":"0")+'\t'+std::to_string(std::max(0.,ms))+'\t'+std::to_string(e.draws)+'\t'+std::to_string(e.dispatches)+'\t'+std::to_string(e.indirect)
            +'\t'+std::to_string(triangles)+'\t'+std::to_string(pixels)+'\t'+e.name+'\t';
        for (size_t k=0;k<e.shaders.size();++k) text+=(k?";":"")+e.shaders[k];
        text+='\t';
        for (size_t k=0;k<e.targets.size();++k) {
            auto& t=targets[e.targets[k]];
            text+=(k?";":"")+std::to_string(e.targets[k])+'|'+t.name+'|'+std::to_string(t.wide)+'|'+std::to_string(t.high)+'|'+GetFormatString(t.format)+'|'+(t.copy.IsValid()?"1":"0");
        }
        text+='\n';
    }
    lists.clear();
}
ARA void ara_frame_take(int pictures) {wanted=pictures?2:1;}
ARA const char* ara_frame_text() {if (done) add_up();return text.c_str();}
ARA void ara_frame_drop() {if (done) GetDevice()->WaitForGPU();done=false;events.clear();targets.clear();lists.clear();text.clear();stamps=counts=0;bytes=0;}

static vec4 value(Format format,const uint8_t* at) {
    const auto* b=at;const auto* s=reinterpret_cast<const uint16_t*>(at);const auto* w=reinterpret_cast<const uint32_t*>(at);const auto* f=reinterpret_cast<const float*>(at);const auto* i=reinterpret_cast<const int16_t*>(at);
    auto half=[](uint16_t v) {return XMConvertHalfToFloat(v);};
    auto one=[](float v) {return std::max(-1.f,v/32767);};
    switch (format) {
        case Format::R32G32B32A32_FLOAT: return {f[0],f[1],f[2],f[3]};
        case Format::R32G32B32_FLOAT: return {f[0],f[1],f[2],1};
        case Format::R16G16B16A16_FLOAT: return {half(s[0]),half(s[1]),half(s[2]),half(s[3])};
        case Format::R16G16B16A16_UNORM: return {s[0]/65535.f,s[1]/65535.f,s[2]/65535.f,s[3]/65535.f};
        case Format::R16G16B16A16_SNORM: return {one(i[0]),one(i[1]),one(i[2]),one(i[3])};
        case Format::R16G16B16A16_UINT: return {float(s[0]),float(s[1]),float(s[2]),float(s[3])};
        case Format::R11G11B10_FLOAT: {XMFLOAT3 c;XMStoreFloat3(&c,XMLoadFloat3PK(reinterpret_cast<const XMFLOAT3PK*>(at)));return {c.x,c.y,c.z,1};}
        case Format::R9G9B9E5_SHAREDEXP: {XMFLOAT3 c;XMStoreFloat3(&c,XMLoadFloat3SE(reinterpret_cast<const XMFLOAT3SE*>(at)));return {c.x,c.y,c.z,1};}
        case Format::R10G10B10A2_UNORM: return {(w[0]&1023)/1023.f,(w[0]>>10&1023)/1023.f,(w[0]>>20&1023)/1023.f,(w[0]>>30)/3.f};
        case Format::R8G8B8A8_UNORM: case Format::R8G8B8A8_UNORM_SRGB: return {b[0]/255.f,b[1]/255.f,b[2]/255.f,b[3]/255.f};
        case Format::B8G8R8A8_UNORM: case Format::B8G8R8A8_UNORM_SRGB: return {b[2]/255.f,b[1]/255.f,b[0]/255.f,b[3]/255.f};
        case Format::R8G8B8A8_SNORM: return {std::max(-1.f,int8_t(b[0])/127.f),std::max(-1.f,int8_t(b[1])/127.f),std::max(-1.f,int8_t(b[2])/127.f),std::max(-1.f,int8_t(b[3])/127.f)};
        case Format::R8G8B8A8_UINT: return {float(b[0]),float(b[1]),float(b[2]),float(b[3])};
        case Format::R32G32_FLOAT: return {f[0],f[1],0,1};
        case Format::R32G32_UINT: return {float(w[0]),float(w[1]),0,1};
        case Format::R16G16_FLOAT: return {half(s[0]),half(s[1]),0,1};
        case Format::R16G16_UNORM: return {s[0]/65535.f,s[1]/65535.f,0,1};
        case Format::R16G16_SNORM: return {one(i[0]),one(i[1]),0,1};
        case Format::R8G8_UNORM: return {b[0]/255.f,b[1]/255.f,0,1};
        case Format::R8G8_SNORM: return {std::max(-1.f,int8_t(b[0])/127.f),std::max(-1.f,int8_t(b[1])/127.f),0,1};
        case Format::R32_FLOAT: return {f[0],f[0],f[0],1};
        case Format::R16_FLOAT: return {half(s[0]),half(s[0]),half(s[0]),1};
        case Format::R16_UNORM: return {s[0]/65535.f,s[0]/65535.f,s[0]/65535.f,1};
        case Format::R8_UNORM: return {b[0]/255.f,b[0]/255.f,b[0]/255.f,1};
        case Format::R32_UINT: return {float(w[0]),float(w[0]),float(w[0]),1};
        case Format::R16_UINT: return {float(s[0]),float(s[0]),float(s[0]),1};
        case Format::R8_UINT: return {float(b[0]),float(b[0]),float(b[0]),1};
        default: return {0,0,0,0};
    }
}
static vec4 read(const Target& t,uint32_t x,uint32_t y) {
    const auto& p=t.copy.mapped_subresources[0];
    return value(t.format,static_cast<const uint8_t*>(p.data_ptr)+size_t(p.row_pitch)*std::min(y,t.high-1)+size_t(GetFormatStride(t.format))*std::min(x,t.wide-1));
}
ARA int ara_frame_value(int target,vec2 at,vec4* out) {
    if (target<0 || size_t(target)>=targets.size() || !targets[target].copy.IsValid()) return 0;
    const auto& t=targets[target];
    *out=read(t,uint32_t(std::clamp(at.x,0.f,1.f)*float(t.wide)),uint32_t(std::clamp(at.y,0.f,1.f)*float(t.high)));
    return 1;
}
ARA int ara_frame_picture(int target,int wide,int high,vec4* out) {
    if (target<0 || size_t(target)>=targets.size() || !targets[target].copy.IsValid()) return 0;
    const auto& t=targets[target];
    for (int y=0;y<high;++y) for (int x=0;x<wide;++x) out[y*wide+x]=read(t,uint32_t((x+.5f)*t.wide/wide),uint32_t((y+.5f)*t.high/high));
    return 1;
}
}
