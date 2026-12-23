#pragma once
// Models and their instances, for the files that read them (model.cpp) and move them (motion.cpp).
#include "ara.hpp"
#include <map>
#include <memory>

namespace ara {
using wi::scene::MeshComponent;
struct Pose {XMFLOAT3 t{0,0,0}; XMFLOAT4 r{0,0,0,1}; XMFLOAT3 s{1,1,1};};
struct Node {std::string name; int parent=-1,mesh=-1,skin=-1; Pose rest;};
// Clips are resampled at a fixed rate, so reading a pose is one lookup and one blend per channel.
struct Channel {std::vector<XMFLOAT3> t; std::vector<XMFLOAT4> r; std::vector<XMFLOAT3> s; std::vector<float> morph;};
// How a clip carries the figure over the ground: the bone that does it, how far it gets in all of the clip and how far it turns.
struct Path {int node=-1; XMFLOAT2 net{0,0}; float turn=0;};
struct Clip {
    std::string name; float seconds=0,rate=30; int frames=1; std::vector<Channel> nodes;
    Path path;
    bool read=false;                           // whether read_steps has filled in the rest
    int cycles=0; float phase=0,stride=0;      // pairs of steps, where in one it starts (0: the left foot is furthest ahead), speed over the ground
};
struct Leg {int hip,knee,foot,toe;};           // toe may be -1
struct Skin {std::vector<int> joints; std::vector<XMFLOAT4X4> inverse;};
struct Morph {std::string name; std::vector<XMFLOAT3> position,normal;};
struct Geometry {
    std::string name;
    std::vector<XMFLOAT3> position,normal;
    std::vector<XMFLOAT4> tangent;
    std::vector<XMFLOAT2> uv,uv2;
    std::vector<uint32_t> color,index;
    std::vector<XMUINT4> joints; std::vector<XMFLOAT4> weights;
    std::vector<AraMeshPart> parts;            // material holds an index until commit
    std::vector<Morph> morphs;
};
struct Look {std::string name; AraMaterial value; Entity entity=0;};
struct Model {
    std::string path,error;
    float scale=1; uint32_t flags=0;
    std::vector<Node> nodes;
    std::vector<Skin> skins;
    std::vector<Clip> clips;
    std::vector<Look> looks;
    std::vector<MeshComponent> built;
    std::vector<std::vector<std::string>> morph_names;
    std::vector<std::vector<int>> part_looks;
    std::vector<std::vector<uint32_t>> need;    // per mesh with bones, see coarse_first
    std::vector<Entity> meshes;
    std::vector<XMFLOAT4X4> bind;               // model space rest pose
    AraBounds bounds{{0,0,0},{0,0,0}};
    int triangles=0,bones=0;
    std::vector<int> human;                    // the bone in each place of a human body, see motion.cpp. Empty for others
    std::vector<Leg> legs;                     // left, right, and for animals the front ones
    std::vector<std::vector<uint8_t>> pictures; // small colour images, when only a thumbnail is wanted
    std::mutex picture_lock;
    bool ready=false;
};
struct Nudge {int node; XMFLOAT3 move; XMFLOAT4 turn;};
// What is left of the old pose after a change: an offset per bone that dies out, starting with the speed the old pose had.
struct Ease {
    struct Bone {XMFLOAT3 turn{},spin{},move{},pace{}; float pull=0; int stage=0;}; // stage: 0 rests, 1 new, 2 waits for the speed of the new pose, 3 dies out
    std::vector<Bone> bones;
    std::vector<Pose> last,before,aim;         // shown last, the one before, and the last pose without offsets
    float step=0,wish=0;                       // seconds between those two, seconds for a change that begins with the next pose
    std::vector<float> where;                  // the bones it is for
    int known=0; bool busy=false;
};
// Bones that hang: where their tips are, relative to the root of the figure.
struct Sway {
    std::vector<AraSpring> bones; std::vector<AraCapsule> solid;
    std::vector<int> above;                    // index of the bone each one hangs on, -1 for the first of a chain
    std::vector<float> made;                   // how large the skeleton is where it hangs
    std::vector<XMFLOAT3> at,speed,aim;        // aim: where the tips would like to be
    std::vector<XMFLOAT4X4> anchor,body;       // where the chains began and the capsules were in the frame before
    XMFLOAT3 root{}; vec3 wind{}; float due=0; bool fresh=true;
};
struct Reach {int node; vec3 target,pole; float weight,limit; vec4 turn{}; bool exact=false;};
struct Instance {
    int model;
    std::vector<Pose> pose,bent;               // from the clips, and with everything that is added to them
    std::vector<XMFLOAT4X4> space;             // node to root
    std::vector<Entity> parts;                 // 0 where a node needs no entity
    std::vector<Entity> objects;
    std::vector<Entity> sources;               // the model's mesh for each of them
    std::vector<Entity> rigs;                  // entities that carry skinned meshes and follow the root
    std::vector<Entity> own_meshes;
    std::vector<std::pair<Entity,int>> morphed; // mesh entity and source mesh index
    std::map<std::string,float> morphs;
    std::vector<Reach> ik,look;
    std::vector<AraHeld> held;                 // sorted by node
    std::vector<int> hidden;
    float hold=0;
    XMFLOAT4X4 placed{},solved{};               // where the root was when it was last sent to the renderer, and when the pose was worked out
    bool dirty=true,faces=false;                // faces: it was placed anew in this frame
    std::vector<Nudge> nudges;
    std::unique_ptr<Ease> ease;                 // only once something eased
    std::unique_ptr<Sway> sway;                 // only with springs
};
Model* model_at(int id);
Instance* instance_at(Entity e);
bool read_model(Model& m);
std::string bare_name(const std::string& s);
void apply_morphs(Instance& i,const std::vector<std::pair<int,std::vector<float>>>* clip);

inline XMMATRIX matrix(const Pose& p) {
    return XMMatrixScalingFromVector(XMLoadFloat3(&p.s))*XMMatrixRotationQuaternion(XMLoadFloat4(&p.r))*XMMatrixTranslationFromVector(XMLoadFloat3(&p.t));
}
inline XMVECTOR turn_of(const XMFLOAT4X4& m) {
    XMVECTOR s,r,t;
    return XMMatrixDecompose(&s,&r,&t,XMLoadFloat4x4(&m))?r:XMQuaternionIdentity();
}
inline XMVECTOR place_of(const XMFLOAT4X4& m) {return XMVectorSet(m._41,m._42,m._43,1);}
XMVECTOR arc(XMVECTOR a,XMVECTOR b);           // the shortest turn from one direction to another

// ---- motion.cpp
void know_body(Model& m);                      // finds the human bones and the legs
void trace(const Model& m,Clip& c);            // fills in how a clip travels
void nudge(const Model& m,Instance& i);
void swing(const Model& m,Instance& i,const XMFLOAT4X4& root);
} // namespace ara
