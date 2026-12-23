// Text that needs more than one letter after the other: letters that join, right to left, marks, where a line may break.
// kb_text_shape picks and places the glyphs. The order of a line with both directions in it is worked out here.
// Simple text never comes here, see core/Ara/Letters.cs.
#include "ara.hpp"
#include "kb_text_shape.h"
extern "C" int kb_bidi_class(unsigned int codepoint);

namespace ara {
const wi::vector<uint8_t>* font_data(uint32_t font);

struct Shaping {kbts_font font{}; float unit=0;};
static std::vector<std::unique_ptr<Shaping>> shapings;
static kbts_shape_context* context;

static Shaping* shaping(uint32_t id) {
    auto* data=font_data(id);
    if (!data) return nullptr;
    if (shapings.size()<id) shapings.resize(id);
    auto& s=shapings[id-1];
    if (!s) {
        s=std::make_unique<Shaping>();
        s->font=kbts_FontFromMemory((void*)data->data(),int(data->size()),0,nullptr,nullptr);
        if (kbts_FontIsValid(&s->font)) {
            kbts_font_info2_1 info{};
            info.Base.Size=sizeof info;
            kbts_GetFontInfo2(&s->font,&info.Base);
            if (info.UnitsPerEm) s->unit=1.f/info.UnitsPerEm;
        }
    }
    return s->unit>0?s.get():nullptr;
}

// ---- both directions in one line: the Unicode bidirectional algorithm, rule names as in UAX 9
enum Kind : uint8_t {ON,BN,L,R,NSM,AL,AN,EN,ES,ET,CS,S,WS,LRE,RLE,LRO,RLO,PDF,LRI,RLI,FSI,PDI};

static Kind kind_of(uint32_t c) {
    switch (c) {
        case 0x9: case 0xb: case 0x1f: return S;
        case 0xc: case 0x20: case 0x1680: case 0x2028: case 0x205f: case 0x3000: return WS;
        case 0x200e: return L;
        case 0x200f: return R;
        case 0x61c: return AL;
        case 0x202a: return LRE; case 0x202b: return RLE; case 0x202c: return PDF; case 0x202d: return LRO; case 0x202e: return RLO;
        case 0x2066: return LRI; case 0x2067: return RLI; case 0x2068: return FSI; case 0x2069: return PDI;
    }
    if (c>=0x2000 && c<=0x200a) return WS;
    if ((c>=0x3400 && c<=0x9fff) || (c>=0xac00 && c<=0xf8ff) || c>=0x20000) return L; // Han, Hangul and icons are ranges that the table leaves out
    return Kind(kb_bidi_class(c));
}
static bool isolates(Kind k) {return k==LRI || k==RLI || k==FSI;}
static uint32_t closing(uint32_t c) { // of an opening bracket, else 0
    switch (c) {
        case 0x5b: case 0x7b: case 0xff3b: case 0xff5b: return c+2;
        case 0x28: case 0xf3a: case 0xf3c: case 0x169b: case 0x2045: case 0x207d: case 0x208d: case 0x2308: case 0x230a: case 0x2329: case 0xff08: case 0xff5f: case 0xff62: return c+1;
    }
    bool pairs=(c>=0x2768 && c<=0x2775) || (c>=0x27e6 && c<=0x27ef) || (c>=0x3008 && c<=0x3011) || (c>=0x3014 && c<=0x301b) || (c>=0x2e22 && c<=0x2e29);
    return pairs && !(c&1)?c+1:c>=0x2983 && c<=0x2998 && (c&1)?c+1:0;
}

/// The level of every character: even runs left to right, odd right to left. Returns that of the paragraph. direction as in ara_shape.
static int levels(const uint32_t* text,int n,int direction,std::vector<uint8_t>& level) {
    std::vector<Kind> kind(n);
    std::vector<int> match(n,-1),open;
    for (int i=0;i<n;++i) {
        kind[i]=kind_of(text[i]);
        if (isolates(kind[i])) open.push_back(i);
        else if (kind[i]==PDI && !open.empty()) {match[open.back()]=i;match[i]=open.back();open.pop_back();}
    }
    auto first=[&](int from,int to) { // P2: the first letter that has a direction, outside isolates
        for (int i=from;i<to;++i) {
            if (kind[i]==L) return 0;
            if (kind[i]==R || kind[i]==AL) return 1;
            if (isolates(kind[i])) {if (match[i]<0) break; i=match[i];}
        }
        return -1;
    };
    int base=direction==1?0:direction==2?1:std::max(0,first(0,n));
    level.assign(n,uint8_t(base));
    // X1 to X8
    struct Entry {int level; int forced; bool isolate;};
    std::vector<Entry> stack{{base,-1,false}};
    int over_isolates=0,over_embeddings=0,valid=0;
    std::vector<uint8_t> gone(n);
    for (int i=0;i<n;++i) {
        auto k=kind[i];
        auto next=[&](int right) {return right?(stack.back().level+1)|1:(stack.back().level+2)&~1;};
        if (k==LRE || k==RLE || k==LRO || k==RLO) {
            gone[i]=1;
            int to=next(k==RLE || k==RLO);
            if (to<=125 && !over_isolates && !over_embeddings) stack.push_back({to,k==LRO?0:k==RLO?1:-1,false});
            else if (!over_isolates) ++over_embeddings;
        } else if (isolates(k)) {
            level[i]=uint8_t(stack.back().level);
            if (stack.back().forced>=0) kind[i]=stack.back().forced?R:L;
            int to=next(k==RLI || (k==FSI && first(i+1,match[i]<0?n:match[i])==1));
            if (to<=125 && !over_isolates && !over_embeddings) {++valid;stack.push_back({to,-1,true});} else ++over_isolates;
        } else if (k==PDI) {
            if (over_isolates) --over_isolates;
            else if (valid) {over_embeddings=0; while (!stack.back().isolate) stack.pop_back(); stack.pop_back(); --valid;}
            level[i]=uint8_t(stack.back().level);
            if (stack.back().forced>=0) kind[i]=stack.back().forced?R:L;
        } else if (k==PDF) {
            gone[i]=1;
            if (over_isolates); else if (over_embeddings) --over_embeddings; else if (!stack.back().isolate && stack.size()>1) stack.pop_back();
        } else {
            if (k==BN) gone[i]=1;
            level[i]=uint8_t(stack.back().level);
            if (stack.back().forced>=0 && k!=BN) kind[i]=stack.back().forced?R:L;
        }
    }
    // BD13: stretches of one level, joined across isolates
    struct Stretch {std::vector<int> at;};
    std::vector<Stretch> stretches;
    std::vector<int> in(n,-1);
    int last=-1;
    for (int i=0;i<n;++i) if (!gone[i]) {
        if (last<0 || level[i]!=level[last]) stretches.push_back({});
        stretches.back().at.push_back(i);
        in[i]=int(stretches.size())-1;
        last=i;
    }
    auto original=[&](int i) {return kind_of(text[i]);};
    std::vector<uint8_t> was=level;
    for (size_t r=0;r<stretches.size();++r) {
        int head=stretches[r].at[0];
        if (original(head)==PDI && match[head]>=0) continue; // belongs to the one that opened it
        std::vector<int> at=stretches[r].at;
        while (isolates(original(at.back())) && match[at.back()]>=0) {
            auto& more=stretches[in[match[at.back()]]].at;
            if (more[0]!=match[at.back()]) break;
            at.insert(at.end(),more.begin(),more.end());
        }
        int own=was[at[0]],before=base,after=base;
        for (int i=at[0]-1;i>=0;--i) if (!gone[i]) {before=was[i];break;}
        if (!(isolates(original(at.back())) && match[at.back()]<0)) for (int i=at.back()+1;i<n;++i) if (!gone[i]) {after=was[i];break;}
        Kind sos=std::max(own,before)&1?R:L,eos=std::max(own,after)&1?R:L,along=own&1?R:L;
        int m=int(at.size());
        auto k=[&](int i)->Kind& {return kind[at[i]];};
        std::vector<uint8_t> mark(m);
        // W1 to W7
        Kind prev=sos;
        for (int i=0;i<m;++i) {
            if (k(i)==NSM) {mark[i]=1;k(i)=prev>=LRI?ON:prev;}
            prev=isolates(original(at[i])) || original(at[i])==PDI?ON:k(i);
        }
        Kind strong=sos;
        for (int i=0;i<m;++i) {
            if (k(i)==L || k(i)==R || k(i)==AL) strong=k(i);
            else if (k(i)==EN && strong==AL) k(i)=AN;
        }
        for (int i=0;i<m;++i) if (k(i)==AL) k(i)=R;
        for (int i=1;i+1<m;++i) {
            if (k(i)==ES && k(i-1)==EN && k(i+1)==EN) k(i)=EN;
            else if (k(i)==CS && k(i-1)==k(i+1) && (k(i-1)==EN || k(i-1)==AN)) k(i)=k(i-1);
        }
        for (int i=0;i<m;) {
            if (k(i)!=ET) {++i;continue;}
            int j=i;
            while (j<m && k(j)==ET) ++j;
            if ((i>0 && k(i-1)==EN) || (j<m && k(j)==EN)) for (int q=i;q<j;++q) k(q)=EN;
            i=j;
        }
        for (int i=0;i<m;++i) if (k(i)==ES || k(i)==ET || k(i)==CS) k(i)=ON;
        strong=sos;
        for (int i=0;i<m;++i) {
            if (k(i)==L || k(i)==R) strong=k(i);
            else if (k(i)==EN && strong==L) k(i)=L;
        }
        // N0: both brackets of a pair go the same way
        auto side=[&](Kind t) {return t==L?L:t==R || t==EN || t==AN?R:ON;};
        struct Pair {int from,to;};
        std::vector<Pair> pairs;
        std::vector<std::pair<uint32_t,int>> waiting;
        auto plain=[](uint32_t c) {return c==0x2329?0x3008u:c==0x232a?0x3009u:c;};
        for (int i=0;i<m;++i) if (k(i)==ON) {
            uint32_t c=plain(text[at[i]]);
            if (uint32_t end=closing(c)) {if (waiting.size()==63) break; waiting.push_back({end,i});}
            else for (int w=int(waiting.size())-1;w>=0;--w) if (waiting[w].first==c) {pairs.push_back({waiting[w].second,i});waiting.resize(w);break;}
        }
        std::sort(pairs.begin(),pairs.end(),[](Pair a,Pair b) {return a.from<b.from;});
        for (auto p:pairs) {
            bool same=false,other=false;
            for (int i=p.from+1;i<p.to;++i) if (auto t=side(k(i)); t!=ON) (t==along?same:other)=true;
            Kind to=ON;
            if (same) to=along;
            else if (other) {
                Kind context=sos;
                for (int i=p.from-1;i>=0;--i) if (auto t=side(k(i)); t!=ON) {context=t;break;}
                to=context!=along?context:along;
            }
            if (to==ON) continue;
            for (int i:{p.from,p.to}) {k(i)=to; for (int j=i+1;j<m && mark[j];++j) k(j)=to;}
        }
        // N1, N2
        for (int i=0;i<m;) {
            if (side(k(i))!=ON) {++i;continue;}
            int j=i;
            while (j<m && side(k(j))==ON) ++j;
            Kind a=i>0?side(k(i-1)):sos,b=j<m?side(k(j)):eos;
            for (int q=i;q<j;++q) k(q)=a==b?a:along;
            i=j;
        }
        // I1, I2
        for (int i=0;i<m;++i) level[at[i]]=uint8_t(own&1?own+(k(i)!=R):own+(k(i)==R?1:k(i)==L?0:2));
    }
    for (int i=0;i<n;++i) if (gone[i]) level[i]=i?level[i-1]:uint8_t(base);
    // L1: what separates, and spaces at the end, follow the paragraph
    bool ending=true;
    for (int i=n-1;i>=0;--i) {
        auto k=original(i);
        if (k==S) ending=true;
        else if (k!=WS && !isolates(k) && k!=PDI && !gone[i]) ending=false;
        if (ending) level[i]=uint8_t(base);
    }
    return base;
}
} // namespace ara
using namespace ara;

ARA int ara_bidi(const uint32_t* text,int count,int direction,uint8_t* out) {
    std::vector<uint8_t> level;
    int base=levels(text,count,direction,level);
    std::copy(level.begin(),level.end(),out);
    return base;
}

ARA int ara_shape(const uint32_t* text,int count,const uint32_t* fonts,float size,int direction,uint32_t language,AraLetter* out,int capacity,int* right) {
    *right=direction==2;
    if (count<=0) return 0;
    if (!context) context=kbts_CreateShapeContext(nullptr,nullptr);
    std::vector<uint8_t> level;
    int base=levels(text,count,direction,level),found=0,flagged=0;
    *right=base;
    std::vector<kbts_break> breaks(count*4+8);
    kbts_BreakEntireStringUtf32(base?KBTS_DIRECTION_RTL:KBTS_DIRECTION_LTR,KBTS_JAPANESE_LINE_BREAK_STYLE_NORMAL,KBTS_BREAK_CONFIG_FLAG_NONE,(int*)text,count,breaks.data(),int(breaks.size()),&found,nullptr,0,&flagged);
    std::vector<kbts_script> script(count+1);
    for (int i=0;i<std::min(found,int(breaks.size()));++i) if ((breaks[i].Flags&KBTS_BREAK_FLAG_SCRIPT) && breaks[i].Position<count) script[breaks[i].Position]=breaks[i].Script;
    for (int i=1;i<count;++i) if (!script[i]) script[i]=script[i-1];
    // Every stretch with one direction, one kind of writing and one font is shaped by itself.
    struct Part {int from,to,level;};
    std::vector<Part> parts;
    std::vector<AraLetter> letters;
    for (int i=0;i<count;) {
        int to=i+1;
        while (to<count && level[to]==level[i] && script[to]==script[i] && fonts[to]==fonts[i]) ++to;
        Part part{int(letters.size()),0,level[i]};
        if (auto* s=shaping(fonts[i]); s && kbts_ShapePushFont(context,&s->font)) {
            float unit=s->unit*size;
            auto way=level[i]&1?KBTS_DIRECTION_RTL:KBTS_DIRECTION_LTR;
            kbts_ShapeBegin(context,way,kbts_language(language));
            kbts_ShapeBeginManualRuns(context);
            kbts_ShapeNextManualRun(context,way,script[i]);
            for (int j=i;j<to;++j) kbts_ShapeCodepointWithUserId(context,int(text[j]),j);
            kbts_ShapeEndManualRuns(context);
            kbts_ShapeEnd(context);
            kbts_run run;
            while (kbts_ShapeRun(context,&run)) {
                kbts_glyph* glyph;
                while (kbts_GlyphIteratorNext(&run.Glyphs,&glyph))
                    letters.push_back({fonts[i],int(glyph->Id),glyph->OffsetX*unit,-glyph->OffsetY*unit,glyph->AdvanceX*unit,std::clamp(i+glyph->UserIdOrCodepointIndex,i,to-1),level[i]&1});
            }
            kbts_ShapePopFont(context);
        }
        part.to=int(letters.size());
        if (part.to>part.from) parts.push_back(part);
        i=to;
    }
    // L2: from the highest level down, everything at least that high is turned around
    int top=0;
    for (auto& p:parts) top=std::max(top,p.level);
    for (int l=top;l>0;--l) for (size_t i=0;i<parts.size();) {
        if (parts[i].level<l) {++i;continue;}
        size_t j=i;
        while (j<parts.size() && parts[j].level>=l) ++j;
        std::reverse(parts.begin()+i,parts.begin()+j);
        i=j;
    }
    int n=0;
    for (auto& p:parts) for (int i=p.from;i<p.to && n<capacity;++i) out[n++]=letters[i];
    return n;
}

ARA void ara_breaks(const uint32_t* text,int count,uint8_t* out) {
    std::vector<kbts_break_flags> flags(count+1);
    int written=0,breaks=0;
    kbts_BreakEntireStringUtf32(KBTS_DIRECTION_DONT_KNOW,KBTS_JAPANESE_LINE_BREAK_STYLE_NORMAL,KBTS_BREAK_CONFIG_FLAG_NONE,(int*)text,count,nullptr,0,&breaks,flags.data(),count+1,&written);
    for (int i=0;i<count;++i) {
        auto f=flags[i];
        out[i]=uint8_t((f&KBTS_BREAK_FLAG_LINE?1:0)|(f&KBTS_BREAK_FLAG_GRAPHEME || i==0?2:0)|(f&KBTS_BREAK_FLAG_WORD?4:0));
    }
}
