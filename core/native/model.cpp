// glTF, FBX and OBJ import, plus animated instances: clip blending, inverse kinematics, look-at and morph targets.
// Files are read as right-handed Y-up data. One place (build) mirrors X into the engine's left-handed space.
#include "ara.hpp"
#define CGLTF_IMPLEMENTATION
#include "cgltf.h"
#include "ufbx.h"
#include "Utility/stb_image.h"
#include <fstream>
#include <algorithm>
#include <filesystem>
#include <functional>
#include <map>
#include <memory>
using namespace wi::scene;
using namespace wi::graphics;
namespace fs=std::filesystem;

namespace ara {
struct Pose {XMFLOAT3 t{0,0,0}; XMFLOAT4 r{0,0,0,1}; XMFLOAT3 s{1,1,1};};
struct Node {std::string name; int parent=-1,mesh=-1,skin=-1; Pose rest;};
// Clips are resampled at a fixed rate, so reading a pose is one lookup and one blend per channel.
struct Channel {std::vector<XMFLOAT3> t; std::vector<XMFLOAT4> r; std::vector<XMFLOAT3> s; std::vector<float> morph;};
struct Clip {std::string name; float seconds=0,rate=30; int frames=1; std::vector<Channel> nodes;};
struct Skin {std::vector<int> joints; std::vector<XMFLOAT4X4> inverse;};
struct Morph {std::string name; std::vector<XMFLOAT3> position,normal;};
struct Geometry {
    std::string name;
    std::vector<XMFLOAT3> position,normal;
    std::vector<XMFLOAT4> tangent;
    std::vector<XMFLOAT2> uv,uv2;
    std::vector<uint32_t> color,index;
    std::vector<XMUINT4> joints; std::vector<XMFLOAT4> weights;
    std::vector<AraMeshPart> parts;            // material holds an index until commit
    std::vector<Morph> morphs;
};
struct Look {std::string name; AraMaterial value; Entity entity=0;};
struct Model {
    std::string path,error;
    float scale=1; uint32_t flags=0;
    std::vector<Node> nodes;
    std::vector<Skin> skins;
    std::vector<Clip> clips;
    std::vector<Look> looks;
    std::vector<MeshComponent> built;
    std::vector<std::vector<std::string>> morph_names;
    std::vector<std::vector<int>> part_looks;
    std::vector<std::vector<uint32_t>> need;    // per mesh with bones, see coarse_first
    std::vector<Entity> meshes;
    std::vector<XMFLOAT4X4> bind;               // model space rest pose
    AraBounds bounds{{0,0,0},{0,0,0}};
    int triangles=0,bones=0;
    std::vector<std::vector<uint8_t>> pictures; // small colour images, when only a thumbnail is wanted
    std::mutex picture_lock;
    bool ready=false;
};
/// Strips of hair lie flat on a head and face anywhere, so each caught the sun by itself and stood out as a dark patch.
/// They take the direction of the skin beneath them instead, and turn their front outwards.
static void comb(Geometry& g,const std::vector<Look>& looks) {
    auto strips=[&](const AraMeshPart& p) {
        if (p.material>=looks.size()) return false;
        auto& l=looks[size_t(p.material)];
        return l.value.cutoff>0 && (l.name.find("opacity")!=std::string::npos || l.name.find("hair")!=std::string::npos || l.name.find("Hair")!=std::string::npos);
    };
    if (g.joints.empty() || g.parts.size()<2 || std::none_of(g.parts.begin(),g.parts.end(),strips)) return;
    std::vector<uint32_t> skin;
    for (auto& p:g.parts) if (!strips(p)) skin.insert(skin.end(),g.index.begin()+p.first,g.index.begin()+p.first+p.count);
    std::sort(skin.begin(),skin.end());skin.erase(std::unique(skin.begin(),skin.end()),skin.end());
    auto at=[&](const std::vector<XMFLOAT3>& v,uint32_t i) {return XMLoadFloat3(&v[i]);};
    for (auto& p:g.parts) if (strips(p)) {
        std::vector<uint32_t> own(g.index.begin()+p.first,g.index.begin()+p.first+p.count);
        std::sort(own.begin(),own.end());own.erase(std::unique(own.begin(),own.end()),own.end());
        for (auto i:own) {
            float best=.08f*.08f;
            uint32_t under=~0u;
            for (auto k:skin) {
                float x=g.position[k].x-g.position[i].x,y=g.position[k].y-g.position[i].y,z=g.position[k].z-g.position[i].z,d=x*x+y*y+z*z;
                if (d<best) {best=d;under=k;}
            }
            if (under!=~0u) g.normal[i]=g.normal[under];
        }
        for (int t=p.first;t+2<p.first+p.count;t+=3) {
            auto a=g.index[t],b=g.index[t+1],c=g.index[t+2];
            auto face=XMVector3Cross(at(g.position,b)-at(g.position,a),at(g.position,c)-at(g.position,a));
            if (XMVectorGetX(XMVector3Dot(face,at(g.normal,a)+at(g.normal,b)+at(g.normal,c)))<0) std::swap(g.index[t+1],g.index[t+2]);
        }
    }
}
static std::vector<std::unique_ptr<Model>> models;
static std::mutex model_lock;
static Model* model_at(int id) {
    std::scoped_lock hold(model_lock);
    return id>=0 && id<int(models.size())?models[size_t(id)].get():nullptr;
}

static XMMATRIX matrix(const Pose& p) {
    return XMMatrixScalingFromVector(XMLoadFloat3(&p.s))*XMMatrixRotationQuaternion(XMLoadFloat4(&p.r))*XMMatrixTranslationFromVector(XMLoadFloat3(&p.t));
}
static Pose mirror(Pose p) {p.t.x=-p.t.x;p.r.y=-p.r.y;p.r.z=-p.r.z;return p;}
static XMFLOAT4X4 mirror(XMFLOAT4X4 m) {
    for (int i=0;i<4;++i) for (int k=0;k<4;++k) if ((i==0)!=(k==0)) m.m[i][k]=-m.m[i][k];
    return m;
}
static Pose split(const XMFLOAT4X4& m) {
    Pose p;
    XMVECTOR s,r,t;
    if (XMMatrixDecompose(&s,&r,&t,XMLoadFloat4x4(&m))) {XMStoreFloat3(&p.s,s);XMStoreFloat4(&p.r,r);XMStoreFloat3(&p.t,t);}
    return p;
}
static AraMaterial plain() {
    AraMaterial m{};
    m.color={1,1,1,1};
    m.uv={1,1,0,0};
    m.roughness=1;m.reflectance=.04f;m.normal=1;m.saturation=1;m.weathering=1;
    return m;
}

// ---- textures
struct Pixels {std::vector<uint8_t> file; std::string name;};
constexpr int sketch_side=128;
static uint32_t load_texture(Model& m,const Pixels& source,bool srgb,bool normal) {
    using wi::resourcemanager::Flags;
    if (source.file.empty()) return 0;
    bool full=m.flags&4;
    if (m.flags&8) {
        std::vector<uint8_t> small(sketch_side*sketch_side*4);
        int w,h;
        if (!srgb || !small_image(source.file.data(),source.file.size(),sketch_side,false,small.data(),&w,&h)) return 0;
        std::scoped_lock hold(m.picture_lock);
        m.pictures.push_back(std::move(small));
        return uint32_t(m.pictures.size());
    }
    int w=0,h=0,c=0;
    auto flags=Flags::NONE;
    // Large maps are block compressed: an eighth of the memory, and faster to sample.
    if (!full && stbi_info_from_memory(source.file.data(),int(source.file.size()),&w,&h,&c) && w>=2048 && !(w%4) && !(h%4)) {
        flags|=Flags::IMPORT_BLOCK_COMPRESSED;
        if (normal) flags|=Flags::IMPORT_NORMALMAP;
    }
    auto name=source.name+(normal?"#n":srgb?"#c":"#l");
    auto dot=source.name.find_last_of('.');
    if (dot!=std::string::npos) name+=source.name.substr(dot);
    // Wicked hands out an image that another thread still reads before it is usable, so the same one is asked for in turn.
    static std::mutex turns[64];
    std::scoped_lock turn(turns[std::hash<std::string>{}(name)%64]);
    return adopt_texture(wi::resourcemanager::Load(name,flags,source.file.data(),source.file.size()),srgb);
}
// Separate roughness, metalness and occlusion images become the one packed map the renderer reads.
static uint32_t pack_surface(const Pixels* occlusion,const Pixels* rough,const Pixels* metal) {
    const Pixels* source[3]={occlusion,rough,metal};
    uint8_t* image[3]={};
    int w=0,h=0;
    for (int i=0;i<3;++i) if (source[i] && !source[i]->file.empty()) {
        int x,y,c;
        image[i]=stbi_load_from_memory(source[i]->file.data(),int(source[i]->file.size()),&x,&y,&c,1);
        if (!image[i]) continue;
        if (!w) {w=x;h=y;}
        else if (w!=x || h!=y) {stbi_image_free(image[i]);image[i]=nullptr;}
    }
    if (!w) return 0;
    std::vector<uint8_t> out(size_t(w)*h*4,255);
    for (size_t p=0;p<size_t(w)*h;++p) for (int i=0;i<3;++i) if (image[i]) out[p*4+size_t(i)]=image[i][p];
    for (auto* i:image) if (i) stbi_image_free(i);
    return ara_texture_create(w,h,out.data(),0,1,0);
}
static std::vector<uint8_t> read_file(const fs::path& path) {
    wi::vector<uint8_t> data;
    if (!wi::helper::FileRead(path.string(),data)) return {};
    return {data.begin(),data.end()};
}
// Artists move files. Look beside the model and in the usual folders before giving up.
static fs::path find_image(const fs::path& model,std::string name) {
    std::replace(name.begin(),name.end(),'\\','/');
    fs::path file=name,base=model.parent_path();
    std::error_code none;
    if (fs::exists(base/file,none)) return base/file;
    for (auto* folder:{"","textures","Textures","Maps","maps","images","../Textures","../textures"})
        if (fs::exists(base/folder/file.filename(),none)) return base/folder/file.filename();
    return {};
}

// ---- common build step
static void build(Model& m,std::vector<Geometry>& geometry) {
    // Parents first, so one pass can walk the hierarchy.
    std::vector<int> order,place(m.nodes.size(),-1);
    std::function<void(int)> visit=[&](int parent) {
        for (int i=0;i<int(m.nodes.size());++i) if (m.nodes[size_t(i)].parent==parent && place[size_t(i)]<0) {
            place[size_t(i)]=int(order.size());order.push_back(i);visit(i);
        }
    };
    visit(-1);
    std::vector<Node> sorted;
    for (int i:order) {
        auto n=m.nodes[size_t(i)];
        if (n.parent>=0) n.parent=place[size_t(n.parent)];
        else {
            for (float* v:{&n.rest.t.x,&n.rest.t.y,&n.rest.t.z,&n.rest.s.x,&n.rest.s.y,&n.rest.s.z}) *v*=m.scale;
        }
        n.rest=mirror(n.rest);
        sorted.push_back(std::move(n));
    }
    for (auto& s:m.skins) {
        for (int& j:s.joints) j=j>=0?place[size_t(j)]:0;
        for (auto& i:s.inverse) i=mirror(i);
        m.bones+=int(s.joints.size());
    }
    for (auto& c:m.clips) {
        std::vector<Channel> moved(sorted.size());
        for (size_t i=0;i<c.nodes.size();++i) if (place[i]>=0) {
            auto& from=c.nodes[i];
            bool root=m.nodes[i].parent<0;
            for (auto& t:from.t) {t.x=-t.x;if (root) t={t.x*m.scale,t.y*m.scale,t.z*m.scale};}
            for (auto& r:from.r) {r.y=-r.y;r.z=-r.z;}
            if (root) for (auto& s:from.s) s={s.x*m.scale,s.y*m.scale,s.z*m.scale};
            moved[size_t(place[i])]=std::move(from);
        }
        c.nodes=std::move(moved);
    }
    m.nodes=std::move(sorted);
    m.bind.resize(m.nodes.size());
    for (size_t i=0;i<m.nodes.size();++i) {
        auto w=matrix(m.nodes[i].rest);
        if (m.nodes[i].parent>=0) w=w*XMLoadFloat4x4(&m.bind[size_t(m.nodes[i].parent)]);
        XMStoreFloat4x4(&m.bind[i],w);
    }
    m.built.resize(geometry.size());
    m.part_looks.resize(geometry.size());
    m.need.resize(geometry.size());
    m.morph_names.resize(geometry.size());
    wi::jobsystem::context work;
    wi::jobsystem::Dispatch(work,uint32_t(geometry.size()),1,[&](wi::jobsystem::JobArgs job) {
        auto& g=geometry[job.jobIndex];
        auto& mesh=m.built[job.jobIndex];
        size_t count=g.position.size();
        mesh.vertex_positions.resize(count);
        for (size_t i=0;i<count;++i) {auto p=g.position[i];mesh.vertex_positions[i]={-p.x,p.y,p.z};}
        for (auto n:g.normal) mesh.vertex_normals.push_back({-n.x,n.y,n.z});
        for (auto t:g.tangent) mesh.vertex_tangents.push_back({-t.x,t.y,t.z,-t.w});
        mesh.vertex_uvset_0.assign(g.uv.begin(),g.uv.end());
        mesh.vertex_uvset_1.assign(g.uv2.begin(),g.uv2.end());
        mesh.vertex_colors.assign(g.color.begin(),g.color.end());
        mesh.indices.assign(g.index.begin(),g.index.end());
        mesh.vertex_boneindices.assign(g.joints.begin(),g.joints.end());
        mesh.vertex_boneweights.assign(g.weights.begin(),g.weights.end());
        for (auto& p:g.parts) {
            auto& s=mesh.subsets.emplace_back();
            s.indexOffset=uint32_t(p.first);s.indexCount=uint32_t(p.count);
            m.part_looks[job.jobIndex].push_back(int(p.material));
        }
        if (mesh.vertex_uvset_0.empty()) mesh.vertex_uvset_0.resize(count);
        if (mesh.vertex_normals.empty() && count) mesh.ComputeNormals(MeshComponent::COMPUTE_NORMALS_SMOOTH_FAST);
        for (auto& t:g.morphs) {
            auto& out=mesh.morph_targets.emplace_back();
            for (auto p:t.position) out.vertex_positions.push_back({-p.x,p.y,p.z});
            for (auto n:t.normal) out.vertex_normals.push_back({-n.x,n.y,n.z});
            m.morph_names[job.jobIndex].push_back(t.name);
        }
        if ((m.flags&1) && g.morphs.empty()) {
            build_lods(mesh);
            if (!g.joints.empty() && mesh.GetLODCount()>1) m.need[job.jobIndex]=coarse_first(mesh);
        }
        if ((m.flags&2) && g.joints.empty() && g.morphs.empty() && wi::renderer::IsMeshShaderAllowed()) mesh.SetClusterLODEnabled(true);
        if (count && !mesh.indices.empty() && !(m.flags&8)) mesh.CreateRenderData();
    });
    wi::jobsystem::Wait(work);
    auto low=XMVectorReplicate(FLT_MAX),high=XMVectorReplicate(-FLT_MAX);
    for (size_t i=0;i<m.nodes.size();++i) {
        int k=m.nodes[i].mesh;
        if (k<0) continue;
        auto& mesh=m.built[size_t(k)];
        size_t per=mesh.subsets_per_lod?mesh.subsets_per_lod:mesh.subsets.size();
        for (size_t s=0;s<per;++s) m.triangles+=int(mesh.subsets[s].indexCount/3);
        // Skinned vertices ignore the node that carries them.
        auto box=m.nodes[i].skin>=0?mesh.aabb:mesh.aabb.transform(XMLoadFloat4x4(&m.bind[i]));
        if (m.nodes[i].skin>=0) {
            auto& skin=m.skins[size_t(m.nodes[i].skin)];
            if (!skin.joints.empty())
                box=mesh.aabb.transform(XMLoadFloat4x4(&skin.inverse[0])*XMLoadFloat4x4(&m.bind[size_t(skin.joints[0])]));
        }
        low=XMVectorMin(low,XMLoadFloat3(&box._min));high=XMVectorMax(high,XMLoadFloat3(&box._max));
    }
    if (m.triangles) {XMFLOAT3 a,b;XMStoreFloat3(&a,low);XMStoreFloat3(&b,high);m.bounds={lv(a),lv(b)};}
}

// ---- glTF
static std::string text(const char* s,const std::string& fallback) {return s && *s?s:fallback;}
static XMFLOAT4 slerp(XMFLOAT4 a,XMFLOAT4 b,float t) {
    XMFLOAT4 r;
    XMStoreFloat4(&r,XMQuaternionSlerp(XMLoadFloat4(&a),XMLoadFloat4(&b),t));
    return r;
}
static void sample_gltf(const cgltf_animation_sampler& s,float time,float* out,int width,bool turn) {
    size_t n=s.input->count;
    float a=0,b=0;
    cgltf_accessor_read_float(s.input,0,&a,1);
    size_t lo=0,hi=n-1;
    if (time<=a) hi=0;
    else {
        cgltf_accessor_read_float(s.input,n-1,&b,1);
        if (time>=b) lo=n-1;
        else while (hi-lo>1) {size_t mid=(lo+hi)/2;float t;cgltf_accessor_read_float(s.input,mid,&t,1);(t<=time?lo:hi)=mid;}
    }
    if (hi<lo) hi=lo;
    bool cubic=s.interpolation==cgltf_interpolation_type_cubic_spline;
    size_t item=cgltf_num_components(s.output->type);
    size_t groups=size_t(width)/item; // morph weights store one scalar per target
    auto read=[&](size_t key,int part,float* v) {
        size_t base=cubic?(key*3+size_t(part))*groups:key*groups;
        for (size_t g=0;g<groups;++g) cgltf_accessor_read_float(s.output,base+g,v+g*item,item);
    };
    float x[64],y[64];
    read(lo,1,x);
    if (lo==hi || s.interpolation==cgltf_interpolation_type_step) {std::copy(x,x+width,out);return;}
    cgltf_accessor_read_float(s.input,lo,&a,1);cgltf_accessor_read_float(s.input,hi,&b,1);
    float d=std::max(1e-6f,b-a),t=std::clamp((time-a)/d,0.f,1.f);
    read(hi,1,y);
    if (cubic) {
        float u[64],v[64];
        read(lo,2,u);read(hi,0,v);
        float t2=t*t,t3=t2*t;
        for (int i=0;i<width;++i) out[i]=(2*t3-3*t2+1)*x[i]+(t3-2*t2+t)*d*u[i]+(3*t2-2*t3)*y[i]+(t3-t2)*d*v[i];
    } else if (turn) {
        auto q=slerp({x[0],x[1],x[2],x[3]},{y[0],y[1],y[2],y[3]},t);
        std::memcpy(out,&q,16);
        return;
    } else for (int i=0;i<width;++i) out[i]=x[i]+(y[i]-x[i])*t;
    if (turn) {float l=1/std::max(1e-9f,std::sqrt(out[0]*out[0]+out[1]*out[1]+out[2]*out[2]+out[3]*out[3]));for (int i=0;i<4;++i) out[i]*=l;}
}

static bool read_gltf(Model& m,std::vector<Geometry>& geometry) {
    cgltf_options options{};
    cgltf_data* raw=nullptr;
    auto status=cgltf_parse_file(&options,m.path.c_str(),&raw);
    if (status!=cgltf_result_success) {m.error=status==cgltf_result_file_not_found?"file not found":"not a readable glTF file";return false;}
    std::unique_ptr<cgltf_data,decltype(&cgltf_free)> data(raw,cgltf_free);
    if (cgltf_load_buffers(&options,raw,m.path.c_str())!=cgltf_result_success) {m.error="its buffers are missing";return false;}
    if (cgltf_validate(raw)!=cgltf_result_success) {m.error="the file is damaged";return false;}
    for (size_t i=0;i<raw->extensions_required_count;++i) {
        std::string e=raw->extensions_required[i];
        if (e=="KHR_draco_mesh_compression" || e=="EXT_meshopt_compression") {m.error="it uses "+e+". Export it without geometry compression";return false;}
    }
    // images
    fs::path file=m.path;
    std::vector<Pixels> images(raw->images_count);
    for (size_t i=0;i<raw->images_count;++i) {
        auto& im=raw->images[i];
        auto& out=images[i];
        std::string type=im.mime_type?im.mime_type:"";
        out.name=m.path+"#"+std::to_string(i)+(type=="image/jpeg"?".jpg":type=="image/ktx2"?".ktx2":".png");
        if (im.buffer_view) {
            auto* p=(const uint8_t*)cgltf_buffer_view_data(im.buffer_view);
            out.file.assign(p,p+im.buffer_view->size);
        } else if (im.uri && !std::strncmp(im.uri,"data:",5)) {
            if (auto* comma=std::strchr(im.uri,',')) {
                size_t length=std::strlen(comma+1),size=length/4*3;
                while (length && comma[length]=='=') {--length;--size;}
                void* bytes=nullptr;
                if (cgltf_load_buffer_base64(&options,size,comma+1,&bytes)==cgltf_result_success) {
                    out.file.assign((uint8_t*)bytes,(uint8_t*)bytes+size);
                    std::free(bytes);
                }
            }
        } else if (im.uri) {
            std::string uri=im.uri;
            uri.resize(cgltf_decode_uri(uri.data()));
            auto found=find_image(file,uri);
            out.file=read_file(found);
            out.name=found.string();
            if (out.file.empty()) log_line("Missing texture "+uri+" for "+m.path,wi::backlog::LogLevel::Warning);
        }
    }
    struct Want {uint32_t* slot; const Pixels* source; bool srgb,normal;};
    std::vector<Want> wants;
    auto want=[&](const cgltf_texture_view& v,uint32_t& slot,bool srgb,bool normal,bool transform,AraMaterial& mat) {
        if (!v.texture) return;
        auto* im=v.texture->has_basisu && v.texture->basisu_image?v.texture->basisu_image:v.texture->image;
        if (!im) return;
        wants.push_back({&slot,&images[size_t(im-raw->images)],srgb,normal});
        if (transform && v.has_transform) mat.uv={v.transform.scale[0],v.transform.scale[1],v.transform.offset[0],v.transform.offset[1]};
    };
    m.looks.resize(raw->materials_count+1);
    m.looks.back()={"Default",plain(),0};
    m.looks.back().value.roughness=.8f;
    for (size_t i=0;i<raw->materials_count;++i) {
        auto& s=raw->materials[i];
        auto& look=m.looks[i];
        look={text(s.name,"Material "+std::to_string(i)),plain(),0};
        auto& v=look.value;
        if (s.has_pbr_metallic_roughness) {
            auto& p=s.pbr_metallic_roughness;
            v.color={p.base_color_factor[0],p.base_color_factor[1],p.base_color_factor[2],p.base_color_factor[3]};
            v.roughness=p.roughness_factor;v.metalness=p.metallic_factor;
            want(p.base_color_texture,v.maps[0],true,false,true,v);
            want(p.metallic_roughness_texture,v.maps[2],false,false,false,v);
        } else if (s.has_pbr_specular_glossiness) {
            auto& p=s.pbr_specular_glossiness;
            v.color={p.diffuse_factor[0],p.diffuse_factor[1],p.diffuse_factor[2],p.diffuse_factor[3]};
            v.roughness=1-p.glossiness_factor;
            want(p.diffuse_texture,v.maps[0],true,false,true,v);
        }
        want(s.normal_texture,v.maps[1],false,true,false,v);
        if (s.normal_texture.texture) v.normal=s.normal_texture.scale;
        if (s.occlusion_texture.texture) {
            if (s.has_pbr_metallic_roughness && s.occlusion_texture.texture==s.pbr_metallic_roughness.metallic_roughness_texture.texture) v.flags|=64;
            else want(s.occlusion_texture,v.maps[5],false,false,false,v);
        }
        want(s.emissive_texture,v.maps[3],true,false,false,v);
        v.emissive={s.emissive_factor[0],s.emissive_factor[1],s.emissive_factor[2],s.has_emissive_strength?s.emissive_strength.emissive_strength:1};
        if (s.double_sided) v.flags|=1;
        if (s.alpha_mode==cgltf_alpha_mode_mask) v.cutoff=s.alpha_cutoff;
        if (s.alpha_mode==cgltf_alpha_mode_blend) v.blend=1;
        if (s.unlit) v.type=6;
        if (s.has_transmission && s.transmission.transmission_factor>0) {v.transmission=s.transmission.transmission_factor;v.blend=1;}
        if (s.has_ior) {float f=(s.ior.ior-1)/(s.ior.ior+1);v.reflectance=f*f;}
        if (s.has_clearcoat && s.clearcoat.clearcoat_factor>0) {v.type=8;v.clearcoat=s.clearcoat.clearcoat_factor;v.clearcoat_roughness=s.clearcoat.clearcoat_roughness_factor;}
        if (s.has_sheen) {v.type=v.type==8?9:7;v.sheen={s.sheen.sheen_color_factor[0],s.sheen.sheen_color_factor[1],s.sheen.sheen_color_factor[2],s.sheen.sheen_roughness_factor};}
        if (s.has_anisotropy) {v.type=3;v.anisotropy=s.anisotropy.anisotropy_strength;v.anisotropy_angle=s.anisotropy.anisotropy_rotation;}
    }
    wi::jobsystem::context work;
    wi::jobsystem::Dispatch(work,uint32_t(wants.size()),1,[&](wi::jobsystem::JobArgs job) {
        auto& w=wants[job.jobIndex];
        *w.slot=load_texture(m,*w.source,w.srgb,w.normal);
    });
    // meshes
    geometry.resize(raw->meshes_count);
    for (size_t k=0;k<raw->meshes_count;++k) {
        auto& in=raw->meshes[k];
        auto& g=geometry[k];
        g.name=text(in.name,"Mesh "+std::to_string(k));
        for (size_t p=0;p<in.primitives_count;++p) {
            auto& prim=in.primitives[p];
            if (prim.type!=cgltf_primitive_type_triangles) continue;
            const cgltf_accessor *position=nullptr,*normal=nullptr,*tangent=nullptr,*uv=nullptr,*uv2=nullptr,*color=nullptr,*joints=nullptr,*weights=nullptr;
            for (size_t a=0;a<prim.attributes_count;++a) {
                auto& at=prim.attributes[a];
                switch (at.type) {
                case cgltf_attribute_type_position: position=at.data;break;
                case cgltf_attribute_type_normal: normal=at.data;break;
                case cgltf_attribute_type_tangent: tangent=at.data;break;
                case cgltf_attribute_type_texcoord: if (at.index==0) uv=at.data;else if (at.index==1) uv2=at.data;break;
                case cgltf_attribute_type_color: if (at.index==0) color=at.data;break;
                case cgltf_attribute_type_joints: if (at.index==0) joints=at.data;break;
                case cgltf_attribute_type_weights: if (at.index==0) weights=at.data;break;
                default: break;
                }
            }
            if (!position) continue;
            size_t base=g.position.size(),n=position->count,first=g.index.size();
            auto fill=[&](auto& list,const cgltf_accessor* a,auto fallback,size_t width) {
                if (!a && list.empty()) return;
                list.resize(base,fallback);
                list.resize(base+n,fallback);
                if (a) for (size_t i=0;i<n;++i) cgltf_accessor_read_float(a,i,(float*)&list[base+i],width);
            };
            fill(g.position,position,XMFLOAT3(0,0,0),3);
            fill(g.normal,normal,XMFLOAT3(0,1,0),3);
            fill(g.tangent,tangent,XMFLOAT4(1,0,0,1),4);
            fill(g.uv,uv,XMFLOAT2(0,0),2);
            fill(g.uv2,uv2,XMFLOAT2(0,0),2);
            fill(g.weights,weights,XMFLOAT4(1,0,0,0),4);
            if (color || !g.color.empty()) {
                g.color.resize(base,~0u);g.color.resize(base+n,~0u);
                if (color) for (size_t i=0;i<n;++i) {float c[4]={1,1,1,1};cgltf_accessor_read_float(color,i,c,4);g.color[base+i]=wi::math::CompressColor(XMFLOAT4(c));}
            }
            if (joints || !g.joints.empty()) {
                g.joints.resize(base,XMUINT4(0,0,0,0));g.joints.resize(base+n,XMUINT4(0,0,0,0));
                if (joints) for (size_t i=0;i<n;++i) cgltf_accessor_read_uint(joints,i,&g.joints[base+i].x,4);
            }
            if (prim.indices) for (size_t i=0;i<prim.indices->count;++i) g.index.push_back(uint32_t(base+cgltf_accessor_read_index(prim.indices,i)));
            else for (size_t i=0;i<n;++i) g.index.push_back(uint32_t(base+i));
            g.index.resize(first+(g.index.size()-first)/3*3);
            g.parts.push_back({int(first),int(g.index.size()-first),prim.material?uint64_t(prim.material-raw->materials):raw->materials_count});
            for (size_t t=0;t<prim.targets_count;++t) {
                if (g.morphs.size()<=t) g.morphs.push_back({in.target_names && t<in.target_names_count?in.target_names[t]:"morph"+std::to_string(t),{},{}});
                auto& morph=g.morphs[t];
                for (size_t a=0;a<prim.targets[t].attributes_count;++a) {
                    auto& at=prim.targets[t].attributes[a];
                    auto* list=at.type==cgltf_attribute_type_position?&morph.position:at.type==cgltf_attribute_type_normal?&morph.normal:nullptr;
                    if (list) fill(*list,at.data,XMFLOAT3(0,0,0),3);
                }
            }
        }
        for (auto& t:g.morphs) {t.position.resize(g.position.size());if (!t.normal.empty()) t.normal.resize(g.position.size());}
        comb(g,m.looks);
    }
    // nodes, skins and clips
    m.nodes.resize(raw->nodes_count);
    for (size_t i=0;i<raw->nodes_count;++i) {
        auto& in=raw->nodes[i];
        auto& n=m.nodes[i];
        n.name=text(in.name,"Node "+std::to_string(i));
        n.parent=in.parent?int(in.parent-raw->nodes):-1;
        n.mesh=in.mesh?int(in.mesh-raw->meshes):-1;
        n.skin=in.skin && in.mesh?int(in.skin-raw->skins):-1;
        XMFLOAT4X4 local;
        cgltf_node_transform_local(&in,&local.m[0][0]);
        if (in.has_matrix) n.rest=split(local);
        else {
            if (in.has_translation) n.rest.t={in.translation[0],in.translation[1],in.translation[2]};
            if (in.has_rotation) n.rest.r={in.rotation[0],in.rotation[1],in.rotation[2],in.rotation[3]};
            if (in.has_scale) n.rest.s={in.scale[0],in.scale[1],in.scale[2]};
        }
    }
    for (size_t i=0;i<raw->skins_count;++i) {
        auto& in=raw->skins[i];
        auto& s=m.skins.emplace_back();
        for (size_t j=0;j<in.joints_count;++j) {
            s.joints.push_back(int(in.joints[j]-raw->nodes));
            auto& inverse=s.inverse.emplace_back(wi::math::IDENTITY_MATRIX);
            if (in.inverse_bind_matrices) cgltf_accessor_read_float(in.inverse_bind_matrices,j,&inverse.m[0][0],16);
        }
    }
    for (size_t i=0;i<raw->animations_count && (!(m.flags&8) || m.flags&16);++i) {
        auto& in=raw->animations[i];
        Clip c;
        c.name=text(in.name,"Clip "+std::to_string(i));
        for (size_t s=0;s<in.samplers_count;++s) {
            float end=0;
            if (in.samplers[s].input->count) cgltf_accessor_read_float(in.samplers[s].input,in.samplers[s].input->count-1,&end,1);
            c.seconds=std::max(c.seconds,end);
        }
        c.rate=c.seconds>20?30.f:60.f;
        c.frames=std::max(1,int(std::ceil(c.seconds*c.rate))+1);
        c.nodes.resize(raw->nodes_count);
        for (size_t k=0;k<in.channels_count;++k) {
            auto& ch=in.channels[k];
            if (!ch.target_node || !ch.sampler || !ch.sampler->input->count) continue;
            auto& out=c.nodes[size_t(ch.target_node-raw->nodes)];
            for (int f=0;f<c.frames;++f) {
                float time=std::min(c.seconds,f/c.rate),v[64]={};
                if (ch.target_path==cgltf_animation_path_type_translation) {sample_gltf(*ch.sampler,time,v,3,false);out.t.push_back({v[0],v[1],v[2]});}
                else if (ch.target_path==cgltf_animation_path_type_rotation) {sample_gltf(*ch.sampler,time,v,4,true);out.r.push_back({v[0],v[1],v[2],v[3]});}
                else if (ch.target_path==cgltf_animation_path_type_scale) {sample_gltf(*ch.sampler,time,v,3,false);out.s.push_back({v[0],v[1],v[2]});}
                else if (ch.target_path==cgltf_animation_path_type_weights && ch.target_node->mesh) {
                    int targets=std::min<int>(64,int(ch.sampler->output->count/ch.sampler->input->count/(ch.sampler->interpolation==cgltf_interpolation_type_cubic_spline?3:1)));
                    sample_gltf(*ch.sampler,time,v,targets,false);
                    out.morph.insert(out.morph.end(),v,v+targets);
                }
            }
        }
        m.clips.push_back(std::move(c));
    }
    wi::jobsystem::Wait(work);
    return true;
}

// ---- FBX and OBJ
static XMFLOAT3 f3(ufbx_vec3 v) {return {float(v.x),float(v.y),float(v.z)};}
static Pose pose_of(const ufbx_transform& t) {
    return {f3(t.translation),{float(t.rotation.x),float(t.rotation.y),float(t.rotation.z),float(t.rotation.w)},f3(t.scale)};
}
static bool read_fbx(Model& m,std::vector<Geometry>& geometry) {
    ufbx_load_opts o{};
    o.target_axes=ufbx_axes_right_handed_y_up;
    o.target_unit_meters=1;
    o.space_conversion=UFBX_SPACE_CONVERSION_MODIFY_GEOMETRY;
    o.geometry_transform_handling=UFBX_GEOMETRY_TRANSFORM_HANDLING_MODIFY_GEOMETRY;
    o.inherit_mode_handling=UFBX_INHERIT_MODE_HANDLING_COMPENSATE;
    o.pivot_handling=UFBX_PIVOT_HANDLING_ADJUST_TO_PIVOT;
    o.generate_missing_normals=true;
    o.load_external_files=true;
    o.ignore_missing_external_files=true;
    ufbx_error error;
    std::unique_ptr<ufbx_scene,decltype(&ufbx_free_scene)> scene_data(ufbx_load_file(m.path.c_str(),&o,&error),ufbx_free_scene);
    auto* raw=scene_data.get();
    if (!raw) {m.error=std::string(error.description.data,error.description.length);return false;}
    fs::path file=m.path;
    std::map<const ufbx_texture*,Pixels> images;
    auto image=[&](const ufbx_material_map& map)->const Pixels* {
        auto* t=map.texture;
        if (!t || !map.texture_enabled) return nullptr;
        if (t->type!=UFBX_TEXTURE_FILE && t->file_textures.count) t=t->file_textures.data[0];
        auto [it,fresh]=images.try_emplace(t);
        auto& p=it->second;
        if (fresh) {
            std::string name(t->relative_filename.data,t->relative_filename.length);
            if (name.empty()) name.assign(t->filename.data,t->filename.length);
            if (t->content.size) {
                p.file.assign((const uint8_t*)t->content.data,(const uint8_t*)t->content.data+t->content.size);
                auto extension=fs::path(name).extension().string();
                p.name=m.path+"#"+std::to_string(t->typed_id)+(extension.empty()?".png":extension);
            } else {
                auto found=find_image(file,name);
                p.file=read_file(found);
                p.name=found.string();
                if (p.file.empty()) log_line("Missing texture "+name+" for "+m.path,wi::backlog::LogLevel::Warning);
            }
        }
        return p.file.empty()?nullptr:&p;
    };
    m.looks.resize(raw->materials.count+1);
    m.looks.back()={"Default",plain(),0};
    m.looks.back().value.roughness=.8f;
    for (size_t i=0;i<raw->materials.count;++i) {
        auto& s=*raw->materials.data[i];
        auto& look=m.looks[i];
        look={text(s.name.data,"Material "+std::to_string(i)),plain(),0};
        auto& v=look.value;
        auto& p=s.pbr;
        if (auto* t=image(p.base_color)) v.maps[0]=load_texture(m,*t,true,false);
        else if (p.base_color.has_value) v.color={float(p.base_color.value_vec4.x),float(p.base_color.value_vec4.y),float(p.base_color.value_vec4.z),1};
        if (p.base_factor.has_value) for (float* c:{&v.color.x,&v.color.y,&v.color.z}) *c*=float(p.base_factor.value_real);
        if (auto* t=image(p.normal_map)) v.maps[1]=load_texture(m,*t,false,true);
        auto *rough=image(p.roughness),*metal=image(p.metalness),*occlusion=image(p.ambient_occlusion);
        v.roughness=rough?1:p.roughness.has_value?float(p.roughness.value_real):.6f;
        v.metalness=metal?1:p.metalness.has_value?float(p.metalness.value_real):0;
        if (rough || metal || occlusion) {
            v.maps[2]=m.flags&8?0:pack_surface(occlusion,rough,metal);
            if (occlusion) v.flags|=64;
            if (!metal && v.metalness<=0) v.metalness=0;
        }
        if (auto* t=image(p.emission_color)) {v.maps[3]=load_texture(m,*t,true,false);v.emissive={1,1,1,1};}
        else if (p.emission_color.has_value) v.emissive={float(p.emission_color.value_vec3.x),float(p.emission_color.value_vec3.y),float(p.emission_color.value_vec3.z),1};
        if (p.emission_factor.has_value) v.emissive.w=float(p.emission_factor.value_real);
        if (p.opacity.has_value && p.opacity.value_real<.999) {v.color.w=float(p.opacity.value_real);v.blend=1;}
        if (image(p.opacity)) v.cutoff=.5f;
        if (s.features.double_sided.enabled) v.flags|=1;
        if (p.coat_factor.has_value && p.coat_factor.value_real>0) {v.type=8;v.clearcoat=float(p.coat_factor.value_real);v.clearcoat_roughness=float(p.coat_roughness.value_real);}
    }
    geometry.resize(raw->meshes.count);
    m.skins.resize(raw->meshes.count);
    std::vector<bool> has_skin(raw->meshes.count);
    for (size_t k=0;k<raw->meshes.count;++k) {
        auto& in=*raw->meshes.data[k];
        auto& g=geometry[k];
        g.name=text(in.name.data,"Mesh "+std::to_string(k));
        auto* skin=in.skin_deformers.count?in.skin_deformers.data[0]:nullptr;
        has_skin[k]=skin!=nullptr;
        if (skin) for (size_t c=0;c<skin->clusters.count;++c) {
            auto& cluster=*skin->clusters.data[c];
            m.skins[k].joints.push_back(cluster.bone_node?int(cluster.bone_node->typed_id):0);
            auto& b=cluster.geometry_to_bone;
            m.skins[k].inverse.push_back(XMFLOAT4X4(float(b.m00),float(b.m10),float(b.m20),0,float(b.m01),float(b.m11),float(b.m21),0,
                float(b.m02),float(b.m12),float(b.m22),0,float(b.m03),float(b.m13),float(b.m23),1));
        }
        std::vector<ufbx_blend_channel*> channels;
        for (size_t d=0;d<in.blend_deformers.count;++d) for (auto* c:in.blend_deformers.data[d]->channels) if (c->target_shape) channels.push_back(c);
        std::vector<uint32_t> source; // corner -> logical vertex
        std::vector<uint32_t> face(in.max_face_triangles*3);
        for (size_t p=0;p<in.material_parts.count;++p) {
            auto& part=in.material_parts.data[p];
            if (!part.num_triangles) continue;
            size_t first=g.position.size();
            for (uint32_t f:part.face_indices) {
                uint32_t n=ufbx_triangulate_face(face.data(),face.size(),&in,in.faces.data[f]);
                for (uint32_t i=0;i<n*3;++i) {
                    uint32_t at=face[i];
                    g.position.push_back(f3(ufbx_get_vertex_vec3(&in.vertex_position,at)));
                    g.normal.push_back(in.vertex_normal.exists?f3(ufbx_get_vertex_vec3(&in.vertex_normal,at)):XMFLOAT3(0,1,0));
                    auto uv=in.vertex_uv.exists?ufbx_get_vertex_vec2(&in.vertex_uv,at):ufbx_vec2{};
                    g.uv.push_back({float(uv.x),1-float(uv.y)});
                    if (in.vertex_color.exists) {auto c=ufbx_get_vertex_vec4(&in.vertex_color,at);g.color.push_back(wi::math::CompressColor(XMFLOAT4(float(c.x),float(c.y),float(c.z),float(c.w))));}
                    source.push_back(in.vertex_indices.data[at]);
                }
            }
            uint64_t look=p<in.materials.count && in.materials.data[p]?in.materials.data[p]->typed_id:raw->materials.count;
            g.parts.push_back({int(first),int(g.position.size()-first),look});
        }
        size_t corners=g.position.size();
        if (!corners) continue;
        g.index.resize(corners);
        std::vector<ufbx_vertex_stream> streams{{g.position.data(),corners,12},{g.normal.data(),corners,12},{g.uv.data(),corners,8},{source.data(),corners,4}};
        if (!g.color.empty()) streams.push_back({g.color.data(),corners,4});
        size_t n=ufbx_generate_indices(streams.data(),streams.size(),g.index.data(),corners,nullptr,&error);
        g.position.resize(n);g.normal.resize(n);g.uv.resize(n);source.resize(n);
        if (!g.color.empty()) g.color.resize(n);
        if (skin) for (size_t i=0;i<n;++i) {
            auto& v=skin->vertices.data[source[i]];
            uint32_t bone[4]={};
            float weight[4]={},sum=0;
            for (uint32_t w=0;w<std::min(4u,v.num_weights);++w) {
                auto& e=skin->weights.data[v.weight_begin+w];
                bone[w]=e.cluster_index;weight[w]=float(e.weight);sum+=weight[w];
            }
            if (sum<=0) {weight[0]=1;sum=1;}
            g.joints.push_back(XMUINT4(bone));
            g.weights.push_back({weight[0]/sum,weight[1]/sum,weight[2]/sum,weight[3]/sum});
        }
        for (auto* c:channels) {
            auto& shape=*c->target_shape;
            std::vector<XMFLOAT3> dp(in.num_vertices),dn(in.num_vertices);
            for (size_t i=0;i<shape.num_offsets;++i) {
                auto v=shape.offset_vertices.data[i];
                if (v>=in.num_vertices) continue;
                dp[v]=f3(shape.position_offsets.data[i]);
                if (shape.normal_offsets.count) dn[v]=f3(shape.normal_offsets.data[i]);
            }
            Morph morph{std::string(c->name.data,c->name.length),{},{}};
            for (auto v:source) {morph.position.push_back(dp[v]);morph.normal.push_back(dn[v]);}
            g.morphs.push_back(std::move(morph));
        }
    }
    m.nodes.resize(raw->nodes.count);
    for (size_t i=0;i<raw->nodes.count;++i) {
        auto& in=*raw->nodes.data[i];
        auto& n=m.nodes[i];
        n.name=in.is_root?"Root":text(in.name.data,"Node "+std::to_string(i));
        n.parent=in.parent?int(in.parent->typed_id):-1;
        n.mesh=in.mesh?int(in.mesh->typed_id):-1;
        n.skin=n.mesh>=0 && has_skin[size_t(n.mesh)]?n.mesh:-1;
        n.rest=pose_of(in.local_transform);
    }
    if (!(m.flags&8) || m.flags&16) for (auto* stack:raw->anim_stacks) {
        Clip c;
        c.name=text(stack->name.data,"Clip");
        c.seconds=float(stack->time_end-stack->time_begin);
        if (c.seconds<=0) continue;
        c.rate=c.seconds>20?30.f:60.f;
        c.frames=std::max(1,int(std::ceil(c.seconds*c.rate))+1);
        c.nodes.resize(raw->nodes.count);
        for (size_t i=0;i<raw->nodes.count;++i) {
            Channel ch;
            auto rest=m.nodes[i].rest;
            bool move=false,turn=false,size=false;
            for (int f=0;f<c.frames;++f) {
                auto p=pose_of(ufbx_evaluate_transform(stack->anim,raw->nodes.data[i],stack->time_begin+std::min(double(c.seconds),double(f)/c.rate)));
                auto differ=[](const float* a,const float* b,int n,float e) {for (int k=0;k<n;++k) if (std::abs(a[k]-b[k])>e) return true;return false;};
                move|=differ(&p.t.x,&rest.t.x,3,1e-5f);turn|=differ(&p.r.x,&rest.r.x,4,1e-5f);size|=differ(&p.s.x,&rest.s.x,3,1e-4f);
                ch.t.push_back(p.t);ch.r.push_back(p.r);ch.s.push_back(p.s);
            }
            if (!move) ch.t.clear();
            if (!turn) ch.r.clear();
            if (!size) ch.s.clear();
            c.nodes[i]=std::move(ch);
        }
        m.clips.push_back(std::move(c));
    }
    return true;
}

static bool read_model(Model& m) {
    std::error_code none;
    if (!fs::exists(m.path,none)) {m.error="file not found";return false;}
    auto extension=wi::helper::toUpper(wi::helper::GetExtensionFromFileName(m.path));
    std::vector<Geometry> geometry;
    bool ok;
    if (extension=="GLB" || extension=="GLTF" || extension=="VRM") ok=read_gltf(m,geometry);
    else if (extension=="FBX" || extension=="OBJ") ok=read_fbx(m,geometry);
    else {m.error="only GLB, glTF, FBX and OBJ models are supported";return false;}
    if (ok) build(m,geometry);
    return ok;
}

// ---- instances
struct Reach {int node; vec3 target,pole; float weight,limit; vec4 turn{}; bool exact=false;};
struct Instance {
    int model;
    std::vector<Pose> pose;
    std::vector<XMFLOAT4X4> space;             // node to root
    std::vector<Entity> parts;                 // 0 where a node needs no entity
    std::vector<Entity> objects;
    std::vector<Entity> sources;               // the model's mesh for each of them
    std::vector<Entity> rigs;                  // entities that carry skinned meshes and follow the root
    std::vector<Entity> own_meshes;
    std::vector<std::pair<Entity,int>> morphed; // mesh entity and source mesh index
    std::map<std::string,float> morphs;
    std::vector<Reach> ik,look;
    std::vector<AraHeld> held;                 // sorted by node
    std::vector<int> hidden;
    float hold=0;
    XMFLOAT4X4 placed{};
    bool dirty=true,faces=false;                // faces: it was placed anew in this frame
};
static std::unordered_map<Entity,std::unique_ptr<Instance>> instances;

// Meshes that follow a skeleton: how many vertices each level of detail needs, and the level it is about to show.
struct Figure {std::vector<uint32_t> need; uint32_t ready=0;};
static std::unordered_map<Entity,Figure> figures;
uint32_t figure_level(Entity id,const MeshComponent& mesh,const wi::primitive::AABB& box,const wi::scene::CameraComponent& camera,float bias) {
    auto half=box.getHalfWidth(),middle=box.getCenter();
    float size=std::max({half.x,half.y,half.z}),distance=wi::math::Distance(middle,camera.Eye);
    // From its distance alone, so it neither changes nor costs more when the camera turns.
    float share=size/std::max(size,(distance-size)*std::tan(camera.fov*.5f)),last=float(mesh.GetLODCount()-1),level=std::log2(1/share)+bias;
    auto it=figures.find(id);
    if (it!=figures.end()) it->second.ready=uint32_t(std::clamp(level-.15f,0.f,last)); // the finer level moves along a little before it shows
    return uint32_t(std::clamp(level,0.f,last));
}
uint32_t figure_vertices(Entity id,uint32_t all,bool rays) {
    auto it=figures.find(id);
    if (it==figures.end() || it->second.need.empty()) return all;
    auto& f=it->second;
    return f.need[std::min({f.ready,rays?2u:~0u,uint32_t(f.need.size()-1)})]; // rays always meet level 2 or a lighter one
}

static void walk(const Model& m,Instance& i,size_t from=0) {
    for (size_t n=from;n<m.nodes.size();++n) {
        auto w=matrix(i.pose[n]);
        if (int p=m.nodes[n].parent;p>=0) w=w*XMLoadFloat4x4(&i.space[size_t(p)]);
        XMStoreFloat4x4(&i.space[n],w);
    }
}
static XMVECTOR turn_of(const XMFLOAT4X4& m) {
    XMVECTOR s,r,t;
    return XMMatrixDecompose(&s,&r,&t,XMLoadFloat4x4(&m))?r:XMQuaternionIdentity();
}
static XMVECTOR place_of(const XMFLOAT4X4& m) {return XMVectorSet(m._41,m._42,m._43,1);}
// Rotate a node by a model space quaternion while its parent stays put.
static void spin(const Model& m,Instance& i,int node,XMVECTOR by) {
    int p=m.nodes[size_t(node)].parent;
    auto parent=p>=0?turn_of(i.space[size_t(p)]):XMQuaternionIdentity();
    auto world=XMQuaternionMultiply(turn_of(i.space[size_t(node)]),by);
    XMStoreFloat4(&i.pose[size_t(node)].r,XMQuaternionNormalize(XMQuaternionMultiply(world,XMQuaternionConjugate(parent))));
    walk(m,i,size_t(node));
}
static XMVECTOR arc(XMVECTOR a,XMVECTOR b) {
    a=XMVector3Normalize(a);b=XMVector3Normalize(b);
    float d=XMVectorGetX(XMVector3Dot(a,b));
    if (d>.99999f) return XMQuaternionIdentity();
    auto axis=XMVector3Cross(a,b);
    if (d<-.99999f || XMVectorGetX(XMVector3LengthSq(axis))<1e-12f) return XMQuaternionRotationAxis(XMVectorSet(0,1,0,0),XM_PI);
    return XMQuaternionRotationAxis(axis,std::acos(std::clamp(d,-1.f,1.f)));
}
static void reach(const Model& m,Instance& i,const Reach& k,FXMMATRIX inverse) {
    int c=k.node,b=m.nodes[size_t(c)].parent,a=b>=0?m.nodes[size_t(b)].parent:-1;
    if (a<0 || k.weight<=0) return;
    auto keep=turn_of(i.space[size_t(c)]);
    XMFLOAT4 further{k.turn.x,k.turn.y,k.turn.z,k.turn.w};
    if (further.x || further.y || further.z || further.w) {
        XMFLOAT4X4 back;
        XMStoreFloat4x4(&back,inverse);
        auto to=k.exact?XMQuaternionMultiply(XMLoadFloat4(&further),turn_of(back)):XMQuaternionMultiply(keep,XMLoadFloat4(&further));
        keep=XMQuaternionSlerp(keep,to,std::min(1.f,k.weight));
    }
    auto pa=place_of(i.space[size_t(a)]),pb=place_of(i.space[size_t(b)]),pc=place_of(i.space[size_t(c)]);
    XMFLOAT3 goal=xm(k.target),pole=xm(k.pole);
    auto target=XMVectorLerp(pc,XMVector3TransformCoord(XMLoadFloat3(&goal),inverse),std::min(1.f,k.weight));
    float ab=XMVectorGetX(XMVector3Length(pb-pa)),bc=XMVectorGetX(XMVector3Length(pc-pb));
    // A hand that has to be somewhere takes the shoulder along when the arm is too short.
    if (int s=m.nodes[size_t(a)].parent;k.exact && s>=0) {
        auto from=place_of(i.space[size_t(s)]);
        auto wide=pa-from,to=target-from;
        auto axis=XMVector3Cross(wide,to);
        float full=XMVectorGetX(XMVector3AngleBetweenVectors(wide,to)),angle=0,most=std::min(full,.6f)*std::min(1.f,k.weight);
        if (XMVectorGetX(XMVector3LengthSq(axis))>1e-10f) {
            auto away=[&](float t) {return XMVectorGetX(XMVector3Length(target-from-XMVector3Rotate(wide,XMQuaternionRotationAxis(axis,t))));};
            while (angle<most && away(angle)>(ab+bc)*.96f) angle+=.02f;
            if (angle>0) {
                spin(m,i,s,XMQuaternionRotationAxis(axis,std::min(angle,most)));
                pa=place_of(i.space[size_t(a)]);pb=place_of(i.space[size_t(b)]);pc=place_of(i.space[size_t(c)]);
            }
        }
    }
    float at=std::clamp(XMVectorGetX(XMVector3Length(target-pa)),std::abs(ab-bc)+1e-4f,ab+bc-1e-4f);
    // Bend in the plane of the pole, keep the bone lengths.
    auto forward=XMVector3Normalize(target-pa);
    auto side=k.pole.x || k.pole.y || k.pole.z?XMVector3TransformCoord(XMLoadFloat3(&pole),inverse)-pa:pb-pa;
    side=side-forward*XMVector3Dot(side,forward);
    if (XMVectorGetX(XMVector3LengthSq(side))<1e-8f) side=XMVector3Orthogonal(forward);
    side=XMVector3Normalize(side);
    float cosine=std::clamp((ab*ab+at*at-bc*bc)/(2*ab*at),-1.f,1.f);
    auto elbow=pa+forward*(cosine*ab)+side*(std::sqrt(1-cosine*cosine)*ab);
    spin(m,i,a,arc(pb-pa,elbow-pa));
    pb=place_of(i.space[size_t(b)]);pc=place_of(i.space[size_t(c)]);
    spin(m,i,b,arc(pc-pb,target-pb));
    // The foot or hand keeps the orientation of the animation, turned further if asked.
    spin(m,i,c,XMQuaternionMultiply(XMQuaternionConjugate(turn_of(i.space[size_t(c)])),keep));
}
static void face(const Model& m,Instance& i,const Reach& k,FXMMATRIX inverse) {
    auto n=size_t(k.node);
    XMFLOAT3 goal=xm(k.target);
    auto to=XMVector3TransformCoord(XMLoadFloat3(&goal),inverse)-place_of(i.space[n]);
    // Characters face +Z in their rest pose, so that direction carried by the bone is its gaze.
    auto rest=XMVector3Rotate(XMVectorSet(0,0,1,0),XMQuaternionConjugate(turn_of(m.bind[n])));
    auto gaze=XMVector3Rotate(rest,turn_of(i.space[n]));
    auto by=arc(gaze,to);
    XMVECTOR axis;
    float angle;
    XMQuaternionToAxisAngle(&axis,&angle,by);
    if (angle<1e-4f || XMVectorGetX(XMVector3LengthSq(axis))<1e-8f) return;
    spin(m,i,k.node,XMQuaternionRotationAxis(axis,std::min(angle,k.limit>0?k.limit:1.2f)*std::min(1.f,k.weight)));
}

// Bones that something else carries. The others follow them in the pose they have.
static void hold(const Model& m,Instance& i) {
    size_t k=0;
    for (size_t n=size_t(i.held[0].node);n<m.nodes.size();++n) {
        auto w=matrix(i.pose[n]);
        if (int p=m.nodes[n].parent;p>=0) w=w*XMLoadFloat4x4(&i.space[size_t(p)]);
        if (k<i.held.size() && i.held[k].node==int(n)) {
            auto& h=i.held[k++];
            XMVECTOR s,r,t;
            if (XMMatrixDecompose(&s,&r,&t,w)) {
                r=XMQuaternionSlerp(r,XMVectorSet(h.rotation.x,h.rotation.y,h.rotation.z,h.rotation.w),i.hold);
                t=XMVectorLerp(t,XMVectorSet(h.position.x,h.position.y,h.position.z,1),i.hold);
                w=XMMatrixScalingFromVector(s)*XMMatrixRotationQuaternion(r)*XMMatrixTranslationFromVector(t);
            }
        }
        XMStoreFloat4x4(&i.space[n],w);
    }
}
// Last, so that hands still reach from where a hidden shoulder would be.
static void vanish(const Model& m,Instance& i) {
    std::vector<uint8_t> gone(m.nodes.size());
    for (int n:i.hidden) gone[size_t(n)]=1;
    for (size_t n=0;n<m.nodes.size();++n) {
        int p=m.nodes[n].parent;
        if (p>=0 && gone[size_t(p)] && !gone[n]) {gone[n]=1;i.space[n]=i.space[size_t(p)];}
        else if (gone[n]) {
            auto place=i.space[n];
            XMStoreFloat4x4(&i.space[n],XMMatrixScaling(1e-4f,1e-4f,1e-4f)*XMMatrixTranslation(place._41,place._42,place._43));
        }
    }
}
static void solve(const Model& m,Instance& i,const XMFLOAT4X4& root) {
    walk(m,i);
    if (!i.held.empty()) hold(m,i);
    else if (!i.ik.empty() || !i.look.empty()) {
        auto inverse=XMMatrixInverse(nullptr,XMLoadFloat4x4(&root));
        for (auto& k:i.look) face(m,i,k,inverse);
        for (auto& k:i.ik) reach(m,i,k,inverse);
    }
    if (!i.hidden.empty()) vanish(m,i);
}

void update_instances() {
    static std::vector<std::pair<Entity,Instance*>> list;
    list.clear();
    for (auto& [root,i]:instances) list.emplace_back(root,i.get());
    wi::jobsystem::context work;
    wi::jobsystem::Dispatch(work,uint32_t(list.size()),4,[](wi::jobsystem::JobArgs job) {
        auto [root,i]=list[job.jobIndex];
        auto* t=scene->transforms.GetComponent(root);
        if (!t) return;
        bool moved=std::memcmp(&t->world,&i->placed,sizeof i->placed)!=0;
        i->faces=moved || i->dirty;
        if (!i->faces) return;
        auto& m=*models[size_t(i->model)];
        if (i->dirty || !i->ik.empty() || !i->look.empty()) solve(m,*i,t->world);
        i->placed=t->world;
        i->dirty=false;
        auto world=XMLoadFloat4x4(&t->world);
        for (size_t n=0;n<i->parts.size();++n) if (i->parts[n]) if (auto* part=scene->transforms.GetComponent(i->parts[n])) {
            XMStoreFloat4x4(&part->world,XMLoadFloat4x4(&i->space[n])*world);
            part->SetDirty(false);
        }
        for (auto rig:i->rigs) if (auto* part=scene->transforms.GetComponent(rig)) {part->world=t->world;part->SetDirty(false);}
    });
    wi::jobsystem::Wait(work);
    // Parts that a file mirrors have a negative size
    for (auto& [root,i]:list) if (i->faces) for (auto part:i->objects) if (auto* t=scene->transforms.GetComponent(part)) face(part,t->world);
}

void release_instance(Entity root) {
    auto it=instances.find(root);
    if (it==instances.end()) return;
    auto i=std::move(it->second);
    instances.erase(it);
    for (auto e:i->objects) face(e,wi::math::IDENTITY_MATRIX);
    for (auto* group:{&i->parts,&i->rigs,&i->own_meshes}) for (auto e:*group) if (e) scene->Entity_Remove(e,false,false);
    for (auto e:i->own_meshes) figures.erase(e);
}
void shutdown_models() {
    instances.clear();
    figures.clear();
    std::scoped_lock hold(model_lock);
    models.clear();
}
static Entity bare() {
    auto e=wi::ecs::CreateEntity();
    scene->transforms.Create(e);
    scene->layers.Create(e);
    return e;
}
static Instance* instance_at(Entity e) {
    auto it=instances.find(e);
    return it==instances.end()?nullptr:it->second.get();
}

static std::string bare_name(const std::string& s) {
    auto at=s.find_last_of(':');
    return at==std::string::npos?s:s.substr(at+1);
}
} // namespace ara
using namespace ara;

ARA int ara_model_parse(const char* path,float scale,uint32_t flags) {
    auto m=std::make_unique<Model>();
    m->path=path;m->scale=scale>0?scale:1;m->flags=flags;
    if (!read_model(*m)) {fail("Cannot load "+m->path+": "+m->error);return -1;}
    std::scoped_lock hold(model_lock);
    models.push_back(std::move(m));
    return int(models.size()-1);
}
// A small lit picture of a model, drawn without the graphics card, so it never disturbs the game. Safe on any thread.
ARA int ara_model_picture(const char* path,int side,uint8_t* rgba) {
    Model m;
    m.path=path;m.flags=8;
    if (!read_model(m)) return 0;
    const int S=side*2;
    auto turn=XMMatrixRotationY(-215*XM_PI/180)*XMMatrixRotationX(-22*XM_PI/180);
    auto light=XMVector3Normalize(XMVectorSet(-.45f,.75f,-.5f,0));
    struct Point {XMFLOAT3 at,normal; XMFLOAT2 uv;};
    std::vector<std::vector<Point>> all(m.nodes.size());
    auto low=XMVectorReplicate(FLT_MAX),high=XMVectorReplicate(-FLT_MAX);
    for (size_t n=0;n<m.nodes.size();++n) {
        if (m.nodes[n].mesh<0) continue;
        auto& mesh=m.built[size_t(m.nodes[n].mesh)];
        auto place=XMLoadFloat4x4(&m.bind[n]);
        if (m.nodes[n].skin>=0) {
            auto& skin=m.skins[size_t(m.nodes[n].skin)];
            if (!skin.joints.empty()) place=XMLoadFloat4x4(&skin.inverse[0])*XMLoadFloat4x4(&m.bind[size_t(skin.joints[0])]);
        }
        place=place*turn;
        for (size_t i=0;i<mesh.vertex_positions.size();++i) {
            auto p=XMVector3Transform(XMLoadFloat3(&mesh.vertex_positions[i]),place);
            low=XMVectorMin(low,p);high=XMVectorMax(high,p);
            auto& out=all[n].emplace_back();
            XMStoreFloat3(&out.at,p);
            XMStoreFloat3(&out.normal,XMVector3Normalize(XMVector3TransformNormal(XMLoadFloat3(&mesh.vertex_normals[i]),place)));
            out.uv=mesh.vertex_uvset_0[i];
        }
    }
    XMFLOAT3 a,b;
    XMStoreFloat3(&a,low);XMStoreFloat3(&b,high);
    float scale=S*.94f/std::max(1e-5f,std::max(b.x-a.x,b.y-a.y)),cx=(a.x+b.x)/2,cy=(a.y+b.y)/2;
    std::vector<float> depth(size_t(S)*S,FLT_MAX);
    std::vector<XMFLOAT4> color(size_t(S)*S,XMFLOAT4(0,0,0,0));
    auto linear=[](float c) {return std::pow(c,2.2f);};
    for (size_t n=0;n<m.nodes.size();++n) {
        if (all[n].empty()) continue;
        auto& mesh=m.built[size_t(m.nodes[n].mesh)];
        auto& looks=m.part_looks[size_t(m.nodes[n].mesh)];
        for (size_t s=0;s<mesh.subsets.size();++s) {
            auto& v=m.looks[size_t(looks[s])].value;
            const uint8_t* map=v.maps[0]?m.pictures[v.maps[0]-1].data():nullptr;
            float cutoff=v.cutoff>0?v.cutoff:v.blend?.35f:0;
            for (size_t t=mesh.subsets[s].indexOffset;t+2<mesh.subsets[s].indexOffset+mesh.subsets[s].indexCount;t+=3) {
                const Point* c[3]={&all[n][mesh.indices[t]],&all[n][mesh.indices[t+1]],&all[n][mesh.indices[t+2]]};
                float x[3],y[3];
                for (int i=0;i<3;++i) {x[i]=S*.5f+(c[i]->at.x-cx)*scale;y[i]=S*.5f-(c[i]->at.y-cy)*scale;}
                float area=(x[1]-x[0])*(y[2]-y[0])-(x[2]-x[0])*(y[1]-y[0]);
                if (std::abs(area)<1e-6f) continue;
                int x0=std::max(0,int(std::min({x[0],x[1],x[2]}))),x1=std::min(S-1,int(std::max({x[0],x[1],x[2]}))+1);
                int y0=std::max(0,int(std::min({y[0],y[1],y[2]}))),y1=std::min(S-1,int(std::max({y[0],y[1],y[2]}))+1);
                for (int py=y0;py<=y1;++py) for (int px=x0;px<=x1;++px) {
                    float fx=px+.5f,fy=py+.5f;
                    float i=((x[1]-fx)*(y[2]-fy)-(x[2]-fx)*(y[1]-fy))/area,j=((x[2]-fx)*(y[0]-fy)-(x[0]-fx)*(y[2]-fy))/area,k=1-i-j;
                    if (i<0 || j<0 || k<0) continue;
                    float z=c[0]->at.z*i+c[1]->at.z*j+c[2]->at.z*k;
                    auto& nearest=depth[size_t(py)*S+px];
                    if (z>=nearest) continue;
                    float r=v.color.x,g=v.color.y,bl=v.color.z,al=1;
                    if (map) {
                        float u=(c[0]->uv.x*i+c[1]->uv.x*j+c[2]->uv.x*k)*v.uv.x+v.uv.z,w=(c[0]->uv.y*i+c[1]->uv.y*j+c[2]->uv.y*k)*v.uv.y+v.uv.w;
                        auto* q=map+(size_t((w-std::floor(w))*sketch_side)%sketch_side*sketch_side+size_t((u-std::floor(u))*sketch_side)%sketch_side)*4;
                        r*=linear(q[0]/255.f);g*=linear(q[1]/255.f);bl*=linear(q[2]/255.f);al=q[3]/255.f;
                    }
                    if (al<cutoff) continue;
                    nearest=z;
                    auto normal=XMVector3Normalize(XMLoadFloat3(&c[0]->normal)*i+XMLoadFloat3(&c[1]->normal)*j+XMLoadFloat3(&c[2]->normal)*k);
                    if (XMVectorGetZ(normal)>0) normal=-normal;
                    float up=XMVectorGetY(normal)*.5f+.5f,rim=1+XMVectorGetZ(normal),lit=std::max(0.f,XMVectorGetX(XMVector3Dot(normal,light)));
                    float shine=std::pow(std::max(0.f,XMVectorGetX(XMVector3Dot(normal,XMVector3Normalize(light+XMVectorSet(0,0,-1,0))))),30.f)*.12f*lit;
                    float base=.25f+.45f*up+1.3f*lit;
                    color[size_t(py)*S+px]={r*base+shine+rim*rim*rim*.1f,g*base+shine+rim*rim*rim*.1f,bl*base+shine+rim*rim*rim*.1f,1};
                }
            }
        }
    }
    for (int y=0;y<side;++y) for (int x=0;x<side;++x) {
        XMFLOAT4 sum{0,0,0,0};
        for (int i=0;i<4;++i) {auto& c=color[size_t(y*2+i/2)*S+x*2+i%2];sum.x+=c.x;sum.y+=c.y;sum.z+=c.z;sum.w+=c.w;}
        auto* out=rgba+(size_t(y)*side+x)*4;
        float w=std::max(1.f,sum.w);
        for (int i=0;i<3;++i) out[i]=uint8_t(std::pow(std::clamp((&sum.x)[i]/w,0.f,1.f),1/2.2f)*255+.5f);
        out[3]=uint8_t(sum.w/4*255);
    }
    return 1;
}
ARA int ara_model_commit(int id) {
    auto* m=model_at(id);
    if (!m) return 0;
    if (m->ready) return 1;
    for (auto& l:m->looks) {l.entity=ara_material_create();ara_material_set(l.entity,&l.value);}
    for (size_t k=0;k<m->built.size();++k) {
        auto& mesh=m->built[k];
        auto& looks=m->part_looks[k];
        for (size_t s=0;s<mesh.subsets.size();++s) mesh.subsets[s].materialID=m->looks[size_t(looks[s%looks.size()])].entity;
        auto e=wi::ecs::CreateEntity();
        scene->meshes.Create(e)=std::move(mesh);
        m->meshes.push_back(e);
    }
    m->built.clear();
    m->ready=true;
    return 1;
}
ARA int ara_model_scaled(int id,float scale) {
    auto* from=model_at(id);
    if (!from || !from->ready || scale<=0) return -1;
    auto m=std::make_unique<Model>();
    m->path=from->path;m->scale=from->scale*scale;m->flags=from->flags;
    m->nodes=from->nodes;m->skins=from->skins;m->clips=from->clips;m->looks=from->looks;m->morph_names=from->morph_names;m->part_looks=from->part_looks;
    m->need=from->need;m->meshes=from->meshes;m->bind=from->bind;m->bounds=from->bounds;m->triangles=from->triangles;m->bones=from->bones;
    auto grow=[scale](auto& v) {v.x*=scale;v.y*=scale;v.z*=scale;};
    for (size_t i=0;i<m->nodes.size();++i) if (m->nodes[i].parent<0) {
        grow(m->nodes[i].rest.t);grow(m->nodes[i].rest.s);
        for (auto& c:m->clips) if (i<c.nodes.size()) {
            for (auto& t:c.nodes[i].t) grow(t);
            for (auto& s:c.nodes[i].s) grow(s);
        }
    }
    for (auto& b:m->bind) XMStoreFloat4x4(&b,XMLoadFloat4x4(&b)*XMMatrixScaling(scale,scale,scale));
    grow(m->bounds.min);grow(m->bounds.max);
    m->ready=true;
    std::scoped_lock hold(model_lock);
    models.push_back(std::move(m));
    return int(models.size()-1);
}
ARA void ara_model_info(int id,AraModelInfo* value) {
    *value={};
    if (auto* m=model_at(id)) *value={int(m->nodes.size()),int(m->meshes.size()),int(m->looks.size()),int(m->clips.size()),m->bones,m->triangles,m->bounds};
}
ARA const char* ara_model_node(int id,int index,AraNode* value) {
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->nodes.size())) return "";
    auto& n=m->nodes[size_t(index)];
    *value={n.parent,n.mesh,n.skin>=0,lv(n.rest.t),{n.rest.r.x,n.rest.r.y,n.rest.r.z,n.rest.r.w},lv(n.rest.s)};
    return n.name.c_str();
}
ARA const char* ara_model_material(int id,int index,uint64_t* material) {
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->looks.size())) return "";
    *material=m->looks[size_t(index)].entity;
    return m->looks[size_t(index)].name.c_str();
}
ARA const char* ara_model_clip(int id,int index,float* seconds) {
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->clips.size())) return "";
    *seconds=m->clips[size_t(index)].seconds;
    return m->clips[size_t(index)].name.c_str();
}
ARA uint64_t ara_model_mesh(int id,int index) {
    auto* m=model_at(id);
    return m && index>=0 && index<int(m->meshes.size())?m->meshes[size_t(index)]:0;
}
ARA int ara_model_append(int id,const char* path) {
    auto* m=model_at(id);
    if (!m) return 0;
    Model other;
    other.path=path;other.scale=m->scale;
    if (!read_model(other)) {fail("Cannot load "+other.path+": "+other.error);return 0;}
    std::map<std::string,int> names;
    for (size_t i=0;i<other.nodes.size();++i) names.try_emplace(bare_name(other.nodes[i].name),int(i));
    int matched=0;
    std::vector<int> from(m->nodes.size(),-1);
    for (size_t i=0;i<m->nodes.size();++i) if (auto it=names.find(bare_name(m->nodes[i].name));it!=names.end()) {from[i]=it->second;++matched;}
    if (!matched) {fail("No bone names in "+other.path+" match "+m->path);return 0;}
    // Where a bone sits in its parent does not depend on the pose. When those directions agree, both files turn their bones
    // the same way, and rotations carry over as they are. Many files store some frame of the animation as their rest pose.
    int alike=0,offsets=0;
    float my_size=0,their_size=0;
    for (size_t i=0;i<m->nodes.size();++i) if (from[i]>=0 && m->nodes[i].parent>=0 && m->nodes[size_t(m->nodes[i].parent)].parent>=0) {
        auto mine=XMLoadFloat3(&m->nodes[i].rest.t),theirs=XMLoadFloat3(&other.nodes[size_t(from[i])].rest.t);
        float a=XMVectorGetX(XMVector3Length(mine)),b=XMVectorGetX(XMVector3Length(theirs));
        if (a<1e-3f || b<1e-3f) continue;
        my_size+=a;their_size+=b;++offsets;
        alike+=XMVectorGetX(XMVector3Dot(mine,theirs))>.96f*a*b;
    }
    const bool same=offsets>3 && alike>offsets*4/5;
    const float size=their_size>0?my_size/their_size:1;
    auto stem=fs::path(path).stem().string();
    for (auto& c:other.clips) {
        Clip out=c;
        if (out.name.empty() || out.name=="Take 001" || out.name=="mixamo.com" || out.name.find('|')!=std::string::npos) out.name=stem;
        out.nodes.assign(m->nodes.size(),{});
        for (size_t i=0;i<m->nodes.size();++i) if (from[i]>=0) {
            auto& source=c.nodes[size_t(from[i])];
            auto &mine=m->nodes[i].rest,&theirs=other.nodes[size_t(from[i])].rest;
            int p=m->nodes[i].parent;
            bool hips=p<0 || m->nodes[size_t(p)].parent<0;
            if (same) {
                out.nodes[i].r=source.r.empty()?std::vector<XMFLOAT4>(size_t(c.frames),theirs.r):source.r;
            } else for (auto r:source.r) {
                // Carry the change from one rest pose onto the other.
                auto delta=XMQuaternionMultiply(XMQuaternionConjugate(XMLoadFloat4(&theirs.r)),XMLoadFloat4(&r));
                XMFLOAT4 q;
                XMStoreFloat4(&q,XMQuaternionNormalize(XMQuaternionMultiply(XMLoadFloat4(&mine.r),delta)));
                out.nodes[i].r.push_back(q);
            }
            // Bone lengths stay those of this model.
            if (hips && !source.t.empty()) {
                float k=!same && std::abs(theirs.t.y)>1e-3f?mine.t.y/theirs.t.y:size;
                for (auto t:source.t) out.nodes[i].t.push_back({t.x*k,t.y*k,t.z*k});
            }
        }
        m->clips.push_back(std::move(out));
    }
    return int(other.clips.size());
}

// Shape, skeleton, materials without images and every clip in one GLB. The model must not be committed yet.
ARA int ara_model_export(int id,const char* path) {
    auto* m=model_at(id);
    if (!m || m->ready) return 0;
    std::vector<uint8_t> data;
    std::string views,accessors,out;
    int count=0;
    auto name=[](std::string v) {for (auto& c:v) if (c=='"' || c=='\\' || uint8_t(c)<32) c='_';return '"'+v+'"';};
    auto add=[](std::string& list,const std::string& item) {if (!list.empty()) list+=',';list+=item;};
    // type: 5120 byte, 5121 ubyte, 5122 short, 5123 ushort, 5125 uint, 5126 float
    auto store=[&](const void* p,size_t n,size_t stride,int type,const char* shape,bool normalized,const std::string& more="") {
        while (data.size()%4) data.push_back(0);
        add(views,"{\"buffer\":0,\"byteOffset\":"+std::to_string(data.size())+",\"byteLength\":"+std::to_string(n*stride)+"}");
        data.insert(data.end(),(const uint8_t*)p,(const uint8_t*)p+n*stride);
        add(accessors,"{\"bufferView\":"+std::to_string(count)+",\"componentType\":"+std::to_string(type)+",\"count\":"+std::to_string(n)+",\"type\":\""+shape+"\""+(normalized?",\"normalized\":true":"")+more+"}");
        return std::to_string(count++);
    };
    auto numbers=[](const float* v,int n) {std::string r="[";char b[32];for (int i=0;i<n;++i) {snprintf(b,32,"%s%.7g",i?",":"",v[i]);r+=b;}return r+"]";};
    std::string meshes,skins,nodes,animations,materials,roots;
    for (size_t i=0;i<m->built.size();++i) {
        auto& in=m->built[i];
        size_t n=in.vertex_positions.size();
        std::vector<XMFLOAT3> p(n),normal(n);
        XMFLOAT3 low{FLT_MAX,FLT_MAX,FLT_MAX},high{-FLT_MAX,-FLT_MAX,-FLT_MAX};
        for (size_t v=0;v<n;++v) {
            auto a=in.vertex_positions[v],b=in.vertex_normals[v];
            p[v]={-a.x,a.y,a.z};normal[v]={-b.x,b.y,b.z};
            for (int k=0;k<3;++k) {(&low.x)[k]=std::min((&low.x)[k],(&p[v].x)[k]);(&high.x)[k]=std::max((&high.x)[k],(&p[v].x)[k]);}
        }
        std::string shape="\"POSITION\":"+store(p.data(),n,12,5126,"VEC3",false,",\"min\":"+numbers(&low.x,3)+",\"max\":"+numbers(&high.x,3));
        shape+=",\"NORMAL\":"+store(normal.data(),n,12,5126,"VEC3",false)+",\"TEXCOORD_0\":"+store(in.vertex_uvset_0.data(),n,8,5126,"VEC2",false);
        if (!in.vertex_boneindices.empty()) {
            std::vector<uint16_t> joint;
            std::vector<uint8_t> weight;
            for (size_t v=0;v<n;++v) {
                auto j=in.vertex_boneindices[v];
                auto w=in.vertex_boneweights[v];
                int left=255;
                for (int k=0;k<4;++k) {joint.push_back(uint16_t((&j.x)[k]));int q=k==3?0:int((&w.x)[k]*255+.5f);weight.push_back(uint8_t(q));left-=q;}
                weight[v*4+3]=0;
                if (left>0 && w.w>0) weight[v*4+3]=uint8_t(left);else weight[v*4]=uint8_t(std::clamp(weight[v*4]+left,0,255));
            }
            shape+=",\"JOINTS_0\":"+store(joint.data(),n,8,5123,"VEC4",false)+",\"WEIGHTS_0\":"+store(weight.data(),n,4,5121,"VEC4",true);
        }
        std::string parts;
        for (size_t k=0;k<in.subsets.size();++k)
            add(parts,"{\"attributes\":{"+shape+"},\"material\":"+std::to_string(m->part_looks[i][k])+",\"indices\":"+store(in.indices.data()+in.subsets[k].indexOffset,in.subsets[k].indexCount,4,5125,"SCALAR",false)+"}");
        add(meshes,"{\"primitives\":["+parts+"]}");
    }
    std::vector<int> skin_at(m->skins.size(),-1);
    int skinned=0;
    for (size_t i=0;i<m->skins.size();++i) {
        auto& in=m->skins[i];
        if (in.joints.empty()) continue;
        std::vector<XMFLOAT4X4> inverse;
        for (auto& x:in.inverse) inverse.push_back(mirror(x));
        std::string joints;
        for (int j:in.joints) add(joints,std::to_string(j));
        add(skins,"{\"joints\":["+joints+"],\"inverseBindMatrices\":"+store(inverse.data(),inverse.size(),64,5126,"MAT4",false)+"}");
        skin_at[i]=skinned++;
    }
    for (size_t i=0;i<m->nodes.size();++i) {
        auto& in=m->nodes[i];
        auto rest=mirror(in.rest);
        std::string kids;
        for (size_t k=0;k<m->nodes.size();++k) if (m->nodes[k].parent==int(i)) add(kids,std::to_string(k));
        if (in.parent<0) add(roots,std::to_string(i));
        std::string node="{\"name\":"+name(in.name)+",\"translation\":"+numbers(&rest.t.x,3)+",\"rotation\":"+numbers(&rest.r.x,4)+",\"scale\":"+numbers(&rest.s.x,3);
        if (!kids.empty()) node+=",\"children\":["+kids+"]";
        if (in.mesh>=0 && !m->built[size_t(in.mesh)].vertex_positions.empty()) {
            node+=",\"mesh\":"+std::to_string(in.mesh);
            if (in.skin>=0 && skin_at[size_t(in.skin)]>=0) node+=",\"skin\":"+std::to_string(skin_at[size_t(in.skin)]);
        }
        add(nodes,node+"}");
    }
    for (auto& l:m->looks) add(materials,"{\"name\":"+name(l.name)+"}");
    for (auto& c:m->clips) {
        const int step=std::max(1,int(c.rate/30+.5f)),keys=(c.frames-1)/step+1;
        std::vector<float> time;
        for (int k=0;k<keys;++k) time.push_back(float(k*step)/c.rate);
        std::string times,channels,samplers;
        int used=0;
        auto channel=[&](size_t node,const char* what,const std::string& values) {
            if (times.empty()) times=store(time.data(),time.size(),4,5126,"SCALAR",false,",\"min\":[0],\"max\":["+std::to_string(time.back())+"]");
            add(samplers,"{\"input\":"+times+",\"output\":"+values+"}");
            add(channels,"{\"sampler\":"+std::to_string(used++)+",\"target\":{\"node\":"+std::to_string(node)+",\"path\":\""+what+"\"}}");
        };
        for (size_t i=0;i<c.nodes.size();++i) {
            auto& in=c.nodes[i];
            if (!in.r.empty()) {
                std::vector<int16_t> q;
                for (int k=0;k<keys;++k) {auto r=in.r[size_t(k*step)];for (float v:{r.x,-r.y,-r.z,r.w}) q.push_back(int16_t(std::lround(std::clamp(v,-1.f,1.f)*32767)));}
                channel(i,"rotation",store(q.data(),size_t(keys),8,5122,"VEC4",true));
            }
            if (!in.t.empty()) {
                std::vector<XMFLOAT3> t;
                for (int k=0;k<keys;++k) {auto v=in.t[size_t(k*step)];t.push_back({-v.x,v.y,v.z});}
                channel(i,"translation",store(t.data(),size_t(keys),12,5126,"VEC3",false));
            }
        }
        if (used) add(animations,"{\"name\":"+name(c.name)+",\"channels\":["+channels+"],\"samplers\":["+samplers+"]}");
    }
    while (data.size()%4) data.push_back(0);
    out="{\"asset\":{\"version\":\"2.0\",\"generator\":\"ara\"},\"scene\":0,\"scenes\":[{\"nodes\":["+roots+"]}],\"nodes\":["+nodes+"],\"materials\":["+materials+"]"
        +(meshes.empty()?"":",\"meshes\":["+meshes+"]")+(skins.empty()?"":",\"skins\":["+skins+"]")+(animations.empty()?"":",\"animations\":["+animations+"]")
        +",\"bufferViews\":["+views+"],\"accessors\":["+accessors+"],\"buffers\":[{\"byteLength\":"+std::to_string(data.size())+"}]}";
    while (out.size()%4) out+=' ';
    std::ofstream file(path,std::ios::binary);
    auto u=[&](size_t v) {uint32_t x=uint32_t(v);file.write((const char*)&x,4);};
    u(0x46546C67);u(2);u(28+out.size()+data.size());
    u(out.size());u(0x4E4F534A);file.write(out.data(),std::streamsize(out.size()));
    u(data.size());u(0x004E4942);file.write((const char*)data.data(),std::streamsize(data.size()));
    return file.good();
}

static Pose sample(const Clip& c,int node,float time,const Pose& rest) {
    auto& ch=c.nodes[size_t(node)];
    float x=std::clamp(time*c.rate,0.f,float(c.frames-1));
    size_t a=size_t(x),b=std::min(a+1,size_t(c.frames-1));
    float t=x-float(a);
    Pose p=rest;
    auto mix=[&](const std::vector<XMFLOAT3>& v,XMFLOAT3& out) {if (!v.empty()) XMStoreFloat3(&out,XMVectorLerp(XMLoadFloat3(&v[a]),XMLoadFloat3(&v[b]),t));};
    mix(ch.t,p.t);mix(ch.s,p.s);
    if (!ch.r.empty()) {
        auto q=XMLoadFloat4(&ch.r[a]),r=XMLoadFloat4(&ch.r[b]);
        if (XMVectorGetX(XMVector4Dot(q,r))<0) r=-r;
        XMStoreFloat4(&p.r,XMQuaternionNormalize(XMVectorLerp(q,r,t)));
    }
    return p;
}

// While a foot stands, it moves under the body as fast as the body should move over the ground.
ARA float ara_model_stride(int id,int index) {
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->clips.size())) return 0;
    auto& c=m->clips[size_t(index)];
    const size_t nodes=m->nodes.size(),frames=size_t(c.frames);
    if (frames<6 || c.seconds>6) return 0;
    std::vector<XMFLOAT3> at(nodes*frames);
    std::vector<XMFLOAT4X4> space(nodes);
    std::vector<uint8_t> bone(nodes);
    for (auto& s:m->skins) for (int j:s.joints) bone[size_t(j)]=1;
    float low=FLT_MAX,high=-FLT_MAX;
    for (size_t f=0;f<frames;++f) for (size_t n=0;n<nodes;++n) {
        auto w=matrix(sample(c,int(n),float(f)/c.rate,m->nodes[n].rest));
        if (int p=m->nodes[n].parent;p>=0) w=w*XMLoadFloat4x4(&space[size_t(p)]);
        XMStoreFloat4x4(&space[n],w);
        at[f*nodes+n]={space[n]._41,space[n]._42,space[n]._43};
        if (bone[n]) {low=std::min(low,space[n]._42);high=std::max(high,space[n]._42);}
    }
    std::vector<float> speeds;
    for (size_t f=0;f+1<frames;++f) {
        size_t foot=0;
        float least=FLT_MAX;
        for (size_t n=0;n<nodes;++n) if (bone[n]) {float y=std::max(at[f*nodes+n].y,at[(f+1)*nodes+n].y);if (y<least) {least=y;foot=n;}}
        if (least>low+(high-low)*.03f) continue;
        auto a=at[f*nodes+foot],b=at[(f+1)*nodes+foot];
        speeds.push_back(std::hypot(b.x-a.x,b.z-a.z)*c.rate);
    }
    if (speeds.empty()) return 0;
    std::nth_element(speeds.begin(),speeds.begin()+long(speeds.size()/2),speeds.end());
    float v=speeds[speeds.size()/2];
    // Clips that carry the figure along have still feet and a travelling root instead.
    float carried=0;
    for (size_t n=0;n<nodes;++n) if (bone[n]) {auto a=at[n],b=at[(frames-1)*nodes+n];carried=std::hypot(b.x-a.x,b.z-a.z)/c.seconds;break;}
    v=std::max(v,carried);
    return v>.15f?v:0;
}

ARA uint64_t ara_instance_create(int id) {
    auto* m=model_at(id);
    if (!m) return 0;
    ara_model_commit(id);
    auto root=bare();
    auto i=std::make_unique<Instance>();
    i->model=id;
    for (auto& n:m->nodes) i->pose.push_back(n.rest);
    i->space=m->bind;
    i->parts.resize(m->nodes.size());
    std::vector<bool> bone(m->nodes.size());
    for (auto& n:m->nodes) if (n.skin>=0) for (int j:m->skins[size_t(n.skin)].joints) bone[size_t(j)]=true;
    for (size_t n=0;n<m->nodes.size();++n) if (bone[n] || (m->nodes[n].mesh>=0 && m->nodes[n].skin<0)) i->parts[n]=bare();
    std::map<int,Entity> armatures;
    for (size_t n=0;n<m->nodes.size();++n) {
        auto& node=m->nodes[n];
        if (node.mesh<0) continue;
        auto source=m->meshes[size_t(node.mesh)];
        auto mesh=source;
        bool morphs=!m->morph_names[size_t(node.mesh)].empty();
        if (node.skin>=0 || morphs) {
            // A posed copy shares the static vertex buffers and owns only the deformed ones.
            auto copy=*scene->meshes.GetComponent(source);
            copy.CreateStreamoutRenderData();
            copy.BLASes.clear();
            for (auto* v:{&copy.vertex_uvset_0,&copy.vertex_uvset_1}) *v={};
            copy.vertex_colors={}; // bones stay: skinning counts them, and picking follows the pose
            for (auto& t:copy.morph_targets) {t.vertex_positions={};t.vertex_normals={};}
            mesh=wi::ecs::CreateEntity();
            if (node.skin>=0) {
                auto& rig=armatures[node.skin];
                if (!rig) {
                    rig=bare();
                    i->rigs.push_back(rig);
                    auto& skin=m->skins[size_t(node.skin)];
                    auto& a=scene->armatures.Create(rig);
                    a.inverseBindMatrices.assign(skin.inverse.begin(),skin.inverse.end());
                    for (int j:skin.joints) a.boneCollection.push_back(i->parts[size_t(j)]);
                }
                copy.armatureID=rig;
            }
            scene->meshes.Create(mesh)=std::move(copy);
            i->own_meshes.push_back(mesh);
            if (node.skin>=0) figures[mesh]={m->need[size_t(node.mesh)]};
            if (morphs) i->morphed.push_back({mesh,node.mesh});
        }
        Entity holder=i->parts[n];
        if (node.skin>=0) {holder=bare();i->rigs.push_back(holder);}
        scene->objects.Create(holder).meshID=mesh;
        i->objects.push_back(holder);i->sources.push_back(source);
    }
    instances[root]=std::move(i);
    return root;
}
ARA uint64_t ara_instance_part(uint64_t id,int node) {
    auto* i=instance_at(id);
    return i && node>=0 && node<int(i->parts.size())?i->parts[size_t(node)]:0;
}
ARA void ara_instance_dress(uint64_t root,const uint64_t* swaps,int count) {
    auto* i=instance_at(root);
    if (!i) return;
    for (size_t n=0;n<i->objects.size();++n) if (auto* object=scene->objects.GetComponent(i->objects[n])) {
        auto* source=scene->meshes.GetComponent(i->sources[n]);
        auto* own=object->meshID==i->sources[n]?nullptr:scene->meshes.GetComponent(object->meshID);
        if (source && own && std::find(i->own_meshes.begin(),i->own_meshes.end(),object->meshID)!=i->own_meshes.end()) {
            for (size_t s=0;s<own->subsets.size() && s<source->subsets.size();++s) {
                auto material=source->subsets[s].materialID;
                for (int k=0;k<count;++k) if (material==swaps[k*2]) {material=swaps[k*2+1];break;}
                own->subsets[s].materialID=material;
            }
        }
        else set_mesh(i->objects[n],ara_mesh_variant(i->sources[n],swaps,count));
    }
}

ARA int ara_instance_objects(uint64_t id,uint64_t* value,int max) {
    auto* i=instance_at(id);
    if (!i) return 0;
    for (int n=0;n<std::min(max,int(i->objects.size()));++n) value[n]=i->objects[size_t(n)];
    return int(i->objects.size());
}
ARA void ara_instance_local(uint64_t id,int node,vec3 position,quat rotation,vec3 scale) {
    auto* i=instance_at(id);
    if (!i || node<0 || node>=int(i->pose.size())) return;
    i->pose[size_t(node)]={xm(position),xm(rotation),xm(scale)};
    i->dirty=true;
}
ARA void ara_instance_node(uint64_t id,int node,mat4* value) {
    auto* i=instance_at(id);
    if (!i || node<0 || node>=int(i->space.size())) {*value={{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1}};return;}
    if (i->dirty) {
        auto* t=scene->transforms.GetComponent(id);
        solve(*models[size_t(i->model)],*i,t?t->world:wi::math::IDENTITY_MATRIX);
        // Entities still need the new pose, so force the next update to write them.
        i->placed={};
        i->dirty=false;
    }
    std::memcpy(value,&i->space[size_t(node)],sizeof *value);
}
static void apply_morphs(Instance& i,const std::vector<std::pair<int,std::vector<float>>>* clip) {
    auto& m=*models[size_t(i.model)];
    for (auto& [entity,source]:i.morphed) if (auto* mesh=scene->meshes.GetComponent(entity)) {
        auto& names=m.morph_names[size_t(source)];
        for (size_t t=0;t<names.size() && t<mesh->morph_targets.size();++t) {
            float w=0;
            if (clip) for (auto& [k,v]:*clip) if (k==source && t<v.size()) w=v[t];
            if (auto it=i.morphs.find(names[t]);it!=i.morphs.end()) w=it->second;
            mesh->morph_targets[t].weight=w;
        }
    }
}
ARA void ara_instance_morph(uint64_t id,const char* name,float weight) {
    if (auto* i=instance_at(id)) {i->morphs[name]=weight;apply_morphs(*i,nullptr);}
}
ARA void ara_instance_pose(uint64_t id,const AraClipState* clips,int count,vec3* root_motion) {
    if (root_motion) *root_motion={};
    auto* i=instance_at(id);
    if (!i) return;
    auto& m=*models[size_t(i->model)];
    size_t nodes=m.nodes.size();
    std::vector<uint8_t> inside(nodes);
    std::vector<std::pair<int,std::vector<float>>> weights;
    for (size_t n=0;n<nodes;++n) i->pose[n]=m.nodes[n].rest;
    for (int k=0;k<count;++k) {
        auto& s=clips[k];
        if (s.clip<0 || s.clip>=int(m.clips.size()) || s.weight<=0) continue;
        auto& c=m.clips[size_t(s.clip)];
        float w=std::min(1.f,s.weight);
        for (size_t n=0;n<nodes;++n) {
            int p=m.nodes[n].parent;
            inside[n]=s.mask<0 || int(n)==s.mask || (p>=0 && inside[size_t(p)]);
            if (!inside[n]) continue;
            auto& out=i->pose[n];
            auto now=sample(c,int(n),s.time,m.nodes[n].rest);
            if (s.additive) {
                auto from=sample(c,int(n),0,m.nodes[n].rest);
                auto delta=XMQuaternionMultiply(XMQuaternionConjugate(XMLoadFloat4(&from.r)),XMLoadFloat4(&now.r));
                XMStoreFloat4(&out.r,XMQuaternionNormalize(XMQuaternionMultiply(XMLoadFloat4(&out.r),XMQuaternionSlerp(XMQuaternionIdentity(),delta,w))));
                XMStoreFloat3(&out.t,XMLoadFloat3(&out.t)+(XMLoadFloat3(&now.t)-XMLoadFloat3(&from.t))*w);
            } else if (w>=1) out=now;
            else {
                XMStoreFloat3(&out.t,XMVectorLerp(XMLoadFloat3(&out.t),XMLoadFloat3(&now.t),w));
                XMStoreFloat3(&out.s,XMVectorLerp(XMLoadFloat3(&out.s),XMLoadFloat3(&now.s),w));
                XMStoreFloat4(&out.r,XMQuaternionSlerp(XMLoadFloat4(&out.r),XMLoadFloat4(&now.r),w));
            }
            auto& morph=c.nodes[n].morph;
            if (!morph.empty() && m.nodes[n].mesh>=0) {
                size_t targets=morph.size()/size_t(c.frames),frame=std::min(size_t(std::max(0.f,s.time)*c.rate),size_t(c.frames-1));
                weights.push_back({m.nodes[n].mesh,{morph.begin()+long(frame*targets),morph.begin()+long((frame+1)*targets)}});
            }
        }
    }
    if (root_motion) for (size_t n=0;n<nodes;++n) {
        // The first bone that travels carries the character. Its ground motion belongs to the caller.
        bool travels=false;
        for (int k=0;k<count;++k) if (clips[k].clip>=0 && clips[k].clip<int(m.clips.size())) travels|=!m.clips[size_t(clips[k].clip)].nodes[n].t.empty();
        if (!travels) continue;
        XMFLOAT4X4 parent=wi::math::IDENTITY_MATRIX;
        if (int p=m.nodes[n].parent;p>=0) parent=m.bind[size_t(p)];
        auto rest=XMLoadFloat3(&m.nodes[n].rest.t);
        auto moved=XMVector3TransformNormal(XMLoadFloat3(&i->pose[n].t)-rest,XMLoadFloat4x4(&parent));
        XMFLOAT3 v;
        XMStoreFloat3(&v,moved);
        *root_motion={v.x,0,v.z};
        auto up=XMVector3TransformNormal(XMVectorSet(0,v.y,0,0),XMMatrixInverse(nullptr,XMLoadFloat4x4(&parent)));
        XMStoreFloat3(&i->pose[n].t,rest+up);
        break;
    }
    if (!weights.empty() || !i->morphs.empty()) apply_morphs(*i,&weights);
    i->dirty=true;
}
static void set_reach(std::vector<Reach>& list,const Reach& r) {
    auto it=std::find_if(list.begin(),list.end(),[&](const Reach& k) {return k.node==r.node;});
    if (r.weight<=0) {if (it!=list.end()) list.erase(it);}
    else if (it!=list.end()) *it=r;
    else list.push_back(r);
}
ARA void ara_instance_ik(uint64_t id,int node,vec3 target,vec3 pole,vec4 turn,int exact,float weight) {
    if (auto* i=instance_at(id);i && node>=0 && node<int(i->pose.size())) {set_reach(i->ik,{node,target,pole,weight,0,turn,exact!=0});i->dirty=true;}
}
ARA void ara_instance_turn(uint64_t id,const int* nodes,const quat* rotations,int count,float weight) {
    auto* i=instance_at(id);
    if (!i || weight<=0) return;
    for (int n=0;n<count;++n) if (nodes[n]>=0 && nodes[n]<int(i->pose.size())) {
        auto to=xm(rotations[n]);
        auto& r=i->pose[size_t(nodes[n])].r;
        XMStoreFloat4(&r,XMQuaternionSlerp(XMLoadFloat4(&r),XMLoadFloat4(&to),std::min(1.f,weight)));
    }
    i->dirty=true;
}
ARA void ara_instance_nudge(uint64_t id,int node,vec3 move,quat turn) {
    auto* i=instance_at(id);
    if (!i || node<0 || node>=int(i->pose.size())) return;
    auto& p=i->pose[size_t(node)];
    p.t.x+=move.x;p.t.y+=move.y;p.t.z+=move.z;
    XMStoreFloat4(&p.r,XMQuaternionMultiply(XMLoadFloat4(&p.r),XMLoadFloat4((const XMFLOAT4*)&turn)));
    i->dirty=true;
}
ARA void ara_instance_look(uint64_t id,int node,vec3 target,float weight,float limit) {
    if (auto* i=instance_at(id);i && node>=0 && node<int(i->pose.size())) {set_reach(i->look,{node,target,{},weight,limit});i->dirty=true;}
}
ARA void ara_instance_hide(uint64_t id,int node,int hidden) {
    auto* i=instance_at(id);
    if (!i || node<0 || node>=int(i->pose.size())) return;
    auto it=std::find(i->hidden.begin(),i->hidden.end(),node);
    if (hidden && it==i->hidden.end()) i->hidden.push_back(node);
    if (!hidden && it!=i->hidden.end()) i->hidden.erase(it);
    i->dirty=true;
}
ARA void ara_instance_hold(uint64_t id,const AraHeld* nodes,int count,float weight) {
    auto* i=instance_at(id);
    if (!i) return;
    i->held.assign(nodes,nodes+count);
    auto wrong=[&](const AraHeld& h) {return h.node<0 || h.node>=int(i->pose.size());};
    i->held.erase(std::remove_if(i->held.begin(),i->held.end(),wrong),i->held.end());
    std::sort(i->held.begin(),i->held.end(),[](const AraHeld& a,const AraHeld& b) {return a.node<b.node;});
    i->hold=std::clamp(weight,0.f,1.f);
    i->dirty=true;
}
ARA int ara_model_bones(int id,AraBone* out,int max) {
    auto* m=model_at(id);
    if (!m || !m->ready) return 0;
    int n=std::min(max,int(m->nodes.size()));
    for (int i=0;i<n;++i) out[i]={{FLT_MAX,FLT_MAX,FLT_MAX},{-FLT_MAX,-FLT_MAX,-FLT_MAX},0};
    for (auto& node:m->nodes) {
        if (node.mesh<0 || node.skin<0) continue;
        auto* mesh=scene->meshes.GetComponent(m->meshes[size_t(node.mesh)]);
        auto& skin=m->skins[size_t(node.skin)];
        if (!mesh || mesh->vertex_boneindices.size()!=mesh->vertex_positions.size()) continue;
        for (size_t v=0;v<mesh->vertex_positions.size();++v) {
            auto& w=mesh->vertex_boneweights[v];
            auto& j=mesh->vertex_boneindices[v];
            const float weight[4]={w.x,w.y,w.z,w.w};
            const uint32_t joint[4]={j.x,j.y,j.z,j.w};
            int best=0;
            for (int k=1;k<4;++k) if (weight[k]>weight[best]) best=k;
            // Skin between two bones belongs to neither, or every limb would reach into the next one.
            if (weight[best]<.6f || joint[best]>=skin.joints.size()) continue;
            int bone=skin.joints[joint[best]];
            if (bone>=n) continue;
            XMFLOAT3 p;
            XMStoreFloat3(&p,XMVector3Transform(XMLoadFloat3(&mesh->vertex_positions[v]),XMLoadFloat4x4(&skin.inverse[joint[best]])));
            auto& o=out[bone];
            o.min={std::min(o.min.x,p.x),std::min(o.min.y,p.y),std::min(o.min.z,p.z)};
            o.max={std::max(o.max.x,p.x),std::max(o.max.y,p.y),std::max(o.max.z,p.z)};
            ++o.points;
        }
    }
    return n;
}
