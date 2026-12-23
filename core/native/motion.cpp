// How figures move: poses from blended clips, soft changes between them, what a clip does with its feet and over the ground,
// clips for skeletons they were not made for, and springs for whatever hangs on a figure.
#include "model.hpp"
#include <algorithm>
#include <array>
#include <complex>
#include <filesystem>
#include <functional>

namespace ara {
using plane=std::complex<float>;                // a place on the ground: z + ix, so that a turn to the right is a product with e^(i angle)
static XMVECTOR q4(const XMFLOAT4& q) {return XMLoadFloat4(&q);}
static XMVECTOR v3(const XMFLOAT3& v) {return XMLoadFloat3(&v);}
static float length(XMVECTOR v) {return XMVectorGetX(XMVector3Length(v));}
static float around(float a) {return a-2*XM_PI*std::floor(a/(2*XM_PI)+.5f);}
// The part of a rotation that turns around the vertical.
static float yaw_of(XMVECTOR q) {XMFLOAT4 r;XMStoreFloat4(&r,q);return around(2*std::atan2(r.y,r.w));}

static Pose sample(const Clip& c,int node,float time,const Pose& rest) {
    auto& ch=c.nodes[size_t(node)];
    float x=std::clamp(time*c.rate,0.f,float(c.frames-1));
    size_t a=size_t(x),b=std::min(a+1,size_t(c.frames-1));
    float t=x-float(a);
    Pose p=rest;
    auto mix=[&](const std::vector<XMFLOAT3>& v,XMFLOAT3& out) {if (!v.empty()) XMStoreFloat3(&out,XMVectorLerp(v3(v[a]),v3(v[b]),t));};
    mix(ch.t,p.t);mix(ch.s,p.s);
    if (!ch.r.empty()) {
        auto q=q4(ch.r[a]),r=q4(ch.r[b]);
        if (XMVectorGetX(XMVector4Dot(q,r))<0) r=-r;
        XMStoreFloat4(&p.r,XMQuaternionNormalize(XMVectorLerp(q,r,t)));
    }
    return p;
}

// ---- how a clip travels
static XMMATRIX above(const Model& m,int node) {
    int p=m.nodes[size_t(node)].parent;
    return p>=0?XMLoadFloat4x4(&m.bind[size_t(p)]):XMMatrixIdentity();
}
struct Stand {plane at; XMFLOAT4 turn;};
static Stand stands(const Model& m,const Clip& c,float time) {
    XMFLOAT4X4 w;
    XMStoreFloat4x4(&w,matrix(sample(c,c.path.node,time,m.nodes[size_t(c.path.node)].rest))*above(m,c.path.node));
    Stand s{{w._43,w._41},{}};
    XMStoreFloat4(&s.turn,turn_of(w));
    return s;
}
// Where the figure has got to after some time, seen from its place at the start. Loops go on for ever at an even pace, and what is
// left of the motion is the sway of the body. Others follow the bone exactly, but only a clip that ends turned turns the figure:
// hips that swing back into a blow and forward again are part of the pose.
static std::pair<plane,float> gone(const Model& m,const Clip& c,float time,bool loop) {
    auto& p=c.path;
    if (p.node<0) return {};
    const plane i(0,1);
    if (!loop) {
        auto a=stands(m,c,0),b=stands(m,c,time);
        float yaw=p.turn==0?0:yaw_of(XMQuaternionMultiply(XMQuaternionConjugate(q4(a.turn)),q4(b.turn)));
        return {b.at-std::exp(i*yaw)*a.at,yaw};
    }
    plane net(p.net.y,p.net.x);
    if (c.seconds<=0 || (net==plane() && p.turn==0)) return {};
    float share=time/c.seconds;
    if (std::abs(p.turn)<.01f) return {net*share,0};
    auto full=std::exp(i*p.turn)-1.f;
    auto pace=std::abs(full)>.01f?net*i*p.turn/full:net;
    return {pace*(std::exp(i*p.turn*share)-1.f)/(i*p.turn),p.turn*share};
}
void trace(const Model& m,Clip& c) {
    c.path={};
    std::vector<int> chain;
    int body=!m.human.empty()?m.human[0]:!m.legs.empty()?m.nodes[size_t(m.legs[0].hip)].parent:-1;
    for (int n=body;n>=0;n=m.nodes[size_t(n)].parent) chain.insert(chain.begin(),n);
    if (chain.empty()) for (int n=0;n<int(c.nodes.size()) && chain.empty();++n) if (!c.nodes[size_t(n)].t.empty()) chain.push_back(n);
    const float size=std::max(1e-3f,m.bounds.max.y-m.bounds.min.y);
    for (int n:chain) {
        auto& t=c.nodes[size_t(n)].t;
        if (t.empty()) continue;
        auto low=XMVectorReplicate(FLT_MAX),high=XMVectorReplicate(-FLT_MAX);
        auto to=above(m,n);
        for (auto& v:t) {auto w=XMVector3TransformNormal(v3(v),to);low=XMVectorMin(low,w);high=XMVectorMax(high,w);}
        auto range=high-low;
        bool away=std::max(XMVectorGetX(range),XMVectorGetZ(range))>size*.1f;
        if (c.path.node<0 || away) c.path.node=n;
        if (away) break;
    }
    if (c.path.node<0) return;
    c.path.turn=1;
    auto [net,turn]=gone(m,c,c.seconds,false);
    // A little is the sway of a loop that was not closed exactly
    if (std::abs(net)>size*.02f) c.path.net={net.imag(),net.real()};
    c.path.turn=std::abs(turn)>.05f?turn:0;
}
static void stay(const Model& m,const Clip& c,int path,float time,Pose& p) {
    auto [away,yaw]=gone(m,c,time,path==1);
    if (away==plane() && yaw==0) return;
    auto up=above(m,c.path.node);
    XMFLOAT4X4 w;
    XMStoreFloat4x4(&w,matrix(p)*up*XMMatrixTranslation(-away.imag(),0,-away.real())*XMMatrixRotationY(-yaw)*XMMatrixInverse(nullptr,up));
    XMStoreFloat3(&p.t,place_of(w));XMStoreFloat4(&p.r,turn_of(w));
}

// ---- how a clip walks
// While a foot stands, it moves under the body as fast as the body should move over the ground. And the feet swing past each
// other once in every pair of steps, which tells where in its step a clip is, so that two gaits can be mixed foot by foot.
static void read_steps(const Model& m,Clip& c) {
    if (c.read) return;
    c.read=true;
    const size_t nodes=m.nodes.size(),frames=size_t(c.frames);
    if (frames<6 || c.seconds>6) return;
    // Only bones that lead to a foot matter. Without known legs any bone may be one.
    std::vector<int> feet;
    std::vector<uint8_t> needed(nodes);
    if (!m.legs.empty()) for (auto& l:m.legs) {feet.push_back(l.foot);if (l.toe>=0) feet.push_back(l.toe);}
    else for (auto& s:m.skins) for (int j:s.joints) feet.push_back(j);
    if (feet.empty()) return;
    for (int f:feet) for (int n=f;n>=0;n=m.nodes[size_t(n)].parent) needed[size_t(n)]=1;
    std::vector<XMFLOAT4X4> space(nodes);
    std::vector<XMFLOAT3> at(feet.size()*frames);
    float low=FLT_MAX;
    for (size_t f=0;f<frames;++f) {
        float time=float(f)/c.rate;
        for (size_t n=0;n<nodes;++n) if (needed[n]) {
            auto pose=sample(c,int(n),time,m.nodes[n].rest);
            if (int(n)==c.path.node) stay(m,c,1,time,pose);
            auto w=matrix(pose);
            if (int p=m.nodes[n].parent;p>=0) w=w*XMLoadFloat4x4(&space[size_t(p)]);
            XMStoreFloat4x4(&space[n],w);
        }
        for (size_t k=0;k<feet.size();++k) {auto& w=space[size_t(feet[k])];at[f*feet.size()+k]={w._41,w._42,w._43};low=std::min(low,w._42);}
    }
    const float size=std::max(1e-3f,m.bounds.max.y-m.bounds.min.y);
    std::vector<std::pair<float,plane>> speeds;
    for (size_t f=0;f+1<frames;++f) {
        size_t foot=0;
        float least=FLT_MAX;
        for (size_t k=0;k<feet.size();++k) {float y=std::max(at[f*feet.size()+k].y,at[(f+1)*feet.size()+k].y);if (y<least) {least=y;foot=k;}}
        if (least>low+size*.03f) continue;
        auto a=at[f*feet.size()+foot],b=at[(f+1)*feet.size()+foot];
        plane v((a.z-b.z)*c.rate,(a.x-b.x)*c.rate);
        speeds.push_back({std::abs(v),v});
    }
    if (speeds.empty()) return;
    std::nth_element(speeds.begin(),speeds.begin()+long(speeds.size()/2),speeds.end(),[](auto& a,auto& b) {return a.first<b.first;});
    float pace=std::max(speeds[speeds.size()/2].first,c.seconds>0?std::hypot(c.path.net.x,c.path.net.y)/c.seconds:0);
    c.stride=pace>.15f?pace:0;
    if (m.legs.size()<2) return;
    // The distance between the feet, along the way they go
    plane way(c.path.net.y,c.path.net.x);
    if (std::abs(way)<size*.1f) {way={};for (auto& s:speeds) way+=s.second;}
    if (std::abs(way)<1e-4f) return;
    way/=std::abs(way);
    const size_t n=frames-1;
    const int left=m.legs[0].foot,right=m.legs[1].foot;
    size_t l=0,r=0;
    for (size_t k=0;k<feet.size();++k) {if (feet[k]==left) l=k;if (feet[k]==right) r=k;}
    float best=size*.02f;
    for (int k=1;k<=6 && size_t(k)*4<n;++k) {
        plane sum;
        for (size_t f=0;f<n;++f) {
            auto a=at[f*feet.size()+l],b=at[f*feet.size()+r];
            sum+=((a.z-b.z)*way.real()+(a.x-b.x)*way.imag())*std::exp(plane(0,-2*XM_PI*float(k)*float(f)/float(n)));
        }
        float strength=std::abs(sum)*2/float(n);
        if (strength>best*1.2f) {best=strength;c.cycles=k;c.phase=std::arg(sum)/(2*XM_PI);}
    }
    c.phase-=std::floor(c.phase);
}

// ---- what the bones are
enum Place {Hips,Spine,Chest,Upper,Neck,Head,Shoulder,Arm,Elbow,Hand,Thigh,Calf,Foot,Toe,RightSide=8,Fingers=22,Jaw=52,LeftEye,RightEye,Places};
struct Words {std::vector<std::string> list; std::string key,digits; int side=0; bool spare=false;};
// "mixamorig:LeftUpLeg", "thigh_l", "Bip01 L Thigh", "J_Bip_L_UpperLeg" and "DEF-thigh.L" all say the same.
static Words read_name(const std::string& full) {
    Words w;
    std::string s=bare_name(full),word;
    auto flush=[&] {if (!word.empty()) w.list.push_back(word);word.clear();};
    for (size_t i=0;i<s.size();++i) {
        char c=s[i];
        bool letter=std::isalpha(uint8_t(c)),digit=std::isdigit(uint8_t(c));
        if (!letter && !digit) {flush();continue;}
        if (!word.empty()) {
            bool was=std::isdigit(uint8_t(word.back())),capital=letter && std::isupper(uint8_t(c));
            if (was!=digit || (capital && i && std::islower(uint8_t(s[i-1])))) flush();
            else if (capital && i+1<s.size() && std::islower(uint8_t(s[i+1]))) flush();
        }
        word+=char(std::tolower(uint8_t(c)));
    }
    flush();
    static const std::vector<std::string> noise={"bip","j","def","org","cc","base","bone","jnt","joint","valve","biped","mixamorig","armature","c","b","m","xtra","bind","skin","sk"};
    static const std::vector<std::string> spare={"ik","fk","twist","roll","end","nub","leaf","pole","target","control","ctrl","helper","slot","handslot","mch","footsteps","socket","poletarget","offset","ribbon","metacarpal"};
    for (size_t i=0;i<w.list.size();++i) {
        auto& t=w.list[i];
        if (std::isdigit(uint8_t(t[0]))) {if (i && !w.key.empty()) w.digits+=t;continue;}
        if (std::find(spare.begin(),spare.end(),t)!=spare.end()) {w.spare=true;continue;}
        if (t=="l" || t=="left" || t=="lft") {w.side=1;continue;}
        if (t=="r" || t=="right" || t=="rgt") {w.side=2;continue;}
        if (std::find(noise.begin(),noise.end(),t)!=noise.end()) continue;
        w.key+=t;
    }
    return w;
}
void know_body(Model& m) {
    m.human.clear();m.legs.clear();
    const size_t count=m.nodes.size();
    std::vector<Words> words;
    std::map<std::string,size_t> first;
    std::vector<uint8_t> joint(count);
    for (auto& s:m.skins) for (int j:s.joints) joint[size_t(j)]=1;
    size_t joints=size_t(std::count(joint.begin(),joint.end(),1));
    if (joints<8) return;
    for (auto& n:m.nodes) words.push_back(read_name(n.name));
    // "horse Spine", "roe_deer Spine", "Alice_Spine": words that nearly every bone begins with say nothing
    std::vector<size_t> past(count);
    auto next=[&](size_t n) {auto& l=words[n].list;size_t k=past[n];while (k<l.size() && std::isdigit(uint8_t(l[k][0]))) ++k;return k;};
    for (bool again=true;again;) {
        again=false;first.clear();
        for (size_t n=0;n<count;++n) if (joint[n]) if (size_t k=next(n);k<words[n].list.size()) if (auto& t=words[n].list[k];t!="l" && t!="r" && t!="left" && t!="right") ++first[t];
        for (auto& [word,times]:first) if (times>joints/2) for (size_t n=0;n<count;++n) if (size_t k=next(n);k<words[n].list.size() && words[n].list[k]==word) {
            again=true;past[n]=k+1;
            if (auto& key=words[n].key;key.rfind(word,0)==0 && key.size()>word.size()) key=key.substr(word.size());
        }
    }
    std::vector<int> body(Places,-1);
    std::vector<int> rank(Places,INT_MAX);
    auto hangs=[&](int n,int on) {for (;n>=0;n=m.nodes[size_t(n)].parent) if (n==on) return true;return false;};
    auto offer=[&](int place,int n,int value) {
        value+=joint[size_t(n)]?0:100;
        if (value<rank[size_t(place)]) {rank[size_t(place)]=value;body[size_t(place)]=n;}
    };
    struct Known {int place; std::vector<std::string> keys;};
    static const std::vector<Known> middle={{Hips,{"pelvis","hips","hip","waist"}},{Neck,{"neck"}},{Head,{"head"}},{Jaw,{"jaw","mjaw","jawbone"}}};
    static const std::vector<Known> sides={
        {Shoulder,{"clavicle","shoulder","collar","shoulderblade"}},{Arm,{"upperarm","uparm","shldrbend","shldr","armupper","arm"}},
        {Elbow,{"forearm","lowerarm","lowarm","forearmbend","armlower","elbow"}},{Hand,{"hand","wrist","palm"}},
        {Thigh,{"thigh","upperleg","upleg","thighbend","legupper","hip","leg"}},{Calf,{"calf","lowerleg","shin","lowleg","shinbend","leglower","knee","leg"}},
        {Foot,{"foot","ankle"}},{Toe,{"toe","toes","toebase","ball"}},{LeftEye,{"eye"}}};
    static const std::vector<std::vector<std::string>> digits={{"thumb"},{"index"},{"middle","mid"},{"ring"},{"pinky","little","small"}};
    std::map<int,std::vector<int>> fingers;
    for (int n=0;n<int(count);++n) {
        auto& w=words[size_t(n)];
        if (w.spare) continue;
        if (!w.side) {
            for (auto& k:middle) for (size_t i=0;i<k.keys.size();++i) if (w.key==k.keys[i]) offer(k.place,n,int(i)*2+(w.digits.empty() || std::stoi(w.digits.substr(0,4))<=1?0:1));
            continue;
        }
        for (auto& k:sides) for (size_t i=0;i<k.keys.size();++i) if (w.key==k.keys[i])
            offer(k.place==LeftEye?LeftEye+w.side-1:k.place+(w.side==2?RightSide:0),n,int(i));
        std::string key=w.key;
        if (key.rfind("hand",0)==0 && key.size()>4) key=key.substr(4);
        int finger=-1;
        for (size_t d=0;d<digits.size();++d) for (auto& name:digits[d]) if (key==name || key==name+"finger" || key==name+"proximal" || key==name+"intermediate" || key==name+"distal") finger=int(d);
        if (key=="finger" && !w.digits.empty()) finger=std::min(4,w.digits[0]-'0');
        if (finger>=0) fingers[(w.side-1)*5+finger].push_back(n); // parents come first
    }
    // "LeftLeg" is the shin where there is a "LeftUpLeg", and the thigh where there is only a knee below it
    for (int side:{0,int(RightSide)}) if (body[size_t(Thigh+side)]>=0 && body[size_t(Thigh+side)]==body[size_t(Calf+side)]) body[size_t(Calf+side)]=-1;
    for (int side:{0,int(RightSide)}) if (int h=body[size_t(Hand+side)],e=body[size_t(Elbow+side)];h>=0 && e>=0) {
        // Some have a wrist and then a hand
        int p=m.nodes[size_t(h)].parent;
        if (p>=0 && p!=e && m.nodes[size_t(p)].parent==e && words[size_t(p)].key=="wrist") body[size_t(Hand+side)]=p;
    }
    for (int side:{0,int(RightSide)}) {
        int hip=body[size_t(Thigh+side)],knee=body[size_t(Calf+side)],foot=body[size_t(Foot+side)],toe=body[size_t(Toe+side)];
        if (hip>=0 && knee>=0 && foot>=0 && hangs(knee,hip)) m.legs.push_back({hip,knee,foot,toe>=0 && hangs(toe,foot)?toe:-1});
    }
    if (m.legs.size()!=2) {m.legs.clear();return;}
    auto at=[&](int n) {return place_of(m.bind[size_t(n)]);};
    for (int p:{int(Hips),int(Neck),int(Head),int(Arm),int(Elbow),int(Hand),Arm+RightSide,Elbow+RightSide,Hand+RightSide}) if (p!=Neck && body[size_t(p)]<0) return;
    auto tall=at(body[Head])-at(body[Hips]);
    if (XMVectorGetY(tall)<length(XMVectorSetY(tall,0))) {
        // Four legs, whose hands are feet
        for (int side:{0,int(RightSide)}) {
            int hand=body[size_t(Hand+side)],toe=-1;
            for (int f=0;f<5 && toe<0;++f) if (auto it=fingers.find((side?5:0)+f);it!=fingers.end()) toe=it->second[0];
            if (hangs(hand,body[size_t(Elbow+side)])) m.legs.push_back({body[size_t(Arm+side)],body[size_t(Elbow+side)],hand,toe});
        }
        return;
    }
    for (auto& [f,list]:fingers) for (size_t i=0;i<list.size() && i<3;++i) body[size_t(Fingers+(f/5)*15+f%5*3+int(i))]=list[i];
    // The back is whatever lies between the hips and the neck, by any name
    std::vector<int> back;
    for (int n=m.nodes[size_t(body[Neck]>=0?body[Neck]:body[Head])].parent;n>=0 && n!=body[Hips];n=m.nodes[size_t(n)].parent) back.insert(back.begin(),n);
    if (!back.empty()) {body[Spine]=back.front();body[Upper]=back.back();body[Chest]=back[back.size()/2];}
    m.human=body;
}

// ---- clips for another body
struct Frame {XMFLOAT4 r{0,0,0,1}; XMFLOAT3 t{0,0,0},s{1,1,1};};
static Frame under(const Frame& f,const Pose& p) {
    Frame out;
    XMStoreFloat4(&out.r,XMQuaternionMultiply(q4(p.r),q4(f.r)));
    XMStoreFloat3(&out.t,v3(f.t)+XMVector3Rotate(v3(p.t)*v3(f.s),q4(f.r)));
    XMStoreFloat3(&out.s,v3(f.s)*v3(p.s));
    return out;
}
// A body as it stands with its arms stretched out, looking along +Z: what both skeletons are compared in.
struct Body {
    std::vector<XMFLOAT4> ref;                 // per node, how it is turned in that pose. w=2 where it does not matter
    std::vector<XMFLOAT3> at;                  // per node, where it was in the pose of its file, turned to look along +Z
    XMFLOAT4 facing{0,0,0,1};
    std::vector<std::pair<int,float>> back;    // the bones of the spine and how high each sits between hips and neck
    float leg=1;
};
static Body stand(const Model& m) {
    auto& h=m.human;
    const size_t count=m.nodes.size();
    std::vector<Frame> rest(count);
    for (size_t n=0;n<count;++n) rest[n]=under(m.nodes[n].parent>=0?rest[size_t(m.nodes[n].parent)]:Frame{},m.nodes[n].rest);
    // A file may store some moment of a movement as the pose of its bones. The skin knows the one it was made in.
    std::vector<Frame> skin=rest;
    std::vector<uint8_t> known(count);
    for (auto& s:m.skins) for (size_t k=0;k<s.joints.size();++k) {
        auto n=size_t(s.joints[k]);
        XMFLOAT4X4 w;
        XMStoreFloat4x4(&w,XMMatrixInverse(nullptr,XMLoadFloat4x4(&s.inverse[k])));
        XMStoreFloat4(&skin[n].r,turn_of(w));XMStoreFloat3(&skin[n].t,place_of(w));known[n]=1;
    }
    // The nodes above may turn the whole figure round
    auto wide=[&](const std::vector<Frame>& f) {return XMVectorSetY(v3(f[size_t(h[Thigh+RightSide])].t)-v3(f[size_t(h[Thigh])].t),0);};
    if (XMVectorGetX(XMVector3Dot(wide(rest),wide(skin)))<0) for (auto& f:skin) {
        auto half=XMVectorSet(0,1,0,0);
        XMStoreFloat4(&f.r,XMQuaternionMultiply(q4(f.r),half));XMStoreFloat3(&f.t,XMVector3Rotate(v3(f.t),half));
    }
    auto upright=[&](const std::vector<Frame>& f) {auto up=XMVector3Normalize(v3(f[size_t(h[Head])].t)-v3(f[size_t(h[Hips])].t));return XMVectorGetY(up)>.9f;};
    bool all=true;
    for (int p:{int(Hips),int(Head),int(Arm),int(Elbow),int(Hand),int(Thigh),int(Calf),int(Foot)}) all&=known[size_t(h[size_t(p)])]!=0 && (p<Arm || known[size_t(h[size_t(p+RightSide)])]!=0);
    float mine=length(v3(rest[size_t(h[Calf])].t)-v3(rest[size_t(h[Thigh])].t)),its=length(v3(skin[size_t(h[Calf])].t)-v3(skin[size_t(h[Thigh])].t));
    if (all && upright(skin) && its>1e-5f) {
        for (size_t n=0;n<count;++n) if (known[n]) {rest[n].r=skin[n].r;XMStoreFloat3(&rest[n].t,v3(skin[n].t)*(mine/its));}
        else rest[n]=under(m.nodes[n].parent>=0?rest[size_t(m.nodes[n].parent)]:Frame{},m.nodes[n].rest);
    }
    Body b;
    b.ref.assign(count,{0,0,0,2});b.at.resize(count);
    auto across=v3(rest[size_t(h[Thigh+RightSide])].t)-v3(rest[size_t(h[Thigh])].t);
    auto facing=XMQuaternionRotationRollPitchYaw(0,std::atan2(XMVectorGetZ(across),XMVectorGetX(across)),0);
    XMStoreFloat4(&b.facing,facing);
    for (size_t n=0;n<count;++n) XMStoreFloat3(&b.at[n],XMVector3Rotate(v3(rest[n].t),facing));
    auto turned=[&](int n) {return XMQuaternionMultiply(q4(rest[size_t(n)].r),facing);};
    auto set=[&](int n,XMVECTOR q) {if (n>=0) XMStoreFloat4(&b.ref[size_t(n)],XMQuaternionNormalize(q));};
    auto to=[&](int a,int c) {return v3(b.at[size_t(c)])-v3(b.at[size_t(a)]);};
    for (int p:{int(Hips),int(Neck),int(Head),int(Shoulder),Shoulder+RightSide,int(Jaw),int(LeftEye),int(RightEye)}) if (int n=h[size_t(p)];n>=0) set(n,turned(n));
    for (int side:{0,int(RightSide)}) {
        auto out=XMVectorSet(side?1.f:-1.f,0,0,0),down=XMVectorSet(0,-1,0,0);
        int a=h[size_t(Arm+side)],e=h[size_t(Elbow+side)],w=h[size_t(Hand+side)];
        auto by=arc(to(a,e),out);
        set(a,XMQuaternionMultiply(turned(a),by));
        by=XMQuaternionMultiply(by,arc(XMVector3Rotate(to(e,w),by),out));
        set(e,XMQuaternionMultiply(turned(e),by));
        // The hand lies flat, its fingers side by side from front to back
        const int* finger=&h[size_t(Fingers+(side?15:0))];
        if (int index=finger[3],little=finger[12]>=0?finger[12]:finger[9];index>=0 && little>=0) {
            auto middle=finger[6]>=0?finger[6]:index;
            by=XMQuaternionMultiply(by,arc(XMVector3Rotate(to(w,middle),by),out));
            auto flat=XMVectorSetX(XMVector3Rotate(to(little,index),by),0);
            if (length(flat)>1e-4f) by=XMQuaternionMultiply(by,XMQuaternionRotationAxis(XMVectorSet(1,0,0,0),std::atan2(-XMVectorGetY(flat),XMVectorGetZ(flat))));
        }
        set(w,XMQuaternionMultiply(turned(w),by));
        for (int f=0;f<5;++f) for (int k=0;k<3;++k) if (int n=finger[f*3+k];n>=0) {
            auto straight=by;
            int next=k<2?finger[f*3+k+1]:-1,from=n;
            if (next<0 && k>0) {next=n;from=finger[f*3+k-1];}
            if (f && next>=0) straight=XMQuaternionMultiply(by,arc(XMVector3Rotate(to(from,next),by),out));
            set(n,XMQuaternionMultiply(turned(n),straight));
        }
        int t=h[size_t(Thigh+side)],c=h[size_t(Calf+side)],f=h[size_t(Foot+side)],o=h[size_t(Toe+side)];
        by=arc(to(t,c),down);
        set(t,XMQuaternionMultiply(turned(t),by));
        set(c,XMQuaternionMultiply(turned(c),XMQuaternionMultiply(by,arc(XMVector3Rotate(to(c,f),by),down))));
        // Soles are flat in the pose of a file. Only turned out feet are turned in.
        auto toes=o>=0?to(f,o):XMVectorSet(0,0,1,0);
        auto in=XMQuaternionRotationRollPitchYaw(0,-std::atan2(XMVectorGetX(toes),XMVectorGetZ(toes)),0);
        if (length(XMVectorSetY(toes,0))<1e-4f || XMVectorGetZ(toes)<0) in=XMQuaternionIdentity();
        set(f,XMQuaternionMultiply(turned(f),in));if (o>=0) set(o,XMQuaternionMultiply(turned(o),in));
    }
    float low=b.at[size_t(h[Hips])].y,high=b.at[size_t(h[Neck]>=0?h[Neck]:h[Head])].y;
    std::vector<int> back;
    for (int n=h[Upper];n>=0 && n!=h[Hips];n=m.nodes[size_t(n)].parent) back.insert(back.begin(),n);
    for (size_t k=0;k<back.size();++k) {
        float from=b.at[size_t(back[k])].y,till=k+1<back.size()?b.at[size_t(back[k+1])].y:high;
        b.back.push_back({back[k],std::clamp(((from+till)/2-low)/std::max(1e-4f,high-low),0.f,1.f)});
        set(back[k],turned(back[k]));
    }
    b.leg=length(to(h[Thigh],h[Calf]))+length(to(h[Calf],h[Foot]));
    return b;
}
static Clip borrow(const Model& m,const Body& mine,const Model& from,const Body& its,const Clip& c) {
    Clip out;
    out.name=c.name;out.seconds=c.seconds;out.rate=c.rate;out.frames=c.frames;
    const size_t count=m.nodes.size();
    out.nodes.resize(count);
    auto &h=m.human,&g=from.human;
    // Some skeletons carry the hips with a bone in the same place
    int carrier=h[Hips];
    for (int p=m.nodes[size_t(carrier)].parent;p>=0 && m.nodes[size_t(p)].parent>=0 && length(v3(mine.at[size_t(p)])-v3(mine.at[size_t(h[Hips])]))<mine.leg*.03f;p=m.nodes[size_t(p)].parent) carrier=p;
    std::vector<int> source(count,-1); // the bone whose turn each one takes over
    for (int p=0;p<Places;++p) if (h[size_t(p)]>=0 && g[size_t(p)]>=0 && p!=Spine && p!=Chest && p!=Upper) source[size_t(h[size_t(p)])]=g[size_t(p)];
    std::vector<float> high(count,-1);
    for (auto& [n,at]:mine.back) high[size_t(n)]=at;
    for (int n=h[Hips];n!=carrier;) {n=m.nodes[size_t(n)].parent;high[size_t(n)]=0;}
    std::vector<uint8_t> loose(count);         // limbs that do not hang on the bone above them, as with feet that something else pulls
    auto hangs=[&](int n,int on) {for (;n>=0;n=m.nodes[size_t(n)].parent) if (n==on) return true;return false;};
    std::vector<int> holder(count,-1);
    for (int side:{0,int(RightSide)}) for (auto [up,low]:{std::pair{int(Calf),int(Foot)},{int(Elbow),int(Hand)}}) {
        int a=h[size_t(up+side)],b=h[size_t(low+side)];
        if (!hangs(b,a)) {loose[size_t(b)]=1;holder[size_t(b)]=a;}
    }
    std::vector<int> order,later; // such a limb can come before the bone that it follows
    std::vector<uint8_t> late(count);
    for (size_t n=0;n<count;++n) {
        int p=m.nodes[n].parent;
        late[n]=loose[n] || (p>=0 && late[size_t(p)]);
        (late[n]?later:order).push_back(int(n));
    }
    order.insert(order.end(),later.begin(),later.end());
    for (size_t n=0;n<count;++n) if (source[n]>=0 || high[n]>=0) out.nodes[n].r.resize(size_t(c.frames));
    out.nodes[size_t(carrier)].t.resize(size_t(c.frames));
    for (size_t n=0;n<count;++n) if (loose[n]) out.nodes[n].t.resize(size_t(c.frames));
    auto face=q4(mine.facing),away=XMQuaternionConjugate(face),turn=q4(its.facing);
    const float k=mine.leg/its.leg;
    auto height=[&](const Model& of,const Body& b) {return b.at[size_t(of.human[Foot])].y;};
    // Some bodies hang in the air until a movement lets them down
    const float air=m.bounds.min.y>mine.leg*.03f && m.bounds.max.y>m.bounds.min.y?m.bounds.min.y:0;
    const float my_foot=height(m,mine)-air,its_foot=height(from,its);
    auto hips=v3(mine.at[size_t(h[Hips])]),its_hips=v3(its.at[size_t(g[Hips])]);
    const float tall=(XMVectorGetY(hips)-air-my_foot)/std::max(1e-4f,XMVectorGetY(its_hips)-its_foot);
    std::vector<Frame> there(from.nodes.size()),here(count);
    std::vector<XMFLOAT4> change(from.nodes.size());
    for (int f=0;f<c.frames;++f) {
        for (size_t n=0;n<there.size();++n) {
            there[n]=under(from.nodes[n].parent>=0?there[size_t(from.nodes[n].parent)]:Frame{},sample(c,int(n),float(f)/c.rate,from.nodes[n].rest));
            if (its.ref[n].w!=2) XMStoreFloat4(&change[n],XMQuaternionMultiply(XMQuaternionConjugate(q4(its.ref[n])),XMQuaternionMultiply(q4(there[n].r),turn)));
        }
        auto spine=[&](float at) {
            int below=g[Hips];
            float from_at=0;
            for (auto& [n,y]:its.back) {
                if (y>=at) return XMQuaternionSlerp(q4(change[size_t(below)]),q4(change[size_t(n)]),y>from_at?(at-from_at)/(y-from_at):1);
                below=n;from_at=y;
            }
            return q4(change[size_t(below)]);
        };
        auto place=[&](int p) {return XMVector3Rotate(v3(there[size_t(g[size_t(p)])].t),turn);};
        XMFLOAT4 more[2][2]={{{0,0,0,1},{0,0,0,1}},{{0,0,0,1},{0,0,0,1}}};
        // First as the turns alone would have it, then with legs of another build put where the feet belong
        for (int pass=0;pass<2;++pass) {
            for (int node:order) {
                auto n=size_t(node);
                auto rest=m.nodes[n].rest;
                Frame up=m.nodes[n].parent>=0?here[size_t(m.nodes[n].parent)]:Frame{};
                auto& ch=out.nodes[n];
                if (int(n)==carrier) {
                    auto to=place(Hips)-its_hips;
                    auto at=XMVectorSetY(hips+to*k,my_foot+(XMVectorGetY(place(Hips))-its_foot)*tall);
                    at=XMVector3Rotate(at,away);
                    XMStoreFloat3(&rest.t,XMVector3Rotate(at-v3(up.t),XMQuaternionConjugate(q4(up.r)))/v3(up.s));
                    ch.t[size_t(f)]=rest.t;
                }
                if (loose[n]) {
                    auto& on=here[size_t(holder[n])];
                    auto along=XMVector3Rotate(v3(mine.at[n])-v3(mine.at[size_t(holder[n])]),XMQuaternionConjugate(q4(mine.ref[size_t(holder[n])])));
                    along=XMVectorSet(0,-length(along),0,0);
                    if (int(n)==h[Hand] || int(n)==h[Hand+RightSide]) along=XMVectorSet(int(n)==h[Hand]?length(along):-length(along),0,0,0);
                    auto bent=XMQuaternionMultiply(XMQuaternionConjugate(q4(mine.ref[size_t(holder[n])])),q4(on.r));
                    XMStoreFloat3(&rest.t,XMVector3Rotate(v3(on.t)+XMVector3Rotate(along,bent)-v3(up.t),XMQuaternionConjugate(q4(up.r)))/v3(up.s));
                    ch.t[size_t(f)]=rest.t;
                }
                if (!ch.r.empty()) {
                    auto by=high[n]>=0?spine(high[n]):q4(change[size_t(source[n])]);
                    auto world=XMQuaternionMultiply(XMQuaternionMultiply(q4(mine.ref[n].w==2?XMFLOAT4(0,0,0,1):mine.ref[n]),by),away);
                    if (mine.ref[n].w==2) world=XMQuaternionMultiply(XMQuaternionMultiply(turn_of(m.bind[n]),face),XMQuaternionMultiply(by,away));
                    for (int side=0;side<2;++side) {
                        if (int(n)==h[size_t(Thigh+side*RightSide)]) world=XMQuaternionMultiply(world,q4(more[side][0]));
                        if (int(n)==h[size_t(Calf+side*RightSide)]) world=XMQuaternionMultiply(world,q4(more[side][1]));
                    }
                    XMStoreFloat4(&rest.r,XMQuaternionNormalize(XMQuaternionMultiply(world,XMQuaternionConjugate(q4(up.r)))));
                    ch.r[size_t(f)]=rest.r;
                }
                here[n]=under(up,rest);
            }
            if (pass) break;
            for (int side=0;side<2;++side) {
                int o=side*RightSide;
                auto a=v3(here[size_t(h[size_t(Thigh+o)])].t),b=v3(here[size_t(h[size_t(Calf+o)])].t),e=v3(here[size_t(h[size_t(Foot+o)])].t);
                auto way=place(Foot+o)-place(Thigh+o);
                auto goal=XMVector3Rotate(a,face)+way*k;
                goal=XMVector3Rotate(XMVectorSetY(goal,my_foot+(XMVectorGetY(place(Foot+o))-its_foot)*k),away);
                float ab=length(b-a),be=length(e-b),at=std::clamp(length(goal-a),std::abs(ab-be)+1e-4f,(ab+be)*.9995f);
                auto forward=XMVector3Normalize(goal-a),bend=b-a;
                bend=bend-forward*XMVector3Dot(bend,forward);
                if (length(bend)<ab*.02f) bend=XMVector3Rotate(XMVectorSet(0,0,1,0),away);
                bend=XMVector3Normalize(bend-forward*XMVector3Dot(bend,forward));
                float cosine=std::clamp((ab*ab+at*at-be*be)/(2*ab*at),-1.f,1.f);
                auto knee=a+forward*(cosine*ab)+bend*(std::sqrt(1-cosine*cosine)*ab);
                XMStoreFloat4(&more[side][0],arc(b-a,knee-a));
                XMStoreFloat4(&more[side][1],arc(e-b,goal-knee));
            }
        }
    }
    return out;
}

// ---- easing
static XMVECTOR to_vector(XMVECTOR q) {        // a rotation as an axis as long as its angle
    if (XMVectorGetW(q)<0) q=-q;
    float s=length(q);
    return s<1e-6f?q*2:q*(2*std::atan2(s,XMVectorGetW(q))/s);
}
static XMVECTOR to_turn(XMVECTOR v) {
    float a=length(v);
    return a<1e-6f?XMQuaternionNormalize(XMVectorSetW(v*.5f,1)):XMQuaternionRotationNormal(v/a,a);
}
static void settle(Instance& i,float dt) {
    if (!i.ease) return;
    auto& e=*i.ease;
    const size_t count=i.pose.size();
    if (dt>0 && e.wish>0) {
        for (size_t n=0;n<count;++n) if (e.where.empty() || e.where[n]>0) {
            auto& b=e.bones[n];
            auto turn=q4(e.last[n].r),at=v3(e.last[n].t);
            b.spin={};b.pace={};
            if (e.known>1) {
                auto spin=to_vector(XMQuaternionMultiply(XMQuaternionConjugate(q4(e.before[n].r)),turn))/e.step,pace=(at-v3(e.before[n].t))/e.step;
                XMStoreFloat3(&b.spin,spin);XMStoreFloat3(&b.pace,pace);
                turn=XMQuaternionMultiply(turn,to_turn(spin*dt));at=at+pace*dt;
            }
            XMStoreFloat3(&b.turn,to_vector(XMQuaternionMultiply(XMQuaternionConjugate(q4(i.pose[n].r)),turn)));
            XMStoreFloat3(&b.move,at-v3(i.pose[n].t));
            b.pull=5.8f/e.wish;b.stage=1;
        }
        e.busy=true;e.wish=0;
    }
    if (dt>0) std::swap(e.before,e.last);
    if (e.busy) {
        if (e.aim.size()!=count) e.aim=i.pose;
        if (dt>0) e.busy=false;
        for (size_t n=0;n<count;++n) {
            auto& b=e.bones[n];
            const auto aim=i.pose[n];
            if (b.stage) {
                auto turn=v3(b.turn),spin=v3(b.spin),move=v3(b.move),pace=v3(b.pace);
                if (dt>0 && b.stage>1) {
                    if (b.stage==2) {
                        // Now the speed of the new pose is known too, and only the difference has to die out
                        spin=spin-to_vector(XMQuaternionMultiply(XMQuaternionConjugate(q4(e.aim[n].r)),q4(aim.r)))/dt;
                        pace=pace-(v3(aim.t)-v3(e.aim[n].t))/dt;
                        if (float fast=length(spin);fast>14) spin=spin*(14/fast);
                    }
                    const float fall=std::exp(-b.pull*dt);
                    auto j=spin+turn*b.pull,l=pace+move*b.pull;
                    turn=(turn+j*dt)*fall;spin=(spin-j*(b.pull*dt))*fall;
                    move=(move+l*dt)*fall;pace=(pace-l*(b.pull*dt))*fall;
                    XMStoreFloat3(&b.turn,turn);XMStoreFloat3(&b.spin,spin);XMStoreFloat3(&b.move,move);XMStoreFloat3(&b.pace,pace);
                }
                if (dt>0) b.stage=std::min(3,b.stage+1);
                if (b.stage==3 && length(turn)<1e-4f && length(move)<1e-5f && length(spin)<1e-3f) b.stage=0;
                else e.busy=true;
                XMStoreFloat4(&i.pose[n].r,XMQuaternionNormalize(XMQuaternionMultiply(q4(aim.r),to_turn(turn))));
                XMStoreFloat3(&i.pose[n].t,v3(aim.t)+move);
            }
            if (dt>0) e.aim[n]=aim;
        }
    }
    if (dt<=0) return;
    if (!e.busy) e.aim.clear();
    e.last=i.pose;e.step=dt;e.known=std::min(2,e.known+1);
}

void nudge(const Model& m,Instance& i) {
    for (auto& k:i.nudges) {
        auto& p=i.bent[size_t(k.node)];
        int up=m.nodes[size_t(k.node)].parent;
        XMVECTOR s=XMVectorReplicate(1),r=XMQuaternionIdentity(),t;
        if (up>=0) XMMatrixDecompose(&s,&r,&t,XMLoadFloat4x4(&m.bind[size_t(up)]));
        XMStoreFloat3(&p.t,v3(p.t)+XMVector3InverseRotate(v3(k.move),r)/s);
        XMStoreFloat4(&p.r,XMQuaternionNormalize(XMQuaternionMultiply(q4(p.r),XMQuaternionMultiply(XMQuaternionMultiply(r,q4(k.turn)),XMQuaternionConjugate(r)))));
    }
}

// ---- springs
void swing(const Model& m,Instance& i,const XMFLOAT4X4& root) {
    auto& s=*i.sway;
    const size_t count=s.bones.size();
    XMVECTOR size,facing,origin;
    if (!count || !XMMatrixDecompose(&size,&facing,&origin,XMLoadFloat4x4(&root))) return;
    const float dt=std::min(s.due,.1f),scale=XMVectorGetY(size);
    s.due=0;
    // Everything relative to the root, or the numbers get coarse far out in a large world
    auto turned=XMMatrixScalingFromVector(size)*XMMatrixRotationQuaternion(facing);
    static thread_local std::vector<XMFLOAT4X4> anchor,body;
    anchor.resize(count);body.resize(s.solid.size());
    for (size_t b=0;b<count;++b) if (s.above[b]<0) {
        int p=m.nodes[size_t(s.bones[b].node)].parent;
        XMStoreFloat4x4(&anchor[b],(p>=0?XMLoadFloat4x4(&i.space[size_t(p)]):XMMatrixIdentity())*turned);
    }
    for (size_t k=0;k<body.size();++k) XMStoreFloat4x4(&body[k],XMLoadFloat4x4(&i.space[size_t(s.solid[k].node)])*turned);
    auto moved=v3(s.root)-origin;
    if (length(moved)>std::max(1.5f*scale,60*dt)) s.fresh=true;    // put somewhere else
    struct Hold {XMVECTOR r,t,aim;};           // how each bone is turned in this moment, where it begins, and where its end would like to be
    static thread_local wi::vector<Hold> hold;
    static thread_local wi::vector<XMVECTOR> x,old,want;
    struct Limb {XMVECTOR a,line,over;float radius;};
    static thread_local wi::vector<Limb> limbs;
    static thread_local std::vector<float> reach,bend;
    limbs.resize(s.solid.size());
    hold.resize(count);x.resize(count);old.resize(count);want.resize(count);reach.resize(count);bend.resize(count);
    for (size_t b=0;b<count;++b) {x[b]=s.fresh?XMVectorZero():v3(s.at[b])+moved;reach[b]=length(v3(xm(s.bones[b].tail)))*scale;bend[b]=std::cos(std::min(s.bones[b].limit,XM_PI));}
    struct Hung {XMVECTOR big,r0,t0,r1,t1;};       // where the first bones hang, before and now
    static thread_local wi::vector<Hung> hung;
    hung.resize(count);
    for (size_t b=0;b<count;++b) if (s.above[b]<0) {
        auto& a=hung[b];
        XMVECTOR none;
        XMMatrixDecompose(&a.big,&a.r1,&a.t1,XMLoadFloat4x4(&anchor[b]));a.r0=a.r1;a.t0=a.t1;
        if (!s.fresh && XMMatrixDecompose(&none,&a.r0,&a.t0,XMLoadFloat4x4(&s.anchor[b]))) a.t0=a.t0+moved;
    }
    auto start=[&](size_t b,float f) {
        XMVECTOR r,t;
        auto& pose=i.bent[size_t(s.bones[b].node)];
        if (int up=s.above[b];up>=0) {r=hold[size_t(up)].r;t=hold[size_t(up)].t+XMVector3Rotate(v3(pose.t)*(scale*s.made[b]),r);}
        else {
            auto& a=hung[b];
            r=f<1?XMQuaternionSlerp(a.r0,a.r1,f):a.r1;t=f<1?XMVectorLerp(a.t0,a.t1,f):a.t1;
            t=t+XMVector3Rotate(v3(pose.t)*a.big,r);
        }
        hold[b].t=t;hold[b].r=XMQuaternionMultiply(q4(pose.r),r);
        hold[b].aim=t+XMVector3Rotate(v3(xm(s.bones[b].tail))*scale,hold[b].r);
    };
    auto point=[&](size_t b) {hold[b].r=XMQuaternionMultiply(hold[b].r,arc(hold[b].aim-hold[b].t,x[b]-hold[b].t));};
    if (s.fresh) for (size_t b=0;b<count;++b) {start(b,1);x[b]=hold[b].aim;s.speed[b]={};}
    const int steps=s.fresh || dt<=0?0:std::clamp(int(std::ceil(dt*120)),1,12);
    const float h=steps?dt/float(steps):0;
    for (size_t b=0;b<count;++b) want[b]=s.fresh?hold[b].aim:v3(s.aim[b])+moved;
    for (int step=0;step<steps;++step) {
        const float f=float(step+1)/float(steps);
        for (size_t k=0;k<limbs.size();++k) {
            auto& c=s.solid[k];
            auto world=XMLoadFloat4x4(&body[k]);
            if (f<1) world=XMLoadFloat4x4(&s.body[k])*XMMatrixTranslationFromVector(moved)*(1-f)+world*f;
            auto a=XMVector3Transform(v3(xm(c.a)),world),line=XMVector3Transform(v3(xm(c.b)),world)-a;
            limbs[k]={a,line,line/std::max(1e-9f,XMVectorGetX(XMVector3LengthSq(line))),c.radius*scale};
        }
        for (size_t b=0;b<count;++b) {
            auto& set=s.bones[b];
            start(b,f);
            old[b]=x[b];
            // The joint resists against the bone it hangs on, the air against how fast it goes through it. Both exact for any length of step
            auto v=v3(s.speed[b])+((hold[b].aim-x[b])*set.stiffness+XMVectorSet(0,-9.81f*set.gravity*scale,0,0))*h;
            auto carried=(hold[b].aim-want[b])/h,wind=v3(xm(s.wind));
            v=carried+(v-carried)*std::exp(-set.damping*h);
            v=wind+(v-wind)*std::exp(-set.drag*h);
            x[b]=x[b]+v*h;
            auto way=x[b]-hold[b].t;
            float away=length(way);
            x[b]=away>1e-6f?hold[b].t+way*(reach[b]/away):hold[b].aim;
            want[b]=hold[b].aim;
            point(b);
        }
        for (int round=0;round<2;++round) {
            for (size_t b=0;b<count;++b) if (int k=s.bones[b].side;k>=0) {
                // Neighbours in a cloth stay about as far apart as they were made
                auto d=x[b]-x[size_t(k)];
                float now=length(d),made=length(want[b]-want[size_t(k)]);
                float to=std::clamp(now,made*.7f,made*1.04f);
                if (now>1e-5f && now!=to) {auto by=d*((to-now)/now*.5f);x[b]=x[b]+by;x[size_t(k)]=x[size_t(k)]-by;}
                // and it bends in soft folds: the one in the middle goes with those beside it
                if (int away=s.bones[size_t(k)].side;away>=0 && away!=int(b)) {
                    size_t m=size_t(k),e=size_t(away);
                    auto by=((x[m]-(x[b]+x[e])*.5f)-(want[m]-(want[b]+want[e])*.5f))*.25f;
                    x[m]=x[m]-by;x[b]=x[b]+by*.5f;x[e]=x[e]+by*.5f;
                }
            }
            for (size_t b=0;b<count;++b) {
                auto& set=s.bones[b];
                if (int up=s.above[b];up>=0) {
                    auto offset=v3(i.bent[size_t(set.node)].t)*(scale*s.made[b]);
                    hold[b].t=length(offset)>1e-5f?hold[size_t(up)].t+XMVector3Normalize(x[size_t(up)]-hold[size_t(up)].t)*XMVector3Length(offset):x[size_t(up)];
                }
                if (set.radius>=0) for (auto& c:limbs) {
                    auto off=[&](XMVECTOR p) {auto d=p-c.a;return d-c.line*XMVectorSaturate(XMVector3Dot(d,c.over));}; // from the nearest point of its middle line
                    auto from=off(x[b]);
                    float room=c.radius+set.radius*scale,away=XMVectorGetX(XMVector3LengthSq(from));
                    if (away>=room*room || away<1e-12f) continue;
                    away=std::sqrt(away);room=std::min(room,length(off(want[b])));
                    if (away<room) x[b]=x[b]+from*(room/away-1);
                }
                auto way=x[b]-hold[b].t,to=want[b]-hold[b].t;
                if (set.limit>0) {
                    float along=XMVectorGetX(XMVector3Dot(way,to)),both=std::sqrt(XMVectorGetX(XMVector3LengthSq(way))*XMVectorGetX(XMVector3LengthSq(to)));
                    if (along<bend[b]*both) way=XMVector3Rotate(to,XMQuaternionSlerp(XMQuaternionIdentity(),arc(to,way),set.limit/std::acos(std::max(-1.f,along/both))));
                }
                float away=length(way);
                if (away>1e-6f) x[b]=hold[b].t+way*(reach[b]/away);
            }
        }
        for (size_t b=0;b<count;++b) {
            auto v=(x[b]-old[b])/h;
            float fast=length(v);
            if (fast>40) v=v*(40/fast);
            XMStoreFloat3(&s.speed[b],v);
        }
        for (size_t b=0;b<count;++b) if (int k=s.bones[b].side;k>=0) {
            auto by=(v3(s.speed[size_t(k)])-v3(s.speed[b]))*(.5f-.5f*std::exp(-30*h));
            XMStoreFloat3(&s.speed[b],v3(s.speed[b])+by);XMStoreFloat3(&s.speed[size_t(k)],v3(s.speed[size_t(k)])-by);
        }
    }
    static thread_local std::vector<uint8_t> touched;
    static thread_local std::vector<int> of;
    touched.assign(m.nodes.size(),0);of.assign(m.nodes.size(),-1);
    for (size_t b=0;b<count;++b) of[size_t(s.bones[b].node)]=int(b);
    auto back=XMQuaternionConjugate(facing);
    for (size_t n=size_t(s.bones[0].node);n<m.nodes.size();++n) {
        int p=m.nodes[n].parent;
        if (int b=of[n];b>=0) {
            start(size_t(b),1);
            point(size_t(b));
            XMVECTOR made,r,t;
            XMMatrixDecompose(&made,&r,&t,XMLoadFloat4x4(&i.space[n]));
            XMStoreFloat4x4(&i.space[n],XMMatrixScalingFromVector(made)*XMMatrixRotationQuaternion(XMQuaternionMultiply(hold[size_t(b)].r,back))*XMMatrixTranslationFromVector(XMVector3Rotate(hold[size_t(b)].t,back)/size));
            touched[n]=1;
        } else if (p>=0 && touched[size_t(p)]) {
            XMStoreFloat4x4(&i.space[n],matrix(i.bent[n])*XMLoadFloat4x4(&i.space[size_t(p)]));
            touched[n]=1;
        }
    }
    for (size_t b=0;b<count;++b) {XMStoreFloat3(&s.at[b],x[b]);XMStoreFloat3(&s.aim[b],hold[b].aim);}
    s.anchor=anchor;s.body=body;
    XMStoreFloat3(&s.root,origin);
    s.fresh=false;
}
} // namespace ara
using namespace ara;

ARA float ara_model_stride(int id,int index) {
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->clips.size())) return 0;
    read_steps(*m,m->clips[size_t(index)]);
    return m->clips[size_t(index)].stride;
}
ARA int ara_model_steps(int id,int index,float* phase) {
    *phase=0;
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->clips.size())) return 0;
    auto& c=m->clips[size_t(index)];
    read_steps(*m,c);
    *phase=c.phase;
    return c.cycles;
}
ARA float ara_model_travel(int id,int index,int loop,float from,float to,vec3* move) {
    *move={};
    auto* m=model_at(id);
    if (!m || index<0 || index>=int(m->clips.size())) return 0;
    auto& c=m->clips[size_t(index)];
    auto [a,before]=gone(*m,c,from,loop!=0);
    auto [b,after]=gone(*m,c,to,loop!=0);
    auto way=(b-a)*std::exp(plane(0,-before));
    *move={way.imag(),0,way.real()};
    return loop?after-before:around(after-before);
}
ARA int ara_model_human(int id,int* bones,int max) {
    auto* m=model_at(id);
    if (!m || m->human.empty()) return 0;
    for (int i=0;i<std::min(max,int(m->human.size()));++i) bones[i]=m->human[size_t(i)];
    return int(m->human.size());
}
ARA int ara_model_legs(int id,int* bones,int max) {
    auto* m=model_at(id);
    if (!m) return 0;
    for (int i=0;i<int(m->legs.size()) && i*4+3<max;++i) {auto& l=m->legs[size_t(i)];bones[i*4]=l.hip;bones[i*4+1]=l.knee;bones[i*4+2]=l.foot;bones[i*4+3]=l.toe;}
    return int(m->legs.size());
}
ARA int ara_model_append(int id,const char* path) {
    auto* m=model_at(id);
    if (!m) return 0;
    Model other;
    other.path=path;other.scale=m->scale;other.flags=8|16; // only bones and movements
    if (!read_model(other)) {fail("Cannot load "+other.path+": "+other.error);return 0;}
    std::map<std::string,int> names;
    for (size_t i=0;i<other.nodes.size();++i) names.try_emplace(bare_name(other.nodes[i].name),int(i));
    int matched=0;
    std::vector<int> from(m->nodes.size(),-1);
    for (size_t i=0;i<m->nodes.size();++i) if (auto it=names.find(bare_name(m->nodes[i].name));it!=names.end()) {from[i]=it->second;++matched;}
    // Where a bone sits in its parent does not depend on the pose. When those directions agree, both files turn their bones
    // the same way, and rotations carry over as they are. Many files store some frame of the animation as their rest pose.
    int alike=0,offsets=0;
    float my_size=0,their_size=0;
    for (size_t i=0;i<m->nodes.size();++i) if (from[i]>=0 && m->nodes[i].parent>=0 && m->nodes[size_t(m->nodes[i].parent)].parent>=0) {
        auto mine=XMLoadFloat3(&m->nodes[i].rest.t),theirs=XMLoadFloat3(&other.nodes[size_t(from[i])].rest.t);
        float a=length(mine),b=length(theirs);
        if (a<1e-3f || b<1e-3f) continue;
        my_size+=a;their_size+=b;++offsets;
        alike+=XMVectorGetX(XMVector3Dot(mine,theirs))>.96f*a*b;
    }
    const bool same=offsets>3 && alike>offsets*4/5,people=!same && !m->human.empty() && !other.human.empty();
    if (!matched && !people) {fail("No bone names in "+other.path+" match "+m->path);return 0;}
    const float size=their_size>0?my_size/their_size:1;
    auto stem=std::filesystem::path(path).stem().string();
    std::vector<Clip> made(other.clips.size());
    Body mine,theirs;
    if (people) {mine=stand(*m);theirs=stand(other);}
    wi::jobsystem::context work;
    wi::jobsystem::Dispatch(work,uint32_t(other.clips.size()),1,[&](wi::jobsystem::JobArgs job) {
        auto& c=other.clips[job.jobIndex];
        Clip& out=made[job.jobIndex];
        if (people) out=borrow(*m,mine,other,theirs,c);
        else {
            out=c;out.read=false;
            out.nodes.assign(m->nodes.size(),{});
            for (size_t i=0;i<m->nodes.size();++i) if (from[i]>=0) {
                auto& source=c.nodes[size_t(from[i])];
                auto &rest=m->nodes[i].rest,&its=other.nodes[size_t(from[i])].rest;
                int p=m->nodes[i].parent;
                bool hips=p<0 || m->nodes[size_t(p)].parent<0;
                if (same) out.nodes[i].r=source.r.empty()?std::vector<XMFLOAT4>(size_t(c.frames),its.r):source.r;
                else for (auto r:source.r) {
                    // Carry the change from one rest pose onto the other.
                    auto delta=XMQuaternionMultiply(XMQuaternionConjugate(q4(its.r)),q4(r));
                    XMFLOAT4 q;
                    XMStoreFloat4(&q,XMQuaternionNormalize(XMQuaternionMultiply(q4(rest.r),delta)));
                    out.nodes[i].r.push_back(q);
                }
                // Bone lengths stay those of this model.
                if (hips && !source.t.empty()) {
                    float k=!same && std::abs(its.t.y)>1e-3f?rest.t.y/its.t.y:size;
                    for (auto t:source.t) out.nodes[i].t.push_back({t.x*k,t.y*k,t.z*k});
                }
            }
        }
        if (out.name.empty() || out.name=="Take 001" || out.name=="mixamo.com" || out.name.find('|')!=std::string::npos) out.name=stem;
        trace(*m,out);
    });
    wi::jobsystem::Wait(work);
    for (auto& c:made) m->clips.push_back(std::move(c));
    return int(made.size());
}

ARA void ara_instance_pose(uint64_t id,const AraClipState* clips,int count,float seconds) {
    auto* i=instance_at(id);
    if (!i) return;
    auto& m=*model_at(i->model);
    const size_t nodes=m.nodes.size();
    static std::vector<uint8_t> inside;
    static std::vector<XMFLOAT4> below,theirs,result; // for steady layers: how each bone is turned in the model
    std::vector<std::pair<int,std::vector<float>>> weights;
    inside.resize(nodes);
    for (size_t n=0;n<nodes;++n) i->pose[n]=m.nodes[n].rest;
    for (int k=0;k<count;++k) {
        auto& s=clips[k];
        if (s.clip<0 || s.clip>=int(m.clips.size()) || s.weight<=0) continue;
        auto& c=m.clips[size_t(s.clip)];
        const float share=std::min(1.f,s.weight);
        if (s.steady) {below.resize(nodes);theirs.resize(nodes);result.resize(nodes);}
        for (size_t n=0;n<nodes;++n) {
            const int p=m.nodes[n].parent;
            inside[n]=s.mask<0 || int(n)==s.mask || (p>=0 && inside[size_t(p)]);
            const float w=s.bones?share*s.bones[n]:inside[n]?share:0;
            auto& out=i->pose[n];
            if (w<=0 && !s.steady) continue;
            auto now=sample(c,int(n),s.time,m.nodes[n].rest);
            if (s.path && int(n)==c.path.node) stay(m,c,s.path,s.time,now);
            if (s.steady) {
                auto up=[&](const std::vector<XMFLOAT4>& v) {return p>=0?q4(v[size_t(p)]):XMQuaternionIdentity();};
                XMStoreFloat4(&below[n],XMQuaternionMultiply(q4(out.r),up(below)));
                XMStoreFloat4(&theirs[n],XMQuaternionMultiply(q4(now.r),up(theirs)));
                if (w<=0) {XMStoreFloat4(&result[n],XMQuaternionMultiply(q4(out.r),up(result)));continue;}
                auto turn=XMQuaternionSlerp(q4(below[n]),q4(theirs[n]),w);
                XMStoreFloat4(&result[n],turn);
                XMStoreFloat4(&out.r,XMQuaternionNormalize(XMQuaternionMultiply(turn,XMQuaternionConjugate(up(result)))));
                XMStoreFloat3(&out.t,XMVectorLerp(v3(out.t),v3(now.t),w));
            } else if (s.additive) {
                auto from=sample(c,int(n),0,m.nodes[n].rest);
                auto delta=XMQuaternionMultiply(XMQuaternionConjugate(q4(from.r)),q4(now.r));
                XMStoreFloat4(&out.r,XMQuaternionNormalize(XMQuaternionMultiply(q4(out.r),XMQuaternionSlerp(XMQuaternionIdentity(),delta,w))));
                XMStoreFloat3(&out.t,v3(out.t)+(v3(now.t)-v3(from.t))*w);
            } else if (w>=1) out=now;
            else {
                XMStoreFloat3(&out.t,XMVectorLerp(v3(out.t),v3(now.t),w));
                XMStoreFloat3(&out.s,XMVectorLerp(v3(out.s),v3(now.s),w));
                XMStoreFloat4(&out.r,XMQuaternionSlerp(q4(out.r),q4(now.r),w));
            }
            auto& morph=c.nodes[n].morph;
            if (!morph.empty() && m.nodes[n].mesh>=0) {
                const size_t targets=morph.size()/size_t(c.frames);
                const float x=std::clamp(s.time*c.rate,0.f,float(c.frames-1));
                const size_t a=size_t(x),b=std::min(a+1,size_t(c.frames-1));
                auto it=std::find_if(weights.begin(),weights.end(),[&](auto& v) {return v.first==m.nodes[n].mesh;});
                if (it==weights.end()) it=weights.insert(weights.end(),{m.nodes[n].mesh,std::vector<float>(targets)});
                for (size_t t=0;t<std::min(targets,it->second.size());++t) {
                    float to=morph[a*targets+t]+(morph[b*targets+t]-morph[a*targets+t])*(x-float(a));
                    it->second[t]+=(to-it->second[t])*w;
                }
            }
        }
    }
    settle(*i,seconds);
    if (!weights.empty() || !i->morphs.empty()) apply_morphs(*i,&weights);
    i->dirty=true;
}
ARA void ara_instance_ease(uint64_t id,float seconds,const float* bones) {
    auto* i=instance_at(id);
    if (!i) return;
    if (!i->ease) {i->ease=std::make_unique<Ease>();i->ease->bones.resize(i->pose.size());i->ease->last=i->ease->before=i->pose;i->ease->known=1;}
    if (seconds<=0) return;
    auto& e=*i->ease;
    // Two changes in one frame: the bones of both, in the time of the later one
    if (!bones || (e.wish>0 && e.where.empty())) e.where.clear();
    else if (e.wish>0) for (size_t n=0;n<e.where.size();++n) e.where[n]=std::max(e.where[n],bones[n]);
    else e.where.assign(bones,bones+i->pose.size());
    e.wish=seconds;
}
ARA void ara_instance_nudge(uint64_t id,int node,vec3 move,quat turn) {
    auto* i=instance_at(id);
    if (!i || node<0 || node>=int(i->pose.size())) return;
    auto it=std::find_if(i->nudges.begin(),i->nudges.end(),[&](auto& k) {return k.node==node;});
    const bool none=move.x==0 && move.y==0 && move.z==0 && turn.x==0 && turn.y==0 && turn.z==0;
    if (none) {if (it==i->nudges.end()) return;i->nudges.erase(it);}
    else if (it!=i->nudges.end()) *it={node,xm(move),xm(turn)};
    else i->nudges.push_back({node,xm(move),xm(turn)});
    i->dirty=true;
}
ARA void ara_instance_bare(uint64_t id,const int* nodes,int count,mat4* out) {
    auto* i=instance_at(id);
    for (int k=0;k<count;++k) {
        auto w=XMMatrixIdentity();
        if (i) {
            auto& m=*model_at(i->model);
            for (int n=nodes[k];n>=0 && n<int(i->pose.size());n=m.nodes[size_t(n)].parent) w=w*matrix(i->pose[size_t(n)]);
        }
        XMStoreFloat4x4((XMFLOAT4X4*)&out[k],w);
    }
}
ARA void ara_instance_springs(uint64_t id,const AraSpring* bones,int count,const AraCapsule* solid,int solids) {
    auto* i=instance_at(id);
    if (!i) return;
    i->dirty=true;
    const int nodes=int(i->pose.size());
    auto s=std::make_unique<Sway>();
    for (int k=0;k<count;++k) if (bones[k].node>=0 && bones[k].node<nodes) s->bones.push_back(bones[k]);
    for (int k=0;k<solids;++k) if (solid[k].node>=0 && solid[k].node<nodes) s->solid.push_back(solid[k]);
    if (s->bones.empty()) {i->sway.reset();return;}
    auto& m=*model_at(i->model);
    for (size_t b=0;b<s->bones.size();++b) {
        int up=-1;
        for (size_t k=0;k<b;++k) if (s->bones[k].node==m.nodes[size_t(s->bones[b].node)].parent) up=int(k);
        s->above.push_back(up);
        if (s->bones[b].side>=int(s->bones.size()) || s->bones[b].side==int(b)) s->bones[b].side=-1;
        int p=m.nodes[size_t(s->bones[b].node)].parent;
        s->made.push_back(p<0?1:XMVectorGetY(XMVector3Length(XMLoadFloat4x4(&m.bind[size_t(p)]).r[1])));
    }
    s->at.resize(s->bones.size());s->speed.resize(s->bones.size());s->aim.resize(s->bones.size());
    i->sway=std::move(s);
}
ARA void ara_instance_sway(uint64_t id,float seconds,vec3 wind) {
    if (auto* i=instance_at(id);i && i->sway) {i->sway->due+=seconds;i->sway->wind=wind;i->dirty=true;}
}
