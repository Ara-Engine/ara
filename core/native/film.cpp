// Films on textures: hands the decoded pictures to a shader that turns their light and colour planes into an ordinary image.
#include "film.hpp"
#include "ara.hpp"
using namespace ara;
using namespace wi::graphics;

namespace {
struct Playing {
    std::shared_ptr<film::Film> film;
    std::shared_ptr<film::Picture> shown;
    uint32_t canvas=0;
    bool fresh=false;
};
std::vector<Playing> films(1);
Playing* find(uint32_t id) {return id<films.size() && films[id].film?&films[id]:nullptr;}
struct Push {uint32_t start,width,height,row,row2;int turn,matrix,full;};
}

void ara::draw_films(CommandList cmd) {
    static Shader shader;
    auto* device=GetDevice();
    for (auto& p:films) {
        if (!p.fresh) continue;
        p.fresh=false;
        auto* t=texture(p.canvas);
        if (!t || !p.film || (!shader.IsValid() && !wi::renderer::LoadShader(ShaderStage::CS,shader,"araFilmCS.cso"))) continue;
        auto& image=t->resource.GetTexture();
        auto& data=p.shown->data;
        auto room=device->AllocateGPU(data.size(),cmd);
        if (!room.data) continue;
        std::memcpy(room.data,data.data(),data.size());
        Push push{uint32_t(room.offset),uint32_t(p.shown->width),uint32_t(p.shown->height),uint32_t(film::Picture::row(p.shown->width)),uint32_t(film::Picture::row((p.shown->width+1)/2)),p.film->turn,p.film->matrix,p.film->full};
        device->EventBegin("Film",cmd);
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

ARA uint32_t ara_film_open(const char* path,int loop,int wait,AraFilm* about) {
    auto f=std::make_shared<film::Film>();
    std::string error;
    if (!f->open(path,loop!=0,wait!=0,error)) {fail(error);return 0;}
    if (!f->warning.empty()) log_line(f->warning,wi::backlog::LogLevel::Warning);
    *about={f->width,f->height,f->turn,f->aspect,f->rate,f->length,f->has_sound()};
    size_t id=1;
    while (id<films.size() && films[id].film) ++id;
    if (id==films.size()) films.emplace_back();
    films[id]={};
    films[id].film=std::move(f);
    return uint32_t(id);
}
ARA int ara_film_show(uint32_t id,double time,uint32_t canvas) {
    auto* p=find(id);
    if (!p) return -1;
    auto now=p->film->at(time);
    if (now && (now!=p->shown || canvas!=p->canvas)) {p->shown=now;p->canvas=canvas;p->fresh=true;}
    return p->shown?p->shown->number:-1;
}
ARA void ara_film_seek(uint32_t id,double time) {if (auto* p=find(id)) p->film->seek(time);}
ARA uint32_t ara_film_play(uint32_t id,const AraVoice* voice) {auto* p=find(id);return p && p->film->has_sound()?play_pipe(voice,p->film->pipe):0;}
ARA double ara_film_heard(uint32_t id,uint32_t voice) {auto* p=find(id);return p?heard_from(voice,*p->film->pipe):-1;}
ARA void ara_film_close(uint32_t id) {if (auto* p=find(id)) *p={};}
