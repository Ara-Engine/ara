// Videos on textures: hands the decoded pictures to a shader that turns their light and colour planes into an ordinary image.
#include "video.hpp"
#include "ara.hpp"
using namespace ara;
using namespace wi::graphics;

namespace {
struct Playing {
    std::shared_ptr<video::Video> video;
    std::shared_ptr<video::Picture> shown;
    uint32_t canvas=0;
    bool fresh=false;
};
std::vector<Playing> videos(1);
Playing* find(uint32_t id) {return id<videos.size() && videos[id].video?&videos[id]:nullptr;}
struct Push {uint32_t start,width,height,row,row2;int turn,matrix,full;};
}

void ara::draw_videos(CommandList cmd) {
    static Shader shader;
    auto* device=GetDevice();
    for (auto& p:videos) {
        if (!p.fresh) continue;
        p.fresh=false;
        auto* t=texture(p.canvas);
        if (!t || !p.video || (!shader.IsValid() && !wi::renderer::LoadShader(ShaderStage::CS,shader,"araVideoCS.cso"))) continue;
        auto& image=t->resource.GetTexture();
        auto& data=p.shown->data;
        auto room=device->AllocateGPU(data.size(),cmd);
        if (!room.data) continue;
        std::memcpy(room.data,data.data(),data.size());
        Push push{uint32_t(room.offset),uint32_t(p.shown->width),uint32_t(p.shown->height),uint32_t(video::Picture::row(p.shown->width)),uint32_t(video::Picture::row((p.shown->width+1)/2)),p.video->turn,p.video->matrix,p.video->full};
        device->EventBegin("Video",cmd);
        device->Barrier(GPUBarrier::Image(&image,image.desc.layout,ResourceState::UNORDERED_ACCESS,0),cmd);
        device->BindComputeShader(&shader,cmd);
        device->BindResource(&room.buffer,0,cmd);
        device->BindUAV(&image,0,cmd,0);
        device->PushConstants(&push,sizeof push,cmd);
        device->Dispatch(uint32_t(t->width+7)/8,uint32_t(t->height+7)/8,1,cmd);
        device->Barrier(GPUBarrier::Image(&image,ResourceState::UNORDERED_ACCESS,image.desc.layout,0),cmd);
        finish_canvas(*t,cmd);
        device->EventEnd(cmd);
    }
}

ARA uint32_t ara_video_open(const char* path,int loop,int wait,AraVideo* about) {
    auto f=std::make_shared<video::Video>();
    std::string error;
    if (!f->open(path,loop!=0,wait!=0,error)) {fail(error);return 0;}
    if (!f->warning.empty()) log_line(f->warning,wi::backlog::LogLevel::Warning);
    *about={f->width,f->height,f->turn,f->aspect,f->rate,f->length,f->has_sound()};
    size_t id=1;
    while (id<videos.size() && videos[id].video) ++id;
    if (id==videos.size()) videos.emplace_back();
    videos[id]={};
    videos[id].video=std::move(f);
    return uint32_t(id);
}
ARA int ara_video_show(uint32_t id,double time,uint32_t canvas) {
    auto* p=find(id);
    if (!p) return -1;
    auto now=p->video->at(time);
    if (now && (now!=p->shown || canvas!=p->canvas)) {p->shown=now;p->canvas=canvas;p->fresh=true;}
    return p->shown?p->shown->number:-1;
}
ARA void ara_video_seek(uint32_t id,double time) {if (auto* p=find(id)) p->video->seek(time);}
ARA uint32_t ara_video_play(uint32_t id,const AraVoice* voice) {auto* p=find(id);return p && p->video->has_sound()?play_pipe(voice,p->video->pipe):0;}
ARA double ara_video_heard(uint32_t id,uint32_t voice) {auto* p=find(id);return p?heard_from(voice,*p->video->pipe):-1;}
ARA void ara_video_close(uint32_t id) {if (auto* p=find(id)) *p={};}
