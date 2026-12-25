// 2D drawing: one instanced shape shader and a glyph atlas. Composited in display space over the finished picture.
#include "ara.hpp"
#include "Utility/stb_truetype.h"
#include <map>
using namespace wi::graphics;

namespace ara {
constexpr int page_size=1024;
constexpr uint32_t glyph_bit=0x80000000u;

struct Font {wi::vector<uint8_t> data; stbtt_fontinfo info{}; int x_height=0;};
struct Page {gpu::Texture texture; std::vector<uint8_t> pixels; int x=1,y=1,row=0; bool dirty=true;};
static std::vector<std::unique_ptr<Font>> fonts;
static std::vector<std::unique_ptr<Page>> pages;
static std::map<std::tuple<uint32_t,int,uint32_t,int>,AraGlyph> glyphs;
static std::vector<AraQuad> quads;
static Shader vs,ps;
static PipelineState pso,pso_canvas;
struct Canvas {uint32_t texture; vec4 clear; std::vector<AraQuad> quads;};
static std::vector<Canvas> canvases;

struct Push {int buffer; uint32_t offset; float2 size_rcp; float4 scene; int blur; float time; int mask; float pad;};

void init_ui() {
    wi::renderer::LoadShader(ShaderStage::VS,vs,"araUiVS.cso");
    wi::renderer::LoadShader(ShaderStage::PS,ps,"araUiPS.cso");
    static BlendState blend;
    blend.render_target[0].blend_enable=true;
    blend.render_target[0].src_blend=Blend::ONE;
    blend.render_target[0].dest_blend=Blend::INV_SRC_ALPHA;
    blend.render_target[0].blend_op=BlendOp::ADD;
    blend.render_target[0].src_blend_alpha=Blend::ZERO;
    blend.render_target[0].dest_blend_alpha=Blend::ONE;
    blend.render_target[0].blend_op_alpha=BlendOp::ADD;
    static RasterizerState raster;
    raster.cull_mode=CullMode::NONE;
    static DepthStencilState depth;
    PipelineStateDesc desc;
    desc.vs=&vs;desc.ps=&ps;desc.bs=&blend;desc.rs=&raster;desc.dss=&depth;
    desc.pt=PrimitiveTopology::TRIANGLESTRIP;
    GetDevice()->CreatePipelineState(&desc,&pso);
    static BlendState over=blend; // a canvas also keeps how opaque it is
    over.render_target[0].src_blend_alpha=Blend::ONE;
    over.render_target[0].dest_blend_alpha=Blend::INV_SRC_ALPHA;
    desc.bs=&over;
    GetDevice()->CreatePipelineState(&desc,&pso_canvas);
}

void clear_ui() {quads.clear();}
// Whether anything shows what is behind it blurred, as glass does. If not, the renderer need not blur it
bool ui_glass() {for (auto& q:quads) if (q.kind==5) return true;return false;}
const wi::vector<uint8_t>* font_data(uint32_t font) {return font && font<=fonts.size()?&fonts[font-1]->data:nullptr;}

static void upload_pages(CommandList cmd) {
    auto* device=GetDevice();
    for (auto& p:pages) if (p->dirty) {
        TextureDesc desc;
        desc.width=desc.height=page_size;
        desc.format=Format::R8_UNORM;
        desc.bind_flags=BindFlag::SHADER_RESOURCE;
        SubresourceData data{p->pixels.data(),page_size,page_size*page_size};
        if (!p->texture.IsValid()) device->CreateTexture(&desc,&data,&p->texture);
        else {
            desc.usage=Usage::UPLOAD;desc.bind_flags=BindFlag::NONE;desc.layout=ResourceState::COPY_SRC;
            gpu::Texture staging;
            device->CreateTexture(&desc,&data,&staging);
            device->Barrier(GPUBarrier::Image(&p->texture,p->texture.desc.layout,ResourceState::COPY_DST),cmd);
            device->CopyResource(&p->texture,&staging,cmd);
            device->Barrier(GPUBarrier::Image(&p->texture,ResourceState::COPY_DST,p->texture.desc.layout),cmd);
        }
        p->dirty=false;
    }
}

const gpu::Texture& target_image();

static void draw_quads(const std::vector<AraQuad>& quads,Push push,int width,int height,const PipelineState& state,CommandList cmd) {
    auto* device=GetDevice();
    auto memory=device->AllocateGPU(quads.size()*sizeof(AraQuad),cmd);
    auto* out=(AraQuad*)memory.data;
    for (size_t i=0;i<quads.size();++i) {
        auto q=quads[i];
        int view=-1;
        if (q.kind==2) {
            auto n=q.texture&~glyph_bit;
            if ((q.texture&glyph_bit) && n<pages.size()) view=device->GetDescriptorIndex(&pages[n]->texture,SubresourceType::SRV);
        } else if (q.texture) view=texture_descriptor(q.texture,false);
        q.texture=uint32_t(view);
        out[i]=q;
    }
    push.buffer=device->GetDescriptorIndex(&memory.buffer,SubresourceType::SRV);
    push.offset=uint32_t(memory.offset);
    push.size_rcp={1.f/width,1.f/height};
    push.time=globals.time;
    Viewport port;
    port.width=float(width);port.height=float(height);
    device->BindViewports(1,&port,cmd);
    Rect scissor{0,0,width,height};
    device->BindScissorRects(1,&scissor,cmd);
    device->BindPipelineState(&state,cmd);
    device->PushConstants(&push,sizeof push,cmd);
    device->DrawInstanced(4,uint32_t(quads.size()),0,0,cmd);
}

void draw_ui(CommandList cmd,const gpu::Texture* blurred,const gpu::Texture* mask) {
    if (quads.empty()) return;
    auto* device=GetDevice();
    upload_pages(cmd);
    Push push{};
    push.blur=blurred && blurred->IsValid()?device->GetDescriptorIndex(blurred,SubresourceType::SRV):-1;
    push.scene={float(frame.left),float(frame.top),1.f/(frame.right-frame.left),1.f/(frame.bottom-frame.top)};
    push.mask=mask?device->GetDescriptorIndex(mask,SubresourceType::SRV):-1;
    device->RenderPassBegin(&target_image(),cmd,false);
    draw_quads(quads,push,out_width,out_height,pso,cmd);
    device->RenderPassEnd(cmd);
}

void draw_canvases(CommandList cmd) {
    if (canvases.empty()) return;
    auto* device=GetDevice();
    upload_pages(cmd);
    for (auto& c:canvases) {
        auto* t=texture(c.texture);
        if (!t || !has_flag(t->resource.GetTexture().desc.bind_flags,BindFlag::RENDER_TARGET)) continue;
        auto image=t->resource.GetTexture();
        image.desc.clear.color[0]=c.clear.x*c.clear.w;image.desc.clear.color[1]=c.clear.y*c.clear.w;image.desc.clear.color[2]=c.clear.z*c.clear.w;image.desc.clear.color[3]=c.clear.w;
        RenderPassImage target=RenderPassImage::RenderTarget(&image,RenderPassImage::LoadOp::CLEAR,RenderPassImage::StoreOp::STORE,image.desc.layout,image.desc.layout,0);
        device->RenderPassBegin(&target,1,cmd);
        Push push{};
        push.blur=push.mask=-1;
        if (!c.quads.empty()) draw_quads(c.quads,push,t->width,t->height,pso_canvas,cmd);
        device->RenderPassEnd(cmd);
        finish_canvas(*t,cmd);
    }
    canvases.clear();
}

// Small letters are made to measure: once for every quarter of a pixel they can begin at, and with the tops of x, o and n
// on a whole pixel. Then their edges are sharp, and equal letters look equal wherever they stand.
static const AraGlyph* find_glyph(uint32_t font,float size,uint32_t code,int phase) {
    if (!font || font>fonts.size()) return nullptr;
    int px=std::clamp(int(size*4+.5f),16,1200); // quarter pixels
    auto key=std::make_tuple(font,px,code,phase);
    auto it=glyphs.find(key);
    if (it!=glyphs.end()) return &it->second;
    auto& f=*fonts[font-1];
    int index=code&0x80000000u?int(code&0x7fffffffu):stbtt_FindGlyphIndex(&f.info,int(code));
    float scale=stbtt_ScaleForMappingEmToPixels(&f.info,px*.25f);
    float rise=scale,shift=phase*.25f;
    if (px<=4*32 && f.x_height>0) {float x=f.x_height*scale;rise=scale*std::max(1.f,std::floor(x+.5f))/x;}
    int advance,bearing,x0,y0,x1,y1;
    stbtt_GetGlyphHMetrics(&f.info,index,&advance,&bearing);
    stbtt_GetGlyphBitmapBoxSubpixel(&f.info,index,scale,rise,shift,0,&x0,&y0,&x1,&y1);
    AraGlyph g{};
    g.advance=advance*scale;
    int w=x1-x0,h=y1-y0;
    if (w>0 && h>0 && w<page_size-2 && h<page_size-2) {
        Page* page=pages.empty()?nullptr:pages.back().get();
        if (page && page->x+w+1>page_size) {page->x=1;page->y+=page->row+1;page->row=0;}
        if (!page || page->y+h+1>page_size) {
            pages.push_back(std::make_unique<Page>());
            page=pages.back().get();
            page->pixels.assign(page_size*page_size,0);
        }
        stbtt_MakeGlyphBitmapSubpixel(&f.info,&page->pixels[size_t(page->y)*page_size+page->x],w,h,page_size,scale,rise,shift,0,index);
        g.x=float(x0);g.y=float(y0);g.w=float(w);g.h=float(h);
        g.uv={float(page->x)/page_size,float(page->y)/page_size,float(page->x+w)/page_size,float(page->y+h)/page_size};
        g.texture=glyph_bit|uint32_t(pages.size()-1);
        page->x+=w+1;
        page->row=std::max(page->row,h);
        page->dirty=true;
    }
    return &glyphs.emplace(key,g).first->second;
}
} // namespace ara
using namespace ara;

ARA void ara_ui(const AraQuad* q,int count) {if (q) quads.insert(quads.end(),q,q+count); else quads.clear();}

ARA void ara_canvas(uint32_t id,vec4 clear,const AraQuad* q,int count) {
    for (auto& c:canvases) if (c.texture==id) {c.clear=clear;c.quads.assign(q,q+count);return;}
    canvases.push_back({id,clear,{q,q+count}});
}

ARA uint32_t ara_font_load(const char* path) {
    auto f=std::make_unique<Font>();
    if (!wi::helper::FileRead(path,f->data) || !stbtt_InitFont(&f->info,f->data.data(),stbtt_GetFontOffsetForIndex(f->data.data(),0))) {
        fail(std::string("Unreadable font: ")+path);
        return 0;
    }
    int x0,y0,x1,y1;
    if (stbtt_GetCodepointBox(&f->info,'x',&x0,&y0,&x1,&y1)) f->x_height=y1;
    fonts.push_back(std::move(f));
    return uint32_t(fonts.size());
}

ARA int ara_glyph(uint32_t font,float size,uint32_t code,int phase,AraGlyph* out) {
    auto* g=find_glyph(font,size,code,phase);
    if (!g) {*out={};return 0;}
    *out=*g;
    return 1;
}

ARA int ara_letter_shape(uint32_t font,uint32_t code,vec3* out,int capacity) {
    if (!font || font>fonts.size()) return 0;
    auto& f=fonts[font-1]->info;
    int glyph=(code&glyph_bit)?int(code&~glyph_bit):stbtt_FindGlyphIndex(&f,int(code)),count=0,ring=-1;
    stbtt_vertex* shape=nullptr;
    int n=stbtt_GetGlyphShape(&f,glyph,&shape);
    const float s=stbtt_ScaleForMappingEmToPixels(&f,1);
    vec2 pen{},first{};
    auto put=[&](vec2 p) {if (count<capacity) out[count]={p.x*s,p.y*s,float(ring)};++count;pen=p;};
    // Points along a curve, so many that it is nowhere further than 1/800 of the letter from the true one
    auto steps=[&](float bend) {return std::clamp(int(std::ceil(std::sqrt(bend*s*100))),2,24);};
    for (int i=0;i<n;++i) {
        auto& v=shape[i];
        vec2 a=pen,b{float(v.cx),float(v.cy)},c{float(v.cx1),float(v.cy1)},to{float(v.x),float(v.y)};
        if (v.type==STBTT_vmove) {++ring;put(first=to);continue;}
        bool closes=to.x==first.x && to.y==first.y && (i+1==n || shape[i+1].type==STBTT_vmove);
        int k=v.type==STBTT_vline?1:v.type==STBTT_vcurve?steps(std::hypot(a.x-2*b.x+to.x,a.y-2*b.y+to.y)):steps(3*std::max(std::hypot(a.x-2*b.x+c.x,a.y-2*b.y+c.y),std::hypot(b.x-2*c.x+to.x,b.y-2*c.y+to.y)));
        for (int j=1;j<=k-(closes?1:0);++j) {
            float t=float(j)/k,u=1-t;
            if (k==1) put(to);
            else if (v.type==STBTT_vcurve) put({u*u*a.x+2*u*t*b.x+t*t*to.x,u*u*a.y+2*u*t*b.y+t*t*to.y});
            else put({u*u*u*a.x+3*u*u*t*b.x+3*u*t*t*c.x+t*t*t*to.x,u*u*u*a.y+3*u*u*t*b.y+3*u*t*t*c.y+t*t*t*to.y});
        }
    }
    stbtt_FreeShape(&f,shape);
    return count;
}

ARA int ara_font_has(uint32_t font,uint32_t code) {return font && font<=fonts.size() && stbtt_FindGlyphIndex(&fonts[font-1]->info,int(code))!=0;}

ARA void ara_font_metrics(uint32_t font,float size,float* ascent,float* descent,float* line) {
    *ascent=size;*descent=0;*line=size*1.2f;
    if (!font || font>fonts.size()) return;
    auto& f=*fonts[font-1];
    int a,d,gap;
    stbtt_GetFontVMetrics(&f.info,&a,&d,&gap);
    float s=stbtt_ScaleForMappingEmToPixels(&f.info,size);
    *ascent=a*s;*descent=-d*s;*line=(a-d+gap)*s;
}

ARA float ara_kerning(uint32_t font,float size,uint32_t left,uint32_t right) {
    if (!font || font>fonts.size()) return 0;
    auto& f=*fonts[font-1];
    return stbtt_GetCodepointKernAdvance(&f.info,int(left),int(right))*stbtt_ScaleForMappingEmToPixels(&f.info,size);
}
