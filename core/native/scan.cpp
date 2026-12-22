// Scanned materials: two BC7 textures in one file. The first holds colour and height, the second the normal, roughness and occlusion.
#include "ara.hpp"
#include "Utility/stb_image.h"
#include "bc7enc.h"
#include <atomic>
#include <cmath>
#include <cstdio>
#include <mutex>
#include <thread>

using namespace ara;
using namespace wi::graphics;

namespace {
struct Header {char magic[4];int width,height,mips;float size;};
struct Image {
    int w=0,h=0,n=0;stbi_uc* p=nullptr;
    Image(const char* path,int channels):n(channels) {int c;if (path) p=stbi_load(path,&w,&h,&c,channels);}
    ~Image() {stbi_image_free(p);}
};
// One texel in the units in which it may be averaged: linear colour, plain vector, and the square of roughness squared
struct Texel {float color[3],height,normal[3],alpha2,occlusion;};
float linear(float v) {return v<=.04045f?v/12.92f:std::pow((v+.055f)/1.055f,2.4f);}
float srgb(float v) {return v<=.0031308f?v*12.92f:1.055f*std::pow(v,1/2.4f)-.055f;}
uint8_t byte(float v) {return uint8_t(std::clamp(v,0.f,1.f)*255+.5f);}

void each(int count,const std::function<void(int)>& work) {
    std::atomic<int> next{0};
    std::vector<std::thread> pool;
    for (int t=0;t<4;++t) pool.emplace_back([&]{for (int i;(i=next++)<count;) work(i);});
    for (auto& t:pool) t.join();
}
void encode(const std::vector<uint8_t>& rgba,int w,int h,bool perceptual,std::FILE* out) {
    int across=(w+3)/4,down=(h+3)/4;
    std::vector<uint8_t> blocks(size_t(across)*down*16);
    bc7enc_compress_block_params p;
    bc7enc_compress_block_params_init(&p);
    if (!perceptual) bc7enc_compress_block_params_init_linear_weights(&p);
    p.m_max_partitions_mode=16;
    each(down,[&](int y) {
        uint8_t block[64];
        for (int x=0;x<across;++x) {
            for (int i=0;i<16;++i) std::memcpy(block+i*4,&rgba[(size_t(std::min(y*4+i/4,h-1))*w+std::min(x*4+i%4,w-1))*4],4);
            bc7enc_compress_block(&blocks[(size_t(y)*across+x)*16],block,&p);
        }
    });
    std::fwrite(blocks.data(),1,blocks.size(),out);
}
}

ARA int ara_scan_cook(const char* color,const char* height,const char* normal,const char* rough,const char* occlusion,float size,int cutout,const char* path) {
    static std::once_flag once;
    std::call_once(once,bc7enc_compress_block_init);
    Image c(color,3),d(height,1),n(normal,3),r(rough,1),o(occlusion,1);
    if (!c.p) return 0;
    int w=c.w&~3,h=c.h&~3;
    auto fits=[&](const Image& i) {return i.p && i.w==c.w && i.h==c.h;};
    std::vector<Texel> level(size_t(w)*h);
    each(h,[&](int y) {
        for (int x=0;x<w;++x) {
            auto& t=level[size_t(y)*w+x];
            size_t at=size_t(y)*c.w+x;
            for (int k=0;k<3;++k) t.color[k]=linear(c.p[at*3+k]/255.f);
            t.height=fits(d)?d.p[at]/255.f:.5f;
            if (fits(n)) for (int k=0;k<3;++k) t.normal[k]=n.p[at*3+k]/127.5f-1;
            else {t.normal[0]=t.normal[1]=0;t.normal[2]=1;}
            float l=std::sqrt(t.normal[0]*t.normal[0]+t.normal[1]*t.normal[1]+t.normal[2]*t.normal[2]);
            for (float& k:t.normal) k/=std::max(l,1e-4f);
            float a=fits(r)?r.p[at]/255.f:.8f;t.alpha2=a*a*a*a;
            t.occlusion=fits(o)?o.p[at]/255.f:1;
        }
    });
    // Heights use the whole range, so that blending works the same for every scan.
    float low=1,high=0;
    for (auto& t:level) {low=std::min(low,t.height);high=std::max(high,t.height);}
    if (high-low>.02f && !cutout) for (auto& t:level) t.height=(t.height-low)/(high-low);
    auto share=[&](float scale) {size_t n=0;for (auto& t:level) n+=t.height*scale>.42f;return float(n)/float(level.size());};
    const float dense=share(1);
    int mips=1;
    while ((w>>mips)>=4 && (h>>mips)>=4) ++mips;
    std::string part=std::string(path)+".part";
    auto* colors=std::tmpfile();auto* details=std::tmpfile();auto* out=std::fopen(part.c_str(),"wb");
    if (!colors || !details || !out) return 0;
    Header head{{'S','C','N','1'},w,h,mips,size};
    std::fwrite(&head,sizeof head,1,out);
    for (int m=0;m<mips;++m) {
        int mw=w>>m,mh=h>>m;
        float grow=1;
        if (cutout && m) {
            float less=.5f,more=8;
            for (int i=0;i<12;++i) {grow=(less+more)/2;(share(grow)<dense?less:more)=grow;}
        }
        std::vector<uint8_t> a(size_t(mw)*mh*4),b(a.size());
        each(mh,[&](int y) {
            for (int x=0;x<mw;++x) {
                auto& t=level[size_t(y)*mw+x];auto* p=&a[(size_t(y)*mw+x)*4];auto* q=&b[(size_t(y)*mw+x)*4];
                for (int k=0;k<3;++k) p[k]=byte(srgb(t.color[k]));
                p[3]=byte(t.height*grow);
                float l=std::max(1e-3f,std::sqrt(t.normal[0]*t.normal[0]+t.normal[1]*t.normal[1]+t.normal[2]*t.normal[2]));
                q[0]=byte(t.normal[0]/l*.5f+.5f);q[1]=byte(t.normal[1]/l*.5f+.5f);
                // Bumps too small to see at this distance still scatter light: what the averaged normal lost becomes roughness.
                float lost=std::min((1-std::min(l,1.f))/l*2,.25f);
                q[2]=byte(std::sqrt(std::sqrt(std::min(1.f,t.alpha2+lost))));q[3]=byte(t.occlusion);
            }
        });
        encode(a,mw,mh,true,colors);encode(b,mw,mh,false,details);
        if (m+1==mips) break;
        std::vector<Texel> next(size_t(mw/2)*(mh/2));
        each(mh/2,[&](int y) {
            for (int x=0;x<mw/2;++x) {
                Texel sum{};auto* s=reinterpret_cast<float*>(&sum);
                for (int i=0;i<4;++i) {
                    auto* f=reinterpret_cast<const float*>(&level[size_t(y*2+i/2)*mw+x*2+i%2]);
                    for (size_t k=0;k<sizeof(Texel)/4;++k) s[k]+=f[k]*.25f;
                }
                next[size_t(y)*(mw/2)+x]=sum;
            }
        });
        level.swap(next);
    }
    std::vector<char> buffer(1<<20);
    for (auto* f:{colors,details}) {
        std::rewind(f);
        for (size_t got;(got=std::fread(buffer.data(),1,buffer.size(),f));) std::fwrite(buffer.data(),1,got,out);
        std::fclose(f);
    }
    std::fclose(out);
    std::remove(path);
    return std::rename(part.c_str(),path)==0;
}

ARA int ara_scan_load(const char* path,int skip,uint32_t* color,uint32_t* detail,float* size) {
    wi::vector<uint8_t> file;
    if (!wi::helper::FileRead(path,file) || file.size()<sizeof(Header) || std::memcmp(file.data(),"SCN1",4)) {fail(std::string("Unreadable scan: ")+path);return 0;}
    Header head;
    std::memcpy(&head,file.data(),sizeof head);
    skip=std::clamp(skip,0,head.mips-1);
    auto* at=file.data()+sizeof head;
    auto* device=GetDevice();
    uint32_t ids[2];
    for (int k=0;k<2;++k) {
        std::vector<SubresourceData> data;
        for (int m=0;m<head.mips;++m) {
            uint32_t across=uint32_t(head.width>>m)/4,down=uint32_t(head.height>>m)/4;
            if (m>=skip) data.push_back({at,across*16,across*down*16});
            at+=size_t(across)*down*16;
        }
        if (at>file.data()+file.size()) {fail(std::string("Incomplete scan: ")+path);return 0;}
        TextureDesc desc;
        desc.width=uint32_t(head.width>>skip);desc.height=uint32_t(head.height>>skip);
        desc.mip_levels=uint32_t(data.size());
        desc.format=Format::BC7_UNORM;
        desc.bind_flags=BindFlag::SHADER_RESOURCE;
        desc.misc_flags=ResourceMiscFlag::TYPED_FORMAT_CASTING;
        gpu::Texture t;
        if (!device->CreateTexture(&desc,data.data(),&t)) {fail("Cannot create scan texture");return 0;}
        int view=-1;
        auto format=Format::BC7_UNORM_SRGB;
        if (!k) view=device->CreateSubresource(&t,SubresourceType::SRV,0,~0u,0,~0u,&format);
        wi::Resource resource;
        resource.SetTexture(t,view);
        ids[k]=adopt_texture(resource,!k);
    }
    *color=ids[0];*detail=ids[1];*size=head.size;
    return 1;
}
