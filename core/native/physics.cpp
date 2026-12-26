// Rigid bodies, queries, joints, characters and cloth on Jolt. The renderer's own physics stays off.
#include "ara.hpp"
#include <Jolt/Jolt.h>
#include <Jolt/Core/Factory.h>
#include <Jolt/Core/JobSystemThreadPool.h>
#include <Jolt/Core/TempAllocator.h>
#include <Jolt/Physics/Body/BodyCreationSettings.h>
#include <Jolt/Physics/Body/BodyLockMulti.h>
#include <Jolt/Physics/Character/CharacterVirtual.h>
#include <Jolt/Physics/Collision/CastResult.h>
#include <Jolt/Physics/Collision/CollideShape.h>
#include <Jolt/Physics/Collision/CollidePointResult.h>
#include <Jolt/Physics/Collision/CollisionCollectorImpl.h>
#include <Jolt/Physics/Collision/CollisionDispatch.h>
#include <Jolt/Physics/Collision/EstimateCollisionResponse.h>
#include <Jolt/Physics/Collision/GroupFilterTable.h>
#include <Jolt/Physics/Collision/PhysicsMaterial.h>
#include <Jolt/Physics/Collision/RayCast.h>
#include <Jolt/Physics/Collision/Shape/BoxShape.h>
#include <Jolt/Physics/Collision/Shape/CapsuleShape.h>
#include <Jolt/Physics/Collision/Shape/ConvexHullShape.h>
#include <Jolt/Physics/Collision/Shape/CylinderShape.h>
#include <Jolt/Physics/Collision/Shape/HeightFieldShape.h>
#include <Jolt/Physics/Collision/Shape/MeshShape.h>
#include <Jolt/Physics/Collision/Shape/OffsetCenterOfMassShape.h>
#include <Jolt/Physics/Collision/Shape/RotatedTranslatedShape.h>
#include <Jolt/Physics/Collision/Shape/ScaledShape.h>
#include <Jolt/Physics/Collision/Shape/SphereShape.h>
#include <Jolt/Physics/Collision/Shape/StaticCompoundShape.h>
#include <Jolt/Physics/Collision/ShapeCast.h>
#include <Jolt/Physics/Constraints/DistanceConstraint.h>
#include <Jolt/Physics/Constraints/FixedConstraint.h>
#include <Jolt/Physics/Constraints/HingeConstraint.h>
#include <Jolt/Physics/Constraints/PointConstraint.h>
#include <Jolt/Physics/Constraints/SliderConstraint.h>
#include <Jolt/Physics/Constraints/SwingTwistConstraint.h>
#include <Jolt/Physics/PhysicsSystem.h>
#include <Jolt/Physics/SoftBody/SoftBodyCreationSettings.h>
#include <Jolt/Physics/SoftBody/SoftBodyMotionProperties.h>
#include <Jolt/RegisterTypes.h>
#include <array>
#include <map>
#include <mutex>
#include <set>
#include <unordered_map>
using namespace JPH;

namespace ara {
static Vec3 jv(vec3 v) {return {v.x,v.y,v.z};}
static Quat jq(quat q) {
    Quat r(q.x,q.y,q.z,q.w);
    return r.LengthSq()<.5f?Quat::sIdentity():r.Normalized();
}
static vec3 out(Vec3Arg v) {return {v.GetX(),v.GetY(),v.GetZ()};}
static quat out(QuatArg q) {return {q.GetX(),q.GetY(),q.GetZ(),q.GetW()};}

// ---- layers. A Jolt layer is one (layer, mask, moving) combination, so games get 32 layers with free masks.
struct Pair {uint8_t layer; bool moving; uint32_t mask;};
static std::vector<Pair> pairs;
static std::mutex pair_lock;
static ObjectLayer object_layer(int layer,uint32_t mask,bool moving) {
    std::scoped_lock hold(pair_lock);
    layer=std::clamp(layer,0,31);
    for (size_t i=0;i<pairs.size();++i) if (pairs[i].layer==layer && pairs[i].mask==mask && pairs[i].moving==moving) return ObjectLayer(i);
    if (pairs.size()==pairs.capacity()) {fail("Too many different collision masks");return 0;}
    pairs.push_back({uint8_t(layer),moving,mask});
    return ObjectLayer(pairs.size()-1);
}
struct Broad final : BroadPhaseLayerInterface {
    uint GetNumBroadPhaseLayers() const override {return 2;}
    BroadPhaseLayer GetBroadPhaseLayer(ObjectLayer l) const override {return BroadPhaseLayer(pairs[l].moving?1:0);}
#if defined(JPH_EXTERNAL_PROFILE) || defined(JPH_PROFILE_ENABLED)
    const char* GetBroadPhaseLayerName(BroadPhaseLayer l) const override {return l==BroadPhaseLayer(0)?"static":"moving";}
#endif
};
struct BroadFilter final : ObjectVsBroadPhaseLayerFilter {
    bool ShouldCollide(ObjectLayer a,BroadPhaseLayer b) const override {return pairs[a].moving || b==BroadPhaseLayer(1);}
};
struct LayerFilter final : ObjectLayerPairFilter {
    bool ShouldCollide(ObjectLayer a,ObjectLayer b) const override {
        auto &x=pairs[a],&y=pairs[b];
        return (x.moving || y.moving) && (x.mask>>y.layer&1) && (y.mask>>x.layer&1);
    }
};
struct MaskFilter final : ObjectLayerFilter {
    uint32_t mask;
    explicit MaskFilter(uint32_t m):mask(m) {}
    bool ShouldCollide(ObjectLayer l) const override {return mask>>pairs[l].layer&1;}
};

// ---- bodies
constexpr uint max_bodies=65536;
struct Slot {uint32_t flags=0; uint64_t user=0; float mass=0;};
static std::vector<Slot> slots;                 // by body index
static BodyID body_id(uint32_t id) {return BodyID(id);}
static uint32_t id_of(BodyID b) {return b.IsInvalid()?0:b.GetIndexAndSequenceNumber();}
struct SolidFilter final : BodyFilter {
    uint32_t ignore;
    explicit SolidFilter(uint32_t i):ignore(i) {}
    bool ShouldCollide(const BodyID& b) const override {return id_of(b)!=ignore;}
    bool ShouldCollideLocked(const Body& b) const override {return !b.IsSensor();}
};

struct Material final : PhysicsMaterial {int id; explicit Material(int i):id(i) {}};
static std::map<int,Ref<Material>> materials;
static std::mutex material_lock;
static const PhysicsMaterial* material(int id) {
    if (!id) return nullptr;
    std::scoped_lock hold(material_lock);
    auto& m=materials[id];
    if (!m) m=new Material(id);
    return m;
}
static int material_id(const PhysicsMaterial* m) {
    return !m || m==PhysicsMaterial::sDefault.GetPtr()?0:static_cast<const Material*>(m)->id;
}

struct Event {AraContact data; bool added; SubShapeIDPair key;};
struct Contacts final : ContactListener {
    std::mutex lock;
    std::vector<Event> events;
    std::vector<SubShapeIDPair> gone;
    static bool watched(const Body& a,const Body& b) {
        return a.IsSensor() || b.IsSensor() || ((slots[a.GetID().GetIndex()].flags|slots[b.GetID().GetIndex()].flags)&64);
    }
    // A ledge holds what comes down onto it and lets everything else through.
    ValidateResult OnContactValidate(const Body& a,const Body& b,RVec3Arg,const CollideShapeResult& r) override {
        bool first=slots[a.GetID().GetIndex()].flags&128;
        if (!first && !(slots[b.GetID().GetIndex()].flags&128)) return ValidateResult::AcceptAllContactsForThisBodyPair;
        const Body &ledge=first?a:b,&other=first?b:a;
        float up=r.mPenetrationAxis.NormalizedOr(Vec3::sAxisY()).GetY()*(first?1:-1);
        bool lands=up>.7f && r.mPenetrationDepth<.15f && other.GetLinearVelocity().GetY()-ledge.GetLinearVelocity().GetY()<.5f;
        return lands?ValidateResult::AcceptContact:ValidateResult::RejectContact;
    }
    void report(const Body& a,const Body& b,const ContactManifold& m,ContactSettings& s,bool added) {
        if (!watched(a,b)) return;
        Event e{};
        e.added=added;
        e.key={a.GetID(),m.mSubShapeID1,b.GetID(),m.mSubShapeID2};
        Vec3 at=Vec3::sZero();
        for (uint i=0;i<m.mRelativeContactPointsOn1.size();++i) at+=m.mRelativeContactPointsOn1[i];
        if (!m.mRelativeContactPointsOn1.empty()) at/=float(m.mRelativeContactPointsOn1.size());
        RVec3 p=m.mBaseOffset+at;
        auto& d=e.data;
        d={id_of(a.GetID()),id_of(b.GetID()),a.GetUserData(),b.GetUserData(),out(Vec3(p)),out(m.mWorldSpaceNormal),0,0,added?0:1,a.IsSensor() || b.IsSensor()};
        Vec3 relative=a.GetPointVelocity(p)-b.GetPointVelocity(p);
        d.speed=std::max(0.f,relative.Dot(m.mWorldSpaceNormal));
        if (!d.sensor && (a.IsDynamic() || b.IsDynamic())) {
            CollisionEstimationResult r;
            EstimateCollisionResponse(a,b,m,r,s.mCombinedFriction,s.mCombinedRestitution,1,added?4:2);
            for (float v:r.mContactImpulse) d.impulse+=v;
        }
        std::scoped_lock hold(lock);
        events.push_back(e);
    }
    void OnContactAdded(const Body& a,const Body& b,const ContactManifold& m,ContactSettings& s) override {report(a,b,m,s,true);}
    void OnContactPersisted(const Body& a,const Body& b,const ContactManifold& m,ContactSettings& s) override {report(a,b,m,s,false);}
    void OnContactRemoved(const SubShapeIDPair& p) override {std::scoped_lock hold(lock);gone.push_back(p);}
};

struct Joint {Ref<Constraint> c; int kind; float limit; uint32_t a,b;};
struct Person {
    Ref<CharacterVirtual> c;
    AraCharacter value;
    uint64_t square=0;          // see Crowd
};
struct Cloth {
    BodyID body;
    Entity mesh;
    std::vector<uint32_t> source;               // physics vertex -> mesh vertex
    std::vector<std::pair<uint32_t,uint32_t>> next;
    std::vector<XMFLOAT4X4> bind;
    std::vector<float> inverse_mass;
};
struct Touch {int count; uint64_t user_a,user_b; bool sensor;};

static std::unique_ptr<PhysicsSystem> physics;
static std::unique_ptr<TempAllocatorImpl> scratch;
static std::unique_ptr<JobSystemThreadPool> jobs;
static Broad broad;
static BroadFilter broad_filter;
static LayerFilter layer_filter;
static Contacts contacts;
// Everyone is listed by the square they stand on, so people only meet their neighbours, however many there are.
class Crowd final : public CharacterVsCharacterCollision {
    static constexpr float side=4;
    std::unordered_map<uint64_t,std::vector<CharacterVirtual*>> squares;
    mutable CharacterVsCharacterCollisionSimple close;
    float widest=0;
    static uint64_t square(int x,int z) {return uint64_t(uint32_t(x))<<32|uint32_t(z);}
    static int cell(float v) {return int(std::floor(v/side));}
    void gather(const CharacterVirtual* c,Vec3 way) const {
        auto from=Vec3(c->GetPosition()),low=Vec3::sMin(from,from+way),high=Vec3::sMax(from,from+way);
        float reach=c->GetShape()->GetLocalBounds().GetExtent().ReduceMax()+widest+.1f;
        close.mCharacters.clear();
        for (int x=cell(low.GetX()-reach);x<=cell(high.GetX()+reach);++x) for (int z=cell(low.GetZ()-reach);z<=cell(high.GetZ()+reach);++z)
            if (auto it=squares.find(square(x,z));it!=squares.end()) close.mCharacters.insert(close.mCharacters.end(),it->second.begin(),it->second.end());
    }
public:
    void clear() {squares.clear();widest=0;}
    void add(CharacterVirtual* c,uint64_t& at,float radius) {
        widest=std::max(widest,radius);
        auto p=Vec3(c->GetPosition());
        at=square(cell(p.GetX()),cell(p.GetZ()));
        squares[at].push_back(c);
    }
    void remove(CharacterVirtual* c,uint64_t at) {
        auto it=squares.find(at);
        if (it==squares.end()) return;
        it->second.erase(std::remove(it->second.begin(),it->second.end(),c),it->second.end());
        if (it->second.empty()) squares.erase(it);
    }
    void moved(CharacterVirtual* c,uint64_t& at) {
        auto p=Vec3(c->GetPosition());
        if (square(cell(p.GetX()),cell(p.GetZ()))!=at) {remove(c,at);add(c,at,0);}
    }
    void CollideCharacter(const CharacterVirtual* c,RMat44Arg place,const CollideShapeSettings& s,RVec3Arg base,CollideShapeCollector& out) const override {
        gather(c,Vec3(place.GetTranslation())-Vec3(c->GetPosition()));close.CollideCharacter(c,place,s,base,out);
    }
    void CastCharacter(const CharacterVirtual* c,RMat44Arg place,Vec3Arg way,const ShapeCastSettings& s,RVec3Arg base,CastShapeCollector& out) const override {
        gather(c,Vec3(place.GetTranslation())-Vec3(c->GetPosition())+way);close.CastCharacter(c,place,way,s,base,out);
    }
};
static Crowd crowd;
static std::map<uint32_t,Joint> joints;
static uint32_t next_joint=1,next_person=1,next_cloth=1;
static std::vector<uint32_t> broken;
static std::map<uint32_t,Person> people;
static std::map<uint32_t,Cloth> cloths;
static Entity cloth_space;
static std::map<std::pair<uint32_t,uint32_t>,Touch> touching;
static std::vector<AraContact> contact_out;
static std::vector<AraBodyState> moved;
static std::set<uint32_t> was_awake;
static int collision_steps=1;
static BodyID world_anchor;
static Vec3 gravity_now(0,-9.81f,0);

static void trace(const char* format,...) {
    char text[512];
    va_list args;
    va_start(args,format);
    vsnprintf(text,sizeof text,format,args);
    va_end(args);
    log_line(text);
}

static void make_world() {
    physics=std::make_unique<PhysicsSystem>();
    physics->Init(max_bodies,0,65536,32768,broad,broad_filter,layer_filter);
    physics->SetContactListener(&contacts);
    physics->SetGravity(gravity_now);
    // Body index 0 never leaves this file, so a zero id always means "none".
    BodyCreationSettings anchor(new SphereShape(.01f),RVec3(0,-1e5f,0),Quat::sIdentity(),EMotionType::Static,object_layer(31,0,false));
    world_anchor=physics->GetBodyInterface().CreateAndAddBody(anchor,EActivation::DontActivate);
}
void init_physics() {
    if (!Factory::sInstance) {
        Trace=trace;
        RegisterDefaultAllocator();
        Factory::sInstance=new Factory;
        RegisterTypes();
    }
    pairs.reserve(4096);
    slots.resize(max_bodies);
    scratch=std::make_unique<TempAllocatorImpl>(64*1024*1024);
    int threads=std::clamp(int(std::thread::hardware_concurrency())-2,1,8);
    jobs=std::make_unique<JobSystemThreadPool>(cMaxPhysicsJobs,cMaxPhysicsBarriers,threads);
    make_world();
}

// Bodies that look the same share the shape of their mesh, whatever their size.
struct MeshShapes {std::vector<std::pair<std::array<float,5>,ShapeRefC>> made;};
static std::unordered_map<uint64_t,MeshShapes> mesh_shapes;
static std::mutex mesh_shapes_lock;
static std::unordered_map<uint64_t,ShapeRefC> baked; // by ara_shape_bake
static std::mutex baked_lock;
void forget_shape(uint64_t mesh) {std::scoped_lock hold(mesh_shapes_lock);mesh_shapes.erase(mesh);}

void shutdown_physics() {
    people.clear();
    crowd.clear();
    joints.clear();
    if (physics) physics->SetContactListener(nullptr);
    physics.reset();
    jobs.reset();
    scratch.reset();
    cloths.clear();
    mesh_shapes.clear();
    {std::scoped_lock hold(baked_lock);baked.clear();}
}
int active_bodies() {return physics?int(physics->GetNumActiveBodies(EBodyType::RigidBody)):0;}

// ---- shapes
static ShapeRefC make_shape(const AraShape& s,bool moving);
static ShapeRefC shape_of(const AraShape& s,bool moving) {
    if (s.kind==7) {std::scoped_lock hold(baked_lock);auto it=baked.find(s.mesh);return it==baked.end()?nullptr:it->second;}
    if (!s.mesh || s.points || (s.kind!=4 && s.kind!=5)) return make_shape(s,moving);
    vec3 k=s.scale;
    if (k.x==0 && k.y==0 && k.z==0) k={1,1,1};
    AraShape one=s;
    one.scale=k;
    auto usual=[](float v) {return std::abs(v)>.1f && std::abs(v)<10;};
    bool wrap=s.kind==5 && !moving && usual(k.x) && usual(k.y) && usual(k.z);
    if (wrap) one.scale={1,1,1};
    std::array<float,5> key={float(s.kind==5 && moving?4:s.kind),float(s.material),one.scale.x,one.scale.y,one.scale.z};
    std::scoped_lock hold(mesh_shapes_lock);
    auto& made=mesh_shapes[s.mesh].made;
    auto it=std::find_if(made.begin(),made.end(),[&](auto& m) {return m.first==key;});
    if (it==made.end()) {
        auto shape=make_shape(one,moving);
        if (!shape) return nullptr;
        if (made.size()>=16) made.erase(made.begin()); // a different size every time is not worth keeping
        made.push_back({key,shape});
        it=made.end()-1;
    }
    if (!wrap || (k.x==1 && k.y==1 && k.z==1)) return it->second;
    return new ScaledShape(it->second,jv(k));
}
static ShapeRefC make_shape(const AraShape& s,bool moving) {
    std::vector<vec3> points;
    std::vector<uint32_t> index;
    vec3 k=s.scale;
    if (k.x==0 && k.y==0 && k.z==0) k={1,1,1};
    auto collect=[&] {
        if (s.points) {
            points.assign(s.points,s.points+s.count);
            if (s.index) index.assign(s.index,s.index+s.index_count);
        } else {
            int v=0,n=0;
            ara_mesh_read(s.mesh,&v,&n,nullptr,nullptr,nullptr,nullptr);
            points.resize(size_t(v));index.resize(size_t(n));
            if (v) ara_mesh_read(s.mesh,&v,&n,points.data(),nullptr,nullptr,index.data());
        }
        for (auto& p:points) p={p.x*k.x,p.y*k.y,p.z*k.z};
    };
    ShapeSettings::ShapeResult r;
    auto* m=material(s.material);
    int kind=s.kind==5 && moving?4:s.kind; // a moving triangle mesh has no volume, so use its hull
    if (kind==0) {
        Vec3 half=Vec3::sMax(jv(s.size)*.5f,Vec3::sReplicate(.002f));
        r=BoxShapeSettings(half,std::min(.02f,half.ReduceMin()*.5f),m).Create();
    } else if (kind==1) r=SphereShapeSettings(std::max(.002f,s.size.x),m).Create();
    else if (kind==2) {
        float radius=std::max(.002f,s.size.x),half=s.size.y*.5f-radius;
        r=half>.001f?CapsuleShapeSettings(half,radius,m).Create():SphereShapeSettings(radius,m).Create();
    } else if (kind==3) {
        float radius=std::max(.002f,s.size.x),half=std::max(.002f,s.size.y*.5f);
        r=CylinderShapeSettings(half,radius,std::min(.02f,std::min(radius,half)*.5f),m).Create();
    } else if (kind==4) {
        collect();
        Array<Vec3> hull;
        for (auto& p:points) hull.push_back(jv(p));
        r=ConvexHullShapeSettings(hull,.01f,m).Create();
    } else if (kind==5) {
        collect();
        VertexList vertices;
        IndexedTriangleList triangles;
        for (auto& p:points) vertices.push_back({p.x,p.y,p.z});
        // Seen from outside, triangles run the other way round in the physics library's right-handed world
        int second=k.x*k.y*k.z<0?1:2;
        for (size_t i=0;i+2<index.size();i+=3) triangles.push_back({index[i],index[i+second],index[i+3-second],0});
        PhysicsMaterialList list;
        if (m) list.push_back(m);
        r=MeshShapeSettings(vertices,triangles,list).Create();
    } else {
        int side=int(std::lround(std::sqrt(double(s.count))));
        std::vector<float> heights(size_t(side)*side);
        for (size_t i=0;i<heights.size();++i) heights[i]=s.points[i].y<=-1e8f?HeightFieldShapeConstants::cNoCollisionValue:s.points[i].y*k.y;
        PhysicsMaterialList list;
        Array<uint8> which;
        if (m) {list.push_back(m);which.resize(size_t(side-1)*(side-1),0);}
        HeightFieldShapeSettings f(heights.data(),Vec3::sZero(),Vec3(k.x,1,k.z),uint32_t(side),which.empty()?nullptr:which.data(),list);
        f.mBlockSize=4;
        f.mBitsPerSample=8;
        r=f.Create();
    }
    if (r.HasError()) {fail(std::string("Collision shape: ")+r.GetError().c_str());return nullptr;}
    return r.Get();
}

static ShapeRefC make_shapes(const AraShape* s,int count,bool moving,Vec3Arg center) {
    ShapeRefC shape;
    if (count==1) {
        shape=shape_of(s[0],moving);
        auto offset=jv(s[0].offset);
        auto turn=jq(s[0].rotation);
        if (shape && (offset.LengthSq()>0 || !turn.IsClose(Quat::sIdentity()))) shape=new RotatedTranslatedShape(offset,turn,shape);
    } else {
        StaticCompoundShapeSettings all;
        int added=0;
        for (int i=0;i<count;++i) if (auto part=shape_of(s[i],moving)) {all.AddShape(jv(s[i].offset),jq(s[i].rotation),part);++added;}
        if (!added) return nullptr;
        auto r=all.Create();
        if (r.HasError()) {fail(std::string("Compound shape: ")+r.GetError().c_str());return nullptr;}
        shape=r.Get();
    }
    if (shape && center.LengthSq()>0) shape=new OffsetCenterOfMassShape(shape,center);
    return shape;
}

ARA uint64_t ara_shape_bake(const AraShape* s) {
    auto shape=make_shape(*s,false);
    if (!shape) return 0;
    std::scoped_lock hold(baked_lock);
    static uint64_t last=0;
    baked[++last]=shape;
    return last;
}
ARA void ara_shape_free(uint64_t id) {std::scoped_lock hold(baked_lock);baked.erase(id);}

static AraBodyState state_of(const Body& b) {
    AraBodyState s{};
    s.body=id_of(b.GetID());
    s.asleep=!b.IsActive();
    s.user=b.GetUserData();
    s.position=out(Vec3(b.GetPosition()));s.rotation=out(b.GetRotation());
    if (!b.IsStatic()) {s.velocity=out(b.GetLinearVelocity());s.spin=out(b.GetAngularVelocity());}
    return s;
}

static float joint_load(const Joint& j) {
    auto* c=j.c.GetPtr();
    switch (j.kind) {
    case 0: return static_cast<FixedConstraint*>(c)->GetTotalLambdaPosition().Length();
    case 1: return static_cast<PointConstraint*>(c)->GetTotalLambdaPosition().Length();
    case 2: return static_cast<HingeConstraint*>(c)->GetTotalLambdaPosition().Length();
    case 3: {auto v=static_cast<SliderConstraint*>(c)->GetTotalLambdaPosition();return std::hypot(v[0],v[1]);}
    case 4: return std::abs(static_cast<DistanceConstraint*>(c)->GetTotalLambdaPosition());
    default: return static_cast<SwingTwistConstraint*>(c)->GetTotalLambdaPosition().Length();
    }
}

static void collect_contacts() {
    contact_out.clear();
    auto less=[](const SubShapeIDPair& a,const SubShapeIDPair& b) {return a<b;};
    std::sort(contacts.events.begin(),contacts.events.end(),[&](const Event& a,const Event& b) {
        return a.added!=b.added?a.added>b.added:less(a.key,b.key);});
    std::sort(contacts.gone.begin(),contacts.gone.end(),less);
    // One event per pair of bodies: the strongest point speaks for the rest.
    std::map<std::pair<uint32_t,uint32_t>,size_t> spoken;
    for (auto& e:contacts.events) {
        std::pair key(e.data.a,e.data.b);
        auto [it,fresh]=touching.try_emplace(key,Touch{0,e.data.user_a,e.data.user_b,e.data.sensor!=0});
        if (e.added) ++it->second.count;
        auto [known,first]=spoken.try_emplace(key,contact_out.size());
        if (first) {
            contact_out.push_back(e.data);
            contact_out.back().phase=fresh?0:1;
        } else {
            auto& c=contact_out[known->second];
            float impulse=c.impulse+e.data.impulse;
            if (e.data.impulse>c.impulse) {int phase=c.phase;c=e.data;c.phase=phase;}
            c.impulse=impulse;
        }
    }
    for (auto& g:contacts.gone) {
        auto it=touching.find({id_of(g.GetBody1ID()),id_of(g.GetBody2ID())});
        if (it==touching.end() || --it->second.count>0) continue;
        AraContact c{};
        c.a=it->first.first;c.b=it->first.second;c.user_a=it->second.user_a;c.user_b=it->second.user_b;
        c.phase=2;c.sensor=it->second.sensor;
        contact_out.push_back(c);
        touching.erase(it);
    }
    contacts.events.clear();
    contacts.gone.clear();
}
static AraHit hit_of(const Body& b,const SubShapeID& part,RVec3Arg point,Vec3Arg normal,float distance) {
    return {id_of(b.GetID()),material_id(b.GetShape()->GetMaterial(part)),b.GetUserData(),out(Vec3(point)),out(normal),distance};
}
} // namespace ara
using namespace ara;

// ---- world
ARA void ara_physics_world(vec3 gravity,int substeps) {
    gravity_now=jv(gravity);
    physics->SetGravity(gravity_now);
    collision_steps=std::clamp(substeps,1,8);
}

// Start over with a fresh world once everything is gone, so the same game run again behaves exactly the same.
ARA void ara_physics_reset() {
    if (physics->GetNumBodies()>1 || !people.empty() || !cloths.empty()) return;
    joints.clear();broken.clear();touching.clear();moved.clear();was_awake.clear();contact_out.clear();
    contacts.events.clear();contacts.gone.clear();
    make_world();
}

ARA void ara_physics_step(float dt) {
    auto error=physics->Update(dt,collision_steps,scratch.get(),jobs.get());
    if (error!=EPhysicsUpdateError::None) log_line("Physics ran out of contact space this step",wi::backlog::LogLevel::Warning);
    collect_contacts();
    BodyIDVector active;
    physics->GetActiveBodies(EBodyType::RigidBody,active);
    std::set<uint32_t> awake;
    for (auto b:active) awake.insert(id_of(b));
    // A body that just fell asleep is reported once more so its final pose lands.
    std::set<uint32_t> all=awake;
    all.insert(was_awake.begin(),was_awake.end());
    moved.clear();
    auto& lock=physics->GetBodyLockInterfaceNoLock();
    for (auto id:all) if (auto* b=lock.TryGetBody(body_id(id))) moved.push_back(state_of(*b));
    was_awake.swap(awake);
    for (auto it=joints.begin();it!=joints.end();) {
        auto& j=it->second;
        if (j.limit>0 && joint_load(j)/(dt/collision_steps)>j.limit) {
            physics->RemoveConstraint(j.c);
            broken.push_back(it->first);
            it=joints.erase(it);
        } else ++it;
    }
}

ARA uint32_t ara_body_create(const AraBody* v,const AraShape* shapes,int count) {
    bool moving=v->motion>0;
    auto shape=count>0?make_shapes(shapes,count,v->motion==2,jv(v->center)):nullptr;
    if (!shape) return 0;
    static constexpr EMotionType motions[]={EMotionType::Static,EMotionType::Kinematic,EMotionType::Dynamic};
    BodyCreationSettings s(shape,RVec3(jv(v->position)),jq(v->rotation),motions[std::clamp(v->motion,0,2)],object_layer(v->layer,v->mask,moving));
    s.mUserData=v->user;
    s.mFriction=v->friction;s.mRestitution=v->bounce;
    s.mLinearDamping=v->drag;s.mAngularDamping=v->spin_drag;s.mGravityFactor=v->gravity;
    s.mLinearVelocity=jv(v->velocity);s.mAngularVelocity=jv(v->spin);
    s.mIsSensor=v->flags&1;
    s.mMotionQuality=v->flags&2?EMotionQuality::LinearCast:EMotionQuality::Discrete;
    s.mAllowSleeping=!(v->flags&8);
    s.mMaxLinearVelocity=2000;s.mMaxAngularVelocity=150;
    if (v->flags&1) s.mCollideKinematicVsNonDynamic=true;
    if (v->flags&4) s.mAllowedDOFs=EAllowedDOFs::TranslationX|EAllowedDOFs::TranslationY|EAllowedDOFs::TranslationZ;
    if (v->flags&32) {s.mAllowedDOFs=EAllowedDOFs::Plane2D;s.mEnhancedInternalEdgeRemoval=true;} // the floors of flat games are rows of boxes
    s.mAllowDynamicOrKinematic=true;
    if (v->motion==2) {
        auto m=shape->GetMassProperties();
        if (v->mass>0) m.ScaleToMass(v->mass);
        vec3 k=v->inertia;
        float f[3]={std::sqrt(k.x>0?k.x:1),std::sqrt(k.y>0?k.y:1),std::sqrt(k.z>0?k.z:1)};
        for (uint r=0;r<3;++r) for (uint c=0;c<3;++c) m.mInertia(r,c)*=f[r]*f[c];
        s.mOverrideMassProperties=EOverrideMassProperties::MassAndInertiaProvided;
        s.mMassPropertiesOverride=m;
    } else if (v->motion==1) {
        s.mOverrideMassProperties=EOverrideMassProperties::MassAndInertiaProvided;
        s.mMassPropertiesOverride.mMass=std::max(1.f,v->mass);
        s.mMassPropertiesOverride.mInertia=Mat44::sIdentity();
    }
    auto& bodies=physics->GetBodyInterface();
    auto* body=bodies.CreateBody(s);
    if (!body) {fail("Too many physics bodies");return 0;}
    slots[body->GetID().GetIndex()]={v->flags,v->user,v->mass};
    bodies.AddBody(body->GetID(),v->flags&16 || !moving?EActivation::DontActivate:EActivation::Activate);
    return id_of(body->GetID());
}

ARA void ara_body_remove(uint32_t id) {
    if (!id) return;
    for (auto it=joints.begin();it!=joints.end();) {
        if (it->second.a==id || it->second.b==id) {physics->RemoveConstraint(it->second.c);it=joints.erase(it);}
        else ++it;
    }
    auto& bodies=physics->GetBodyInterface();
    if (!bodies.IsAdded(body_id(id))) return;
    // Neighbours resting on it must wake up.
    bodies.ActivateBodiesInAABox(bodies.GetTransformedShape(body_id(id)).GetWorldSpaceBounds(),{},{});
    bodies.RemoveBody(body_id(id));
    bodies.DestroyBody(body_id(id));
    was_awake.erase(id);
}

ARA int ara_bodies_moved(const AraBodyState** value) {*value=moved.data();return int(moved.size());}
ARA void ara_body_get(uint32_t id,AraBodyState* value) {
    BodyLockRead lock(physics->GetBodyLockInterface(),body_id(id));
    *value=lock.Succeeded()?state_of(lock.GetBody()):AraBodyState{};
}
ARA void ara_body_pose(uint32_t id,vec3 position,quat rotation,int wake) {
    physics->GetBodyInterface().SetPositionAndRotation(body_id(id),RVec3(jv(position)),jq(rotation),wake?EActivation::Activate:EActivation::DontActivate);
}
ARA void ara_body_follow(uint32_t id,vec3 position,quat rotation,float dt) {
    physics->GetBodyInterface().MoveKinematic(body_id(id),RVec3(jv(position)),jq(rotation),std::max(1e-4f,dt));
}
ARA void ara_body_velocity(uint32_t id,vec3 velocity,vec3 spin) {
    physics->GetBodyInterface().SetLinearAndAngularVelocity(body_id(id),jv(velocity),jv(spin));
}
ARA void ara_body_push(uint32_t id,int mode,vec3 value,vec3 point) {
    auto& b=physics->GetBodyInterface();
    auto v=jv(value);
    RVec3 p(jv(point));
    switch (mode) {
    case 0: b.AddForce(body_id(id),v);break;
    case 1: b.AddForce(body_id(id),v,p);break;
    case 2: b.AddImpulse(body_id(id),v);break;
    case 3: b.AddImpulse(body_id(id),v,p);break;
    case 4: b.AddTorque(body_id(id),v);break;
    case 5: b.AddAngularImpulse(body_id(id),v);break;
    default: break;
    }
}
ARA void ara_body_tune(uint32_t id,float friction,float bounce,float drag,float spin_drag,float gravity,float mass) {
    BodyLockWrite lock(physics->GetBodyLockInterface(),body_id(id));
    if (!lock.Succeeded()) return;
    auto& b=lock.GetBody();
    b.SetFriction(friction);b.SetRestitution(bounce);
    if (b.IsStatic()) return;
    auto& m=*b.GetMotionProperties();
    m.SetLinearDamping(drag);m.SetAngularDamping(spin_drag);m.SetGravityFactor(gravity);
    if (mass>0 && b.IsDynamic()) m.ScaleToMass(mass);
}
ARA void ara_body_motion(uint32_t id,int motion,int layer,uint32_t mask,int enabled) {
    auto& b=physics->GetBodyInterface();
    auto body=body_id(id);
    static constexpr EMotionType motions[]={EMotionType::Static,EMotionType::Kinematic,EMotionType::Dynamic};
    if (enabled && !b.IsAdded(body)) b.AddBody(body,EActivation::Activate);
    b.SetObjectLayer(body,object_layer(layer,mask,motion>0));
    b.SetMotionType(body,motions[std::clamp(motion,0,2)],motion?EActivation::Activate:EActivation::DontActivate);
    if (!enabled && b.IsAdded(body)) b.RemoveBody(body);
}
ARA float ara_body_mass(uint32_t id,vec3* center,vec3* inverse_inertia) {
    *center=*inverse_inertia={};
    BodyLockRead lock(physics->GetBodyLockInterface(),body_id(id));
    if (!lock.Succeeded()) return 0;
    auto& b=lock.GetBody();
    // A mesh has no centre of mass, so static things give the middle of their bounds
    *center=out(b.IsStatic()?b.GetWorldSpaceBounds().GetCenter():Vec3(b.GetCenterOfMassPosition()));
    if (!b.IsDynamic()) return 0;
    auto m=b.GetMotionProperties()->GetLocalSpaceInverseInertia();
    *inverse_inertia={m(0,0),m(1,1),m(2,2)};
    return 1/b.GetMotionProperties()->GetInverseMass();
}
ARA int ara_contacts(const AraContact** value) {*value=contact_out.data();return int(contact_out.size());}

// ---- queries
// Thin surfaces can be hit from behind. The normal always points back to where the ray came from.
static Vec3 facing(Vec3 normal,Vec3 ray) {return normal.Dot(ray)>0?-normal:normal;}
ARA int ara_ray(vec3 origin,vec3 direction,float distance,uint32_t mask,uint32_t ignore,AraHit* value) {
    *value={};
    auto dir=jv(direction).NormalizedOr(Vec3(0,0,1));
    RRayCast ray(RVec3(jv(origin)),dir*distance);
    RayCastResult hit;
    if (!physics->GetNarrowPhaseQuery().CastRay(ray,hit,{},MaskFilter(mask),SolidFilter(ignore))) return 0;
    BodyLockRead lock(physics->GetBodyLockInterface(),hit.mBodyID);
    if (!lock.Succeeded()) return 0;
    auto p=ray.GetPointOnRay(hit.mFraction);
    *value=hit_of(lock.GetBody(),hit.mSubShapeID2,p,facing(lock.GetBody().GetWorldSpaceSurfaceNormal(hit.mSubShapeID2,p),dir),hit.mFraction*distance);
    return 1;
}
ARA int ara_rays(int count,const vec3* origin,const vec3* direction,float distance,uint32_t mask,uint32_t ignore,AraHit* value) {
    int hits=0;
    for (int i=0;i<count;++i) hits+=ara_ray(origin[i],direction[i],distance,mask,ignore,&value[i]);
    return hits;
}
ARA int ara_ray_all(vec3 origin,vec3 direction,float distance,uint32_t mask,AraHit* value,int max) {
    RRayCast ray(RVec3(jv(origin)),jv(direction).NormalizedOr(Vec3(0,0,1))*distance);
    AllHitCollisionCollector<CastRayCollector> all;
    physics->GetNarrowPhaseQuery().CastRay(ray,RayCastSettings(),all,{},MaskFilter(mask),SolidFilter(0));
    all.Sort();
    int n=0;
    for (auto& h:all.mHits) {
        if (n==max) break;
        BodyLockRead lock(physics->GetBodyLockInterface(),h.mBodyID);
        if (!lock.Succeeded()) continue;
        auto p=ray.GetPointOnRay(h.mFraction);
        value[n++]=hit_of(lock.GetBody(),h.mSubShapeID2,p,facing(lock.GetBody().GetWorldSpaceSurfaceNormal(h.mSubShapeID2,p),ray.mDirection),h.mFraction*distance);
    }
    return n;
}
ARA int ara_sweep(const AraShape* shape,vec3 position,quat rotation,vec3 travel,uint32_t mask,uint32_t ignore,AraHit* value) {
    *value={};
    auto s=make_shapes(shape,1,true,Vec3::sZero());
    if (!s) return 0;
    auto cast=RShapeCast::sFromWorldTransform(s,Vec3::sReplicate(1),RMat44::sRotationTranslation(jq(rotation),RVec3(jv(position))),jv(travel));
    ShapeCastSettings settings;
    settings.mReturnDeepestPoint=true;
    ClosestHitCollisionCollector<CastShapeCollector> hit;
    physics->GetNarrowPhaseQuery().CastShape(cast,settings,RVec3::sZero(),hit,{},MaskFilter(mask),SolidFilter(ignore));
    if (!hit.HadHit()) return 0;
    BodyLockRead lock(physics->GetBodyLockInterface(),hit.mHit.mBodyID2);
    if (!lock.Succeeded()) return 0;
    *value=hit_of(lock.GetBody(),hit.mHit.mSubShapeID2,RVec3(hit.mHit.mContactPointOn2),-hit.mHit.mPenetrationAxis.NormalizedOr(Vec3::sAxisY()),
                  hit.mHit.mFraction*jv(travel).Length());
    return 1;
}
ARA int ara_overlap(const AraShape* shape,vec3 position,quat rotation,uint32_t mask,uint32_t ignore,AraHit* value,int max) {
    auto s=make_shapes(shape,1,true,Vec3::sZero());
    if (!s) return 0;
    auto place=RMat44::sRotationTranslation(jq(rotation),RVec3(jv(position))).PreTranslated(s->GetCenterOfMass());
    AllHitCollisionCollector<CollideShapeCollector> all;
    physics->GetNarrowPhaseQuery().CollideShape(s,Vec3::sReplicate(1),place,CollideShapeSettings(),RVec3::sZero(),all,{},MaskFilter(mask),SolidFilter(ignore));
    std::map<uint32_t,const CollideShapeResult*> best; // one entry per body, in id order
    for (auto& h:all.mHits) {
        auto& b=best[id_of(h.mBodyID2)];
        if (!b || h.mPenetrationDepth>b->mPenetrationDepth) b=&h;
    }
    int n=0;
    for (auto& [id,h]:best) {
        if (n==max) break;
        BodyLockRead lock(physics->GetBodyLockInterface(),h->mBodyID2);
        if (lock.Succeeded()) value[n++]=hit_of(lock.GetBody(),h->mSubShapeID2,RVec3(h->mContactPointOn2),-h->mPenetrationAxis.NormalizedOr(Vec3::sAxisY()),h->mPenetrationDepth);
    }
    return n;
}

// ---- for liquids, see fluid.cpp
struct StillFilter final : ObjectLayerFilter {
    uint32_t mask;
    explicit StillFilter(uint32_t m):mask(m) {}
    bool ShouldCollide(ObjectLayer l) const override {return !pairs[l].moving && (mask>>pairs[l].layer&1);}
};
struct MovingFilter final : ObjectLayerFilter {
    uint32_t mask;
    explicit MovingFilter(uint32_t m):mask(m) {}
    bool ShouldCollide(ObjectLayer l) const override {return pairs[l].moving && (mask>>pairs[l].layer&1);}
};
ARA float ara_body_volume(uint32_t body,vec3* min,vec3* max) {
    BodyLockRead lock(physics->GetBodyLockInterface(),body_id(body));
    if (!lock.Succeeded()) return 0;
    const auto box=lock.GetBody().GetWorldSpaceBounds();
    *min=out(box.mMin);*max=out(box.mMax);
    const float v=lock.GetBody().GetShape()->GetVolume();
    return v>0?v:box.GetVolume()*.5f;
}
ARA int ara_solid_key(vec3 min,vec3 max,uint32_t mask) {
    AllHitCollisionCollector<CollideShapeBodyCollector> all;
    physics->GetBroadPhaseQuery().CollideAABox(AABox(jv(min),jv(max)),all,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(0)),StillFilter(mask));
    uint32_t key=0;
    for (auto& id:all.mHits) key+=id_of(id)*2654435761u;
    return int(key);
}
ARA void ara_solid_field(vec3 origin,float cell,int nx,int ny,int nz,uint32_t mask,uint16_t* away) {
    static constexpr int side=8; // static: Visual C++ would carry them into the job below, and a job holds 96 bytes
    static constexpr float reach=3.9f;
    const StillFilter still(mask);
    const SolidFilter solid(0);
    std::mutex moving;
    std::vector<std::pair<size_t,Vec3>> moved; // out of the middles that lie just inside of something
    wi::jobsystem::context work;
    wi::jobsystem::Dispatch(work,uint32_t((nz+side-1)/side*((ny+side-1)/side)),1,[&](wi::jobsystem::JobArgs args) {
        const int z0=int(args.jobIndex)/((ny+side-1)/side)*side,y0=int(args.jobIndex)%((ny+side-1)/side)*side;
        const SphereShape ball(reach*cell);
        ball.SetEmbedded();
        auto& query=physics->GetNarrowPhaseQueryNoLock();
        for (int x0=0;x0<nx;x0+=side) {
            const Vec3 low=jv(origin)+Vec3(float(x0),float(y0),float(z0))*cell;
            AnyHitCollisionCollector<CollideShapeBodyCollector> any;
            AABox box(low,low+Vec3::sReplicate(side*cell));
            box.ExpandBy(Vec3::sReplicate(reach*cell));
            physics->GetBroadPhaseQuery().CollideAABox(box,any,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(0)),still);
            const bool near=any.HadHit();
            for (int z=z0;z<std::min(z0+side,nz);++z) for (int y=y0;y<std::min(y0+side,ny);++y) for (int x=x0;x<std::min(x0+side,nx);++x) {
                float far=reach;
                if (near) {
                    const RVec3 at(jv(origin)+Vec3(x+.5f,y+.5f,z+.5f)*cell);
                    ClosestHitCollisionCollector<CollideShapeCollector> hit; // the deepest one
                    CollideShapeSettings s;
                    s.mBackFaceMode=EBackFaceMode::CollideWithBackFaces;
                    query.CollideShape(&ball,Vec3::sOne(),RMat44::sTranslation(at),s,at,hit,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(0)),still,solid);
                    if (hit.HadHit()) {
                        far=reach-hit.mHit.mPenetrationDepth/cell;
                        AnyHitCollisionCollector<CollidePointCollector> inside;
                        if (far>0) query.CollidePoint(at,inside,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(0)),still,solid);
                        if (inside.HadHit()) far=-far;
                        if (far<=0 && far>-1) {
                            const Vec3 out=inside.HadHit()?(hit.mHit.mContactPointOn2-Vec3(at)).NormalizedOr(Vec3::sAxisY()):-hit.mHit.mPenetrationAxis.NormalizedOr(Vec3::sAxisY());
                            std::lock_guard lock(moving);
                            moved.emplace_back((size_t(z)*size_t(ny)+size_t(y))*size_t(nx)+size_t(x),out*((.02f-far)*cell));
                        }
                    }
                }
                away[(size_t(z)*size_t(ny)+size_t(y))*size_t(nx)+size_t(x)]=uint16_t(std::clamp(far*32+128,0.f,255.f));
            }
        }
    });
    wi::jobsystem::Wait(work);
    // What is thinner than a cell may lie between their middles, where the distances alone do not show it. So look from one to the next where both are close to something.
    // A middle that lies in it stands for the side it is nearer to
    std::unordered_map<size_t,Vec3> aside;
    for (auto& [at,way]:moved) aside.emplace(at,way);
    const size_t step[]={1,size_t(nx),size_t(nx)*size_t(ny)};
    wi::jobsystem::Dispatch(work,uint32_t(nz),1,[&](wi::jobsystem::JobArgs args) {
        auto& query=physics->GetNarrowPhaseQueryNoLock();
        const int z=int(args.jobIndex);
        auto place=[&](size_t i,int x,int y,int z) {
            const Vec3 p=jv(origin)+Vec3(x+.5f,y+.5f,z+.5f)*cell;
            const auto it=aside.find(i);
            return it==aside.end()?p:p+it->second;
        };
        for (int y=0;y<ny;++y) for (int x=0;x<nx;++x) {
            const size_t i=(size_t(z)*size_t(ny)+size_t(y))*size_t(nx)+size_t(x);
            const int a=away[i]&255;
            if (a<=96 || a>=162) continue;
            for (int k=0;k<3;++k) {
                if ((k==0?x:k==1?y:z)==0) continue;
                const int b=away[i-step[k]]&255;
                if (b<=96 || a+b>=256+36) continue;
                const Vec3 from=place(i,x,y,z),to=place(i-step[k],x-(k==0),y-(k==1),z-(k==2));
                RayCastResult hit;
                if (query.CastRay(RRayCast(RVec3(from),to-from),hit,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(0)),still,solid)) away[i]|=uint16_t(256<<k);
            }
        }
    });
    wi::jobsystem::Wait(work);
}
ARA int ara_blockers(vec3 min,vec3 max,uint32_t mask,AraBlocker* value,int most) {
    AllHitCollisionCollector<CollideShapeBodyCollector> all;
    const AABox box(jv(min),jv(max));
    physics->GetBroadPhaseQuery().CollideAABox(box,all,SpecifiedBroadPhaseLayerFilter(BroadPhaseLayer(1)),MovingFilter(mask));
    std::sort(all.mHits.begin(),all.mHits.end());
    int n=0;
    for (auto& id:all.mHits) {
        BodyLockRead lock(physics->GetBodyLockInterface(),id);
        if (!lock.Succeeded() || lock.GetBody().IsSensor()) continue;
        auto& body=lock.GetBody();
        AllHitCollisionCollector<TransformedShapeCollector> parts;
        body.GetTransformedShape().CollectTransformedShapes(box,parts);
        for (auto& p:parts.mHits) {
            if (n==most) return n;
            auto& o=value[n++];
            o={};
            const Vec3 at(p.mShapePositionCOM);
            o.at=out(at);o.turn=out(p.mShapeRotation);
            const Vec3 scale=p.GetShapeScale().Abs();
            if (p.mShape->GetSubType()==EShapeSubType::Sphere) o.radius=static_cast<const SphereShape*>(p.mShape.GetPtr())->GetRadius()*scale.GetX();
            else if (p.mShape->GetSubType()==EShapeSubType::Capsule) {
                auto* c=static_cast<const CapsuleShape*>(p.mShape.GetPtr());
                o.kind=2;o.radius=c->GetRadius()*scale.GetX();o.half={0,c->GetHalfHeightOfCylinder()*scale.GetX(),0};
            } else {
                auto bounds=p.mShape->GetLocalBounds();
                auto half=bounds.GetExtent()*scale;
                const bool round=p.mShape->GetSubType()==EShapeSubType::Cylinder;
                o.kind=1;o.radius=round?half.GetX()*.6f:0;
                if (round) half=Vec3::sMax(half-Vec3::sReplicate(o.radius),Vec3::sReplicate(.01f));
                o.half=out(half);
                o.at=out(at+p.mShapeRotation*(bounds.GetCenter()*p.GetShapeScale()));
            }
            o.speed=out(body.GetPointVelocity(RVec3(jv(o.at))));
            o.spin=out(body.GetAngularVelocity());
        }
    }
    return n;
}

// ---- joints
ARA uint32_t ara_joint_create(const AraJoint* v) {
    BodyID ids[2]={body_id(v->a),v->b?body_id(v->b):world_anchor};
    BodyLockMultiWrite lock(physics->GetBodyLockInterface(),ids,2);
    auto *a=lock.GetBody(0),*b=v->b?lock.GetBody(1):&Body::sFixedToWorld;
    if (!a || !b) {fail("A joint needs existing bodies");return 0;}
    RVec3 at(jv(v->anchor));
    auto axis=jv(v->axis).NormalizedOr(Vec3::sAxisY());
    auto normal=jv(v->normal);
    normal=(normal-axis*normal.Dot(axis)).NormalizedOr(axis.GetNormalizedPerpendicular());
    SpringSettings spring(ESpringMode::FrequencyAndDamping,v->frequency,v->damping);
    MotorSettings motor(std::max(.5f,v->frequency>0?v->frequency:8.f),std::max(.1f,v->damping>0?v->damping:1.f));
    float force=v->motor_force>0?v->motor_force:FLT_MAX;
    motor.SetForceLimit(force);
    motor.SetTorqueLimit(force);
    Ref<Constraint> c;
    if (v->kind==0) {FixedConstraintSettings s;s.mAutoDetectPoint=true;c=s.Create(*a,*b);}
    else if (v->kind==1) {PointConstraintSettings s;s.mPoint1=s.mPoint2=at;c=s.Create(*a,*b);}
    else if (v->kind==2) {
        HingeConstraintSettings s;
        s.mPoint1=s.mPoint2=at;s.mHingeAxis1=s.mHingeAxis2=axis;s.mNormalAxis1=s.mNormalAxis2=normal;
        if (v->min<v->max) {s.mLimitsMin=std::clamp(v->min,-JPH_PI,0.f);s.mLimitsMax=std::clamp(v->max,0.f,JPH_PI);}
        s.mLimitsSpringSettings=spring;s.mMotorSettings=motor;s.mMaxFrictionTorque=v->friction;
        c=s.Create(*a,*b);
    } else if (v->kind==3) {
        SliderConstraintSettings s;
        s.mPoint1=s.mPoint2=at;s.SetSliderAxis(axis);s.mNormalAxis1=s.mNormalAxis2=normal;
        if (v->min<v->max) {s.mLimitsMin=std::min(0.f,v->min);s.mLimitsMax=std::max(0.f,v->max);}
        s.mLimitsSpringSettings=spring;s.mMotorSettings=motor;
        c=s.Create(*a,*b);
    } else if (v->kind==4) {
        DistanceConstraintSettings s;
        s.mPoint1=at;s.mPoint2=RVec3(jv(v->anchor_b));
        s.mMinDistance=v->min;s.mMaxDistance=v->max;s.mLimitsSpringSettings=spring;
        c=s.Create(*a,*b);
    } else {
        SwingTwistConstraintSettings s;
        s.mPosition1=s.mPosition2=at;s.mTwistAxis1=s.mTwistAxis2=axis;s.mPlaneAxis1=s.mPlaneAxis2=normal;
        s.mNormalHalfConeAngle=s.mPlaneHalfConeAngle=v->swing;
        s.mTwistMinAngle=-v->twist;s.mTwistMaxAngle=v->twist;
        s.mSwingMotorSettings=s.mTwistMotorSettings=motor;s.mMaxFrictionTorque=v->friction;
        c=s.Create(*a,*b);
    }
    physics->AddConstraint(c);
    auto id=next_joint++;
    joints[id]={c,v->kind,v->break_force,v->a,v->b};
    return id;
}
ARA void ara_bodies_group(const uint32_t* bodies,int count) {
    static CollisionGroup::GroupID next=0;
    std::vector<BodyID> ids;
    for (int i=0;i<count;++i) ids.push_back(body_id(bodies[i]));
    Ref<GroupFilterTable> table=new GroupFilterTable(uint(count));
    ++next;
    BodyLockMultiWrite lock(physics->GetBodyLockInterface(),ids.data(),count);
    CollideShapeSettings close;
    close.mMaxSeparationDistance=.015f;
    for (int i=0;i<count;++i) for (int k=0;k<i;++k) {
        auto *a=lock.GetBody(i),*b=lock.GetBody(k);
        if (!a || !b) continue;
        bool joined=std::any_of(joints.begin(),joints.end(),[&](auto& j) {return (j.second.a==bodies[i] && j.second.b==bodies[k]) || (j.second.a==bodies[k] && j.second.b==bodies[i]);});
        if (!joined && a->GetWorldSpaceBounds().Overlaps(b->GetWorldSpaceBounds())) {
            AnyHitCollisionCollector<CollideShapeCollector> hit;
            CollisionDispatch::sCollideShapeVsShape(a->GetShape(),b->GetShape(),Vec3::sOne(),Vec3::sOne(),a->GetCenterOfMassTransform().ToMat44(),b->GetCenterOfMassTransform().ToMat44(),{},{},close,hit);
            joined=hit.HadHit();
        }
        if (joined) table->DisableCollision(uint(i),uint(k));
    }
    for (int i=0;i<count;++i) if (auto* b=lock.GetBody(i)) b->SetCollisionGroup(CollisionGroup(table,next,uint(i)));
}
ARA void ara_joint_motor(uint32_t id,int mode,float target) {
    auto it=joints.find(id);
    if (it==joints.end()) return;
    auto state=mode==1?EMotorState::Velocity:mode==2?EMotorState::Position:EMotorState::Off;
    auto* c=it->second.c.GetPtr();
    if (it->second.kind==2) {
        auto* h=static_cast<HingeConstraint*>(c);
        h->SetMotorState(state);
        if (mode==1) h->SetTargetAngularVelocity(target); else if (mode==2) h->SetTargetAngle(target);
    } else if (it->second.kind==3) {
        auto* s=static_cast<SliderConstraint*>(c);
        s->SetMotorState(state);
        if (mode==1) s->SetTargetVelocity(target); else if (mode==2) s->SetTargetPosition(target);
    } else if (it->second.kind==5) {
        auto* s=static_cast<SwingTwistConstraint*>(c);
        s->SetSwingMotorState(state);s->SetTwistMotorState(state);
        s->SetTargetOrientationCS(Quat::sIdentity());
    }
    auto& bodies=physics->GetBodyInterface();
    bodies.ActivateBody(body_id(it->second.a));
    if (it->second.b) bodies.ActivateBody(body_id(it->second.b));
}
ARA float ara_joint_value(uint32_t id) {
    auto it=joints.find(id);
    if (it==joints.end()) return 0;
    auto* c=it->second.c.GetPtr();
    if (it->second.kind==2) return static_cast<HingeConstraint*>(c)->GetCurrentAngle();
    if (it->second.kind==3) return static_cast<SliderConstraint*>(c)->GetCurrentPosition();
    return 0;
}
ARA void ara_joint_remove(uint32_t id) {
    auto it=joints.find(id);
    if (it==joints.end()) return;
    physics->RemoveConstraint(it->second.c);
    auto& bodies=physics->GetBodyInterface();
    bodies.ActivateBody(body_id(it->second.a));
    if (it->second.b) bodies.ActivateBody(body_id(it->second.b));
    joints.erase(it);
}
ARA int ara_joints_broken(uint32_t* value,int max) {
    int n=std::min(max,int(broken.size()));
    std::copy_n(broken.begin(),n,value);
    broken.erase(broken.begin(),broken.begin()+n);
    return n;
}

// ---- characters. Position is the point between the feet.
static ShapeRefC person_shape(const AraCharacter& v,float shrink) {
    float r=std::max(.05f,v.radius-shrink),half=std::max(.01f,v.height*.5f-v.radius);
    return new RotatedTranslatedShape(Vec3(0,v.height*.5f,0),Quat::sIdentity(),new CapsuleShape(half,r));
}
ARA uint32_t ara_character_create(const AraCharacter* v,vec3 position) {
    CharacterVirtualSettings s;
    s.mShape=person_shape(*v,0);
    s.mInnerBodyShape=person_shape(*v,.02f);
    s.mInnerBodyLayer=object_layer(v->layer,v->mask,true);
    s.mMaxSlopeAngle=v->slope>0?v->slope:DegreesToRadians(50);
    s.mMass=v->mass>0?v->mass:75;
    s.mMaxStrength=v->push>0?v->push:400;
    s.mSupportingVolume=Plane(Vec3::sAxisY(),-v->radius);
    s.mEnhancedInternalEdgeRemoval=true;
    auto id=next_person++;
    s.mID=CharacterID(id); // creation order, not a global counter, so runs repeat exactly
    Ref<CharacterVirtual> c=new CharacterVirtual(&s,RVec3(jv(position)),Quat::sIdentity(),v->user,physics.get());
    c->SetCharacterVsCharacterCollision(&crowd);
    slots[c->GetInnerBodyID().GetIndex()]={0,v->user,s.mMass};
    auto& person=people[id]={c,*v};
    crowd.add(c,person.square,v->radius);
    return id;
}
ARA void ara_character_move(uint32_t id,vec3 velocity,float dt,AraCharacterState* value) {
    *value={};
    auto it=people.find(id);
    if (it==people.end()) return;
    auto& c=*it->second.c;
    auto& v=it->second.value;
    c.SetLinearVelocity(jv(velocity));
    CharacterVirtual::ExtendedUpdateSettings s;
    s.mWalkStairsStepUp=Vec3(0,v.step,0);
    s.mStickToFloorStepDown=velocity.y>.1f?Vec3::sZero():Vec3(0,-std::max(.05f,v.step),0);
    MaskFilter mask(v.mask);
    c.ExtendedUpdate(dt,physics->GetGravity(),s,{},mask,SolidFilter(id_of(c.GetInnerBodyID())),{},*scratch);
    crowd.moved(&c,it->second.square);
    static constexpr int ground[]={1,2,3,0}; // OnGround, OnSteepGround, NotSupported, InAir
    value->position=out(Vec3(c.GetPosition()));
    value->velocity=out(c.GetLinearVelocity());
    value->ground=ground[int(c.GetGroundState())];
    value->ground_normal=out(c.GetGroundNormal());
    value->ground_velocity=out(c.GetGroundVelocity());
    value->ground_body=id_of(c.GetGroundBodyID());
    value->ground_user=c.GetGroundUserData();
    value->material=material_id(c.GetGroundMaterial());
}
ARA void ara_character_place(uint32_t id,vec3 position) {
    auto it=people.find(id);
    if (it==people.end()) return;
    it->second.c->SetPosition(RVec3(jv(position)));
    crowd.moved(it->second.c,it->second.square);
    it->second.c->SetLinearVelocity(Vec3::sZero());
}
ARA int ara_character_resize(uint32_t id,float height) {
    auto it=people.find(id);
    if (it==people.end()) return 0;
    auto next=it->second.value;
    next.height=std::max(height,next.radius*2+.02f);
    auto& c=*it->second.c;
    if (!c.SetShape(person_shape(next,0),.05f,{},MaskFilter(next.mask),SolidFilter(id_of(c.GetInnerBodyID())),{},*scratch)) return 0;
    c.SetInnerBodyShape(person_shape(next,.02f));
    it->second.value=next;
    return 1;
}
ARA void ara_character_remove(uint32_t id) {
    auto it=people.find(id);
    if (it==people.end()) return;
    crowd.remove(it->second.c,it->second.square);
    people.erase(it);
}

// ---- cloth. Each simulated vertex drives the rendered mesh like a bone.
static XMMATRIX frame_at(FXMVECTOR p0,FXMVECTOR p1,FXMVECTOR p2) {
    auto t=p2-p1,b=p1-p0;
    auto n=XMVector3Cross(b,t);
    t=XMVector3Cross(b,n);
    return XMMATRIX(XMVector3Normalize(t),XMVector3Normalize(b),XMVector3Normalize(n),XMVectorSetW(p0,1));
}
static void size_cloth_space() {
    size_t total=0;
    for (auto& [id,c]:cloths) total+=c.source.size();
    // The renderer reserves skinning memory by counting armature bones, and an armature without a transform is only counted.
    if (!cloth_space) cloth_space=wi::ecs::CreateEntity();
    auto* a=scene->armatures.GetComponent(cloth_space);
    if (!a) a=&scene->armatures.Create(cloth_space);
    a->boneCollection.assign(total,wi::ecs::INVALID_ENTITY);
}
static void pose_cloth(Cloth& c) {
    auto* soft=scene->softbodies.GetComponent(c.mesh);
    if (!soft) return;
    BodyLockRead lock(physics->GetBodyLockInterface(),c.body);
    if (!lock.Succeeded()) return;
    auto& vertices=static_cast<const SoftBodyMotionProperties*>(lock.GetBody().GetMotionProperties())->GetVertices();
    auto at=[&](uint32_t i) {auto p=vertices[i].mPosition;return XMVectorSet(p.GetX(),p.GetY(),p.GetZ(),1);};
    soft->aabb=wi::primitive::AABB();
    for (size_t i=0;i<c.source.size();++i) {
        XMFLOAT4X4 m;
        XMStoreFloat4x4(&m,XMLoadFloat4x4(&c.bind[i])*frame_at(at(uint32_t(i)),at(c.next[i].first),at(c.next[i].second)));
        soft->boneData[i].Create(m);
        XMFLOAT3 p;
        XMStoreFloat3(&p,at(uint32_t(i)));
        soft->aabb._min=wi::math::Min(soft->aabb._min,p);
        soft->aabb._max=wi::math::Max(soft->aabb._max,p);
    }
    if (auto* mesh=scene->meshes.GetComponent(c.mesh)) mesh->aabb=soft->aabb;
}
ARA uint32_t ara_cloth_create(const AraCloth* v,uint64_t* mesh_out) {
    flush_meshes();
    *mesh_out=0;
    auto* source=scene->meshes.GetComponent(v->mesh);
    if (!source || source->vertex_positions.empty()) {fail("Cloth needs a mesh");return 0;}
    Cloth c;
    auto mesh=*source;
    size_t count=mesh.vertex_positions.size();
    auto world=XMLoadFloat4x4((const XMFLOAT4X4*)&v->world);
    // Vertices split only by UV or normal seams must move together.
    std::map<std::tuple<int,int,int>,uint32_t> welded;
    std::vector<uint32_t> node(count);
    for (size_t i=0;i<count;++i) {
        auto p=mesh.vertex_positions[i];
        auto key=std::make_tuple(int(std::lround(p.x*4096)),int(std::lround(p.y*4096)),int(std::lround(p.z*4096)));
        auto [it,fresh]=welded.try_emplace(key,uint32_t(c.source.size()));
        if (fresh) c.source.push_back(uint32_t(i));
        node[i]=it->second;
    }
    size_t nodes=c.source.size();
    Ref<SoftBodySharedSettings> shared=new SoftBodySharedSettings;
    c.next.resize(nodes);
    c.inverse_mass.resize(nodes);
    float inverse=float(nodes)/std::max(.01f,v->mass);
    std::vector<XMFLOAT3> placed(nodes);
    std::vector<uint8_t> pinned(nodes);
    if (v->pinned) for (size_t i=0;i<count;++i) pinned[node[i]]|=v->pinned[i];
    for (size_t i=0;i<nodes;++i) {
        XMStoreFloat3(&placed[i],XMVector3Transform(XMLoadFloat3(&mesh.vertex_positions[c.source[i]]),world));
        SoftBodySharedSettings::Vertex vertex;
        vertex.mPosition={placed[i].x,placed[i].y,placed[i].z};
        c.inverse_mass[i]=vertex.mInvMass=pinned[i]?0:inverse;
        shared->mVertices.push_back(vertex);
    }
    size_t per=mesh.subsets_per_lod?mesh.subsets_per_lod:mesh.subsets.size();
    for (size_t s=0;s<per;++s) for (uint32_t i=0;i+2<mesh.subsets[s].indexCount;i+=3) {
        uint32_t t[3];
        for (int k=0;k<3;++k) t[k]=node[mesh.indices[mesh.subsets[s].indexOffset+i+k]];
        if (t[0]==t[1] || t[1]==t[2] || t[0]==t[2]) continue;
        shared->AddFace(SoftBodySharedSettings::Face(t[0],t[1],t[2]));
        for (int k=0;k<3;++k) c.next[t[k]]={t[(k+2)%3],t[(k+1)%3]};
    }
    SoftBodySharedSettings::VertexAttributes attributes{v->compliance,v->compliance,v->bend};
    shared->CreateConstraints(&attributes,1,SoftBodySharedSettings::EBendType::Distance);
    shared->Optimize();
    SoftBodyCreationSettings s(shared,RVec3::sZero(),Quat::sIdentity(),object_layer(v->layer,v->mask,true));
    s.mUserData=v->user;
    s.mLinearDamping=v->damping;s.mPressure=v->pressure;s.mGravityFactor=v->gravity;
    s.mUpdatePosition=false;s.mVertexRadius=.02f;s.mNumIterations=8;
    c.body=physics->GetBodyInterface().CreateAndAddSoftBody(s,EActivation::Activate);
    if (c.body.IsInvalid()) {fail("Too many physics bodies");return 0;}
    slots[c.body.GetIndex()]={0,v->user,v->mass};
    c.bind.resize(nodes);
    for (size_t i=0;i<nodes;++i) {
        auto p=[&](uint32_t n) {return XMLoadFloat3(&placed[n]);};
        XMStoreFloat4x4(&c.bind[i],world*XMMatrixInverse(nullptr,frame_at(p(uint32_t(i)),p(c.next[i].first),p(c.next[i].second))));
    }
    mesh.SetQuantizedPositionsDisabled(true); // small positions are stored relative to the bounds, and the bounds of cloth change
    mesh.vertex_boneindices.resize(count);
    mesh.vertex_boneweights.resize(count);
    for (size_t i=0;i<count;++i) {mesh.vertex_boneindices[i]={node[i],0,0,0};mesh.vertex_boneweights[i]={1,0,0,0};}
    mesh.CreateRenderData();
    c.mesh=wi::ecs::CreateEntity();
    scene->meshes.Create(c.mesh)=std::move(mesh);
    auto& soft=scene->softbodies.Create(c.mesh);
    soft.boneData.resize(nodes);
    *mesh_out=c.mesh;
    auto id=next_cloth++;
    pose_cloth(cloths[id]=std::move(c));
    size_cloth_space();
    return id;
}
ARA void ara_cloth_pin(uint32_t id,int vertex,vec3 world) {
    auto it=cloths.find(id);
    if (it==cloths.end()) return;
    BodyLockWrite lock(physics->GetBodyLockInterface(),it->second.body);
    if (!lock.Succeeded()) return;
    auto& vertices=static_cast<SoftBodyMotionProperties*>(lock.GetBody().GetMotionProperties())->GetVertices();
    auto& source=it->second.source;
    auto n=size_t(std::find(source.begin(),source.end(),uint32_t(vertex))-source.begin());
    if (n>=vertices.size()) return;
    vertices[n].mPosition=jv(world);
    vertices[n].mVelocity=Vec3::sZero();
    vertices[n].mInvMass=0;
}
ARA void ara_cloth_wind(uint32_t id,vec3 wind) {
    auto it=cloths.find(id);
    if (it==cloths.end()) return;
    BodyLockWrite lock(physics->GetBodyLockInterface(),it->second.body);
    if (!lock.Succeeded()) return;
    auto* motion=static_cast<SoftBodyMotionProperties*>(lock.GetBody().GetMotionProperties());
    auto& v=motion->GetVertices();
    auto air=jv(wind);
    // Air pushes every face along its normal, by the area it shows and the speed it passes at.
    for (auto& f:motion->GetFaces()) {
        auto &a=v[f.mVertex[0]],&b=v[f.mVertex[1]],&c=v[f.mVertex[2]];
        auto n=(b.mPosition-a.mPosition).Cross(c.mPosition-a.mPosition)*.5f;
        float area=n.Length();
        if (area<1e-9f) continue;
        auto flow=air-(a.mVelocity+b.mVelocity+c.mVelocity)/3.f;
        auto push=n*(n.Dot(flow)/area*flow.Length()*1.2f/3.f/60.f);
        for (auto* p:{&a,&b,&c}) if (p->mInvMass>0) {
            auto dv=push*p->mInvMass;
            float l=dv.Length();
            p->mVelocity+=l>2?dv*(2/l):dv;
        }
    }
    if (!lock.GetBody().IsActive()) physics->GetBodyInterfaceNoLock().ActivateBody(it->second.body);
}
ARA void ara_cloth_sync() {
    bool removed=false;
    for (auto it=cloths.begin();it!=cloths.end();) {
        if (scene->meshes.Contains(it->second.mesh)) {pose_cloth(it->second);++it;continue;}
        physics->GetBodyInterface().RemoveBody(it->second.body);
        physics->GetBodyInterface().DestroyBody(it->second.body);
        it=cloths.erase(it);
        removed=true;
    }
    if (removed) size_cloth_space();
}
