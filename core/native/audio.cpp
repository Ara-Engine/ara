// A 48 kHz stereo mixer: 3D voices with ear delay, Doppler and air absorption, buses, reverb and a limiter.
// The device pulls it live. Films and tests pull the same mix through ara_audio_render.
#include "ara.hpp"
#define STB_VORBIS_HEADER_ONLY
#include "Utility/stb_vorbis.c"
#undef STB_VORBIS_HEADER_ONLY
#define MA_NO_ENCODING
#define MA_NO_ENGINE
#define MA_NO_NODE_GRAPH
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_GENERATION
#define MA_API static
#define MINIAUDIO_IMPLEMENTATION
#include "Utility/miniaudio.h"
#include <array>
#include <memory>

namespace ara {
constexpr int rate=48000,max_voices=512,max_mixed=128,buses=16,block=256;

struct Sound {
    std::vector<int16_t> data;
    int channels=1;
    int64_t frames=0;
    float pitch=1;                      // source rate over ours
    std::atomic<bool> ready{false};
};
struct Voice {
    uint32_t id=0;
    std::shared_ptr<Sound> sound;
    AraVoice set{};
    double at=0;
    float left=0,right=0,pitch=1,damp=0,send=0; // current values, ramped towards the target each block
    float delay_left=0,delay_right=0;
    float low_left=0,low_right=0;
    float fade=1,fade_step=0;
    bool fresh=true;
};
struct Bus {float gain=1,target=1,damp=0,target_damp=0,low_left=0,low_right=0;};

static std::mutex lock;
static std::vector<std::shared_ptr<Sound>> sounds(1);
static std::array<Voice,max_voices> voices;
static std::array<Bus,buses> bus;
static uint32_t next_voice=1;
static vec3 ear{},ear_velocity{};
static quat ear_turn{0,0,0,1};
static bool paused=false;
static bool device_open=false;
static ma_device device;
static float limiter=1;

// ---- reverb: eight damped combs into four diffusers per side
struct Reverb {
    struct Comb {std::vector<float> line; size_t at=0; float low=0;};
    struct Pass {std::vector<float> line; size_t at=0;};
    Comb comb[2][8];
    Pass pass[2][4];
    float feedback=.8f,damping=.3f,wet=.25f;
    Reverb() {
        static constexpr int c[]={1215,1293,1390,1476,1548,1623,1695,1760},a[]={605,480,371,245};
        for (int s=0;s<2;++s) {
            for (int i=0;i<8;++i) comb[s][i].line.assign(size_t(c[i]+s*25),0);
            for (int i=0;i<4;++i) pass[s][i].line.assign(size_t(a[i]+s*25),0);
        }
    }
    float run(int side,float in) {
        float sum=0;
        for (auto& c:comb[side]) {
            float v=c.line[c.at];
            c.low=v+(c.low-v)*damping;
            c.line[c.at]=in+c.low*feedback+1e-20f;
            if (++c.at==c.line.size()) c.at=0;
            sum+=v;
        }
        sum*=.125f;
        for (auto& p:pass[side]) {
            float v=p.line[p.at],out=v-sum;
            p.line[p.at]=sum+v*.5f;
            if (++p.at==p.line.size()) p.at=0;
            sum=out;
        }
        return sum;
    }
};
static Reverb room;

static float length(vec3 v) {return std::sqrt(v.x*v.x+v.y*v.y+v.z*v.z);}
static vec3 unrotate(quat q,vec3 v) {
    vec3 u{-q.x,-q.y,-q.z};
    vec3 t{2*(u.y*v.z-u.z*v.y),2*(u.z*v.x-u.x*v.z),2*(u.x*v.y-u.y*v.x)};
    return {v.x+q.w*t.x+u.y*t.z-u.z*t.y,v.y+q.w*t.y+u.z*t.x-u.x*t.z,v.z+q.w*t.z+u.x*t.y-u.y*t.x};
}

struct Target {float left,right,pitch,damp,delay_left,delay_right,loudness;};
static Target aim(const AraVoice& v) {
    Target t{};
    if (!v.spatial) {
        float p=std::clamp(v.pan,-1.f,1.f);
        t={v.gain*std::min(1.f,1-p),v.gain*std::min(1.f,1+p),v.pitch,v.lowpass,0,0,v.gain};
        return t;
    }
    vec3 to{v.position.x-ear.x,v.position.y-ear.y,v.position.z-ear.z};
    float d=length(to),near_range=std::max(.1f,v.near_range),range=std::max(near_range+.1f,v.range);
    float far_fade=std::clamp((range-d)/(range*.25f),0.f,1.f);
    float gain=v.gain*near_range/std::max(near_range,d)*far_fade*far_fade*(3-2*far_fade);
    vec3 local=unrotate(ear_turn,to);
    // Sources inside the near range surround the listener instead of snapping between ears.
    float spread=std::clamp(d/near_range,0.f,1.f),side=d>1e-4f?local.x/d*spread:0,front=d>1e-4f?local.z/d*spread:1;
    float angle=(side*.8f+1)*.25f*3.14159265f;
    t.left=gain*std::cos(angle)*1.25f;
    t.right=gain*std::sin(angle)*1.25f;
    t.delay_left=side>0?side*31:0;      // about 0.65 ms across the head
    t.delay_right=side<0?-side*31:0;
    float behind=std::max(0.f,-front)*.22f,air=std::min(.75f,d/std::max(60.f,range)*.7f);
    t.damp=1-(1-std::clamp(v.lowpass,0.f,1.f))*(1-behind)*(1-air);
    float closing=d>.5f?((v.velocity.x-ear_velocity.x)*to.x+(v.velocity.y-ear_velocity.y)*to.y+(v.velocity.z-ear_velocity.z)*to.z)/d:0;
    t.pitch=v.pitch*std::clamp(343/(343+std::clamp(closing,-170.f,340.f)),.5f,2.f);
    t.loudness=gain;
    return t;
}
// 0 leaves the signal alone, 1 keeps only the lowest rumble.
static float pole(float damp) {return damp<=.001f?1:1-std::exp(-2*3.14159265f*20000*std::pow(.008f,std::clamp(damp,0.f,1.f))/rate);}

static float sample(const Sound& s,double at,int channel,bool loop) {
    auto i=int64_t(std::floor(at));
    float f=float(at-double(i));
    auto read=[&](int64_t n) {
        if (loop) {n%=s.frames;if (n<0) n+=s.frames;}
        else if (n<0 || n>=s.frames) return 0.f;
        return s.data[size_t(n*s.channels+channel)]*(1/32768.f);
    };
    float a=read(i-1),b=read(i),c=read(i+1),d=read(i+2);
    float c1=.5f*(c-a),c2=a-2.5f*b+2*c-.5f*d,c3=.5f*(d-a)+1.5f*(b-c);
    return ((c3*f+c2)*f+c1)*f+b;
}

static void mix(float* out,int frames) {
    static float dry[buses][block*2],send[block*2];
    std::memset(out,0,sizeof(float)*size_t(frames)*2);
    if (paused) return;
    std::memset(dry,0,sizeof dry);
    std::memset(send,0,sizeof send);
    struct Pick {float loudness; int voice; Target target;};
    static std::vector<Pick> picks;
    picks.clear();
    for (int i=0;i<max_voices;++i) {
        auto& v=voices[i];
        if (!v.id || !v.sound->ready) continue;
        auto t=aim(v.set);
        picks.push_back({t.loudness*v.fade,i,t});
    }
    std::sort(picks.begin(),picks.end(),[](const Pick& a,const Pick& b) {return a.loudness!=b.loudness?a.loudness>b.loudness:a.voice<b.voice;});
    float step=1.f/frames;
    for (size_t n=0;n<picks.size();++n) {
        auto& v=voices[picks[n].voice];
        auto t=picks[n].target;
        auto& s=*v.sound;
        if (v.fresh) {
            v.left=t.left;v.right=t.right;v.pitch=t.pitch;v.damp=t.damp;v.send=v.set.reverb;
            v.delay_left=t.delay_left;v.delay_right=t.delay_right;v.fresh=false;
        }
        bool audible=n<max_mixed && (t.loudness>1e-4f || v.left+v.right>1e-4f);
        double speed=v.pitch*s.pitch,speed_step=double(t.pitch-v.pitch)*s.pitch*step;
        if (!audible) v.at+=double(t.pitch)*s.pitch*frames;
        else {
            float l=v.left,r=v.right,dl=v.delay_left,dr=v.delay_right,w=v.send;
            float ls=(t.left-l)*step,rs=(t.right-r)*step,dls=(t.delay_left-dl)*step,drs=(t.delay_right-dr)*step,ws=(v.set.reverb-w)*step;
            float k=pole(v.damp),ks=(pole(t.damp)-k)*step;
            auto* to=dry[std::clamp(v.set.bus,0,buses-1)];
            bool loop=v.set.loop,wide=s.channels>1;
            for (int i=0;i<frames;++i) {
                float a=sample(s,v.at-dl*speed,0,loop),b=wide || dl!=dr?sample(s,v.at-dr*speed,wide?1:0,loop):a;
                v.low_left+=(a-v.low_left)*k;v.low_right+=(b-v.low_right)*k;
                float x=v.low_left*l*v.fade,y=v.low_right*r*v.fade;
                to[i*2]+=x;to[i*2+1]+=y;
                send[i*2]+=x*w;send[i*2+1]+=y*w;
                l+=ls;r+=rs;dl+=dls;dr+=drs;k+=ks;w+=ws;
                v.at+=speed;speed+=speed_step;
                v.fade=std::max(0.f,v.fade-v.fade_step);
            }
        }
        if (!audible) v.fade=std::max(0.f,v.fade-v.fade_step*frames);
        v.left=t.left;v.right=t.right;v.pitch=t.pitch;v.damp=t.damp;v.send=v.set.reverb;
        v.delay_left=t.delay_left;v.delay_right=t.delay_right;
        if (v.set.loop && s.frames) v.at=std::fmod(v.at,double(s.frames));
        if (v.fade<=0 || (!v.set.loop && v.at>=double(s.frames)+64)) {v.id=0;v.sound.reset();}
    }
    // Bus 0 is the master, the others feed it.
    for (int b=1;b<buses;++b) {
        auto& c=bus[b];
        float g=c.gain,gs=(c.target-g)*step,k=pole(c.damp),ks=(pole(c.target_damp)-k)*step;
        for (int i=0;i<frames;++i) {
            c.low_left+=(dry[b][i*2]-c.low_left)*k;c.low_right+=(dry[b][i*2+1]-c.low_right)*k;
            dry[0][i*2]+=c.low_left*g;dry[0][i*2+1]+=c.low_right*g;
            g+=gs;k+=ks;
        }
        c.gain=c.target;c.damp=c.target_damp;
    }
    auto& m=bus[0];
    float g=m.gain,gs=(m.target-g)*step,k=pole(m.damp),ks=(pole(m.target_damp)-k)*step;
    for (int i=0;i<frames;++i) {
        float in=(send[i*2]+send[i*2+1])*.5f;
        float l=dry[0][i*2]+room.run(0,in)*room.wet*3,r=dry[0][i*2+1]+room.run(1,in)*room.wet*3;
        m.low_left+=(l-m.low_left)*k;m.low_right+=(r-m.low_right)*k;
        l=m.low_left*g;r=m.low_right*g;
        float peak=std::max(std::abs(l),std::abs(r));
        float want=peak>.92f?.92f/peak:1;
        limiter=want<limiter?want:limiter+(want-limiter)*.00012f;
        out[i*2]=l*limiter;out[i*2+1]=r*limiter;
        g+=gs;k+=ks;
    }
    m.gain=m.target;m.damp=m.target_damp;
}
static void pull(float* out,int frames) {
    std::scoped_lock hold(lock);
    while (frames>0) {
        int n=std::min(frames,block);
        mix(out,n);
        out+=n*2;frames-=n;
    }
}

static bool decode(const std::string& path,Sound& s) {
    wi::vector<uint8_t> file;
    if (!wi::helper::FileRead(path,file)) return false;
    if (file.size()>4 && !std::memcmp(file.data(),"OggS",4)) {
        int channels=0,source=0;
        short* data=nullptr;
        int n=stb_vorbis_decode_memory(file.data(),int(file.size()),&channels,&source,&data);
        if (n<=0) return false;
        s.data.assign(data,data+size_t(n)*channels);
        free(data);
        s.channels=channels;s.frames=n;s.pitch=float(source)/rate;
        return true;
    }
    auto config=ma_decoder_config_init(ma_format_s16,0,0);
    ma_uint64 frames=0;
    void* data=nullptr;
    if (ma_decode_memory(file.data(),file.size(),&config,&frames,&data)!=MA_SUCCESS) return false;
    s.data.assign((int16_t*)data,(int16_t*)data+frames*config.channels);
    ma_free(data,nullptr);
    s.channels=int(config.channels);s.frames=int64_t(frames);s.pitch=float(config.sampleRate)/rate;
    return true;
}

void init_audio(bool open) {
    if (!open) return;
    auto config=ma_device_config_init(ma_device_type_playback);
    config.playback.format=ma_format_f32;
    config.playback.channels=2;
    config.sampleRate=rate;
    config.periodSizeInFrames=480;
    config.dataCallback=[](ma_device*,void* out,const void*,ma_uint32 frames) {pull((float*)out,int(frames));};
    if (ma_device_init(nullptr,&config,&device)!=MA_SUCCESS) {log_line("No audio device, continuing without sound",wi::backlog::LogLevel::Warning);return;}
    ma_device_start(&device);
    device_open=true;
}
void shutdown_audio() {
    if (device_open) ma_device_uninit(&device);
    device_open=false;
}
int active_voices() {
    std::scoped_lock hold(lock);
    return int(std::count_if(voices.begin(),voices.end(),[](const Voice& v) {return v.id!=0;}));
}
static Voice* find(uint32_t id) {
    for (auto& v:voices) if (v.id==id && id) return &v;
    return nullptr;
}
static wi::jobsystem::context decoding;
} // namespace ara
using namespace ara;

ARA uint32_t ara_sound_load(const char* path) {
    if (!wi::helper::FileExists(path)) {fail(std::string("Sound not found: ")+path);return 0;}
    auto s=std::make_shared<Sound>();
    std::string name=path;
    auto work=[s,name](wi::jobsystem::JobArgs) {
        if (!decode(name,*s)) log_line("Unreadable sound: "+name,wi::backlog::LogLevel::Error);
        s->ready=s->frames>0;
    };
    // Music decodes in the background while playing live. Offline mixes wait so that they repeat exactly.
    if (device_open && wi::helper::FileSize(name)>1<<20) {decoding.priority=wi::jobsystem::Priority::Low;wi::jobsystem::Execute(decoding,work);}
    else {
        work({});
        if (!s->ready) {fail("Unreadable sound: "+name);return 0;}
    }
    std::scoped_lock hold(lock);
    sounds.push_back(s);
    return uint32_t(sounds.size()-1);
}
ARA uint32_t ara_sound_create(const float* samples,int frames,int channels,int source) {
    auto s=std::make_shared<Sound>();
    s->channels=channels;s->frames=frames;s->pitch=float(source)/rate;
    s->data.resize(size_t(frames)*channels);
    for (size_t i=0;i<s->data.size();++i) s->data[i]=int16_t(std::clamp(samples[i],-1.f,1.f)*32767);
    s->ready=true;
    std::scoped_lock hold(lock);
    sounds.push_back(s);
    return uint32_t(sounds.size()-1);
}
ARA float ara_sound_length(uint32_t id) {
    std::scoped_lock hold(lock);
    if (!id || id>=sounds.size() || !sounds[id]->ready) return 0;
    return float(sounds[id]->frames)/(rate*sounds[id]->pitch);
}
ARA float ara_sound_loudness(uint32_t id,float at,float span) {
    std::scoped_lock hold(lock);
    if (!id || id>=sounds.size() || !sounds[id]->ready) return 0;
    auto& s=*sounds[id];
    const float per=rate*s.pitch;
    int64_t from=std::max<int64_t>(0,int64_t((at-span/2)*per)),to=std::min(s.frames,int64_t((at+span/2)*per));
    double sum=0;
    for (int64_t f=from;f<to;++f) {float v=s.data[size_t(f*s.channels)]*(1/32768.f);sum+=v*v;}
    return to>from?float(std::sqrt(sum/double(to-from))):0;
}
ARA uint32_t ara_voice_play(const AraVoice* set) {
    std::scoped_lock hold(lock);
    if (!set->sound || set->sound>=sounds.size()) return 0;
    Voice* slot=nullptr;
    for (auto& v:voices) if (!v.id) {slot=&v;break;}
    if (!slot) {
        // Steal the quietest one-shot.
        float quiet=1e9f;
        for (auto& v:voices) if (!v.set.loop) {float l=aim(v.set).loudness;if (l<quiet) {quiet=l;slot=&v;}}
        if (!slot || quiet>aim(*set).loudness) return 0;
    }
    *slot={};
    slot->id=next_voice++;
    if (!next_voice) next_voice=1;
    slot->sound=sounds[set->sound];
    slot->set=*set;
    slot->at=double(set->start)*rate*slot->sound->pitch;
    return slot->id;
}
ARA void ara_voice_set(uint32_t id,const AraVoice* set) {
    std::scoped_lock hold(lock);
    if (auto* v=find(id)) {auto sound=v->set.sound;v->set=*set;v->set.sound=sound;}
}
ARA void ara_voice_stop(uint32_t id,float fade) {
    std::scoped_lock hold(lock);
    float step=1/(std::max(.004f,fade)*rate);
    if (!id) for (auto& v:voices) v.fade_step=step;
    else if (auto* v=find(id)) v->fade_step=step;
}
ARA int ara_voice_active(uint32_t id) {std::scoped_lock hold(lock);return find(id)!=nullptr;}
ARA void ara_bus(int index,float gain,float lowpass) {
    std::scoped_lock hold(lock);
    if (index<0 || index>=buses) return;
    bus[size_t(index)].target=gain;bus[size_t(index)].target_damp=lowpass;
}
ARA void ara_listener(vec3 position,quat rotation,vec3 velocity) {
    std::scoped_lock hold(lock);
    ear=position;ear_turn=rotation;ear_velocity=velocity;
}
ARA void ara_reverb(float size,float damping,float wet) {
    std::scoped_lock hold(lock);
    room.feedback=.7f+std::clamp(size,0.f,1.f)*.28f;room.damping=std::clamp(damping,0.f,1.f)*.8f;room.wet=wet;
}
ARA void ara_audio_pause(int value) {std::scoped_lock hold(lock);paused=value;}
ARA int ara_audio_render(float* stereo,int frames) {
    if (device_open) return 0;
    pull(stereo,frames);
    return frames;
}
