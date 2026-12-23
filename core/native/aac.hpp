#pragma once
// Decodes AAC-LC, the sound inside nearly every MP4: one packet in, 1024 stereo frames out. More speakers are mixed to two.
// Of HE-AAC it plays the plain part, which lacks the highest tones. Written from ISO/IEC 14496-3, checked against ffmpeg.
#include "aac_tables.hpp"
#include <algorithm>
#include <cmath>
#include <complex>
#include <cstring>
#include <memory>
#include <vector>
namespace aac {
constexpr float pi=3.14159265358979f;
constexpr int rates[13]={96000,88200,64000,48000,44100,32000,24000,22050,16000,12000,11025,8000,7350};
struct Bits {
    const uint8_t* data;
    int size,at=0;                      // in bits
    uint32_t peek(int n) const {
        uint64_t v=0;
        for (int i=0;i<8;++i) {int b=(at>>3)+i;v=v<<8|(b*8<size?data[b]:0);}
        return n?uint32_t(v<<(at&7)>>(64-n)):0;
    }
    uint32_t get(int n) {auto v=peek(n);at+=n;return v;}
    bool over() const {return at>size;}
};
// Codes of up to ten bits come from a table, the rare longer ones are searched by their length.
struct Book {
    static constexpr int quick=10;
    const uint16_t* meaning;
    uint16_t fast[1<<quick]{};          // length in the low four bits
    uint32_t first[21]{};
    int begin[21]{};
    int read(Bits& b) const {
        auto v=b.peek(20);
        if (auto f=fast[v>>(20-quick)]) {b.at+=f&15;return f>>4;}
        for (int l=quick+1;l<=19;++l) {
            uint32_t code=v>>(20-l);
            if (int i=int(code-first[l]);code>=first[l] && i<begin[l+1]-begin[l]) {b.at+=l;return meaning[begin[l]+i];}
        }
        b.at=b.size+1;
        return 0;
    }
};
struct Tables {
    Book book[12];
    float power[8192],scale[512];
    float sine[1024],bell[1024],short_sine[128],short_bell[128];
    Tables() {
        const uint16_t* m=book_meanings;
        for (int k=0;k<12;++k) {
            auto& b=book[k];
            b.meaning=m;
            uint32_t code=0;
            int n=0;
            for (int l=1;l<=19;++l) {
                code<<=1;b.first[l]=code;b.begin[l]=n;
                for (int i=0;i<book_lengths[k][l-1];++i,++code,++n)
                    if (l<=Book::quick) for (uint32_t f=code<<(Book::quick-l);f<(code+1)<<(Book::quick-l);++f) b.fast[f]=uint16_t(m[n]<<4|l);
            }
            b.begin[20]=n;m+=n;
        }
        for (int i=0;i<8192;++i) power[i]=std::pow(float(i),4.f/3);
        for (int i=0;i<512;++i) scale[i]=std::pow(2.f,float(i-200)/4);
        auto windows=[](float* sine,float* bell,int n,double alpha) {
            auto bessel=[](double x) {double sum=1,part=1;for (int k=1;k<60;++k) {part*=x/2/k;sum+=part*part;}return sum;};
            double all=0,sum=0;
            auto weight=[&](int i) {double r=(i-n/2.)/(n/2.);return bessel(3.14159265358979323846*alpha*std::sqrt(std::max(0.,1-r*r)));};
            for (int i=0;i<=n;++i) all+=weight(i);
            for (int i=0;i<n;++i) {sum+=weight(i);bell[i]=float(std::sqrt(sum/all));sine[i]=std::sin(pi*(float(i)+.5f)/float(2*n));}
        };
        windows(sine,bell,1024,4);windows(short_sine,short_bell,128,6);
    }
};
inline const Tables& tables() {static const Tables t;return t;}

// The inverse transform of n lines into 2n samples, by a complex transform of a quarter of that.
struct Turn {
    int n;
    std::vector<std::complex<float>> twist,root,t;
    std::vector<int> back;
    std::vector<float> y;
    explicit Turn(int size):n(size),twist(size_t(size/2)),root(size_t(size/4)),t(size_t(size/2)),back(size_t(size/2)),y(size_t(size)) {
        int h=n/2,bits=0;
        while (1<<bits<h) ++bits;
        for (int i=0;i<h;++i) {
            twist[size_t(i)]=std::polar(1.f,-pi*float(8*i+1)/float(8*n));
            for (int b=0;b<bits;++b) if (i>>b&1) back[size_t(i)]|=1<<(bits-1-b);
        }
        for (int i=0;i<h/2;++i) root[size_t(i)]=std::polar(1.f,-2*pi*float(i)/float(h));
    }
    static std::complex<float> times(std::complex<float> a,std::complex<float> b) {return {a.real()*b.real()-a.imag()*b.imag(),a.real()*b.imag()+a.imag()*b.real()};}
    void run(const float* in,float* out) {
        int h=n/2;
        for (int i=0;i<h;++i) t[size_t(back[size_t(i)])]=times({in[2*i],in[n-1-2*i]},twist[size_t(i)]);
        for (int half=1;half<h;half*=2) for (int a=0;a<h;a+=2*half) for (int i=0;i<half;++i) {
            auto &p=t[size_t(a+i)],&q=t[size_t(a+i+half)];
            auto w=times(q,root[size_t(i*(h/2/half))]);
            q=p-w;p+=w;
        }
        for (int i=0;i<h;++i) {auto u=times(t[size_t(i)],twist[size_t(i)]);y[size_t(2*i)]=u.real();y[size_t(n-1-2*i)]=-u.imag();}
        float k=1.f/float(n);
        for (int i=0;i<h;++i) {
            out[i]=y[size_t(i+h)]*k;out[2*n-1-i]=-y[size_t(h-1-i)]*k;
            out[h+i]=-y[size_t(n-1-i)]*k;out[n+i]=-y[size_t(h-1-i)]*k;
        }
    }
};

struct Channel {
    int sequence=0,shape=0,before=0;    // window sequence and shapes
    int bands=0,groups=1,length[8]{1};
    const uint16_t* edge=nullptr;
    uint8_t book[8][52]{};
    int16_t factor[8][52]{};
    struct Filter {int length=0,order=0;bool down=false;float a[21]{};};
    Filter filter[8][4];
    int filters[8]{};
    float line[1024]{},overlap[1024]{};
    bool brief() const {return sequence==2;}
};
class Decoder {
    int index=4,layout=0;
    Channel channel[8];
    bool same[8][52]{};                 // bands coded as middle and side
    Turn wide{1024},narrow{128};
    uint32_t dice=1;
    float wave[2048],piece[256];

    const uint16_t* long_edges() const {const uint16_t* t[]={band_96_1024,band_96_1024,band_64_1024,band_48_1024,band_48_1024,band_32_1024,band_24_1024,band_24_1024,band_16_1024,band_16_1024,band_16_1024,band_8_1024,band_8_1024};return t[index];}
    const uint16_t* short_edges() const {const uint16_t* t[]={band_64_128,band_64_128,band_64_128,band_48_128,band_48_128,band_48_128,band_24_128,band_24_128,band_16_128,band_16_128,band_16_128,band_8_128,band_8_128};return t[index];}
    int many(bool brief) const {constexpr int l[]={41,41,47,49,49,51,47,47,43,43,43,40,40},s[]={12,12,12,14,14,14,15,15,15,15,15,15,15};return brief?s[index]:l[index];}

    bool info(Bits& b,Channel& c) {
        b.get(1);
        c.sequence=int(b.get(2));c.shape=int(b.get(1));c.groups=1;c.length[0]=1;
        if (c.brief()) {
            c.bands=int(b.get(4));
            auto g=b.get(7);
            for (int i=6;i>=0;--i) if (g>>i&1) ++c.length[c.groups-1]; else c.length[c.groups++]=1;
        } else {c.bands=int(b.get(6));if (b.get(1)) return false;} // prediction belongs to other profiles
        c.edge=c.brief()?short_edges():long_edges();
        return c.bands<=many(c.brief());
    }
    bool stream(Bits& b,Channel& c,bool shared) {
        auto& t=tables();
        int gain=int(b.get(8));
        if (!shared && !info(b,c)) return false;
        bool brief=c.brief();
        int bits=brief?3:5,escape=(1<<bits)-1;
        for (int g=0;g<c.groups;++g) for (int k=0;k<c.bands;) {
            int book=int(b.get(4)),n=0,more;
            do {more=int(b.get(bits));n+=more;} while (more==escape && !b.over());
            if (book==12 || k+n>c.bands || b.over() || (!n && b.over())) return false;
            while (n-->0) c.book[g][k++]=uint8_t(book);
        }
        int factor=gain,noise=gain-90,side=0;
        bool first=true;
        for (int g=0;g<c.groups;++g) for (int k=0;k<c.bands;++k) {
            int book=c.book[g][k];
            auto step=[&] {return t.book[11].read(b)-60;};
            int v=0;
            if (book>=14) v=side+=step();
            else if (book==13) {if (first) {noise+=int(b.get(9))-256;first=false;} else noise+=step();v=noise;}
            else if (book) v=factor+=step();
            c.factor[g][k]=int16_t(v);
        }
        int pulses=0,place[4]{},height[4]{};
        if (b.get(1)) {
            if (brief) return false;
            pulses=int(b.get(2))+1;
            int start=int(b.get(6));
            if (start>=many(false)) return false;
            int at=c.edge[start];
            for (int i=0;i<pulses;++i) {at+=int(b.get(5));place[i]=at;height[i]=int(b.get(4));if (at>=1024) return false;}
        }
        std::fill_n(c.filters,8,0);
        if (b.get(1)) for (int w=0;w<(brief?8:1);++w) {
            c.filters[w]=int(b.get(brief?1:2));
            if (!c.filters[w]) continue;
            int fine=int(b.get(1))+3;
            for (int f=0;f<c.filters[w];++f) {
                auto& x=c.filter[w][f];
                x={};
                x.length=int(b.get(brief?4:6));x.order=int(b.get(brief?3:5));
                if (!x.order) continue;
                if (x.order>20) return false;
                x.down=b.get(1);
                int width=fine-int(b.get(1));
                x.a[0]=1;
                for (int m=1;m<=x.order;++m) {
                    int v=int(b.get(width));
                    if (v>>(width-1)) v-=1<<width;
                    float r=std::sin(float(v)/((float(1<<(fine-1))+(v>=0?-.5f:.5f))/(pi/2))),n[21];
                    for (int i=1;i<m;++i) n[i]=x.a[i]+r*x.a[m-i];
                    for (int i=1;i<m;++i) x.a[i]=n[i];
                    x.a[m]=r;
                }
            }
        }
        if (b.get(1)) return false;     // gain control as well
        std::fill_n(c.line,1024,0.f);
        int window=0;
        for (int g=0;g<c.groups;window+=c.length[g++]) for (int k=0;k<c.bands;++k) {
            int book=c.book[g][k];
            if (!book || book>=13) continue;
            float scale=t.scale[std::clamp(c.factor[g][k]+100,0,511)];
            auto& codes=t.book[book-1];
            for (int w=0;w<c.length[g];++w) for (int i=c.edge[k];i<c.edge[k+1];) {
                float* to=c.line+(window+w)*128+i;
                int v=codes.read(b),q[4],n=book<5?4:2;
                if (book<5) {q[0]=v/27;q[1]=v/9%3;q[2]=v/3%3;q[3]=v%3;if (book<3) for (int& x:q) --x;}
                else {int base=book<7?9:book<9?8:book<11?13:17;q[0]=v/base;q[1]=v%base;if (book<7) {q[0]-=4;q[1]-=4;}}
                if (book==3 || book==4 || book>=7) {
                    bool minus[4]{};
                    for (int j=0;j<n;++j) if (q[j]) minus[j]=b.get(1);
                    if (book==11) for (int j=0;j<2;++j) if (q[j]==16) {int e=4;while (b.get(1) && e<13) ++e;q[j]=(1<<e)+int(b.get(e));}
                    for (int j=0;j<n;++j) if (minus[j]) q[j]=-q[j];
                }
                if (pulses) for (int j=0;j<n;++j) for (int p=0;p<pulses;++p) if (place[p]==i+j) q[j]+=q[j]>0?height[p]:-height[p];
                for (int j=0;j<n;++j) {float x=t.power[std::min(8191,std::abs(q[j]))]*scale;to[j]=q[j]<0?-x:x;}
                i+=n;
            }
            if (b.over()) return false;
        }
        return true;
    }
    void noise(Channel& c,int g,int k,int window) {
        float level=tables().scale[std::clamp(c.factor[g][k]+200,0,511)];
        for (int w=0;w<c.length[g];++w) {
            float* x=c.line+(window+w)*128;
            float sum=1e-9f;
            for (int i=c.edge[k];i<c.edge[k+1];++i) {dice=dice*1664525u+1013904223u;x[i]=float(int32_t(dice))/2147483648.f;sum+=x[i]*x[i];}
            float s=level/std::sqrt(sum);
            for (int i=c.edge[k];i<c.edge[k+1];++i) x[i]*=s;
        }
    }
    void shape(Channel& c) {
        constexpr int l[]={31,31,34,40,42,51,46,46,42,42,42,39,39},s[]={9,9,10,14,14,14,14,14,14,14,14,14,14};
        int most=std::min((c.brief()?s:l)[index],c.bands);
        for (int w=0;w<(c.brief()?8:1);++w) {
            int top=many(c.brief());
            for (int f=0;f<c.filters[w];++f) {
                auto& x=c.filter[w][f];
                int low=std::max(0,top-x.length),from=c.edge[std::min(low,most)],to=c.edge[std::min(top,most)];
                top=low;
                if (!x.order) continue;
                float* line=c.line+w*128;
                for (int i=0;i<to-from;++i) {
                    int at=x.down?to-1-i:from+i,back=x.down?1:-1;
                    float v=line[at];
                    for (int m=1;m<=std::min(i,x.order);++m) v-=x.a[m]*line[at+back*m];
                    line[at]=v;
                }
            }
        }
    }
    void sound(Channel& c,float* out) {
        auto& t=tables();
        const float *rise=c.before?t.bell:t.sine,*fall=c.shape?t.bell:t.sine;
        const float *quick_rise=c.before?t.short_bell:t.short_sine,*quick_fall=c.shape?t.short_bell:t.short_sine;
        if (c.brief()) {
            std::fill_n(wave,2048,0.f);
            for (int w=0;w<8;++w) {
                narrow.run(c.line+w*128,piece);
                const float* up=w?quick_fall:quick_rise;
                for (int i=0;i<128;++i) {wave[448+w*128+i]+=piece[i]*up[i];wave[576+w*128+i]+=piece[128+i]*quick_fall[127-i];}
            }
        } else {
            wide.run(c.line,wave);
            if (c.sequence==3) {std::fill_n(wave,448,0.f);for (int i=0;i<128;++i) wave[448+i]*=quick_rise[i];}
            else for (int i=0;i<1024;++i) wave[i]*=rise[i];
            if (c.sequence==1) {for (int i=0;i<128;++i) wave[1472+i]*=quick_fall[127-i];std::fill_n(wave+1600,448,0.f);}
            else for (int i=0;i<1024;++i) wave[1024+i]*=fall[1023-i];
        }
        for (int i=0;i<1024;++i) out[i]=wave[i]+c.overlap[i];
        std::copy_n(wave+1024,1024,c.overlap);
        c.before=c.shape;
    }
    void finish(Channel* c,int n,bool shared,int mask) {
        int window=0;
        if (n==2) for (int g=0;g<c[0].groups && shared;window+=c[0].length[g++]) for (int k=0;k<c[0].bands;++k) {
            int left=c[0].book[g][k],right=c[1].book[g][k];
            if (left==13) noise(c[0],g,k,window);
            if (right==13) {
                if (left==13 && same[g][k]) {
                    float s=tables().scale[std::clamp(c[1].factor[g][k]-c[0].factor[g][k]+200,0,511)];
                    for (int w=0;w<c[0].length[g];++w) for (int i=c[0].edge[k];i<c[0].edge[k+1];++i) c[1].line[(window+w)*128+i]=c[0].line[(window+w)*128+i]*s;
                } else noise(c[1],g,k,window);
            }
            float s=right>=14?(right==15?1.f:-1.f)*(mask==1 && same[g][k]?-1.f:1.f)*std::pow(.5f,float(c[1].factor[g][k])/4):0;
            if (!s && (!same[g][k] || left>=13 || right>=13)) continue;
            for (int w=0;w<c[0].length[g];++w) for (int i=c[0].edge[k];i<c[0].edge[k+1];++i) {
                float &a=c[0].line[(window+w)*128+i],&b=c[1].line[(window+w)*128+i];
                if (s) b=a*s; else {float m=a,d=b;a=m+d;b=m-d;}
            }
        }
        if (!shared) for (int i=0;i<n;++i) {window=0;for (int g=0;g<c[i].groups;window+=c[i].length[g++]) for (int k=0;k<c[i].bands;++k) if (c[i].book[g][k]==13) noise(c[i],g,k,window);}
        for (int i=0;i<n;++i) shape(c[i]);
    }
    static void skip_program(Bits& b) { // how the speakers stand, for unusual sets
        b.get(4+2+4);
        int n[6]={int(b.get(4)),int(b.get(4)),int(b.get(4)),int(b.get(2)),int(b.get(3)),int(b.get(4))};
        for (int i=0;i<2;++i) if (b.get(1)) b.get(4);
        if (b.get(1)) b.get(3);
        b.at+=(n[0]+n[1]+n[2])*5+(n[3]+n[4])*4+n[5]*5;
        b.at=(b.at+7)&~7;
        b.at+=int(b.get(8))*8;
    }
public:
    int rate=44100;
    // Reads what the file says about its sound. False for kinds other than AAC-LC and HE-AAC.
    bool open(const uint8_t* config,int size) {
        Bits b{config,size*8};
        auto kind=[&] {int k=int(b.get(5));return k==31?32+int(b.get(6)):k;};
        auto pace=[&] {int i=int(b.get(4));if (i<15) return i;int r=int(b.get(24)),best=0;for (int k=0;k<13;++k) if (std::abs(rates[k]-r)<std::abs(rates[best]-r)) best=k;return best;};
        int k=kind();
        index=pace();layout=int(b.get(4));
        if (k==5 || k==29) {pace();k=kind();}
        if (k!=2 || index>12 || layout>7 || b.get(1)) return false; // the last is for frames of 960
        rate=rates[index];
        return true;
    }
    void reset() {for (auto& c:channel) {std::fill_n(c.overlap,1024,0.f);c.before=0;}}
    // Returns 1024 pairs in out, or silence and false for a broken packet.
    bool decode(const uint8_t* data,int size,float* out) {
        Bits b{data,size*8};
        int n=0;
        bool well=true;
        std::fill_n(out,2048,0.f);
        static thread_local float one[1024];
        float side[8][2];
        int elements=0;
        auto play=[&](int first,int count,bool low) {
            for (int i=0;i<count;++i) {
                sound(channel[first+i],one);
                // In front in the middle, then pairs from the front to the back, then the middle of the back. The low one is left out.
                float l=.7071f,r=.7071f;
                if (count==2) {l=i?0.f:1.f;r=1-l;if (elements>1) {l*=.7071f;r*=.7071f;}}
                else if (layout==1 || (!first && !layout)) l=r=1;
                if (low) l=r=0;
                side[first+i][0]=l;side[first+i][1]=r;
                l/=32768;r/=32768;
                for (int s=0;s<1024;++s) {out[s*2]+=one[s]*l;out[s*2+1]+=one[s]*r;}
            }
        };
        int pairs=0;
        while (well && !b.over()) {
            int id=int(b.get(3));
            if (id==7) break;
            if (id==0 || id==3) {
                b.get(4);
                if (n>=8 || !stream(b,channel[n],false)) {well=false;break;}
                finish(&channel[n],1,false,0);play(n,1,id==3);n+=1;
            } else if (id==1) {
                b.get(4);
                auto* c=&channel[n];
                if (n>=7) {well=false;break;}
                bool shared=b.get(1);
                int mask=0;
                std::memset(same,0,sizeof(same));
                if (shared) {
                    if (!info(b,c[0])) {well=false;break;}
                    mask=int(b.get(2));
                    for (int g=0;g<c[0].groups;++g) for (int k=0;k<c[0].bands;++k) same[g][k]=mask==2 || (mask==1 && b.get(1));
                    c[1].sequence=c[0].sequence;c[1].shape=c[0].shape;c[1].bands=c[0].bands;c[1].groups=c[0].groups;c[1].edge=c[0].edge;
                    std::copy_n(c[0].length,8,c[1].length);
                }
                if (!stream(b,c[0],shared) || !stream(b,c[1],shared)) {well=false;break;}
                elements=++pairs;
                finish(c,2,shared,mask);play(n,2,false);n+=2;
            } else if (id==4) {b.get(4);bool even=b.get(1);int k=int(b.get(8));if (k==255) k+=int(b.get(8));if (even) b.at=(b.at+7)&~7;b.at+=k*8;}
            else if (id==5) skip_program(b);
            else if (id==6) {int k=int(b.get(4));if (k==15) k+=int(b.get(8))-1;b.at+=k*8;}
            else well=false;
        }
        for (int i=0;i<2048;++i) if (!std::isfinite(out[i])) out[i]=0;
        return well && !b.over();
    }
};
}
