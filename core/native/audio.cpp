// A 48 kHz stereo mixer: 3D voices with ear delay, Doppler, air and walls, groups with effects that make room for each other, a hall and a limiter.
// The device pulls it live. Films and tests pull the same mix through ara_audio_render.
#include "ara.hpp"
#include "effects.hpp"
#include "pipe.hpp"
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

namespace ara {
constexpr int max_voices=512,max_mixed=128,buses=16;

// Short ones lie decoded in memory. Long ones stay compressed and are decoded while they play.
struct Sound {
    std::vector<int16_t> data;
    std::vector<uint8_t> file;
    int channels=1;
    int64_t frames=0;
    float pitch=1;                      // source rate over ours
    int copies=16;
    std::atomic<bool> ready{false};
};
struct Stream {
    std::shared_ptr<video::Pipe> pipe;   // instead of a file
    static constexpr int size=1<<13;
    std::shared_ptr<Sound> sound;
    stb_vorbis* ogg=nullptr;
    ma_decoder other{};
    bool open=false,loop=false,done=false;
    std::vector<float> ring;
    int64_t begin=0,end=0;              // frames held, counted on through the loops
    Stream(std::shared_ptr<Sound> s,bool l,int64_t from):sound(std::move(s)),loop(l),ring(size_t(size)*sound->channels) {
        auto& f=sound->file;
        if (!std::memcmp(f.data(),"OggS",4)) {
            int error=0;
            ogg=stb_vorbis_open_memory(f.data(),int(f.size()),&error,nullptr);
            open=ogg!=nullptr;
            if (open && from>0) stb_vorbis_seek(ogg,unsigned(from));
        } else {
            auto config=ma_decoder_config_init(ma_format_f32,ma_uint32(sound->channels),0);
            open=ma_decoder_init_memory(f.data(),f.size(),&config,&other)==MA_SUCCESS;
            if (open && from>0) ma_decoder_seek_to_pcm_frame(&other,ma_uint64(from));
        }
        begin=end=from;
    }
    Stream(std::shared_ptr<Sound> s,std::shared_ptr<video::Pipe> p):pipe(std::move(p)),sound(std::move(s)),ring(size_t(size)*sound->channels) {}
    ~Stream() {if (ogg) stb_vorbis_close(ogg);else if (open) ma_decoder_uninit(&other);}
    int more(float* to,int frames) {
        if (ogg) return stb_vorbis_get_samples_float_interleaved(ogg,sound->channels,to,frames*sound->channels);
        ma_uint64 n=0;
        ma_decoder_read_pcm_frames(&other,to,ma_uint64(frames),&n);
        return int(n);
    }
    void need(int64_t upto) {
        bool again=false;
        while (end<upto) {
            int from=int(end&(size-1)),room=std::min(1024,size-from);
            float* to=&ring[size_t(from)*sound->channels];
            if (pipe && !done) {
                int n=pipe->hear(to,room=std::min(room,256));
                done=n<0;n=std::max(0,n);
                std::fill(to+n*2,to+room*2,0.f);
                end+=room;begin=std::max(begin,end-size);
                continue;
            }
            int n=open && !done?more(to,room):0;
            if (n<=0 && open && loop && !again) {again=true;if (ogg) stb_vorbis_seek_start(ogg);else ma_decoder_seek_to_pcm_frame(&other,0);continue;}
            if (n<=0) {done=true;n=room;std::fill(to,to+n*sound->channels,0.f);}
            else again=false;
            end+=n;begin=std::max(begin,end-size);
        }
    }
};
struct Voice {
    uint32_t id=0;
    std::shared_ptr<Sound> sound;
    std::unique_ptr<Stream> stream;
    std::unique_ptr<Chain> chain;
    AraVoice set{};
    double at=0;
    float left=0,right=0,pitch=1,damp=0,send=0; // current values, ramped towards the target each block
    float delay_left=0,delay_right=0;
    float low_left=0,low_right=0;
    float fade=1,fade_step=0;
    uint64_t stop=0,looked=0;           // when it starts to fade, and when it last looked for walls
    float wall=0,want_wall=0;
    float ringing=0;                    // seconds of echo left after the end
    bool fresh=true;
};
struct Bus {
    float gain=1,target=1,damp=0,target_damp=0,low[2]{},send_low[2]{};
    Chain chain;
    float ringing=0;
    float level=0,peak=0;               // how loud it is, for ducking and for those who look
    float duck=0;                       // dB
};
struct Duck {int bus,under; float by,above;};

static std::mutex lock;
static std::vector<std::shared_ptr<Sound>> sounds(1);
static std::array<Voice,max_voices> voices;
static std::array<Bus,buses> bus;
static std::vector<Duck> ducks;
static uint32_t next_voice=1;
struct Ear {vec3 at{},velocity{}; quat turn{0,0,0,1};};
static Ear ears[4];                     // one for everybody at this window
static int listening=1;
static uint64_t clock_now=0;
static bool paused=false;
static float hush=1;                    // 0 while paused
static bool device_open=false;
static ma_device device;
static Hall halls[2];
static int hall=0;                      // the one that is heard. The other one dies away in its own time.
static float wet=.25f,want_wet=.25f,room[3]={1.2f,.3f,.4f};
static uint64_t moved=0;
static int comfort=1;
static float leveled=0;                 // dB
static Chain night;
static Loudness loudness,before_limit;
static Limiter limiter;
static int heard=0,rays=0;
static uint32_t wall_mask=0,held=0;

static float length(vec3 v) {return std::sqrt(v.x*v.x+v.y*v.y+v.z*v.z);}
static vec3 unrotate(quat q,vec3 v) {
    vec3 u{-q.x,-q.y,-q.z};
    vec3 t{2*(u.y*v.z-u.z*v.y),2*(u.z*v.x-u.x*v.z),2*(u.x*v.y-u.y*v.x)};
    return {v.x+q.w*t.x+u.y*t.z-u.z*t.y,v.y+q.w*t.y+u.z*t.x-u.x*t.z,v.z+q.w*t.z+u.x*t.y-u.y*t.x};
}

static const Ear& nearest(vec3 p) {
    int best=0;
    float least=0;
    for (int i=0;i<listening;++i) {
        float d=length({p.x-ears[i].at.x,p.y-ears[i].at.y,p.z-ears[i].at.z});
        if (!i || d<least) {least=d;best=i;}
    }
    return ears[best];
}

struct Target {float left,right,pitch,damp,delay_left,delay_right,loudness,send;};
static Target aim(const AraVoice& v,float wall) {
    Target t{};
    if (!v.spatial) {
        float p=std::clamp(v.pan,-1.f,1.f);
        t={v.gain*std::min(1.f,1-p),v.gain*std::min(1.f,1+p),v.pitch,v.lowpass,0,0,v.gain,v.gain*v.reverb};
        return t;
    }
    auto& ear=nearest(v.position);
    vec3 to{v.position.x-ear.at.x,v.position.y-ear.at.y,v.position.z-ear.at.z};
    float d=length(to),near_range=std::max(.1f,v.near_range),range=std::max(near_range+.1f,v.range);
    float far_fade=std::clamp((range-d)/(range*.25f),0.f,1.f);
    far_fade*=far_fade*(3-2*far_fade);
    float drop=near_range/std::max(near_range,d),gain=v.gain*drop*far_fade*(1-.62f*wall);
    vec3 local=unrotate(ear.turn,to);
    // Sources inside the near range surround the listener instead of snapping between ears.
    float spread=std::clamp(d/near_range,0.f,1.f),side=d>1e-4f?local.x/d*spread:0,front=d>1e-4f?local.z/d*spread:1;
    float angle=(side*.8f+1)*.25f*pi;
    t.left=gain*std::cos(angle)*1.25f;
    t.right=gain*std::sin(angle)*1.25f;
    t.delay_left=side>0?side*31:0;      // about 0.65 ms across the head
    t.delay_right=side<0?-side*31:0;
    float behind=std::max(0.f,-front)*.22f,air=std::min(.75f,d/std::max(60.f,range)*.7f);
    t.damp=1-(1-std::clamp(v.lowpass,0.f,1.f))*(1-behind)*(1-air)*(1-.75f*wall);
    float closing=d>.5f?((v.velocity.x-ear.velocity.x)*to.x+(v.velocity.y-ear.velocity.y)*to.y+(v.velocity.z-ear.velocity.z)*to.z)/d:0;
    t.pitch=v.pitch*std::clamp(343/(343+std::clamp(closing,-170.f,340.f)),.5f,2.f);
    t.loudness=gain;
    // A room answers about as loud from everywhere, so what is far away is mostly echo.
    t.send=v.gain*std::sqrt(drop)*far_fade*(1-.3f*wall)*v.reverb;
    return t;
}
static float weight(const Voice& v,float loud) {return loud*v.fade*std::pow(2.f,v.set.priority);}
// 0 leaves the signal alone, 1 keeps only the lowest rumble.
static float pole(float damp) {return damp<=.001f?1:1-std::exp(-2*pi*20000*std::pow(.008f,std::clamp(damp,0.f,1.f))/rate);}

static float curve(float a,float b,float c,float d,float f) {
    float c1=.5f*(c-a),c2=a-2.5f*b+2*c-.5f*d,c3=.5f*(d-a)+1.5f*(b-c);
    return ((c3*f+c2)*f+c1)*f+b;
}
static float sample(const Sound& s,double at,int channel,bool loop) {
    auto i=int64_t(std::floor(at));
    float f=float(at-double(i));
    if (i>0 && i+2<s.frames) {
        auto* d=&s.data[size_t((i-1)*s.channels+channel)];
        int c=s.channels;
        return curve(d[0],d[c],d[2*c],d[3*c],f)*(1/32768.f);
    }
    auto read=[&](int64_t n) {
        if (loop) {n%=s.frames;if (n<0) n+=s.frames;}
        else if (n<0 || n>=s.frames) return 0.f;
        return s.data[size_t(n*s.channels+channel)]*(1/32768.f);
    };
    return curve(read(i-1),read(i),read(i+1),read(i+2),f);
}
static float sample(const Stream& s,double at,int channel) {
    auto i=int64_t(std::floor(at));
    float f=float(at-double(i));
    auto read=[&](int64_t n) {return n<s.begin || n>=s.end?0.f:s.ring[size_t(n&(Stream::size-1))*size_t(s.sound->channels)+size_t(channel)];};
    return curve(read(i-1),read(i),read(i+1),read(i+2),f);
}

static float dry[buses][block*2],send[buses][block*2];
static bool used[buses];

// One voice into its group. mixed is false for those that are too quiet to matter: they only move on.
static void mix(Voice& v,const Target& t,bool mixed,int frames) {
    auto& s=*v.sound;
    int from=v.set.when>clock_now?int(std::min<uint64_t>(v.set.when-clock_now,uint64_t(frames))):0;
    if (from==frames && v.fresh) return;
    float step=1.f/float(frames);
    float left=mixed?t.left:0,right=mixed?t.right:0,to_send=mixed?t.send:0;
    if (v.fresh) {v.left=left;v.right=right;v.pitch=t.pitch;v.damp=t.damp;v.send=to_send;v.delay_left=t.delay_left;v.delay_right=t.delay_right;v.fresh=false;}
    bool audible=left+right+to_send>1e-4f || v.left+v.right+v.send>1e-4f;
    double speed=v.pitch*s.pitch,speed_step=double(t.pitch-v.pitch)*s.pitch*step;
    int stop=v.stop?int(std::clamp<int64_t>(int64_t(v.stop)-int64_t(clock_now),0,frames)):0;
    if (v.stream) v.stream->need(int64_t(v.at+std::max(double(v.pitch),double(t.pitch))*s.pitch*frames)+4);
    if (!audible) {
        v.at+=double(t.pitch)*s.pitch*(frames-from);
        v.fade=std::max(0.f,v.fade-v.fade_step*float(frames-stop));
    } else {
        static float x[block*2];
        float dl=v.delay_left,dr=v.delay_right,dls=(t.delay_left-dl)*step,drs=(t.delay_right-dr)*step;
        bool loop=v.set.loop,wide=s.channels>1;
        std::fill(x,x+from*2,0.f);
        auto read=[&](auto& source) {
            for (int i=from;i<frames;++i) {
                float a=source(v.at-dl*speed,0);
                x[i*2]=a;x[i*2+1]=wide || dl!=dr?source(v.at-dr*speed,wide?1:0):a;
                dl+=dls;dr+=drs;v.at+=speed;speed+=speed_step;
            }
        };
        if (v.stream) {auto f=[&](double at,int c) {return sample(*v.stream,at,c);};read(f);}
        else {auto f=[&](double at,int c) {return sample(s,at,c,loop);};read(f);}
        if (v.chain) v.chain->run(x,frames);
        float l=v.left,r=v.right,w=v.send,ls=(left-l)*step,rs=(right-r)*step,ws=(to_send-w)*step;
        float k=pole(v.damp),ks=(pole(t.damp)-k)*step;
        int b=std::clamp(v.set.bus,0,buses-1);
        auto* to=dry[b];auto* back=send[b];
        used[b]=true;
        for (int i=0;i<frames;++i) {
            v.low_left+=(x[i*2]-v.low_left)*k;v.low_right+=(x[i*2+1]-v.low_right)*k;
            float a=v.low_left*v.fade,c=v.low_right*v.fade;
            to[i*2]+=a*l;to[i*2+1]+=c*r;
            back[i*2]+=a*w;back[i*2+1]+=c*w;
            l+=ls;r+=rs;k+=ks;w+=ws;
            if (i>=stop) v.fade=std::max(0.f,v.fade-v.fade_step);
        }
    }
    v.left=left;v.right=right;v.pitch=t.pitch;v.damp=t.damp;v.send=to_send;
    v.delay_left=t.delay_left;v.delay_right=t.delay_right;
    if (v.set.loop && s.frames && !v.stream) v.at=std::fmod(v.at,double(s.frames));
    bool over=!v.set.loop && v.at>=double(s.frames)+64;
    if (over && v.chain) {v.ringing+=float(frames)/rate;over=v.ringing>v.chain->tail();}
    if (v.fade<=0 || over) {v.id=0;v.sound.reset();v.stream.reset();v.chain.reset();}
}

// The room turned into another one: the new one starts to answer and the old one rings out.
static void move_room() {
    auto& h=halls[hall];
    bool other=std::abs(std::log(h.seconds/room[0]))>.08f || std::abs(h.scale-room[1])>.03f || std::abs(h.dark-room[2])>.05f;
    if (!other || (clock_now>0 && clock_now-moved<rate/3)) {h.want=1;return;}
    moved=clock_now;
    if (clock_now) {h.want=0;hall=1-hall;}
    auto& n=halls[hall];
    n.clear();n.shape(room[0],room[1],room[2]);
    n.feed=clock_now?0:1;n.want=1;
}

static void mix(float* out,int frames) {
    std::memset(out,0,sizeof(float)*size_t(frames)*2);
    if (paused && hush<=0) return;
    std::memset(dry,0,sizeof dry);
    std::memset(send,0,sizeof send);
    std::fill(used,used+buses,false);
    struct Pick {float loudness; int voice; Target target;};
    static std::vector<Pick> picks;
    picks.clear();
    float wall=reach(.09f,frames);
    for (int i=0;i<max_voices;++i) {
        auto& v=voices[i];
        if (!v.id || !v.sound->ready) continue;
        bool still=held>>std::clamp(v.set.bus,0,buses-1)&1;
        if (still && (v.fresh || v.left+v.right+v.send==0)) continue;
        v.wall=v.fresh?v.want_wall:v.wall+(v.want_wall-v.wall)*wall;
        auto t=aim(v.set,v.wall);
        if (still) t.left=t.right=t.send=0;
        picks.push_back({weight(v,t.loudness),i,t});
    }
    std::sort(picks.begin(),picks.end(),[](const Pick& a,const Pick& b) {return a.loudness!=b.loudness?a.loudness>b.loudness:a.voice<b.voice;});
    heard=0;
    for (size_t n=0;n<picks.size();++n) {
        bool mixed=n<max_mixed && picks[n].target.loudness>1e-4f; // the others move on in silence
        heard+=mixed;
        mix(voices[picks[n].voice],picks[n].target,mixed,frames);
    }
    // Bus 0 is the master, the others feed it.
    float step=1.f/float(frames);
    static float back[block*2];
    std::memset(back,0,sizeof back);
    for (int b=1;b<buses;++b) {
        auto& c=bus[b];
        c.ringing=used[b]?0:c.ringing+float(frames)/rate;
        if (!used[b] && c.ringing>c.chain.tail()) {c.level=c.peak=0;c.gain=c.target;c.damp=c.target_damp;c.chain.fresh=true;continue;}
        float duck=0;
        for (auto& d:ducks) if (d.bus==b) {float over=std::clamp((db(bus[d.under].level)-d.above)/9,0.f,1.f);duck=std::max(duck,d.by*over*over*(3-2*over));}
        float before=ratio(-c.duck);
        c.duck+=(duck-c.duck)*reach(duck>c.duck?.07f:.55f,frames);
        if (!c.chain.idle() || c.chain.fresh) c.chain.run(dry[b],frames);
        float g=c.gain*before,gs=(c.target*ratio(-c.duck)-g)*step,k=pole(c.damp),ks=(pole(c.target_damp)-k)*step;
        float k2=std::min(1.f,1-std::exp(-2*pi*c.chain.now.low/rate)),w=c.chain.now.reverb,top=0;
        double sum=0;
        if (c.chain.now.low>=19900) k2=1;
        for (int i=0;i<frames;++i) {
            for (int s=0;s<2;++s) {
                c.low[s]+=(dry[b][i*2+s]-c.low[s])*k;
                float x=c.low[s]*g;
                dry[0][i*2+s]+=x;
                c.send_low[s]+=(send[b][i*2+s]-c.send_low[s])*std::min(k,k2);
                back[i*2+s]+=c.send_low[s]*g+x*w;
                sum+=double(x)*x;top=std::max(top,std::abs(x));
            }
            g+=gs;k+=ks;
        }
        float level=float(std::sqrt(sum/(frames*2)));
        c.level+=(level-c.level)*reach(level>c.level?.012f:.18f,frames);
        c.peak=std::max(top,c.peak*.97f);
        c.gain=c.target;c.damp=c.target_damp;
    }
    move_room();
    static float answer[block*2];
    std::memset(answer,0,sizeof answer);
    for (auto& h:halls) if (!h.silent()) h.run(back,answer,frames);
    auto& m=bus[0];
    float w=wet;
    wet+=(want_wet-wet)*reach(.15f,frames);
    for (int i=0;i<frames*2;++i) out[i]=dry[0][i]+answer[i]*(w+(wet-w)*float(i/2)*step);
    if (!m.chain.idle() || m.chain.fresh) m.chain.run(out,frames);
    AraEffects quiet=plain();
    if (comfort==2) quiet.squeeze=.75f;
    night.set(quiet);
    if (!night.idle()) night.run(out,frames);
    // Ears tire of what stays loud. It is turned down slowly, and comes back even slower.
    float over=comfort?std::max(before_limit.recent+leveled-(comfort==2?-23.f:-17.f),before_limit.moment+leveled-(comfort==2?-19.f:-12.f)):0;
    float lower=std::clamp(over*.85f,0.f,40.f),before=ratio(-leveled);
    leveled+=(lower-leveled)*reach(lower>leveled?.5f:3.f,frames);
    float after=ratio(-leveled),h=hush;
    hush=std::clamp(hush+(paused?-1:1)*float(frames)/(rate*.02f),0.f,1.f);
    float g=m.gain*before*h,gs=(m.target*after*hush-g)*step,k=pole(m.damp),ks=(pole(m.target_damp)-k)*step;
    double sum=0;
    for (int i=0;i<frames;++i) {
        for (int s=0;s<2;++s) {
            m.low[s]+=(out[i*2+s]-m.low[s])*k;
            float x=m.low[s]*g;
            out[i*2+s]=std::isfinite(x)?x:0;
            sum+=double(x)*x;
        }
        g+=gs;k+=ks;
    }
    m.gain=m.target;m.damp=m.target_damp;
    before_limit.run(out,frames);
    limiter.run(out,frames);
    loudness.run(out,frames);
    m.level=float(std::sqrt(sum/(frames*2)));m.peak=limiter.peak;
    clock_now+=uint64_t(frames);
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
    constexpr int64_t longest=20;       // seconds that are worth decoding ahead
    wi::vector<uint8_t> file;
    if (!wi::helper::FileRead(path,file)) return false;
    if (file.size()>4 && !std::memcmp(file.data(),"OggS",4)) {
        int error=0;
        auto* ogg=stb_vorbis_open_memory(file.data(),int(file.size()),&error,nullptr);
        if (!ogg) return false;
        auto info=stb_vorbis_get_info(ogg);
        s.channels=std::min(2,info.channels);s.pitch=float(info.sample_rate)/rate;
        s.frames=stb_vorbis_stream_length_in_samples(ogg);
        if (s.frames>longest*info.sample_rate) s.file.assign(file.begin(),file.end());
        else {
            s.data.resize(size_t(s.frames)*size_t(s.channels));
            s.frames=stb_vorbis_get_samples_short_interleaved(ogg,s.channels,s.data.data(),int(s.data.size()));
            for (int n;(s.frames<int64_t(s.data.size())/s.channels) && (n=stb_vorbis_get_samples_short_interleaved(ogg,s.channels,s.data.data()+s.frames*s.channels,int(s.data.size()-size_t(s.frames*s.channels))))>0;) s.frames+=n;
        }
        stb_vorbis_close(ogg);
        return s.frames>0;
    }
    auto config=ma_decoder_config_init(ma_format_s16,0,0);
    ma_decoder decoder;
    if (ma_decoder_init_memory(file.data(),file.size(),&config,&decoder)!=MA_SUCCESS) return false;
    s.channels=int(decoder.outputChannels);s.pitch=float(decoder.outputSampleRate)/rate;
    if (s.channels>2) {ma_decoder_uninit(&decoder);config.channels=2;if (ma_decoder_init_memory(file.data(),file.size(),&config,&decoder)!=MA_SUCCESS) return false;s.channels=2;}
    ma_uint64 frames=0;
    ma_decoder_get_length_in_pcm_frames(&decoder,&frames);
    s.frames=int64_t(frames);
    if (s.frames>longest*decoder.outputSampleRate) s.file.assign(file.begin(),file.end());
    else {
        s.data.resize(size_t(frames)*size_t(s.channels));
        ma_uint64 n=0;
        ma_decoder_read_pcm_frames(&decoder,s.data.data(),frames,&n);
        s.frames=int64_t(n);
    }
    ma_decoder_uninit(&decoder);
    return s.frames>0;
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
// 0 when the ear sees it, 1 behind something thick. Sound bends around edges, so a way close by lets some of it pass.
static float between(vec3 from,const AraVoice& v,uint32_t mask,int& cast) {
    vec3 to{v.position.x-from.x,v.position.y-from.y,v.position.z-from.z};
    float d=length(to),short_of=std::max(1.f,std::min(v.near_range,d*.3f));
    if (d<short_of+.3f || d>v.range) return 0;
    AraHit hit;
    ++cast;
    if (!ara_ray(from,to,d-short_of,mask,v.ignore,&hit)) return 0;
    vec3 way{to.x/d,to.y/d,to.z/d};
    float flat=std::sqrt(way.x*way.x+way.z*way.z)+1e-4f;
    vec3 side{-way.z/flat,0,way.x/flat};
    float open=0,wide=std::clamp(d*.18f,1.2f,5.f);
    vec3 end{v.position.x-way.x*short_of,v.position.y-way.y*short_of,v.position.z-way.z*short_of};
    for (int i=0;i<4;++i) {
        // Through a point beside the middle, or above it
        float x=i==0?wide:i==1?-wide:0,y=i==2?wide:i==3?wide*2.2f:0;
        vec3 p{(from.x+end.x)/2+side.x*x,(from.y+end.y)/2+y,(from.z+end.z)/2+side.z*x},a{p.x-from.x,p.y-from.y,p.z-from.z},b{end.x-p.x,end.y-p.y,end.z-p.z};
        cast+=2;
        if (!ara_ray(from,a,length(a),mask,v.ignore,&hit) && !ara_ray(p,b,length(b),mask,v.ignore,&hit)) open+=1;
    }
    AraHit out;
    ++cast;
    float thick=3;
    if (ara_ray(from,to,d-short_of,mask,v.ignore,&hit) && ara_ray(end,{-way.x,-way.y,-way.z},d-short_of-hit.distance,mask,v.ignore,&out))
        thick=std::max(0.f,d-short_of-hit.distance-out.distance);
    return (.62f+.38f*std::min(1.f,thick/2))*(1-.19f*open);
}
static Voice* find(uint32_t id) {
    for (auto& v:voices) if (v.id==id && id) return &v;
    return nullptr;
}
} // namespace ara
using namespace ara;

ARA uint32_t ara_sound_load(const char* path) {
    if (!wi::helper::FileExists(path)) {fail(std::string("Sound not found: ")+path);return 0;}
    auto s=std::make_shared<Sound>();
    if (!decode(path,*s)) {fail(std::string("Unreadable sound: ")+path);return 0;}
    s->ready=true;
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
ARA void ara_sound_limit(uint32_t id,int copies) {
    std::scoped_lock hold(lock);
    if (id && id<sounds.size()) sounds[id]->copies=std::max(1,copies);
}
static uint32_t play(const AraVoice* set,std::shared_ptr<Sound> sound,std::shared_ptr<video::Pipe> pipe) {
    vec3 from;
    {std::scoped_lock hold(lock);from=nearest(set->position).at;}
    int cast=0;
    float wall=set->spatial && wall_mask?between(from,*set,wall_mask,cast):0;
    auto start=int64_t(double(set->start)*rate*sound->pitch);
    if (set->loop && sound->frames) start%=sound->frames;
    auto stream=pipe?std::make_unique<Stream>(sound,pipe):sound->file.empty()?nullptr:std::make_unique<Stream>(sound,set->loop!=0,start);
    std::scoped_lock hold(lock);
    float loud=aim(*set,wall).loudness*std::pow(2.f,set->priority);
    auto quietest=[&](bool same,int& count) {
        Voice* least=nullptr;
        for (auto& v:voices) if (v.id && !v.set.loop && !v.fade_step && (!same || v.sound==sound)) {
            ++count;
            if (!least || weight(v,aim(v.set,v.wall).loudness)<weight(*least,aim(least->set,least->wall).loudness)) least=&v;
        }
        return least;
    };
    int count=0;
    if (!set->loop) if (auto* least=quietest(true,count);count>=sound->copies) {
        if (weight(*least,aim(least->set,least->wall).loudness)>loud) return 0;
        least->fade_step=1/(.03f*rate);
    }
    Voice* slot=nullptr;
    for (auto& v:voices) if (!v.id) {slot=&v;break;}
    if (!slot) {
        slot=quietest(false,count);
        if (!slot || weight(*slot,aim(slot->set,slot->wall).loudness)>loud) return 0;
    }
    *slot={};
    slot->id=next_voice++;
    if (!next_voice) next_voice=1;
    slot->sound=sound;slot->stream=std::move(stream);
    slot->set=*set;
    slot->at=double(start);
    slot->want_wall=wall;slot->looked=clock_now;
    return slot->id;
}
ARA uint32_t ara_voice_play(const AraVoice* set) {
    std::shared_ptr<Sound> sound;
    {std::scoped_lock hold(lock);if (!set->sound || set->sound>=sounds.size()) return 0;sound=sounds[set->sound];}
    return play(set,sound,nullptr);
}
uint32_t ara::play_pipe(const AraVoice* set,const std::shared_ptr<video::Pipe>& pipe) {
    auto sound=std::make_shared<Sound>();
    sound->channels=2;sound->frames=int64_t(1)<<50;sound->pitch=float(pipe->rate)/rate;sound->ready=true;
    return play(set,sound,pipe);
}
// What the ear gets from it at this moment, as a time in the film.
double ara::heard_from(uint32_t id,video::Pipe& pipe) {
    std::scoped_lock hold(lock);
    auto* v=find(id);
    if (!v || !v->stream || v->stream->done || !device_open) return -1;
    std::scoped_lock hold2(pipe.lock);
    return std::max(pipe.from,pipe.from+(double(pipe.taken)-std::max(0.,double(v->stream->end)-v->at))/pipe.rate);
}
ARA void ara_voice_set(uint32_t id,const AraVoice* set) {
    std::scoped_lock hold(lock);
    if (auto* v=find(id)) {auto keep=v->set;v->set=*set;v->set.sound=keep.sound;v->set.when=keep.when;}
}
ARA void ara_voice_effects(uint32_t id,const AraEffects* effects) {
    std::unique_ptr<Chain> fresh;
    {std::scoped_lock hold(lock);auto* v=find(id);if (!v) return;if (!v->chain) fresh=std::make_unique<Chain>();}
    std::scoped_lock hold(lock);
    if (auto* v=find(id)) {if (!v->chain) v->chain=std::move(fresh);if (v->chain) v->chain->set(*effects);}
}
ARA void ara_voice_stop(uint32_t id,float fade,uint64_t when) {
    std::scoped_lock hold(lock);
    float step=1/(std::max(.004f,fade)*rate);
    if (!id) for (auto& v:voices) {v.fade_step=step;v.stop=when;}
    else if (auto* v=find(id)) {v->fade_step=step;v->stop=when;}
}
ARA int ara_voice_active(uint32_t id) {std::scoped_lock hold(lock);return find(id)!=nullptr;}
ARA float ara_voice_loud(uint32_t id) {
    std::scoped_lock hold(lock);
    auto* v=find(id);
    if (!v || !v->sound->frames) return 0;
    auto& s=*v->sound;
    int64_t at=int64_t(v->at),from=std::max<int64_t>(0,at-480);
    double sum=0;
    int n=0;
    for (int64_t i=from;i<at+960;i+=3) {
        float x=0;
        if (v->stream) {if (i<v->stream->begin || i>=v->stream->end) continue;x=v->stream->ring[size_t(i&(Stream::size-1))*s.channels];}
        else if (i<s.frames) x=float(s.data[size_t(i)*s.channels])/32768;
        else break;
        sum+=x*x;++n;
    }
    return n?std::min(1.f,float(std::sqrt(sum/n))*2.6f):0;
}
ARA float ara_voice_wall(uint32_t id) {std::scoped_lock hold(lock);auto* v=find(id);return v?v->want_wall:0;}
ARA void ara_bus(int index,float gain,float lowpass) {
    std::scoped_lock hold(lock);
    if (index<0 || index>=buses) return;
    bus[size_t(index)].target=gain;bus[size_t(index)].target_damp=lowpass;
}
ARA void ara_bus_effects(int index,const AraEffects* effects) {
    std::scoped_lock hold(lock);
    if (index>=0 && index<buses) bus[size_t(index)].chain.set(*effects);
}
ARA void ara_duck(int index,int under,float by,float above) {
    if (index<=0 || index>=buses || under<=0 || under>=buses) return;
    std::scoped_lock hold(lock);
    ducks.erase(std::remove_if(ducks.begin(),ducks.end(),[&](const Duck& d) {return d.bus==index && d.under==under;}),ducks.end());
    if (by>0) ducks.push_back({index,under,by,above});
}
ARA void ara_listener(int index,int count,vec3 position,quat rotation,vec3 velocity) {
    std::scoped_lock hold(lock);
    listening=std::clamp(count,1,4);
    ears[std::clamp(index,0,3)]={position,velocity,rotation};
}
// Ten times a second for each voice, the ones that waited longest first.
ARA void ara_walls(uint32_t mask) {
    constexpr int budget=8;
    struct Look {uint32_t id; AraVoice set; uint64_t looked; float wall; vec3 from;};
    static std::vector<Look> list;
    list.clear();
    {
        std::scoped_lock hold(lock);
        wall_mask=mask;
        for (auto& v:voices) if (v.id && v.set.spatial && v.set.gain>0 && clock_now-v.looked>=rate/10) list.push_back({v.id,v.set,v.looked,0,nearest(v.set.position).at});
    }
    if (list.size()>budget) {std::nth_element(list.begin(),list.begin()+budget,list.end(),[](const Look& a,const Look& b) {return a.looked<b.looked;});list.resize(budget);}
    int cast=0;
    if (mask) for (auto& l:list) l.wall=between(l.from,l.set,mask,cast);
    std::scoped_lock hold(lock);
    rays=cast;
    for (auto& l:list) if (auto* v=find(l.id)) {v->want_wall=l.wall;v->looked=clock_now;}
}
ARA void ara_reverb(float seconds,float size,float damping,float amount) {
    std::scoped_lock hold(lock);
    room[0]=std::clamp(seconds,.1f,20.f);room[1]=std::clamp(size,0.f,1.f);room[2]=std::clamp(damping,0.f,1.f);want_wet=std::max(0.f,amount);
}
ARA void ara_audio_comfort(int mode) {std::scoped_lock hold(lock);comfort=mode;}
ARA void ara_audio_pause(int value) {std::scoped_lock hold(lock);paused=value;}
ARA void ara_audio_hold(uint32_t groups) {std::scoped_lock hold(lock);held=groups;}
ARA uint64_t ara_audio_clock() {std::scoped_lock hold(lock);return clock_now;}
ARA void ara_audio_meter(int index,AraMeter* m) {
    std::scoped_lock hold(lock);
    auto& b=bus[size_t(std::clamp(index,0,buses-1))];
    *m={db(b.peak),db(b.level),loudness.moment,loudness.recent,loudness.whole(),limiter.reduction,leveled,b.duck,int(std::count_if(voices.begin(),voices.end(),[](const Voice& v) {return v.id!=0;})),heard,rays};
}
ARA int ara_audio_render(float* stereo,int frames) {
    if (device_open) return 0;
    pull(stereo,frames);
    return frames;
}
