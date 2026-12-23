// What sound goes through on its way out: filters, compressor, distortion, pitch, echo, reverb, loudness and the limiter.
// Everything works in place on interleaved stereo at 48 kHz.
#pragma once
#include "api.h"
#include <algorithm>
#include <cmath>
#include <cstring>
#include <memory>
#include <vector>

namespace ara {
constexpr int rate=48000,block=256;
constexpr float pi=3.14159265f;
inline float db(float x) {return 20*std::log10(std::max(x,1e-7f));}
inline float ratio(float decibel) {return std::pow(10.f,decibel/20);}
// How far a value gets towards its target in n samples when it needs about this many seconds.
inline float reach(float seconds,int n=1) {return 1-std::exp(-float(n)/(std::max(1e-5f,seconds)*rate));}

// A state variable filter after Andrew Simper. It stays calm while its frequency moves.
struct Filter {
    float a1=1,a2=0,a3=0,m0=1,m1=0,m2=0,s1[2]{},s2[2]{};
    void solve(float g,float k) {a1=1/(1+g*(g+k));a2=g*a1;a3=g*a2;}
    static float warp(float hz) {return std::tan(pi*std::clamp(hz,5.f,rate*.49f)/rate);}
    void low(float hz,float q=.7071f) {solve(warp(hz),1/q);m0=0;m1=0;m2=1;}
    void high(float hz,float q=.7071f) {solve(warp(hz),1/q);m0=1;m1=-1/q;m2=-1;}
    void bell(float hz,float gain,float q) {float a=std::pow(10.f,gain/40),k=1/(q*a);solve(warp(hz),k);m0=1;m1=k*(a*a-1);m2=0;}
    void low_shelf(float hz,float gain) {float a=std::pow(10.f,gain/40),k=1.4142f;solve(warp(hz)/std::sqrt(a),k);m0=1;m1=k*(a-1);m2=a*a-1;}
    void high_shelf(float hz,float gain) {float a=std::pow(10.f,gain/40),k=1.4142f;solve(warp(hz)*std::sqrt(a),k);m0=a*a;m1=k*(1-a)*a;m2=1-a*a;}
    float run(float x,int side) {
        float v3=x-s2[side],v1=a1*s1[side]+a2*v3,v2=s2[side]+a2*s1[side]+a3*v3;
        s1[side]=2*v1-s1[side]+1e-20f;s2[side]=2*v2-s2[side];
        return m0*x+m1*v1+m2*v2;
    }
    void run(float* x,int n) {for (int i=0;i<n;++i) {x[i*2]=run(x[i*2],0);x[i*2+1]=run(x[i*2+1],1);}}
    void rest() {s1[0]=s1[1]=s2[0]=s2[1]=0;}
};

// Moves the pitch and keeps the length. Reads a delay line faster or slower and jumps back where the wave looks the same.
struct Shifter {
    static constexpr int size=1<<14,window=1440,fade=480;
    std::vector<float> line=std::vector<float>(size*2);
    int at=0,fading=0;
    double delay=window*1.5,old=0;
    float read(double d,int side) const {
        double p=double(at)-d+size;
        int i=int(p);
        float f=float(p-i);
        auto get=[&](int n) {return line[size_t(((i+n)&(size-1))*2+side)];};
        float a=get(-1),b=get(0),c=get(1),e=get(2);
        return (((.5f*(e-a)+1.5f*(b-c))*f+a-2.5f*b+2*c-.5f*e)*f+.5f*(c-a))*f+b;
    }
    // The delay near the wanted one at which the wave continues best.
    double match(double from,double want) const {
        auto get=[&](int d) {auto n=size_t((at-d)&(size-1))*2;return line[n]+line[n+1];};
        float here[64];
        for (int k=0;k<64;++k) here[k]=get(int(from)+k*6);
        auto fit=[&](int o) {
            float same=1e-9f,power=1e-9f;
            for (int k=0;k<64;++k) {float b=get(int(want)+o+k*6);same+=here[k]*b;power+=b*b;}
            return same/std::sqrt(power);
        };
        int best=0;
        float top=-1e9f;
        for (int o=-480;o<=480;o+=3) if (float f=fit(o);f>top) {top=f;best=o;}
        for (int o=best-2,end=best+2;o<=end;++o) if (float f=fit(o);f>top) {top=f;best=o;}
        // Between samples, where the three best points say the top is
        float a=fit(best-1),b=fit(best+1),bend=a-2*top+b;
        return want-(want-int(want))+(from-int(from))+best+(bend<0?std::clamp(.5f*(a-b)/bend,-.5f,.5f):0);
    }
    void run(float* x,int n,float speed) {
        for (int i=0;i<n;++i) {
            line[size_t(at*2)]=x[i*2];line[size_t(at*2+1)]=x[i*2+1];
            double drift=1-double(speed);
            for (int s=0;s<2;++s) {
                float y=read(delay,s);
                if (fading>0) {float w=float(fading)/fade;w=w*w*(3-2*w);y+=(read(old,s)-y)*w;}
                x[i*2+s]=y;
            }
            at=(at+1)&(size-1);
            delay+=drift;old+=drift;
            if (fading>0) --fading;
            else if (delay<fade*std::max(0.f,speed-1)+520 || delay>window*2+520) {old=delay;delay=match(delay,window+(drift<0?window:0)+520);fading=fade;}
        }
    }
};

// Repeats that get darker and wander from side to side.
struct Echo {
    static constexpr int size=1<<17; // 2.7 seconds
    std::vector<float> line=std::vector<float>(size*2);
    int at=0;
    float delay=0,low[2]{};
    float read(float d,int side) const {
        float p=float(at)-d+size;
        int i=int(p);
        float f=p-float(i);
        return line[size_t((i&(size-1))*2+side)]*(1-f)+line[size_t(((i+1)&(size-1))*2+side)]*f;
    }
    void run(float* x,int n,float seconds,float repeat,float level) {
        float want=std::clamp(seconds*rate,64.f,float(size-block-8)),glide=reach(.12f);
        if (delay<=0) delay=want;
        for (int i=0;i<n;++i) {
            delay+=(want-delay)*glide;
            float l=read(delay,0),r=read(delay,1);
            low[0]+=(l-low[0])*.45f;low[1]+=(r-low[1])*.45f;
            // Crossing over makes them bounce between the ears.
            line[size_t(at*2)]=x[i*2]*.75f+x[i*2+1]*.25f+low[1]*repeat+1e-20f;
            line[size_t(at*2+1)]=low[0]*repeat+x[i*2+1]*.1f+1e-20f;
            at=(at+1)&(size-1);
            x[i*2]+=l*level;x[i*2+1]+=r*level;
        }
    }
};

inline AraEffects plain() {AraEffects e{};e.low=20000;e.high=10;e.echo_time=.35f;e.echo_repeat=.4f;return e;}
inline bool same(const AraEffects& a,const AraEffects& b) {return !std::memcmp(&a,&b,sizeof a);}

// One row of effects. What is not used costs nothing.
struct Chain {
    static constexpr int piece=64;
    AraEffects now=plain(),want=plain();
    Filter low,high,bass,middle,treble;
    std::unique_ptr<Echo> echo;
    std::unique_ptr<Shifter> shifter;
    float level=0,held[2]{},pitched=0;
    float reduction=0;      // of the compressor, in dB
    bool low_on=false,fresh=true;
    // Memory comes from here, on the thread of the game, never while mixing.
    void set(const AraEffects& e) {
        want=e;
        want.low=std::clamp(e.low,20.f,20000.f);want.high=std::clamp(e.high,10.f,18000.f);
        want.echo_repeat=std::clamp(e.echo_repeat,0.f,.95f);want.pitch=std::clamp(e.pitch,-24.f,24.f);
        if (want.echo>0 && !echo) echo=std::make_unique<Echo>();
        if (want.pitch!=0 && !shifter) shifter=std::make_unique<Shifter>();
    }
    bool idle() const {return same(now,want) && now.gain==0 && now.low>=19900 && now.high<=11 && now.bass==0 && now.middle==0 && now.treble==0 && now.squeeze==0 && now.drive==0 && now.echo==0 && now.pitch==0;}
    // How long it goes on sounding after the last sample went in.
    float tail() const {return now.echo>0 || want.echo>0?std::min(12.f,now.echo_time*std::log(.001f)/std::log(std::clamp(now.echo_repeat,.05f,.95f))+now.echo_time):shifter?.1f:.02f;}
    static float toward(float a,float b,float k,float close) {float v=a+(b-a)*k;return std::abs(b-v)<close?b:v;}
    void glide(float k) {
        now.gain=toward(now.gain,want.gain,k,.01f);
        now.low=std::exp(toward(std::log(now.low),std::log(want.low),k,.002f));if (std::abs(now.low-want.low)<want.low*.003f) now.low=want.low;
        now.high=std::exp(toward(std::log(now.high),std::log(want.high),k,.002f));if (std::abs(now.high-want.high)<want.high*.003f) now.high=want.high;
        now.bass=toward(now.bass,want.bass,k,.01f);now.middle=toward(now.middle,want.middle,k,.01f);now.treble=toward(now.treble,want.treble,k,.01f);
        now.squeeze=toward(now.squeeze,want.squeeze,k,.002f);now.drive=toward(now.drive,want.drive,k,.002f);
        now.echo=toward(now.echo,want.echo,k,.002f);now.echo_repeat=toward(now.echo_repeat,want.echo_repeat,k,.002f);now.echo_time=want.echo_time;
        now.reverb=toward(now.reverb,want.reverb,k,.002f);now.pitch=toward(now.pitch,want.pitch,k,.01f);
    }
    void run(float* x,int frames) {
        if (fresh) {now=want;fresh=false;}
        for (int from=0;from<frames;from+=piece) step(x+from*2,std::min(piece,frames-from));
    }
    void step(float* x,int n) {
        float before=now.gain;
        if (!same(now,want)) glide(reach(.03f,n));
        if (now.high>11) {high.high(now.high);high.run(x,n);} else high.rest();
        if (now.low<19900) {
            low.low(now.low);
            if (!low_on) {low.s2[0]=x[0];low.s2[1]=x[1];low.s1[0]=low.s1[1]=0;} // no click when it starts
            low.run(x,n);
        }
        low_on=now.low<19900;
        if (now.bass!=0) {bass.low_shelf(220,now.bass);bass.run(x,n);} else bass.rest();
        if (now.middle!=0) {middle.bell(1100,now.middle,.7f);middle.run(x,n);} else middle.rest();
        if (now.treble!=0) {treble.high_shelf(4200,now.treble);treble.run(x,n);} else treble.rest();
        if (now.squeeze>0) squeeze(x,n);
        if (now.drive>0) drive(x,n);
        if (now.pitch!=0) {if (shifter) shifter->run(x,n,std::pow(2.f,now.pitch/12));}
        if (now.echo>0 && echo) echo->run(x,n,now.echo_time,now.echo_repeat,now.echo);
        if (before!=0 || now.gain!=0) {
            float g=ratio(before),s=(ratio(now.gain)-g)/float(n);
            for (int i=0;i<n;++i,g+=s) {x[i*2]*=g;x[i*2+1]*=g;}
        }
    }
    // The louder it gets, the more it is held back. Quiet parts come up a little, so the whole stays about as loud.
    void squeeze(float* x,int n) {
        static const float up=reach(.006f),down=reach(.16f);
        float line=-10-26*now.squeeze,slope=1-1/(1+5*now.squeeze),lift=-line*slope*.55f,knee=8;
        float g=0;
        for (int i=0;i<n;++i) {
            float p=std::max(std::abs(x[i*2]),std::abs(x[i*2+1]));
            level+=(p-level)*(p>level?up:down);
            if (!(i&7)) {
                float over=db(level)-line;
                reduction=over<=-knee/2?0:over>=knee/2?over*slope:(over+knee/2)*(over+knee/2)/(2*knee)*slope;
                g=ratio(lift-reduction);
            }
            x[i*2]*=g;x[i*2+1]*=g;
        }
    }
    // A soft clipper. The average of its curve between two samples is used, which keeps false tones out.
    void drive(float* x,int n) {
        float g=ratio(now.drive*36),back=ratio(-now.drive*14)/std::tanh(std::min(3.f,.5f*g)+.2f);
        auto area=[](float v) {v=std::abs(v);return v+std::log1p(std::exp(-2*v))-.69314718f;};
        for (int i=0;i<n;++i) for (int s=0;s<2;++s) {
            float v=x[i*2+s]*g,d=v-held[s];
            float y=std::abs(d)>1e-3f?(area(v)-area(held[s]))/d:std::tanh((v+held[s])*.5f);
            held[s]=v;x[i*2+s]=y*back;
        }
    }
};

// A hall made of sixteen delays that feed each other, after Jot. Each knows how much it must lose to fall silent in time, more in the treble than in the bass.
struct Hall {
    static constexpr int lines=16,size=1<<14;
    float seconds=1.2f,scale=.3f,dark=.4f; // time until it is 60 dB quieter, size 0 to 1, how much sooner treble dies
    std::vector<float> line=std::vector<float>(size*lines),early=std::vector<float>(size*2),diffuse=std::vector<float>(4096*8);
    int at=0,length[lines]{},spread[8]{},taps[2][8]{};
    float gain[lines]{},damp[lines]{},low[lines]{},tapped[2][8]{},turn=0;
    float feed=0,want=0;    // how much of the sound comes in here
    double quiet=1e9;       // seconds since something came in
    static int prime(int n) {
        n|=1;
        for (;;n+=2) {bool ok=true;for (int k=3;k*k<=n;k+=2) if (n%k==0) {ok=false;break;} if (ok) return n;}
    }
    void shape(float s,float size01,float d) {
        seconds=std::clamp(s,.1f,20.f);scale=std::clamp(size01,0.f,1.f);dark=std::clamp(d,0.f,1.f);
        float shortest=.0075f+.026f*scale,longest=.022f+.110f*scale;
        for (int i=0;i<lines;++i) {
            float l=shortest*std::pow(longest/shortest,(float(i)+.5f)/lines);
            length[i]=std::min(size-64,prime(int(l*rate)));
            float d0=std::pow(10.f,-3*float(length[i])/rate/seconds),d1=std::pow(10.f,-3*float(length[i])/rate/(seconds*(1-.88f*dark)));
            // One pole that loses d0 per round in the bass and d1 at 6 kHz
            float r=std::min(.9999f,d1/d0),c=std::cos(2*pi*6000/rate),q=r*r;
            float b=(1-q*c-std::sqrt(std::max(0.f,(1-q*c)*(1-q*c)-(1-q)*(1-q))))/(1-q+1e-9f);
            gain[i]=d0;damp[i]=std::clamp(b,0.f,.98f);
        }
        static constexpr float around[2][8]={{.13f,.21f,.33f,.42f,.56f,.67f,.83f,1},{.11f,.24f,.30f,.47f,.53f,.71f,.79f,.95f}};
        static constexpr float sign[2][8]={{1,-1,1,1,-1,1,-1,1},{-1,1,1,-1,1,1,-1,-1}};
        for (int s2=0;s2<2;++s2) for (int i=0;i<8;++i) {taps[s2][i]=int((.004f+.075f*scale)*around[s2][i]*rate)+20;tapped[s2][i]=sign[s2][i]*std::pow(.8f,float(i))*.45f;}
        static constexpr int blur[8]={211,337,523,797,229,353,557,769};
        for (int i=0;i<8;++i) spread[i]=int(float(blur[i])*(.6f+scale));
    }
    Hall() {shape(1.2f,.3f,.4f);}
    void clear() {std::fill(line.begin(),line.end(),0.f);std::fill(early.begin(),early.end(),0.f);std::fill(diffuse.begin(),diffuse.end(),0.f);std::fill(low,low+lines,0.f);}
    bool silent() const {return feed==0 && want==0 && quiet>seconds*1.3+.2;}
    void run(const float* in,float* out,int n) {
        const int mask=size-1;
        float glide=reach(.15f),heard=0,predelay=(.002f+.02f*scale)*rate;
        // Two of the delays breathe a little, which keeps the tail from ringing like metal.
        turn+=2*pi*.35f*float(n)/rate;if (turn>2*pi) turn-=2*pi;
        float wave[4]={std::sin(turn),std::cos(turn),std::sin(turn+2.1f),std::cos(turn+2.1f)};
        float late=std::sqrt(1-std::min(.999f,gain[lines/2]*gain[lines/2]))*1.05f; // as loud for long tails as for short ones
        for (int i=0;i<n;++i) {
            feed+=(want-feed)*glide;
            float x[2]={in[i*2]*feed,in[i*2+1]*feed};
            heard=std::max(heard,std::abs(x[0])+std::abs(x[1]));
            early[size_t((at&mask)*2)]=x[0];early[size_t((at&mask)*2+1)]=x[1];
            float wet[2]{},into[2];
            for (int s=0;s<2;++s) {
                for (int k=0;k<8;++k) wet[s]+=early[size_t(((at-taps[s][k])&mask)*2+(k&1?1-s:s))]*tapped[s][k];
                float v=early[size_t(((at-int(predelay))&mask)*2+s)];
                for (int k=0;k<4;++k) {
                    float* d=&diffuse[size_t((s*4+k)*4096)];
                    float held=d[(at-spread[s*4+k])&4095],w=v-held*.62f;
                    d[at&4095]=w+1e-20f;v=held+w*.62f;
                }
                into[s]=v;
            }
            float r[lines];
            for (int k=0;k<lines;++k) {
                const float* d=&line[size_t(k*size)];
                float v;
                if (k%4==3) { // the ones that breathe
                    float p=float(at&mask)-float(length[k])-12-wave[k/4]*9+size;
                    int j=int(p);float f=p-float(j);
                    v=d[j&mask]*(1-f)+d[(j+1)&mask]*f;
                } else v=d[(at-length[k])&mask];
                low[k]=v*(1-damp[k])+low[k]*damp[k];
                r[k]=low[k]*gain[k];
            }
            for (int k=0;k<lines;++k) wet[k&1]+=r[k]*(k&2?-1.f:1.f)*late;
            // Everything goes back into everything else and nothing gets lost.
            for (int h=1;h<lines;h*=2) for (int a=0;a<lines;a+=h*2) for (int b=a;b<a+h;++b) {float u=r[b],w=r[b+h];r[b]=u+w;r[b+h]=u-w;}
            for (int k=0;k<lines;++k) line[size_t(k*size+(at&mask))]=r[k]*.25f+into[k&1]*(k&4?-.5f:.5f)+1e-20f;
            out[i*2]+=wet[0];out[i*2+1]+=wet[1];
            ++at;
        }
        quiet=heard>1e-5f?0:quiet+double(n)/rate;
    }
};

// Loudness as people hear it, by ITU-R BS.1770: 0.4 seconds for this moment, 3 seconds for a while, and the whole without its silences.
struct Loudness {
    Filter shelf,cut;
    double sum=0;
    int count=0;
    float steps[30]{};      // power of the last 30 tenths of a second
    int at=0;
    int histogram[700]{};   // -70 to 0 LUFS in tenths
    float moment=-70,recent=-70;
    Loudness() {shelf.high_shelf(1682,4);cut.high(38.1f,.5f);}
    static float loud(double power) {return power<1e-9?-70.f:float(-.691+10*std::log10(power));}
    void run(const float* x,int n) {
        for (int i=0;i<n;++i) {
            for (int s=0;s<2;++s) {float v=cut.run(shelf.run(x[i*2+s],s),s);sum+=double(v)*v;}
            if (++count<rate/10) continue;
            steps[at]=float(sum/count);at=(at+1)%30;sum=0;count=0;
            double a=0,b=0;
            for (float v:steps) b+=v;
            for (int k=1;k<=4;++k) a+=steps[(at-k+30)%30];
            moment=loud(a/4);recent=loud(b/30);
            int bin=int((moment+70)*10);
            if (bin>0) ++histogram[std::min(699,bin)];
        }
    }
    float whole() const {
        auto mean=[&](int from) {double p=0;long long c=0;for (int i=std::max(0,from);i<700;++i) {p+=histogram[i]*std::pow(10.,(i/10.-70+.05+.691)/10);c+=histogram[i];}return c?loud(p/double(c)):-70.f;};
        return mean(int((mean(0)-10+70)*10));
    }
    void reset() {std::fill(histogram,histogram+700,0);}
};

// Nothing gets past the ceiling. It sees two milliseconds ahead, so it can turn down before the peak and never has to cut it off.
struct Limiter {
    static constexpr int ahead=96,later=ahead+8,window=ahead+16; // the points between samples are only known a little later
    float ceiling=.891f;    // -1 dB
    float line[later*2]{},least[window]{},smooth[ahead]{},past[2][12]{};
    int at=0,at_least=0,at_line=0;
    float held=1,release=1;
    double total=ahead;
    float peak=0,reduction=0;
    float phase[3][12];
    Limiter() {
        for (auto& v:least) v=1;
        for (auto& v:smooth) v=1;
        // Three points between two samples, to see peaks that only appear after conversion
        for (int p=0;p<3;++p) {
            float sum=0;
            for (int k=0;k<12;++k) {float t=float(k)-5.5f+.5f-float(p+1)/4,w=.5f+.5f*std::cos(pi*t/6.5f);phase[p][k]=(std::abs(t)<1e-5f?1:std::sin(pi*t)/(pi*t))*w;sum+=phase[p][k];}
            for (auto& v:phase[p]) v/=sum;
        }
    }
    float seen(float v,int s) {
        std::memmove(past[s]+1,past[s],sizeof(float)*11);past[s][0]=v;
        float top=std::abs(v);
        if (top>ceiling*.5f) for (auto& f:phase) {float y=0;for (int k=0;k<12;++k) y+=past[s][k]*f[k];top=std::max(top,std::abs(y));}
        return top;
    }
    void run(float* x,int n) {
        static const float back=reach(.12f);
        float top=0,worst=1;
        for (int i=0;i<n;++i) {
            float p=std::max(seen(x[i*2],0),seen(x[i*2+1],1));
            float want=p>ceiling?ceiling/p:1;
            // The least of the last two milliseconds, then its average over as long: it arrives in time and without a corner.
            least[at_least]=want;at_least=(at_least+1)%window;
            float low=want;
            if (want>held) for (float v:least) low=std::min(low,v);
            held=low;
            release=low<release?low:release+(low-release)*back;
            total+=double(release)-smooth[at];smooth[at]=release;at=(at+1)%ahead;
            float g=std::min(1.f,float(total/ahead));
            float l=line[at_line*2],r=line[at_line*2+1];
            line[at_line*2]=x[i*2];line[at_line*2+1]=x[i*2+1];at_line=(at_line+1)%later;
            x[i*2]=std::clamp(l*g,-ceiling,ceiling);x[i*2+1]=std::clamp(r*g,-ceiling,ceiling);
            top=std::max({top,std::abs(x[i*2]),std::abs(x[i*2+1])});worst=std::min(worst,g);
        }
        peak=std::max(peak*.97f,top);reduction=std::max(-db(worst),reduction*.97f);
    }
};
} // namespace ara
