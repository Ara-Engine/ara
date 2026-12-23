#pragma once
// Plays MP4 files with H.264 pictures and AAC sound. A thread per video reads and decodes a little ahead of what is shown and heard.
// Needs nothing from the renderer: video.cpp hands the pictures to it and the sound to the mixer.
#include "aac.hpp"
#include "edge264/edge264.h"
#include "pipe.hpp"
#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <deque>
#include <filesystem>
#include <fstream>
#include <functional>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>
#if defined(_MSC_VER) && !defined(__clang__)
#define ARA_SYSTEM_H264 // edge264 does not compile there, so Windows decodes
#endif
#ifdef ARA_SYSTEM_H264
#define NOMINMAX
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mferror.h>
#include <mftransform.h>
#include <codecapi.h>
#include <wmcodecdsp.h>
#pragma comment(lib,"mfplat.lib")
#pragma comment(lib,"mfuuid.lib")
#pragma comment(lib,"ole32.lib")
#pragma comment(lib,"wmcodecdspuuid.lib")
#endif

namespace video {
// ---- the file. Boxes in boxes, each with its size and a name of four letters.
struct Sample {int64_t at;uint32_t size;bool key;double time;};
struct Track {
    std::vector<Sample> samples;
    std::vector<uint8_t> setup;         // what the decoder must know first: avcC, or the two bytes and more of AAC
    std::string kind,codec;
    double scale=1,start=0,end=0;
    int width=0,height=0,turn=0;
    float wide=0,high=0;                // as it is meant to be shown
    int matrix=0;bool full=false;
};
class File {
    std::ifstream in;
    std::vector<uint8_t> head;
    double clock=1000;
    struct Span {
        const uint8_t* p;size_t n;
        uint64_t get(size_t at,int bytes) const {uint64_t v=0;for (int i=0;i<bytes;++i) v=v<<8|(at+size_t(i)<n?p[at+size_t(i)]:0);return v;}
        uint32_t u32(size_t at) const {return uint32_t(get(at,4));}
        Span from(size_t at) const {return at<n?Span{p+at,n-at}:Span{p,0};}
    };
    template<class F> static void boxes(Span s,F each) {
        while (s.n>=8) {
            uint64_t size=s.u32(0),lead=8;
            if (size==1) {size=s.get(8,8);lead=16;} else if (!size) size=s.n;
            if (size<lead || size>s.n) return;
            char name[5]{};
            std::memcpy(name,s.p+4,4);
            each(std::string(name),Span{s.p+lead,size_t(size-lead)});
            s=s.from(size_t(size));
        }
    }
    static Span inside(Span s,std::initializer_list<const char*> path) {
        for (auto* want:path) {Span found{s.p,0};boxes(s,[&](const std::string& name,Span b) {if (name==want && !found.n) found=b;});s=found;}
        return s;
    }
    void sound(Track& t,Span entry) {
        // Sizes of nested descriptors: 7 bits per byte. The one with tag 5 is what the decoder wants.
        auto esds=inside(entry.from(28),{"esds"}).from(4);
        size_t at=0;
        while (at+2<esds.n) {
            auto tag=esds.p[at++];
            size_t size=0;
            for (int i=0;i<4 && at<esds.n;++i) {auto b=esds.p[at++];size=size<<7|(b&127);if (!(b&128)) break;}
            if (tag==3) at+=3; else if (tag==4) at+=13;
            else if (tag==5) {t.setup.assign(esds.p+at,esds.p+std::min(esds.n,at+size));return;}
            else at+=size;
        }
    }
    void picture(Track& t,Span entry) {
        t.width=int(entry.get(24,2));t.height=int(entry.get(26,2));
        boxes(entry.from(78),[&](const std::string& name,Span b) {
            if (name=="avcC") t.setup.assign(b.p,b.p+b.n);
            if (name=="colr" && b.n>=10 && (!std::memcmp(b.p,"nclx",4) || !std::memcmp(b.p,"nclc",4))) {t.matrix=int(b.get(8,2));t.full=b.n>10 && b.p[10]>>7;}
        });
    }
    void track(Span trak) {
        Track t;
        auto media=inside(trak,{"mdia"}),table=inside(media,{"minf","stbl"}),handler=inside(media,{"hdlr"}),about=inside(media,{"mdhd"});
        if (handler.n<12 || !about.n) return;
        t.kind.assign((const char*)handler.p+8,4);
        t.scale=std::max(1u,about.p[0]?about.u32(20):about.u32(12));
        auto kinds=inside(table,{"stsd"});
        if (kinds.n<16) return;
        t.codec.assign((const char*)kinds.p+12,4);
        Span entry{kinds.p+16,std::min(kinds.n-16,size_t(std::max(8u,kinds.u32(8))-8))};
        if (t.kind=="vide") picture(t,entry); else if (t.kind=="soun") sound(t,entry); else return;
        if (auto h=inside(trak,{"tkhd"});h.n) {
            size_t m=h.p[0]?52:40;
            int a=int(h.u32(m)),b=int(h.u32(m+4));
            t.turn=a==0?(b>0?1:3):a<0?2:0;
            t.wide=float(h.u32(m+36))/65536;t.high=float(h.u32(m+40))/65536;
        }
        // Where each piece lies, how long it is shown and how much later than it is decoded
        auto sizes=inside(table,{"stsz"}),chunks=inside(table,{"stco"}),groups=inside(table,{"stsc"}),times=inside(table,{"stts"}),later=inside(table,{"ctts"}),keys=inside(table,{"stss"});
        int wide=4;
        if (!chunks.n) {chunks=inside(table,{"co64"});wide=8;}
        size_t count=sizes.u32(8),each=sizes.u32(4);
        if (!each) count=std::min(count,sizes.n>12?(sizes.n-12)/4:0);
        count=std::min(count,size_t(1)<<26);
        t.samples.resize(count);
        size_t n=0,group=0,group_count=groups.u32(4),chunk_count=std::min(size_t(chunks.u32(4)),chunks.n/size_t(wide));
        for (size_t c=0;c<chunk_count && n<count;++c) {
            while (group+1<group_count && groups.u32(8+(group+1)*12)<=c+1) ++group;
            auto at=int64_t(chunks.get(8+c*size_t(wide),wide));
            for (uint32_t i=0,k=groups.u32(12+group*12);i<k && n<count;++i,++n) {
                auto& s=t.samples[n];
                s.at=at;s.size=uint32_t(each?each:sizes.u32(12+n*4));s.key=!keys.n;at+=s.size;
            }
        }
        t.samples.resize(n);
        int64_t now=0;
        size_t i=0;
        double last=0;
        for (size_t e=0,m=times.u32(4);e<m && i<n;++e) for (uint32_t k=times.u32(8+e*8),d=times.u32(12+e*8);k-->0 && i<n;++i) {t.samples[i].time=double(now);now+=d;last=d;}
        i=0;
        for (size_t e=0,m=later.n?later.u32(4):0;e<m && i<n;++e) for (uint32_t k=later.u32(8+e*8);k-->0 && i<n;++i) t.samples[i].time+=int32_t(later.u32(12+e*8));
        for (size_t e=0,m=keys.n?keys.u32(4):0;e<m;++e) if (auto k=keys.u32(8+e*4);k && k<=n) t.samples[k-1].key=true;
        // The edit list says what comes before the beginning, and whether it begins later than the rest
        double skip=0,wait=0;
        if (auto edits=inside(trak,{"edts","elst"});edits.n) {
            bool big=edits.p[0]==1;
            size_t step=big?20:12;
            for (size_t e=0,m=edits.u32(4);e<m && e<64;++e) {
                auto at=8+e*step;
                int64_t media=big?int64_t(edits.get(at+8,8)):int32_t(edits.u32(at+4));
                if (media<0) {wait+=double(edits.get(at,big?8:4))/clock;continue;}
                skip=double(media);break;
            }
        }
        for (auto& s:t.samples) {s.time=(s.time-skip)/t.scale+wait;t.end=std::max(t.end,s.time+last/t.scale);}
        tracks.push_back(std::move(t));
    }
public:
    std::vector<Track> tracks;
    bool open(const std::string& path,std::string& error) {
        in.open(std::filesystem::u8path(path),std::ios::binary);
        if (!in) {error="There is no video "+path;return false;}
        in.seekg(0,std::ios::end);
        int64_t size=in.tellg(),at=0;
        bool pieces=false;
        while (at+8<=size) {
            uint8_t b[16]{};
            in.clear();in.seekg(at);in.read((char*)b,16);
            Span s{b,16};
            int64_t n=s.u32(0),lead=8;
            if (n==1) {n=int64_t(s.get(8,8));lead=16;} else if (!n) n=size-at;
            if (n<lead || n>size-at) break;
            if (!std::memcmp(b+4,"moov",4) && n<(1<<28)) {head.resize(size_t(n-lead));in.clear();in.seekg(at+lead);in.read((char*)head.data(),n-lead);}
            if (!std::memcmp(b+4,"moof",4)) pieces=true;
            at+=n;
        }
        if (head.empty()) {error=path+" is not a whole MP4 file";return false;}
        Span moov{head.data(),head.size()};
        if (auto h=inside(moov,{"mvhd"});h.n) clock=std::max(1u,h.p[0]?h.u32(20):h.u32(12));
        boxes(moov,[&](const std::string& name,Span b) {if (name=="trak") track(b);});
        if (pieces && std::none_of(tracks.begin(),tracks.end(),[](auto& t) {return !t.samples.empty();})) {error=path+" was written in pieces for streaming. This makes it whole: ffmpeg -i in.mp4 -c copy out.mp4";return false;}
        return true;
    }
    bool read(const Sample& s,std::vector<uint8_t>& to) {
        if (s.size>(1u<<28)) return false;
        to.resize(s.size+64);
        std::fill(to.end()-64,to.end(),uint8_t(0));
        in.clear();in.seekg(s.at);in.read((char*)to.data(),s.size);
        return in.gcount()==std::streamsize(s.size);
    }
};

// ---- pictures: a plane of light, and two of colour with half as many points each way, without gaps between their rows
struct Picture {
    std::vector<uint8_t> data;
    int width=0,height=0,number=0;
    double time=0;
    static size_t row(int w) {return size_t(w+3)&~size_t(3);}
    static size_t size(int w,int h) {return row(w)*size_t(h)+2*row((w+1)/2)*size_t((h+1)/2);}
    void take(const uint8_t* const plane[3],int stride,int stride2) {
        data.resize(size(width,height));
        auto* to=data.data();
        for (int c=0;c<3;++c) {
            int w=c?(width+1)/2:width,h=c?(height+1)/2:height;
            for (int y=0;y<h;++y,to+=row(w)) std::memcpy(to,plane[c]+ptrdiff_t(y)*(c?stride2:stride),size_t(w));
        }
    }
};
#ifndef ARA_SYSTEM_H264
class Decoder {
    Edge264Decoder* decoder=nullptr;
    int prefix=4;
    template<class F> void drain(F& each) {
        Edge264Frame f;
        while (!edge264_get_frame(decoder,&f)) {
            Picture p;
            p.width=f.fmt.width;p.height=f.fmt.height;p.number=int((intptr_t)f.frame_ref)-1;
            p.take(f.samples,f.fmt.stride_luma,f.fmt.stride_chroma);
            each(std::move(p));
        }
    }
    template<class F> int unit(const uint8_t* data,size_t size,int number,F& each) {
        for (int tries=0;;++tries) {
            int r=edge264_decode_nal(decoder,data,size,nullptr,(void*)(intptr_t(number)+1));
            drain(each);
            if ((r!=EDGE264_FULL && r!=EDGE264_DRAINFORMAT) || tries>40) return r;
        }
    }
public:
    int broken=0;
    ~Decoder() {if (decoder) edge264_close(&decoder);}
    bool open(const std::vector<uint8_t>& setup,int,int) {
        Edge264Settings s{};
        s.n_threads=1;
        if (setup.size()<7 || edge264_open(&decoder,&s)) return false;
        prefix=(setup[4]&3)+1;
        auto none=[](Picture&&) {};
        size_t at=5;
        for (int kind=0;kind<2;++kind) {
            int n=at<setup.size()?setup[at++]&(kind?255:31):0;
            while (n-->0 && at+2<=setup.size()) {
                size_t size=size_t(setup[at])<<8|setup[at+1];
                at+=2;
                if (at+size>setup.size()) return false;
                std::vector<uint8_t> padded(setup.begin()+ptrdiff_t(at),setup.begin()+ptrdiff_t(at+size));
                padded.resize(size+64);
                if (unit(padded.data(),size,0,none)==EDGE264_NOTSUP) return false;
                at+=size;
            }
        }
        return true;
    }
    template<class F> void put(const std::vector<uint8_t>& data,size_t size,int number,F each) {
        for (size_t at=0;at+size_t(prefix)<size;) {
            size_t n=0;
            for (int i=0;i<prefix;++i) n=n<<8|data[at++];
            if (!n || n>size-at) break;
            if (int r=unit(data.data()+at,n,number,each);r==EDGE264_BADSTREAM || r==EDGE264_NOTSUP) ++broken;
            at+=n;
        }
        edge264_end_access_unit(decoder);
        drain(each);
    }
    template<class F> void finish(F each) {edge264_end_sequence(decoder);drain(each);}
    void forget() {edge264_discard_frames(decoder);}
};
#else
// The decoder that comes with Windows. It takes the same packets with start codes between them and gives NV12 back.
class Decoder {
    IMFTransform* it=nullptr;
    int prefix=4,width=0,height=0,stride=0,rows=0,left=0,top=0;
    std::vector<uint8_t> head,bytes;
    static constexpr uint8_t code[4]={0,0,0,1};
    template<class T> static void drop(T*& p) {if (p) p->Release();p=nullptr;}
    bool shape() {
        for (DWORD i=0;;++i) {
            IMFMediaType* type=nullptr;
            if (FAILED(it->GetOutputAvailableType(0,i,&type))) return false;
            GUID kind{};
            type->GetGUID(MF_MT_SUBTYPE,&kind);
            if (kind==MFVideoFormat_NV12 && SUCCEEDED(it->SetOutputType(0,type,0))) {
                UINT32 w=0,h=0,s=0;
                MFGetAttributeSize(type,MF_MT_FRAME_SIZE,&w,&h);
                type->GetUINT32(MF_MT_DEFAULT_STRIDE,&s);
                stride=s?int(s):int(w);rows=int(h);width=int(w);height=int(h);left=top=0;
                MFVideoArea area{};
                if (SUCCEEDED(type->GetBlob(MF_MT_MINIMUM_DISPLAY_APERTURE,(UINT8*)&area,sizeof area,nullptr))) {width=area.Area.cx;height=area.Area.cy;left=area.OffsetX.value;top=area.OffsetY.value;}
                drop(type);
                return true;
            }
            drop(type);
        }
    }
    template<class F> void drain(F& each) {
        for (;;) {
            MFT_OUTPUT_STREAM_INFO info{};
            it->GetOutputStreamInfo(0,&info);
            MFT_OUTPUT_DATA_BUFFER out{};
            IMFMediaBuffer* buffer=nullptr;
            if (!(info.dwFlags&MFT_OUTPUT_STREAM_PROVIDES_SAMPLES)) {
                MFCreateSample(&out.pSample);MFCreateMemoryBuffer(info.cbSize,&buffer);out.pSample->AddBuffer(buffer);drop(buffer);
            }
            DWORD status=0;
            auto r=it->ProcessOutput(0,1,&out,&status);
            if (out.pEvents) out.pEvents->Release();
            if (r==MF_E_TRANSFORM_STREAM_CHANGE) {drop(out.pSample);if (!shape()) return;continue;}
            if (FAILED(r) || !out.pSample) {drop(out.pSample);return;}
            BYTE* p=nullptr;
            DWORD n=0;
            LONGLONG time=0;
            out.pSample->GetSampleTime(&time);
            if (SUCCEEDED(out.pSample->ConvertToContiguousBuffer(&buffer)) && SUCCEEDED(buffer->Lock(&p,nullptr,&n))) {
                if (size_t(stride)*size_t(rows)*3/2<=n) {
                    Picture f;
                    f.width=width;f.height=height;f.number=int(time/10000);
                    int w=(width+1)/2,h=(height+1)/2;
                    std::vector<uint8_t> two(size_t(w)*size_t(h)*2);
                    auto* uv=p+ptrdiff_t(stride)*rows+ptrdiff_t(top/2)*stride+left;
                    for (int y=0;y<h;++y) for (int x=0;x<w;++x) {two[size_t(y*w+x)]=uv[y*stride+x*2];two[size_t((h+y)*w+x)]=uv[y*stride+x*2+1];}
                    const uint8_t* planes[3]={p+ptrdiff_t(top)*stride+left,two.data(),two.data()+size_t(w)*size_t(h)};
                    f.take(planes,stride,w);
                    each(std::move(f));
                }
                buffer->Unlock();
            }
            drop(buffer);drop(out.pSample);
        }
    }
public:
    int broken=0;
    ~Decoder() {if (it) {drop(it);MFShutdown();CoUninitialize();}}
    bool open(const std::vector<uint8_t>& setup,int w,int h) {
        if (setup.size()<7) return false;
        CoInitializeEx(nullptr,COINIT_MULTITHREADED);
        if (FAILED(MFStartup(MF_VERSION,MFSTARTUP_LITE)) || FAILED(CoCreateInstance(CLSID_CMSH264DecoderMFT,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&it)))) return false;
        prefix=(setup[4]&3)+1;
        size_t at=5;
        for (int kind=0;kind<2;++kind) {
            int n=at<setup.size()?setup[at++]&(kind?255:31):0;
            while (n-->0 && at+2<=setup.size()) {
                size_t size=size_t(setup[at])<<8|setup[at+1];
                at+=2;
                if (at+size>setup.size()) return false;
                head.insert(head.end(),code,code+4);head.insert(head.end(),setup.begin()+ptrdiff_t(at),setup.begin()+ptrdiff_t(at+size));
                at+=size;
            }
        }
        IMFMediaType* type=nullptr;
        MFCreateMediaType(&type);
        type->SetGUID(MF_MT_MAJOR_TYPE,MFMediaType_Video);type->SetGUID(MF_MT_SUBTYPE,MFVideoFormat_H264);
        MFSetAttributeSize(type,MF_MT_FRAME_SIZE,UINT32(w),UINT32(h));
        bool fine=SUCCEEDED(it->SetInputType(0,type,0)) && shape();
        drop(type);
        it->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING,0);
        return fine;
    }
    template<class F> void put(const std::vector<uint8_t>& data,size_t size,int number,F each) {
        bytes=head;
        for (size_t at=0;at+size_t(prefix)<size;) {
            size_t n=0;
            for (int i=0;i<prefix;++i) n=n<<8|data[at++];
            if (!n || n>size-at) break;
            bytes.insert(bytes.end(),code,code+4);bytes.insert(bytes.end(),data.begin()+ptrdiff_t(at),data.begin()+ptrdiff_t(at+n));
            at+=n;
        }
        IMFSample* sample=nullptr;
        IMFMediaBuffer* buffer=nullptr;
        BYTE* p=nullptr;
        MFCreateSample(&sample);MFCreateMemoryBuffer(DWORD(bytes.size()),&buffer);
        if (SUCCEEDED(buffer->Lock(&p,nullptr,nullptr))) {std::memcpy(p,bytes.data(),bytes.size());buffer->Unlock();buffer->SetCurrentLength(DWORD(bytes.size()));}
        sample->AddBuffer(buffer);sample->SetSampleTime(LONGLONG(number)*10000);
        auto r=it->ProcessInput(0,sample,0);
        if (r==MF_E_NOTACCEPTING) {drain(each);r=it->ProcessInput(0,sample,0);}
        if (FAILED(r)) ++broken;
        drop(buffer);drop(sample);
        drain(each);
    }
    template<class F> void finish(F each) {it->ProcessMessage(MFT_MESSAGE_COMMAND_DRAIN,0);drain(each);it->ProcessMessage(MFT_MESSAGE_COMMAND_FLUSH,0);}
    void forget() {it->ProcessMessage(MFT_MESSAGE_COMMAND_FLUSH,0);}
};
#endif

class Video {
    static constexpr size_t ahead=5;
    File file;
    Track *seen=nullptr,*heard=nullptr;
    Decoder decoder;
    aac::Decoder ears;
    std::thread worker;
    std::mutex lock;
    std::condition_variable wake,made;
    std::deque<std::shared_ptr<Picture>> ready;
    std::vector<int> place;             // which picture a sample is, by its time
    double want=0,jump=-1;
    bool quit=false,finished=false;
    // Only the thread touches these
    size_t next=0,next_sound=0;
    double base=0,base_sound=0,after=0;
    int64_t written=0;                  // sound up to here, in pairs of the whole video with its loops
    bool sounds=false,starting=false;
    std::vector<uint8_t> packet;
    float pcm[2048];

    void take(Picture&& p,std::vector<std::shared_ptr<Picture>>& got) {
        size_t i=size_t(std::clamp(p.number,0,int(seen->samples.size())-1));
        p.time=base+seen->samples[i].time;p.number=place[i];
        got.push_back(std::make_shared<Picture>(std::move(p)));
    }
    void look() {
        std::vector<std::shared_ptr<Picture>> got;
        auto each=[&](Picture&& p) {take(std::move(p),got);};
        bool end=false;
        double now;
        {std::scoped_lock hold(lock);now=want;}
        // Too slow for this video: go on from the last whole picture before now
        if (!pipe->wait && next<seen->samples.size() && now>base+seen->samples[next].time+.4) {
            size_t k=next;
            for (size_t i=next;i<seen->samples.size() && base+seen->samples[i].time<=now;++i) if (seen->samples[i].key) k=i;
            if (k>next) {decoder.forget();next=k;}
        }
        if (next<seen->samples.size()) {
            auto& s=seen->samples[next];
            if (file.read(s,packet)) decoder.put(packet,s.size,int(next),each);
            ++next;
        } else {
            decoder.finish(each);
            if (loop) {next=0;base+=length;} else end=true;
        }
        std::scoped_lock hold(lock);
        for (auto& p:got) if (p->time+1e-6>=after) ready.push_back(std::move(p)); // what comes before was only on the way to where it jumped
        finished=end;
        made.notify_all();
    }
    void push(const float* from,int64_t pairs) {
        std::scoped_lock hold(pipe->lock);
        for (int64_t i=0;i<pairs;++i,++pipe->wrote) {auto k=pipe->wrote%Pipe::size*2;pipe->ring[k]=from?from[i*2]:0;pipe->ring[k+1]=from?from[i*2+1]:0;}
        written+=pairs;
        pipe->more.notify_all();
    }
    void listen() {
        double rate=ears.rate;
        auto limit=int64_t(std::llround((base_sound+length)*rate));
        if (next_sound<heard->samples.size()) {
            auto& s=heard->samples[next_sound];
            bool fine=file.read(s,packet) && ears.decode(packet.data(),int(s.size),pcm);
            if (!fine) std::fill_n(pcm,2048,0.f);
            ++next_sound;
            if (starting) {starting=false;return;} // the first one after a jump lacks its other half
            auto at=int64_t(std::llround((base_sound+s.time)*rate));
            if (at>written) push(nullptr,std::min<int64_t>({at-written,limit-written,4096}));
            auto skip=std::clamp<int64_t>(written-at,0,1024),n=std::min<int64_t>(1024-skip,limit-written);
            if (n>0) push(pcm+skip*2,n);
        } else if (loop) {
            if (written<limit) {push(nullptr,std::min<int64_t>(limit-written,4096));return;}
            next_sound=0;base_sound+=length;ears.reset();
        } else {
            sounds=false;
            std::scoped_lock hold(pipe->lock);
            pipe->done=true;pipe->more.notify_all();
        }
    }
    void go(double to) {
        double loops=loop && length>0?std::floor(to/length):0,at=to-loops*length;
        base=base_sound=loops*length;after=to;
        next=0;
        for (size_t i=0;i<seen->samples.size();++i) if (seen->samples[i].key && seen->samples[i].time<=at+1e-6) next=i;
        // The picture that stands at that moment began before it
        double best=-1;
        for (auto& s:seen->samples) if (s.time<=at+1e-6) best=std::max(best,s.time);
        after=base+std::max(best,0.);
        decoder.forget();
        if (heard) {
            next_sound=0;
            while (next_sound+1<heard->samples.size() && heard->samples[next_sound+1].time<=at) ++next_sound;
            starting=next_sound>0;
            if (starting) --next_sound;
            ears.reset();sounds=true;
            written=int64_t(std::llround(to*ears.rate));
            std::scoped_lock hold(pipe->lock);
            pipe->wrote=pipe->taken=0;pipe->from=to;pipe->done=false;
        }
    }
    void run() {
        for (;;) {
            bool eyes,ear;
            double to=-1;
            {
                std::unique_lock hold(lock);
                auto hungry=[&] {if (!heard || !sounds) return false;std::scoped_lock h(pipe->lock);return pipe->wrote-pipe->taken<size_t(ears.rate*.4);};
                auto idle=[&] {return !quit && jump<0 && (finished || ready.size()>=ahead) && !hungry();};
                while (idle()) wake.wait_for(hold,std::chrono::milliseconds(20)); // the mixer takes sound without a word
                if (quit) return;
                if (jump>=0) {to=jump;jump=-1;ready.clear();finished=false;}
                eyes=!finished && ready.size()<ahead;ear=hungry();
            }
            if (to>=0) {go(to);continue;}
            if (ear) listen();
            else if (eyes) look();
        }
    }
public:
    std::shared_ptr<Pipe> pipe=std::make_shared<Pipe>();
    int width=0,height=0,turn=0,matrix=1;
    bool full=false,loop=false;
    float aspect=1,rate=0;              // of its pictures per second
    double length=0;
    bool has_sound() const {return heard;}
    int broken() const {return decoder.broken;}
    // wait: whoever asks for a picture or a sound gets the right one, however long it takes. For pictures and tests without a clock.
    bool open(const std::string& path,bool again,bool wait,std::string& error) {
        if (!file.open(path,error)) return false;
        for (auto& t:file.tracks) {
            if (t.samples.empty()) continue;
            if (t.kind=="vide" && !seen) {
                if (t.codec!="avc1" && t.codec!="avc3") {error=path+" holds "+t.codec+" pictures. Videos must be H.264: ffmpeg -i in -c:v libx264 -pix_fmt yuv420p -c:a aac out.mp4";return false;}
                seen=&t;
            } else if (t.kind=="soun" && !heard && t.codec=="mp4a" && ears.open(t.setup.data(),int(t.setup.size()))) heard=&t;
            else if (t.kind=="soun" && !heard) warning=path+" has sound that is not AAC-LC, so it stays silent";
        }
        if (!seen) {error=path+" has no pictures";return false;}
        if (!decoder.open(seen->setup,seen->width,seen->height)) {error=path+" is H.264 of a kind that cannot be played. Make it progressive and 4:2:0: ffmpeg -i in -c:v libx264 -pix_fmt yuv420p -c:a aac out.mp4";return false;}
        width=seen->width;height=seen->height;turn=seen->turn;full=seen->full;loop=again;
        matrix=seen->matrix==5 || seen->matrix==6?0:seen->matrix==1?1:seen->matrix==9?2:height>=720 || width>=1280;
        aspect=seen->wide>0 && seen->high>0?seen->wide/seen->high:float(width)/float(std::max(1,height));
        if (turn&1) aspect=1/aspect;
        length=seen->end;
        if (heard && heard->end>length+.1) length=heard->end;
        rate=float(double(seen->samples.size())/std::max(.001,seen->end));
        std::vector<int> order(seen->samples.size());
        for (size_t i=0;i<order.size();++i) order[i]=int(i);
        std::sort(order.begin(),order.end(),[&](int a,int b) {return seen->samples[size_t(a)].time<seen->samples[size_t(b)].time;});
        place.resize(order.size());
        for (size_t i=0;i<order.size();++i) place[size_t(order[i])]=int(i);
        pipe->rate=ears.rate;pipe->wait=wait;pipe->done=!heard;
        jump=0;
        worker=std::thread([this] {run();});
        return true;
    }
    std::string warning;
    ~Video() {
        {std::scoped_lock hold(lock);quit=true;}
        wake.notify_all();
        if (worker.joinable()) worker.join();
        std::scoped_lock hold(pipe->lock);
        pipe->closed=true;pipe->more.notify_all();
    }
    // The picture that stands at this moment, null while there is none.
    std::shared_ptr<Picture> at(double time) {
        std::unique_lock hold(lock);
        want=time;
        auto settle=[&] {while (ready.size()>1 && ready[1]->time<=time+1e-4) ready.pop_front();wake.notify_all();return jump<0 && (ready.size()>1 || (finished && !ready.empty()));};
        if (pipe->wait) made.wait_for(hold,std::chrono::seconds(10),settle);
        else settle();
        return jump>=0 || ready.empty()?nullptr:ready.front();
    }
    void seek(double time) {
        {std::scoped_lock hold(lock);jump=std::max(0.,loop?time:std::min(time,length));want=jump;ready.clear();}
        wake.notify_all();
    }
};
}
