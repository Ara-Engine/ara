// Textures, materials and meshes.
#include "ara.hpp"
#include "Utility/meshoptimizer/meshoptimizer.h"
#include <algorithm>
#include <array>
#include <filesystem>
#include <fstream>
#include <chrono>
#include <map>
#include <mutex>
#ifdef __GLIBC__
#include <malloc.h>
#endif
#include <unordered_set>
using namespace wi::graphics;
using namespace wi::scene;

// Defined in the engine's version of wiRenderer.cpp, see core/renderer.py
namespace wi::renderer {bool SurfaceKeeps(int id);bool LoadSurfaceKeeper(int id,Shader& shader);int RandomGridIndex();}

namespace ara {
void forget_shape(Entity id);
static std::vector<Texture> textures(1);
static std::vector<uint32_t> free_textures;
static std::mutex texture_lock;

const Texture* texture(uint32_t id) {
    std::scoped_lock hold(texture_lock);
    return id && id<textures.size() && textures[id].used?&textures[id]:nullptr;
}

int texture_descriptor(uint32_t id,bool srgb) {
    auto* t=texture(id);
    if (!t || !t->resource.IsValid()) return -1;
    return GetDevice()->GetDescriptorIndex(&t->resource.GetTexture(),SubresourceType::SRV,
                                           srgb?t->resource.GetTextureSRGBSubresource():-1);
}

uint32_t adopt_texture(wi::Resource resource,bool srgb) {
    if (!resource.IsValid() || !resource.GetTexture().IsValid()) return 0;
    std::scoped_lock hold(texture_lock);
    uint32_t id;
    if (free_textures.empty()) {id=uint32_t(textures.size());textures.emplace_back();}
    else {id=free_textures.back();free_textures.pop_back();}
    auto& t=textures[id];
    auto& d=resource.GetTexture().desc;
    t={resource,int(d.width),int(d.height),srgb,d.mip_levels>1,true};
    return id;
}

// ---- texture data
static float to_linear(uint8_t v) {
    static const auto table=[] {
        std::array<float,256> t{};
        for (int i=0;i<256;++i) {float c=i/255.f;t[i]=c<=.04045f?c/12.92f:std::pow((c+.055f)/1.055f,2.4f);}
        return t;
    }();
    return table[v];
}
static uint8_t to_srgb(float c) {
    c=std::clamp(c,0.f,1.f);
    c=c<=.0031308f?c*12.92f:1.055f*std::pow(c,1/2.4f)-.055f;
    return uint8_t(c*255+.5f);
}

// mips: 0 none, 1 plain averages, 2 also keeps as many pixels above half opacity, so leaves do not thin out far away.
static std::vector<std::vector<uint8_t>> mip_chain(const uint8_t* rgba,int w,int h,bool srgb,int mips) {
    auto covered=[](const std::vector<uint8_t>& p,float scale) {
        size_t n=0;
        for (size_t i=3;i<p.size();i+=4) n+=p[i]*scale>=127.5f;
        return double(n)*4/p.size();
    };
    std::vector<std::vector<uint8_t>> levels;
    levels.emplace_back(rgba,rgba+size_t(w)*h*4);
    while (mips && (w>1 || h>1)) {
        int nw=std::max(1,w/2),nh=std::max(1,h/2);
        std::vector<uint8_t> next(size_t(nw)*nh*4);
        const auto& src=levels.back();
        for (int y=0;y<nh;++y) for (int x=0;x<nw;++x) {
            int x0=std::min(x*2,w-1),x1=std::min(x*2+1,w-1),y0=std::min(y*2,h-1),y1=std::min(y*2+1,h-1);
            const uint8_t* p[4]={&src[(size_t(y0)*w+x0)*4],&src[(size_t(y0)*w+x1)*4],&src[(size_t(y1)*w+x0)*4],&src[(size_t(y1)*w+x1)*4]};
            auto* out=&next[(size_t(y)*nw+x)*4];
            for (int c=0;c<4;++c) {
                if (srgb && c<3) out[c]=to_srgb((to_linear(p[0][c])+to_linear(p[1][c])+to_linear(p[2][c])+to_linear(p[3][c]))/4);
                else out[c]=uint8_t((p[0][c]+p[1][c]+p[2][c]+p[3][c]+2)/4);
            }
        }
        levels.push_back(std::move(next));
        w=nw;h=nh;
    }
    if (mips==2) {
        double want=covered(levels[0],1);
        for (size_t i=1;i<levels.size();++i) {
            float low=.25f,high=4;
            for (int k=0;k<10;++k) {float middle=(low+high)/2;(covered(levels[i],middle)<want?low:high)=middle;}
            for (size_t a=3;a<levels[i].size();a+=4) levels[i][a]=uint8_t(std::min(255.f,levels[i][a]*high));
        }
    }
    return levels;
}

struct TextureUpload {gpu::Texture target,staging;};
static std::vector<TextureUpload> uploads;
static std::vector<Entity> reshaped; // meshes from ara_mesh_own whose points moved since the last picture
static void upload_shape(const MeshComponent& mesh,CommandList cmd) {
    auto* device=GetDevice();
    auto data=device->AllocateGPU(mesh.streamoutBuffer.desc.size,cmd);
    if (!data.data) return;
    auto* p=(MeshComponent::Vertex_POS32W*)((uint8_t*)data.data+mesh.so_pos.offset);
    auto* n=(MeshComponent::Vertex_NOR*)((uint8_t*)data.data+mesh.so_nor.offset);
    size_t count=mesh.vertex_positions.size();
    bool wind=mesh.vertex_windweights.size()==count;
    for (size_t i=0;i<count;++i) {p[i].FromFULL(mesh.vertex_positions[i],wind?mesh.vertex_windweights[i]:0);n[i].FromFULL(mesh.vertex_normals[i]);}
    device->Barrier(GPUBarrier::Buffer(&mesh.streamoutBuffer,ResourceState::SHADER_RESOURCE,ResourceState::COPY_DST),cmd);
    device->CopyBuffer(&mesh.streamoutBuffer,0,&data.buffer,data.offset,mesh.streamoutBuffer.desc.size,cmd);
    device->Barrier(GPUBarrier::Buffer(&mesh.streamoutBuffer,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE),cmd);
}

void upload_textures(CommandList cmd) {
    std::scoped_lock hold(texture_lock);
    auto* device=GetDevice();
    for (auto& u:uploads) {
        device->Barrier(GPUBarrier::Image(&u.target,u.target.desc.layout,ResourceState::COPY_DST),cmd);
        device->CopyResource(&u.target,&u.staging,cmd);
        device->Barrier(GPUBarrier::Image(&u.target,ResourceState::COPY_DST,u.target.desc.layout),cmd);
    }
    uploads.clear();
    for (auto id:reshaped) if (auto* mesh=scene->meshes.GetComponent(id); mesh && mesh->streamoutBuffer.IsValid()) upload_shape(*mesh,cmd);
    reshaped.clear();
}

// ---- materials
SurfaceGlobals globals{};
static std::vector<SurfaceBlock> blocks;
static std::vector<int> free_blocks;
static std::unordered_map<Entity,int> block_of;
static std::unordered_map<Entity,AraMaterial> authored;
static GPUBuffer block_buffer;
static int block_descriptor=-1;
static std::vector<int> dirty_blocks;

bool weathered(const MaterialComponent& m) {
    return (globals.wetness>0 || globals.puddles>0 || globals.snow>0 || globals.water[1].z>0) && m.userdata.y<blocks.size() && blocks[m.userdata.y].weathering>0;
}
void init_materials() {
    GPUBufferDesc desc;
    desc.size=sizeof(SurfaceGlobals)+sizeof(SurfaceBlock)*max_materials;
    desc.bind_flags=BindFlag::SHADER_RESOURCE;
    desc.misc_flags=ResourceMiscFlag::BUFFER_RAW;
    GetDevice()->CreateBufferZeroed(&desc,&block_buffer);
    GetDevice()->SetName(&block_buffer,"ara_surface_blocks");
    block_descriptor=GetDevice()->GetDescriptorIndex(&block_buffer,SubresourceType::SRV);
}

int surface_blocks() {return block_descriptor;}

// ---- what the Keep functions of surfaces gave, see Kept in araSurface.hlsli
static constexpr uint32_t keep_size=2048;
struct Keep {gpu::Texture map; bool stale=true;};
static std::unordered_map<Entity,Keep> keeps;
static std::unordered_map<int,Shader> keepers;

void keep_again(int surface) {
    keepers.erase(surface);
    for (auto& [id,k]:keeps) if (authored[id].surface==surface) k.stale=true;
}

static void run_keepers(CommandList cmd) {
    auto* device=GetDevice();
    for (auto& [id,k]:keeps) {
        if (!k.stale) continue;
        k.stale=false;
        int surface=authored[id].surface;
        auto& shader=keepers[surface];
        if (!shader.IsValid() && !wi::renderer::LoadSurfaceKeeper(surface,shader)) continue;
        struct {uint32_t block,size;int buffer,grid;} push{uint32_t(block_of[id]),keep_size,block_descriptor,wi::renderer::RandomGridIndex()};
        device->EventBegin("Keep",cmd);
        device->Barrier(GPUBarrier::Image(&k.map,k.map.desc.layout,ResourceState::UNORDERED_ACCESS),cmd);
        device->BindComputeShader(&shader,cmd);
        device->BindUAV(&k.map,0,cmd);
        device->PushConstants(&push,sizeof push,cmd);
        device->Dispatch(keep_size/8,keep_size/8,1,cmd);
        device->Barrier(GPUBarrier::Image(&k.map,ResourceState::UNORDERED_ACCESS,k.map.desc.layout),cmd);
        device->EventEnd(cmd);
    }
}

static int kept_map(Entity id,const AraMaterial& v) {
    if (!wi::renderer::SurfaceKeeps(v.surface)) {keeps.erase(id);return -1;}
    auto& k=keeps[id];
    if (!k.map.IsValid()) {
        TextureDesc desc;
        desc.width=desc.height=keep_size;
        desc.format=Format::R16G16B16A16_FLOAT;
        desc.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
        desc.layout=ResourceState::SHADER_RESOURCE;
        GetDevice()->CreateTexture(&desc,nullptr,&k.map);
        GetDevice()->SetName(&k.map,"ara_kept");
    }
    else {
        auto& was=authored[id];
        k.stale|=was.surface!=v.surface || std::memcmp(was.params,v.params,sizeof v.params) || std::memcmp(was.extra,v.extra,sizeof v.extra) || std::memcmp(was.scans,v.scans,sizeof v.scans);
    }
    return GetDevice()->GetDescriptorIndex(&k.map,SubresourceType::SRV);
}

// The part that is not about materials, for another view in the same frame.
void upload_globals(CommandList cmd) {
    auto* device=GetDevice();
    device->Barrier(GPUBarrier::Buffer(&block_buffer,ResourceState::SHADER_RESOURCE,ResourceState::COPY_DST),cmd);
    device->UpdateBuffer(&block_buffer,&globals,cmd,sizeof globals,0);
    device->Barrier(GPUBarrier::Buffer(&block_buffer,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE),cmd);
}

void upload_materials(CommandList cmd) {
    auto* device=GetDevice();
    device->Barrier(GPUBarrier::Buffer(&block_buffer,ResourceState::SHADER_RESOURCE,ResourceState::COPY_DST),cmd);
    device->UpdateBuffer(&block_buffer,&globals,cmd,sizeof globals,0);
    std::sort(dirty_blocks.begin(),dirty_blocks.end());
    dirty_blocks.erase(std::unique(dirty_blocks.begin(),dirty_blocks.end()),dirty_blocks.end());
    for (size_t i=0;i<dirty_blocks.size();) {
        size_t end=i+1;
        while (end<dirty_blocks.size() && dirty_blocks[end]==dirty_blocks[end-1]+1) ++end;
        int first=dirty_blocks[i],count=int(end-i);
        device->UpdateBuffer(&block_buffer,&blocks[first],cmd,sizeof(SurfaceBlock)*count,sizeof(SurfaceGlobals)+sizeof(SurfaceBlock)*first);
        i=end;
    }
    dirty_blocks.clear();
    device->Barrier(GPUBarrier::Buffer(&block_buffer,ResourceState::COPY_DST,ResourceState::SHADER_RESOURCE),cmd);
    run_keepers(cmd);
}

void copy_material(Entity from,MaterialComponent& to) {
    if (auto* m=scene->materials.GetComponent(from)) {to=*m;to.SetDirty();}
}

static constexpr int slots[8]={MaterialComponent::BASECOLORMAP,MaterialComponent::NORMALMAP,MaterialComponent::SURFACEMAP,
    MaterialComponent::EMISSIVEMAP,MaterialComponent::DISPLACEMENTMAP,MaterialComponent::OCCLUSIONMAP,
    MaterialComponent::CLEARCOATNORMALMAP,MaterialComponent::TRANSPARENCYMAP};

// Finished meshes wait here until the main thread can touch the scene.
struct PendingMesh {Entity entity; MeshComponent mesh; bool replace;};
static std::vector<PendingMesh> pending;
static std::mutex pending_lock;

void queue_mesh(Entity entity,MeshComponent&& mesh,bool replace) {
    std::scoped_lock hold(pending_lock);
    pending.push_back({entity,std::move(mesh),replace});
}

void flush_meshes() {
    std::vector<PendingMesh> ready;
    {
        std::scoped_lock hold(pending_lock);
        if (pending.empty()) return;
        ready.swap(pending);
    }
    for (auto& p:ready) {
        auto* mesh=scene->meshes.GetComponent(p.entity);
        if (!mesh) {
            if (p.replace) continue; // removed before the replacement arrived
            mesh=&scene->meshes.Create(p.entity);
        }
        auto armature=mesh->armatureID;
        // Objects remember the level of detail they last showed. It may not exist any more.
        if (p.mesh.GetLODCount()<mesh->GetLODCount())
            for (size_t i=0;i<scene->objects.GetCount();++i) if (scene->objects[i].meshID==p.entity) scene->objects[i].lod=0;
        *mesh=std::move(p.mesh);
        if (!mesh->IsSkinned()) mesh->armatureID=armature;
    }
}

// ---- detail levels and clusters kept on disk, because working them out takes seconds. One file: a table, then the packed blocks.
struct KeptLevels {uint64_t key,offset; uint32_t size:31,large:1,day:31,read:1;};
static struct {
    std::string path[2];                              // what came with the game, and what this computer made
    std::ifstream file[2];
    std::unordered_map<uint64_t,std::pair<int,KeptLevels>> table;
    std::unordered_map<uint64_t,std::vector<uint32_t>> fresh; // made since the file was written
    std::mutex lock;
    bool starting=false,write=false;
} kept;
static uint32_t today() {return uint32_t(std::chrono::duration_cast<std::chrono::hours>(std::chrono::system_clock::now().time_since_epoch()).count()/24);}
uint64_t mix(uint64_t h,const void* data,size_t size) {
    auto* p=(const uint8_t*)data;
    for (uint64_t v;size;) {
        size_t n=std::min<size_t>(8,size);
        v=0;std::memcpy(&v,p,n);p+=n;size-=n;
        h=(h^v)*0x9e3779b97f4a7c15ull;h^=h>>32;
    }
    return h;
}
uint64_t levels_key(const MeshComponent& mesh,bool keep_border) {
    uint64_t h=mix(1,&keep_border,1); // the 1 counts up when build_lods itself changes
    h=mix(h,mesh.vertex_positions.data(),mesh.vertex_positions.size()*sizeof(XMFLOAT3));
    h=mix(h,mesh.vertex_normals.data(),mesh.vertex_normals.size()*sizeof(XMFLOAT3));
    if (keep_border && !mesh.vertex_colors.empty()) h=mix(h,mesh.vertex_colors.data(),mesh.vertex_colors.size()*4);
    h=mix(h,mesh.indices.data(),mesh.indices.size()*4);
    for (auto& s:mesh.subsets) {uint32_t part[2]={s.indexOffset,s.indexCount};h=mix(h,part,8);}
    return h;
}
// Small meshes only while a game starts, and only until a start that does not need them: tiles of a land that is being shaped would pile up.
bool worth_keeping(size_t indices) {return !kept.path[1].empty() && (indices>=30000 || kept.starting);}
bool take_kept(uint64_t key,std::vector<uint32_t>& block) {
    std::scoped_lock hold(kept.lock);
    auto it=kept.table.find(key);
    if (it==kept.table.end()) return false;
    auto& [from,e]=it->second;
    block.resize((e.size+3)/4);
    auto& f=kept.file[from];
    f.clear();f.seekg(std::streamoff(e.offset));
    if (e.size<16 || !f.read((char*)block.data(),e.size)) return false;
    e.read=1;
    if (from==1 && e.day+7<today()) kept.write=true; // what nothing reads for a month goes, so note now and then that it is read
    e.day=today();
    return true;
}
// The fourth number of every block is how many indices the mesh itself has.
void add_kept(uint64_t key,std::vector<uint32_t> block) {
    std::scoped_lock hold(kept.lock);
    kept.fresh.emplace(key,std::move(block));
    kept.write=true;
}
// A block is: count of subsets, count of indices, size of the packed indices, indices of the mesh itself, where each subset starts and how long it is, the packed indices.
static bool read_levels(MeshComponent& mesh,uint64_t key) {
    std::vector<uint32_t> block;
    if (!take_kept(key,block)) return false;
    size_t subsets=block[0],indices=block[1],packed=block[2],head=4+subsets*2;
    if (head+(packed+3)/4>block.size() || indices>1u<<30) return false;
    std::vector<uint32_t> index(indices);
    if (indices && meshopt_decodeIndexBuffer(index.data(),indices,4,(const uint8_t*)(block.data()+head),packed)) return false;
    auto base=mesh.subsets;
    mesh.subsets_per_lod=uint32_t(base.size());
    mesh.indices.insert(mesh.indices.end(),index.begin(),index.end());
    for (size_t i=0;i<subsets;++i) {
        auto s=base[i%base.size()];
        s.indexOffset=block[4+i*2];s.indexCount=block[5+i*2];
        mesh.subsets.push_back(s);
    }
    return true;
}
static void add_levels(const MeshComponent& mesh,size_t indices,uint64_t key) {
    size_t added=mesh.indices.size()-indices;
    std::vector<uint32_t> block={uint32_t(mesh.subsets.size()-mesh.subsets_per_lod),uint32_t(added),0,uint32_t(indices)};
    for (size_t i=mesh.subsets_per_lod;i<mesh.subsets.size();++i) {block.push_back(mesh.subsets[i].indexOffset);block.push_back(mesh.subsets[i].indexCount);}
    if (added) {
        std::vector<uint8_t> packed(meshopt_encodeIndexBufferBound(added,mesh.vertex_positions.size()));
        size_t size=meshopt_encodeIndexBuffer(packed.data(),packed.size(),mesh.indices.data()+indices,added),head=block.size();
        block[2]=uint32_t(size);
        block.resize(head+(size+3)/4);
        std::memcpy(block.data()+head,packed.data(),size);
    }
    add_kept(key,std::move(block));
}
static void open_kept(int which) {
    auto& f=kept.file[which];
    f.close();f.clear();
    if (kept.path[which].empty()) return;
    f.open(std::filesystem::u8path(kept.path[which]),std::ios::binary);
    uint32_t head[2]; // version, entries
    if (!f.read((char*)head,sizeof head) || head[0]!=2 || head[1]>1u<<22) return;
    std::vector<KeptLevels> table(head[1]);
    if (f.read((char*)table.data(),std::streamsize(table.size()*sizeof(KeptLevels)))) for (auto& e:table) {e.read=0;kept.table[e.key]={which,e};}
}
static void save_kept() {
    std::scoped_lock hold(kept.lock);
    kept.starting=false;
    if (!kept.write) return;
    kept.write=false;
    std::vector<KeptLevels> table;
    std::vector<uint64_t> source; // where a block is now, 0 for a new one
    for (auto& [key,entry]:kept.table) if (entry.first==1 && (entry.second.read || (entry.second.large && entry.second.day+30>=today())) && !kept.fresh.count(key)) {table.push_back(entry.second);source.push_back(entry.second.offset);}
    for (auto& [key,block]:kept.fresh) {table.push_back({key,0,uint32_t(block.size()*4),block[3]>=30000,today(),0});source.push_back(0);}
    uint64_t at=8+table.size()*sizeof(KeptLevels);
    for (auto& e:table) {e.offset=at;at+=(e.size+3)/4*4;}
    // Written aside and renamed, so a game that is stopped halfway leaves nothing broken behind.
    std::error_code none;
    auto path=std::filesystem::u8path(kept.path[1]),aside=path;
    aside+="."+std::to_string(std::chrono::steady_clock::now().time_since_epoch().count());
    std::filesystem::create_directories(path.parent_path(),none);
    bool good;
    {
        std::ofstream f(aside,std::ios::binary);
        uint32_t head[2]={2,uint32_t(table.size())};
        f.write((char*)head,sizeof head);f.write((char*)table.data(),std::streamsize(table.size()*sizeof(KeptLevels)));
        std::vector<char> block;
        for (size_t i=0;i<table.size();++i) {
            block.assign((table[i].size+3)/4*4,0);
            if (source[i]) {kept.file[1].clear();kept.file[1].seekg(std::streamoff(source[i]));kept.file[1].read(block.data(),table[i].size);}
            else std::memcpy(block.data(),kept.fresh[table[i].key].data(),table[i].size);
            f.write(block.data(),std::streamsize(block.size()));
        }
        good=bool(f);
    }
    kept.file[1].close();
    if (good) std::filesystem::rename(aside,path,none);
    if (!good || none) std::filesystem::remove(aside,none);
    kept.fresh.clear();
    for (auto it=kept.table.begin();it!=kept.table.end();) it=it->second.first==1?kept.table.erase(it):std::next(it);
    open_kept(1);
}

// Each level is used when the object is half as large on screen as for the one before. Its allowed error is
// about one pixel at that size, so a switch cannot be seen. Triangle counts follow from that.
void build_lods(MeshComponent& mesh,bool keep_border) {
    size_t total=mesh.indices.size();
    if (total<1500 || mesh.subsets_per_lod) return;
    // From ten thousand triangles on, clusters cost no more than the levels, and soon much less. See clusters.cpp.
    if (total>=30000 && !keep_border && !mesh.IsDynamic() && mesh.vertex_boneindices.empty() && wi::renderer::IsMeshShaderAllowed()) mesh.SetClusterLODEnabled(true);
    const bool keep=worth_keeping(total);
    const uint64_t key=keep?levels_key(mesh,keep_border):0;
    if (keep && read_levels(mesh,key)) return;
    auto base=mesh.subsets;
    mesh.subsets_per_lod=uint32_t(base.size());
    std::vector<std::vector<uint32_t>> parts;
    for (auto& s:base) parts.emplace_back(mesh.indices.begin()+s.indexOffset,mesh.indices.begin()+s.indexOffset+s.indexCount);
    const float weights[7]={.4f,.4f,.4f,.25f,.25f,.25f,.25f};
    const unsigned border=keep_border?meshopt_SimplifyLockBorder:0; // neighbouring tiles must meet at every level
    bool normals=mesh.vertex_normals.size()==mesh.vertex_positions.size();
    // The colours of ground say what it is made of, so they hold edges in place as well
    std::vector<float> marks;
    const float* looks=normals?&mesh.vertex_normals[0].x:nullptr;
    size_t many=3;
    if (keep_border && normals && mesh.vertex_colors.size()==mesh.vertex_positions.size()) {
        many=7;marks.resize(mesh.vertex_positions.size()*many);looks=marks.data();
        for (size_t i=0;i<mesh.vertex_positions.size();++i) {
            std::memcpy(&marks[i*many],&mesh.vertex_normals[i],12);
            for (int c=0;c<4;++c) marks[i*many+3+c]=float(mesh.vertex_colors[i]>>c*8&255)/255;
        }
    }
    for (int level=1;level<8;++level) {
        size_t level_total=0;
        // Small loose pieces go when they are no longer seen. From the third level on, seams in the texture no longer hold edges in place.
        const unsigned options=border|meshopt_SimplifyPrune|(level>2?meshopt_SimplifyPermissive:0);
        for (size_t p=0;p<base.size();++p) {
            auto& from=parts[p];
            std::vector<uint32_t> lod(from.size());
            float reached=0,error=float(1<<level)/1500;
            size_t n=from.empty()?0:normals?
                meshopt_simplifyWithAttributes(lod.data(),from.data(),from.size(),&mesh.vertex_positions[0].x,mesh.vertex_positions.size(),sizeof(XMFLOAT3),
                    looks,many*4,weights,many,nullptr,12,error,options,&reached):
                meshopt_simplify(lod.data(),from.data(),from.size(),&mesh.vertex_positions[0].x,mesh.vertex_positions.size(),sizeof(XMFLOAT3),12,error,options,&reached);
            if (n && n<from.size()*9/10) {
                meshopt_optimizeVertexCache(lod.data(),lod.data(),n,mesh.vertex_positions.size());
                lod.resize(n);
                from=std::move(lod);
                auto subset=base[p];
                subset.indexOffset=uint32_t(mesh.indices.size());
                subset.indexCount=uint32_t(n);
                mesh.indices.insert(mesh.indices.end(),from.begin(),from.end());
                mesh.subsets.push_back(subset);
            } else mesh.subsets.push_back(mesh.subsets[mesh.subsets.size()-base.size()]); // share the level before
            level_total+=from.size();
        }
        if (level_total<120) break;
    }
    if (keep) add_levels(mesh,total,key);
    if (getenv("ARA_LEVELS")) {fprintf(stderr,"levels %zu parts:",base.size());for (uint32_t l=0;l<mesh.GetLODCount();++l) {uint32_t a=0,b=0;size_t n=0;mesh.GetLODSubsetRange(l,a,b);for (;a<b;++a) n+=mesh.subsets[a].indexCount/3;fprintf(stderr," %zu",n);}fprintf(stderr,"\n");}
}

// Put the vertices of the coarse levels first, so a figure far away only has to move those with its bones.
// Returns how many each level needs.
std::vector<uint32_t> coarse_first(MeshComponent& mesh) {
    const uint32_t count=uint32_t(mesh.vertex_positions.size()),none=~0u;
    std::vector<uint32_t> place(count,none),need(mesh.GetLODCount());
    uint32_t next=0;
    for (uint32_t level=mesh.GetLODCount();level--;) {
        uint32_t first=0,last=0;
        mesh.GetLODSubsetRange(level,first,last);
        for (uint32_t s=first;s<last;++s) for (uint32_t k=0;k<mesh.subsets[s].indexCount;++k) {
            auto& at=place[mesh.indices[mesh.subsets[s].indexOffset+k]];
            if (at==none) at=next++;
        }
        need[level]=next;
    }
    for (auto& at:place) if (at==none) at=next++;
    auto move=[&](auto& list) {
        if (list.size()!=count) return;
        auto from=list;
        for (uint32_t i=0;i<count;++i) list[place[i]]=from[i];
    };
    move(mesh.vertex_positions);move(mesh.vertex_normals);move(mesh.vertex_tangents);move(mesh.vertex_uvset_0);move(mesh.vertex_uvset_1);
    move(mesh.vertex_colors);move(mesh.vertex_windweights);move(mesh.vertex_boneindices);move(mesh.vertex_boneweights);
    for (auto& i:mesh.indices) i=place[i];
    return need;
}

static MeshComponent make_mesh(const AraMeshData& d) {
    MeshComponent mesh;
    mesh.vertex_positions.assign((const XMFLOAT3*)d.position,(const XMFLOAT3*)d.position+d.vertices);
    mesh.indices.assign(d.index,d.index+d.indices);
    if (d.normal) mesh.vertex_normals.assign((const XMFLOAT3*)d.normal,(const XMFLOAT3*)d.normal+d.vertices);
    if (d.tangent) mesh.vertex_tangents.assign((const XMFLOAT4*)d.tangent,(const XMFLOAT4*)d.tangent+d.vertices);
    if (d.uv) mesh.vertex_uvset_0.assign((const XMFLOAT2*)d.uv,(const XMFLOAT2*)d.uv+d.vertices);
    if (d.uv2) mesh.vertex_uvset_1.assign((const XMFLOAT2*)d.uv2,(const XMFLOAT2*)d.uv2+d.vertices);
    if (d.color) mesh.vertex_colors.assign(d.color,d.color+d.vertices);
    if (d.wind) mesh.vertex_windweights.assign(d.wind,d.wind+d.vertices);
    for (int i=0;i<d.parts;++i) {
        auto& s=mesh.subsets.emplace_back();
        s.indexOffset=uint32_t(d.part[i].first);
        s.indexCount=uint32_t(d.part[i].count);
        s.materialID=look_or_plain(d.part[i].material);
    }
    if (d.levels>1) mesh.subsets_per_lod=uint32_t(d.parts/d.levels);
    if (!d.parts) {auto& s=mesh.subsets.emplace_back();s.indexCount=uint32_t(d.indices);s.materialID=plain_look;}
    if (!d.normal) mesh.ComputeNormals(MeshComponent::COMPUTE_NORMALS_SMOOTH_FAST);
    mesh.SetDynamic(d.flags&1);
    mesh.SetDoubleSidedShadow(d.flags&2);
    mesh.SetQuantizedPositionsDisabled(d.flags&16);
    if (d.flags&4) build_lods(mesh,d.flags&32);
    if (d.wind) for (auto& s:mesh.subsets)
        for (uint32_t i=s.indexOffset;i<s.indexOffset+s.indexCount;++i) if (mesh.vertex_windweights[mesh.indices[i]]) {s.flags|=1u<<30;break;} // read by shadowmaps.inl
    mesh.CreateRenderData();
    return mesh;
}
} // namespace ara
using namespace ara;

// ---- textures
ARA uint32_t ara_texture_load(const char* path,int srgb,int stream) {
    using wi::resourcemanager::Flags;
    if (!wi::helper::FileExists(path)) {fail(std::string("Texture not found: ")+path);return 0;}
    auto flags=Flags::NONE;
    if (stream&1) flags|=Flags::STREAMING;
    if (stream&2) flags|=Flags::IMPORT_BLOCK_COMPRESSED;
    if (stream&4) flags|=Flags::IMPORT_NORMALMAP;
    if (stream&8) flags|=Flags::IMPORT_COLORGRADINGLUT;
    auto resource=wi::resourcemanager::Load(path,flags);
    auto id=adopt_texture(resource,srgb);
    if (!id) fail(std::string("Unreadable texture: ")+path);
    return id;
}

ARA uint32_t ara_texture_create(int width,int height,const uint8_t* rgba,int srgb,int mips,int nearest) {
    std::vector<uint8_t> empty;
    if (!rgba) {empty.assign(size_t(width)*height*4,0);rgba=empty.data();}
    auto levels=mip_chain(rgba,width,height,srgb,mips);
    std::vector<SubresourceData> data;
    int w=width;
    for (auto& level:levels) {
        auto& s=data.emplace_back();
        s.data_ptr=level.data();
        s.row_pitch=uint32_t(w*4);
        s.slice_pitch=uint32_t(level.size());
        w=std::max(1,w/2);
    }
    TextureDesc desc;
    desc.width=uint32_t(width);desc.height=uint32_t(height);
    desc.mip_levels=uint32_t(levels.size());
    desc.format=Format::R8G8B8A8_UNORM;
    desc.bind_flags=BindFlag::SHADER_RESOURCE;
    desc.misc_flags=ResourceMiscFlag::TYPED_FORMAT_CASTING;
    gpu::Texture t;
    auto* device=GetDevice();
    if (!device->CreateTexture(&desc,data.data(),&t)) {fail("Cannot create texture");return 0;}
    auto format=Format::R8G8B8A8_UNORM_SRGB;
    int view=device->CreateSubresource(&t,SubresourceType::SRV,0,~0u,0,~0u,&format);
    wi::Resource resource;
    resource.SetTexture(t,view);
    return adopt_texture(resource,srgb);
}

static std::vector<uint32_t> blank; // canvases that nobody has drawn on yet
ARA uint32_t ara_texture_canvas(int width,int height,int hdr) {
    TextureDesc desc;
    desc.width=uint32_t(std::max(4,width));desc.height=uint32_t(std::max(4,height));
    desc.mip_levels=GetMipCount(desc.width,desc.height);
    desc.format=hdr?Format::R16G16B16A16_FLOAT:Format::R8G8B8A8_UNORM;
    desc.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::RENDER_TARGET|BindFlag::UNORDERED_ACCESS;
    if (!hdr) desc.misc_flags=ResourceMiscFlag::TYPED_FORMAT_CASTING;
    gpu::Texture t;
    auto* device=GetDevice();
    if (!device->CreateTexture(&desc,nullptr,&t)) {fail("Cannot create canvas");return 0;}
    for (uint32_t i=0;i<desc.mip_levels;++i) {
        device->CreateSubresource(&t,SubresourceType::SRV,0,1,i,1);
        device->CreateSubresource(&t,SubresourceType::UAV,0,1,i,1);
    }
    device->CreateSubresource(&t,SubresourceType::RTV,0,1,0,1);
    int view=-1;
    auto format=Format::R8G8B8A8_UNORM_SRGB;
    if (!hdr) view=device->CreateSubresource(&t,SubresourceType::SRV,0,~0u,0,~0u,&format);
    wi::Resource resource;
    resource.SetTexture(t,view);
    blank.push_back(adopt_texture(resource,!hdr));
    return blank.back();
}
void ara::clear_canvases(CommandList cmd) {
    for (auto id:blank) if (auto* t=texture(id);t && has_flag(t->resource.GetTexture().desc.bind_flags,BindFlag::RENDER_TARGET)) {
        auto image=t->resource.GetTexture();
        RenderPassImage target=RenderPassImage::RenderTarget(&image,RenderPassImage::LoadOp::CLEAR,RenderPassImage::StoreOp::STORE,image.desc.layout,image.desc.layout,0);
        GetDevice()->RenderPassBegin(&target,1,cmd);
        GetDevice()->RenderPassEnd(cmd);
        finish_canvas(*t,cmd);
    }
    blank.clear();
}
void ara::finish_canvas(const Texture& t,CommandList cmd) {
    if (t.mips) wi::renderer::GenerateMipChain(t.resource.GetTexture(),wi::renderer::MIPGENFILTER_LINEAR,cmd);
}

ARA void ara_texture_update(uint32_t id,const uint8_t* rgba) {
    auto* t=texture(id);
    if (!t) return;
    auto levels=mip_chain(rgba,t->width,t->height,t->srgb,t->mips);
    std::vector<SubresourceData> data;
    int w=t->width;
    for (auto& level:levels) {
        data.push_back({level.data(),uint32_t(w*4),uint32_t(level.size())});
        w=std::max(1,w/2);
    }
    TextureDesc desc=t->resource.GetTexture().desc;
    desc.usage=Usage::UPLOAD;
    desc.bind_flags=BindFlag::NONE;
    desc.misc_flags=ResourceMiscFlag::NONE;
    desc.layout=ResourceState::COPY_SRC;
    gpu::Texture staging;
    if (!GetDevice()->CreateTexture(&desc,data.data(),&staging)) return;
    std::scoped_lock hold(texture_lock);
    uploads.push_back({t->resource.GetTexture(),staging});
}

ARA void ara_texture_size(uint32_t id,int* width,int* height) {
    auto* t=texture(id);
    *width=t?t->width:0;*height=t?t->height:0;
}

ARA void ara_texture_free(uint32_t id) {
    if (!texture(id)) return;
    std::scoped_lock hold(texture_lock);
    textures[id]={};
    free_textures.push_back(id);
}

// ---- materials
// Things without a material are light grey, because the renderer would not draw them at all.
uint64_t ara::plain_look;
void ara::make_plain_look() {
    plain_look=ara_material_create();
    auto& m=*scene->materials.GetComponent(plain_look);
    m.SetBaseColor({.55f,.55f,.56f,1});m.SetRoughness(.6f);m.SetReflectance(.04f);m.SetMetalness(0);m.SetUseVertexColors(true);
}

ARA uint64_t ara_material_create() {
    auto entity=wi::ecs::CreateEntity();
    auto& m=scene->materials.Create(entity);
    m.SetPreferUncompressedTexturesEnabled(true);
    int block;
    if (!free_blocks.empty()) {block=free_blocks.back();free_blocks.pop_back();}
    else {
        block=int(blocks.size());
        if (block>=max_materials) block=0;
        else blocks.emplace_back();
    }
    blocks[block]={};
    block_of[entity]=block;
    return entity;
}

ARA void ara_material_set(uint64_t id,const AraMaterial* v) {
    auto* m=scene->materials.GetComponent(id);
    if (!m) return;
    m->baseColor=xm(v->color);
    m->emissiveColor=xm(v->emissive);
    m->texMulAdd=xm(v->uv);
    m->subsurfaceScattering=xm(v->subsurface);
    m->sheenColor={v->sheen.x,v->sheen.y,v->sheen.z,1};
    m->sheenRoughness=v->sheen.w;
    m->roughness=v->roughness;m->metalness=v->metalness;m->reflectance=v->reflectance;
    m->normalMapStrength=v->normal;
    m->alphaRef=1-std::clamp(v->cutoff,0.f,1.f);
    m->transmission=v->transmission;m->refraction=v->refraction;m->parallaxOcclusionMapping=v->parallax;
    m->displacementMapping=0;
    m->clearcoat=v->clearcoat;m->clearcoatRoughness=v->clearcoat_roughness;
    m->anisotropy_strength=v->anisotropy;m->anisotropy_rotation=v->anisotropy_angle;
    m->saturation=v->saturation;m->blend_with_terrain_height=v->terrain_blend;m->mesh_blend=v->mesh_blend;m->cloak=v->cloak;
    m->shaderType=MaterialComponent::SHADERTYPE(std::clamp(v->type,0,int(MaterialComponent::SHADERTYPE_COUNT)-1));
    static constexpr wi::enums::BLENDMODE blends[]={wi::enums::BLENDMODE_OPAQUE,wi::enums::BLENDMODE_ALPHA,wi::enums::BLENDMODE_PREMULTIPLIED,
        wi::enums::BLENDMODE_ADDITIVE,wi::enums::BLENDMODE_ALPHA,wi::enums::BLENDMODE_MULTIPLY};
    m->userBlendMode=blends[std::clamp(v->blend,0,5)];
    m->SetDoubleSided(v->flags&1);
    m->SetCastShadow(!(v->flags&2));
    m->SetReceiveShadow(!(v->flags&4));
    m->SetUseVertexColors(v->flags&8);
    m->SetUseWind(v->flags&16);
    m->SetOutlineEnabled(v->flags&32);
    m->SetOcclusionEnabled_Primary(v->flags&64 || v->surface>0); // a surface function has its own
    m->SetOcclusionEnabled_Secondary(v->maps[5]!=0);
    for (int i=0;i<8;++i) {
        auto& slot=m->textures[slots[i]];
        auto* t=texture(v->maps[i]);
        slot.resource=t?t->resource:wi::Resource{};
    }
    int index=block_of[id];
    auto& b=blocks[index];
    std::memcpy(b.params,v->params,sizeof b.params);
    for (int i=0;i<8;++i) {
        auto* t=texture(v->extra[i]);
        b.extra[i]=t?texture_descriptor(v->extra[i],t->srgb):-1;
    }
    if (int map=kept_map(id,*v);map>=0) b.extra[7]=map;
    b.weathering=v->weathering;b.packed=v->flags&64?1.f:0.f;
    for (int i=0;i<16;++i) {
        auto* t=texture(v->scans[i]);
        b.scan[i]=t?texture_descriptor(v->scans[i],t->srgb):-1;
    }
    std::memcpy(b.scan_scale,v->scan_scale,sizeof b.scan_scale);
    dirty_blocks.push_back(index);
    m->userdata=uint4(uint32_t(v->surface),uint32_t(index),uint32_t(block_descriptor+1),0);
    m->SetDirty();
    // Far pictures of what wears it are out of date
    for (size_t i=0;i<scene->impostors.GetCount();++i) if (auto* mesh=scene->meshes.GetComponent(scene->impostors.GetEntity(i)))
        if (std::any_of(mesh->subsets.begin(),mesh->subsets.end(),[&](auto& s) {return s.materialID==id;})) scene->impostors[i].SetDirty();
    authored[id]=*v;
}

ARA void ara_material_get(uint64_t id,AraMaterial* out) {
    auto it=authored.find(id);
    if (it!=authored.end()) *out=it->second;
}

// ---- meshes
ARA uint64_t ara_mesh_create(const AraMeshData* data) {
    auto entity=wi::ecs::CreateEntity();
    queue_mesh(entity,make_mesh(*data),false);
    return entity;
}

ARA void ara_kept(const char* ready,const char* fresh) {
    std::scoped_lock hold(kept.lock);
    kept.path[0]=ready;kept.path[1]=fresh;kept.starting=true;
    open_kept(1);open_kept(0);
}
ARA void ara_kept_save() {save_kept();}
ARA void ara_mesh_replace(uint64_t id,const AraMeshData* data) {forget_shape(id);queue_mesh(id,make_mesh(*data),true);}

ARA void ara_mesh_material(uint64_t id,int part,uint64_t material) {
    flush_meshes();
    auto* mesh=scene->meshes.GetComponent(id);
    if (!mesh) return;
    int per=mesh->subsets_per_lod?int(mesh->subsets_per_lod):int(mesh->subsets.size());
    for (int i=part;i<int(mesh->subsets.size()) && part<per;i+=per) mesh->subsets[i].materialID=look_or_plain(material);
}

ARA void ara_mesh_dress(uint64_t id,uint64_t from,uint64_t to) {
    flush_meshes();
    auto* mesh=scene->meshes.GetComponent(id);
    if (!mesh) return;
    for (auto& s:mesh->subsets) if (!from || s.materialID==from) s.materialID=look_or_plain(to);
}

// Copies meet rays with the shape of the original, see light_ray_scene in core/renderer.py
static MeshComponent sharing(MeshComponent& source) {
    if (source.BLASes.empty() && GetDevice()->CheckCapability(GraphicsDeviceCapability::RAYTRACING)) source.CreateRaytracingRenderData();
    auto copy=source; // the GPU buffers are shared
    copy.BLAS_state=MeshComponent::BLAS_STATE_COMPLETE;
    copy._flags|=1u<<30;
    return copy;
}

static std::map<std::vector<uint64_t>,uint64_t> made; // a mesh and what it wears instead of what -> the copy
ARA uint64_t ara_mesh_variant(uint64_t id,const uint64_t* swaps,int count) {
    flush_meshes();
    auto* source=scene->meshes.GetComponent(id);
    if (!source) return id;
    std::vector<uint64_t> key{id};
    for (int i=0;i<count;++i) {
        auto from=swaps[i*2];
        if (!from || std::any_of(source->subsets.begin(),source->subsets.end(),[&](auto& s) {return s.materialID==from;})) key.insert(key.end(),{from,swaps[i*2+1]});
    }
    if (key.size()==1) return id;
    auto& known=made[key];
    if (known) if (auto* m=scene->meshes.GetComponent(known); m && m->generalBuffer.internal_state==source->generalBuffer.internal_state) return known;
    auto copy=sharing(*source);
    for (auto& s:copy.subsets) for (size_t i=1;i<key.size();i+=2) if (!key[i] || s.materialID==key[i]) {s.materialID=look_or_plain(key[i+1]);break;}
    known=wi::ecs::CreateEntity();
    scene->meshes.Create(known)=std::move(copy);
    return known;
}

// The same mesh with its triangles turned round, for things of negative size: those would show their insides. It follows the shape of one that bends.
struct Twin {Entity mesh=0; const void* made_from=nullptr;};
static std::unordered_map<Entity,Twin> twins;
Entity ara::turned_round(Entity id) {
    flush_meshes();
    auto* source=scene->meshes.GetComponent(id);
    if (!source || source->IsSkinned() || source->indices.empty()) return id;
    auto& twin=twins[id];
    const void* now=source->generalBuffer.internal_state.get();
    if (twin.mesh && twin.made_from==now && scene->meshes.Contains(twin.mesh)) return twin.mesh;
    if (twin.mesh) scene->Entity_Remove(twin.mesh,false,false);
    auto copy=*source;
    for (size_t i=0;i+2<copy.indices.size();i+=3) std::swap(copy.indices[i+1],copy.indices[i+2]);
    for (auto& tangent:copy.vertex_tangents) tangent.w=-tangent.w;
    copy.BLASes.clear();copy.BLAS_state=MeshComponent::BLAS_STATE_NEEDS_REBUILD;copy._flags&=~(1u<<30);
    copy.CreateRenderData();
    std::tie(copy.streamoutBuffer,copy.so_pos,copy.so_nor,copy.so_tan,copy.so_pre)=std::tie(source->streamoutBuffer,source->so_pos,source->so_nor,source->so_tan,source->so_pre);
    twin={wi::ecs::CreateEntity(),now};
    scene->meshes.Create(twin.mesh)=std::move(copy);
    return twin.mesh;
}
void ara::forget_twin(Entity id) {
    auto it=twins.find(id);
    if (it==twins.end()) return;
    scene->Entity_Remove(it->second.mesh,false,false);
    twins.erase(it);
}

ARA uint64_t ara_mesh_own(uint64_t id) {
    flush_meshes();
    auto* source=scene->meshes.GetComponent(id);
    if (!source || source->vertex_positions.empty()) return 0;
    auto copy=sharing(*source);
    if (copy.vertex_normals.size()!=copy.vertex_positions.size()) copy.vertex_normals.assign(copy.vertex_positions.size(),{0,1,0});
    auto* device=GetDevice();
    GPUBufferDesc desc;
    desc.bind_flags=BindFlag::VERTEX_BUFFER|BindFlag::SHADER_RESOURCE;
    desc.misc_flags=ResourceMiscFlag::BUFFER_RAW|ResourceMiscFlag::TYPED_FORMAT_CASTING|ResourceMiscFlag::NO_DEFAULT_DESCRIPTORS;
    if (device->CheckCapability(GraphicsDeviceCapability::RAYTRACING)) desc.misc_flags|=ResourceMiscFlag::RAY_TRACING;
    size_t count=copy.vertex_positions.size();
    uint64_t step=std::max<uint64_t>(16,device->GetMinOffsetAlignment(&desc));
    copy.so_pos={};copy.so_nor={};copy.so_tan={};copy.so_pre={};
    copy.so_pos.offset=0; // it counts as missing without one
    copy.so_pos.size=count*sizeof(MeshComponent::Vertex_POS32W);
    copy.so_nor.offset=(copy.so_pos.size+step-1)/step*step;
    copy.so_nor.size=count*sizeof(MeshComponent::Vertex_NOR);
    desc.size=copy.so_nor.offset+copy.so_nor.size;
    copy.streamoutBuffer={};
    if (!device->CreateBuffer(&desc,nullptr,&copy.streamoutBuffer)) {fail("Not enough memory for a mesh that bends");return 0;}
    device->SetName(&copy.streamoutBuffer,"ara_mesh_own");
    auto view=[&](MeshComponent::BufferView& v,Format format) {
        v.subresource_srv=device->CreateSubresource(&copy.streamoutBuffer,SubresourceType::SRV,v.offset,v.size,&format);
        v.descriptor_srv=device->GetDescriptorIndex(&copy.streamoutBuffer,SubresourceType::SRV,v.subresource_srv);
    };
    view(copy.so_pos,MeshComponent::Vertex_POS32W::FORMAT);
    view(copy.so_nor,MeshComponent::Vertex_NOR::FORMAT);
    auto made=wi::ecs::CreateEntity();
    auto& mesh=scene->meshes.Create(made)=std::move(copy);
    auto position=mesh.vertex_positions;auto normal=mesh.vertex_normals;
    ara_mesh_shape(made,(const vec3*)position.data(),(const vec3*)normal.data());
    return made;
}

ARA void ara_mesh_shape(uint64_t id,const vec3* position,const vec3* normal) {
    auto* mesh=scene->meshes.GetComponent(id);
    if (!mesh || !mesh->streamoutBuffer.IsValid()) return;
    size_t count=mesh->vertex_positions.size();
    std::memcpy(mesh->vertex_positions.data(),position,count*sizeof(vec3));
    std::memcpy(mesh->vertex_normals.data(),normal,count*sizeof(vec3));
    auto low=position[0],high=position[0];
    for (size_t i=1;i<count;++i) {
        auto v=position[i];
        low={std::min(low.x,v.x),std::min(low.y,v.y),std::min(low.z,v.z)};
        high={std::max(high.x,v.x),std::max(high.y,v.y),std::max(high.z,v.z)};
    }
    mesh->aabb=wi::primitive::AABB({low.x,low.y,low.z},{high.x,high.y,high.z});
    if (std::find(reshaped.begin(),reshaped.end(),id)==reshaped.end()) reshaped.push_back(id);
}

ARA void ara_mesh_bounds(uint64_t id,AraBounds* out) {
    flush_meshes();
    *out={};
    if (auto* mesh=scene->meshes.GetComponent(id)) *out={lv(mesh->aabb._min),lv(mesh->aabb._max)};
}

ARA void ara_mesh_read(uint64_t id,int* vertices,int* indices,vec3* position,vec3* normal,vec2* uv,uint32_t* index) {
    flush_meshes();
    *vertices=*indices=0;
    auto* mesh=scene->meshes.GetComponent(id);
    if (!mesh) return;
    size_t count=0;
    size_t per=mesh->subsets_per_lod?mesh->subsets_per_lod:mesh->subsets.size();
    for (size_t i=0;i<per;++i) count=std::max(count,size_t(mesh->subsets[i].indexOffset+mesh->subsets[i].indexCount));
    *vertices=int(mesh->vertex_positions.size());*indices=int(count);
    if (position) std::memcpy(position,mesh->vertex_positions.data(),mesh->vertex_positions.size()*sizeof(vec3));
    if (normal && !mesh->vertex_normals.empty()) std::memcpy(normal,mesh->vertex_normals.data(),mesh->vertex_normals.size()*sizeof(vec3));
    if (uv && !mesh->vertex_uvset_0.empty()) std::memcpy(uv,mesh->vertex_uvset_0.data(),mesh->vertex_uvset_0.size()*sizeof(vec2));
    if (index) std::memcpy(index,mesh->indices.data(),count*4);
}

ARA void ara_mesh_parts(uint64_t id,int* count,AraMeshPart* out) {
    flush_meshes();
    *count=0;
    auto* mesh=scene->meshes.GetComponent(id);
    if (!mesh) return;
    int per=mesh->subsets_per_lod?int(mesh->subsets_per_lod):int(mesh->subsets.size());
    *count=per;
    if (out) for (int i=0;i<per;++i) out[i]={int(mesh->subsets[i].indexOffset),int(mesh->subsets[i].indexCount),mesh->subsets[i].materialID};
}

// Meshes that the game has lost sight of. They go as soon as nothing in the scene shows them, together with their copies in other materials.
static std::mutex unused_lock;
static std::unordered_set<Entity> unused;
ARA void ara_mesh_unused(uint64_t id) {std::scoped_lock hold(unused_lock);unused.insert(id);}
void ara::sweep_meshes(const std::unordered_map<uint64_t,uint64_t>& inverted) {
    std::unordered_map<Entity,Entity> going; // and whom it was copied from
    {
        std::scoped_lock hold(unused_lock);
        if (unused.empty()) return;
        for (auto id:unused) going[id]=id;
    }
    for (auto& [key,copy]:made) if (auto it=going.find(key[0]);it!=going.end()) {auto of=it->second;going[copy]=of;} // copies of copies too: a copy comes after its source in here
    std::unordered_set<Entity> shown;
    auto see=[&](Entity mesh) {if (auto it=going.find(mesh);it!=going.end()) shown.insert(it->second);};
    for (size_t i=0;i<scene->objects.GetCount();++i) see(scene->objects[i].meshID);
    for (size_t i=0;i<scene->emitters.GetCount();++i) see(scene->emitters[i].meshID);
    for (size_t i=0;i<scene->hairs.GetCount();++i) see(scene->hairs[i].meshID);
    for (auto& [object,mesh]:inverted) see(mesh);
    for (auto it=going.begin();it!=going.end();) it=shown.count(it->second)?going.erase(it):std::next(it);
    if (going.empty()) return;
    for (auto it=made.begin();it!=made.end();) it=going.count(it->second)?made.erase(it):std::next(it);
    size_t freed=0;
    for (auto& [id,of]:going) {
        if (auto* m=scene->meshes.GetComponent(id)) freed+=m->vertex_positions.size()*48+m->indices.size()*4;
        forget_twin(id);forget_shape(id);scene->Entity_Remove(id,false,false);
    }
    {
        std::scoped_lock hold(unused_lock);
        for (auto& [id,of]:going) unused.erase(id);
    }
#ifdef __GLIBC__
    if (freed>200u<<20) malloc_trim(0); // a whole level went. Without this the C library keeps its memory for itself
#endif
}

// How far a mesh reaches from the upright line through its middle, and up and down, as shares of its radius in 8 bits each: its flat picture needs no more room
static uint32_t picture_shape(const MeshComponent& mesh) {
    const auto middle=mesh.aabb.getCenter(),half=mesh.aabb.getHalfWidth();
    const float radius=std::max(1e-6f,mesh.GetBoundingSphere().radius);
    float wide=0;
    for (auto& p:mesh.vertex_positions) wide=std::max(wide,(p.x-middle.x)*(p.x-middle.x)+(p.z-middle.z)*(p.z-middle.z));
    auto bits=[&](float x) {return uint32_t(std::ceil(std::clamp(x/radius,0.f,1.f)*255));};
    return mesh.vertex_positions.empty()?0xffff:bits(std::sqrt(wide))|bits(half.y)<<8;
}
ARA void ara_mesh_impostor(uint64_t id,float distance) {
    flush_meshes();
    auto* impostor=scene->impostors.GetComponent(id);
    if (distance<=0) {if (impostor) scene->impostors.Remove(id);return;}
    if (!impostor) {
        impostor=&scene->impostors.Create(id);
        if (auto* mesh=scene->meshes.GetComponent(id)) impostor->_flags|=picture_shape(*mesh)<<8;
    }
    impostor->swapInDistance=distance;
}
ARA uint64_t ara_crowd(uint64_t id,float distance) {
    flush_meshes();
    auto* source=scene->meshes.GetComponent(id);
    if (!source) return 0;
    auto copy=sharing(*source);
    auto made=wi::ecs::CreateEntity();
    const auto shape=picture_shape(copy);
    scene->meshes.Create(made)=std::move(copy);
    auto& impostor=scene->impostors.Create(made);
    impostor.swapInDistance=distance;
    impostor._flags|=shape<<8;
    return made;
}
ARA void ara_crowd_places(uint64_t id,int count,const AraPlace* places) {
    auto* impostor=scene->impostors.GetComponent(id);
    if (!impostor) return;
    impostor->static_impostors={};impostor->static_impostor_count=uint32_t(count);
    if (count<=0) return;
    std::vector<wi::scene::ImpostorComponent::StaticImpostor> list(count);
    for (int i=0;i<count;++i) list[i].Create({places[i].at.x,places[i].at.y,places[i].at.z},places[i].turn,places[i].size);
    GPUBufferDesc desc;
    desc.size=list.size()*sizeof(list[0]);
    desc.bind_flags=BindFlag::SHADER_RESOURCE;
    desc.misc_flags=ResourceMiscFlag::BUFFER_RAW;
    if (!GetDevice()->CreateBuffer(&desc,list.data(),&impostor->static_impostors)) {fail("Not enough memory for a forest");impostor->static_impostor_count=0;}
}
ARA void ara_mesh_remove(uint64_t id) {scene->Entity_Remove(id);}

namespace ara {
void forget_material(Entity id) {
    auto it=block_of.find(id);
    if (it==block_of.end()) return;
    free_blocks.push_back(it->second);
    block_of.erase(it);
    authored.erase(id);
    keeps.erase(id);
}
}
