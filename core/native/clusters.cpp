// Dense models as clusters of up to 124 triangles, with coarser clusters that stand in for groups of them, down to a handful for the whole thing. For every picture and
// every shadow map the clusters are chosen here that are just fine enough where they stand, and objectHF_mesh_shading.hlsli draws them. So a statue of two million triangles
// costs what is seen of it. Ray tracing, and cards that cannot draw clusters, use the levels of build_lods.
#include "ara.hpp"
#include "clusters.hpp"
#include "Utility/meshoptimizer/meshoptimizer.h"
#include "Utility/meshoptimizer/clusterlod.h"
#include <array>

using namespace wi::scene;

namespace ara {
// What choosing needs, kept in MeshComponent::cluster_ranges behind the entries of the parts, so that it lives and dies with the mesh: first where each part has its groups and clusters.
struct Kept {uint32_t groups,group_count,clusters,cluster_count;}; // places count in ranges
struct Group {XMFLOAT3 center;float radius,error;uint32_t first;};  // clusters that were simplified together, sorted by how much that changed them, the coarse ones first
struct Box {XMFLOAT3 center;float radius;XMFLOAT3 axis;float cutoff;uint32_t refined,unused;}; // refined: the group this cluster is a simpler version of
using Range=MeshComponent::SubsetClusterRange;

static uint32_t keep(wi::vector<Range>& ranges,const void* data,size_t size) {
    size_t at=ranges.size();
    ranges.resize(at+(size+sizeof(Range)-1)/sizeof(Range));
    std::memcpy((void*)&ranges[at],data,size);
    return uint32_t(at);
}

// A kept block is: count of clusters, count of ranges, size of the packed clusters, indices of the mesh, the ranges, for each cluster its triangles, vertices and packed size, the packed clusters.
static bool read_clusters(uint64_t key,wi::vector<ShaderCluster>& clusters,wi::vector<Range>& ranges) {
    std::vector<uint32_t> block;
    if (!take_kept(key,block)) return false;
    const size_t count=block[0],many=block[1],heads=4+many*(sizeof(Range)/4),packed=heads+count;
    if (packed+(block[2]+3)/4>block.size()) return false;
    ranges.resize(many);
    if (many) std::memcpy((void*)ranges.data(),&block[4],many*sizeof(Range));
    clusters.assign(count,{});
    auto* from=(const uint8_t*)(block.data()+packed);
    for (size_t i=0;i<count;++i) {
        auto& c=clusters[i];
        const uint32_t head=block[heads+i];
        c.triangleCount=head&255;c.vertexCount=head>>8&255;
        if (c.triangleCount>MESHLET_TRIANGLE_COUNT || c.vertexCount>MESHLET_VERTEX_COUNT || meshopt_decodeMeshlet(c.vertices,c.vertexCount,4,c.triangles,c.triangleCount,4,from,head>>16)) return false;
        from+=head>>16;
    }
    return true;
}
static void add_clusters(uint64_t key,size_t indices,const wi::vector<ShaderCluster>& clusters,const wi::vector<Range>& ranges) {
    std::vector<uint32_t> block={uint32_t(clusters.size()),uint32_t(ranges.size()),0,uint32_t(indices)};
    block.insert(block.end(),(const uint32_t*)ranges.data(),(const uint32_t*)(ranges.data()+ranges.size()));
    std::vector<uint8_t> packed;
    for (auto& c:clusters) {
        uint8_t local[MESHLET_TRIANGLE_COUNT*3];
        for (uint32_t t=0;t<c.triangleCount;++t) for (uint32_t k=0;k<3;++k) local[t*3+k]=uint8_t(c.triangles[t].raw>>k*8);
        const size_t at=packed.size();
        packed.resize(at+meshopt_encodeMeshletBound(c.vertexCount,c.triangleCount));
        const size_t size=meshopt_encodeMeshlet(&packed[at],packed.size()-at,c.vertices,c.vertexCount,local,c.triangleCount);
        packed.resize(at+size);
        block.push_back(c.triangleCount|c.vertexCount<<8|uint32_t(size)<<16);
    }
    block[2]=uint32_t(packed.size());
    const size_t at=block.size();
    block.resize(at+(packed.size()+3)/4);
    std::memcpy(&block[at],packed.data(),packed.size());
    add_kept(key,std::move(block));
}

void build_clusters(const MeshComponent& mesh,wi::vector<ShaderCluster>& clusters,wi::vector<Range>& ranges) {
    size_t indices=0;
    for (uint32_t s=0;s<(mesh.subsets_per_lod?mesh.subsets_per_lod:mesh.subsets.size());++s) indices+=mesh.subsets[s].indexCount;
    const uint32_t made_by=1; // counts up when the clusters come out differently
    uint64_t key=0;
    if (worth_keeping(indices)) {
        key=mix(levels_key(mesh,false),&made_by,4);
        key=mix(key,mesh.vertex_uvset_0.data(),mesh.vertex_uvset_0.size()*sizeof(XMFLOAT2));
        key=mix(key,mesh.vertex_colors.data(),mesh.vertex_colors.size()*4);
    }
    if (key && read_clusters(key,clusters,ranges)) return;
    clusters.clear();
    const size_t points=mesh.vertex_positions.size();
    uint32_t first=0,last=0;
    mesh.GetLODSubsetRange(0,first,last);
    // What must not melt together: normals count, and vertices in one place with different normals or textures are a hard edge or a seam, which stays one.
    // Parts with materials of their own keep the very edge between them, because each has clusters of its own.
    const size_t many=mesh.vertex_colors.size()==points?7:3; // painted colours hold edges in place as well
    std::vector<float> marks(points*many);
    if (mesh.vertex_normals.size()==points) for (size_t i=0;i<points;++i) std::memcpy(&marks[i*many],&mesh.vertex_normals[i],12);
    if (many==7) for (size_t i=0;i<points;++i) for (int c=0;c<4;++c) marks[i*many+3+size_t(c)]=float(mesh.vertex_colors[i]>>c*8&255)/255;
    const float weights[7]={.5f,.5f,.5f,.25f,.25f,.25f,.25f};
    std::vector<uint8_t> hold(points);
    std::vector<uint32_t> same(points),owner(points,~0u);
    meshopt_generatePositionRemap(same.data(),&mesh.vertex_positions[0].x,points,sizeof(XMFLOAT3));
    for (uint32_t s=first;s<last;++s) for (uint32_t i=0;i<mesh.subsets[s].indexCount;++i) {
        auto& o=owner[same[mesh.indices[mesh.subsets[s].indexOffset+i]]];
        o=o==~0u || o==s?s:~0u-1;
    }
    for (size_t i=0;i<points;++i) {
        const size_t twin=same[i];
        const float* a=&marks[i*many],*b=&marks[twin*many];
        const bool hard=a[0]*b[0]+a[1]*b[1]+a[2]*b[2]<.9f; // 25 degrees
        const bool seam=i<mesh.vertex_uvset_0.size() && (mesh.vertex_uvset_0[i].x!=mesh.vertex_uvset_0[twin].x || mesh.vertex_uvset_0[i].y!=mesh.vertex_uvset_0[twin].y);
        const bool stripe=many==7 && mesh.vertex_colors[i]!=mesh.vertex_colors[twin];
        if (twin!=i && (hard || seam || stripe)) hold[i]=hold[twin]=meshopt_SimplifyVertex_Protect;
        if (owner[twin]==~0u-1) hold[i]|=meshopt_SimplifyVertex_Lock;
    }
    // The area of a cluster, and how much of it has normals that point elsewhere than its triangles do
    auto lean=[&](const uint32_t* v,const ShaderClusterTriangle& t,float& area) {
        ShaderClusterTriangle c=t;
        const uint32_t i[3]={v[c.i0()],v[c.i1()],v[c.i2()]};
        const XMVECTOR p=XMLoadFloat3(&mesh.vertex_positions[i[0]]),n=XMVector3Cross(XMLoadFloat3(&mesh.vertex_positions[i[1]])-p,XMLoadFloat3(&mesh.vertex_positions[i[2]])-p);
        area=XMVectorGetX(XMVector3Length(n));
        std::array<float,3> along{};
        if (area>0) for (int k=0;k<3;++k) along[size_t(k)]=XMVectorGetX(XMVector3Dot(n,XMLoadFloat3((const XMFLOAT3*)&marks[i[k]*many])))/area;
        return along;
    };
    float side=0; // of a triangle the normals are on
    auto crooked=[&](const ShaderCluster& c) {
        float all=0,off=0;
        for (uint32_t k=0;k<c.triangleCount;++k) {
            float area;
            for (float d:lean(c.vertices,c.triangles[k],area)) off+=area*std::max(0.f,.7f-d*side)/3;
            all+=area;
        }
        return std::pair(all,off);
    };
    ranges.assign(last-first,{});
    std::vector<Kept> places(last-first);
    const uint32_t table=keep(ranges,places.data(),places.size()*sizeof(Kept));
    for (uint32_t s=first;s<last;++s) {
        auto& place=places[s-first];
        if (!mesh.subsets[s].indexCount) continue;
        clodConfig config=clodDefaultConfig(MESHLET_TRIANGLE_COUNT);
        config.max_vertices=MESHLET_VERTEX_COUNT;
        clodMesh from{};
        from.indices=&mesh.indices[mesh.subsets[s].indexOffset];
        from.index_count=mesh.subsets[s].indexCount;
        from.vertex_count=points;
        from.vertex_positions=&mesh.vertex_positions[0].x;
        from.vertex_positions_stride=sizeof(XMFLOAT3);
        from.vertex_attributes=marks.data();
        from.vertex_attributes_stride=many*sizeof(float);
        from.vertex_lock=hold.data();
        from.attribute_weights=weights;
        from.attribute_count=many;
        std::vector<ShaderCluster> made;
        std::vector<Box> boxes;
        std::vector<Group> groups;
        std::vector<uint32_t> ends;
        clodBuild(config,from,[&](clodGroup group,const clodCluster* parts,size_t count) {
            groups.push_back({XMFLOAT3(group.simplified.center),group.simplified.radius,group.simplified.error,uint32_t(made.size())});
            for (size_t i=0;i<count;++i) {
                auto& part=parts[i];
                auto& c=made.emplace_back();
                uint8_t local[MESHLET_TRIANGLE_COUNT*3];
                c.triangleCount=uint32_t(part.index_count/3);
                c.vertexCount=uint32_t(clodLocalIndices(c.vertices,local,part.indices,part.index_count));
                for (size_t t=0;t<part.index_count/3;++t) c.triangles[t].init(local[t*3],local[t*3+1],local[t*3+2]);
                auto b=meshopt_computeMeshletBounds(c.vertices,local,part.index_count/3,&mesh.vertex_positions[0].x,points,sizeof(XMFLOAT3));
                boxes.push_back({XMFLOAT3(b.center),b.radius,{-b.cone_axis[0],-b.cone_axis[1],-b.cone_axis[2]},b.cone_cutoff,uint32_t(part.refined),0});
            }
            ends.push_back(uint32_t(made.size()));
            return int(groups.size()-1);
        });
        for (auto& c:made) for (uint32_t k=0;k<c.triangleCount;++k) {float area;for (float d:lean(c.vertices,c.triangles[k],area)) side+=area*d;}
        side=side<0?-1.f:1.f;
        // The simplifier's last resort looks at places only. A wall whose corners got the normals of its rounded edge is right to the millimetre and lit all wrong: count that as an error too.
        std::vector<float> area(groups.size()),wrong(groups.size()),area_before(groups.size()),wrong_before(groups.size());
        for (uint32_t g=0;g<groups.size();++g) for (uint32_t i=groups[g].first;i<ends[g];++i) {
            const auto [a,w]=crooked(made[i]);
            area_before[g]+=a;wrong_before[g]+=w;
            if (auto r=boxes[i].refined;r!=~0u) {area[r]+=a;wrong[r]+=w;}
        }
        for (uint32_t g=0;g<groups.size();++g) {
            auto& e=groups[g].error;
            if (area[g]>0 && area_before[g]>0) e+=groups[g].radius*std::max(0.f,wrong[g]/area[g]-wrong_before[g]/area_before[g]);
            for (uint32_t i=groups[g].first;i<ends[g];++i) if (auto r=boxes[i].refined;r!=~0u) e=std::max(e,groups[r].error); // what is made from it cannot be better
        }
        std::vector<uint32_t> order(groups.size()),now(groups.size());
        for (uint32_t i=0;i<order.size();++i) order[i]=i;
        std::stable_sort(order.begin(),order.end(),[&](uint32_t a,uint32_t b) {return groups[a].error>groups[b].error;});
        for (uint32_t i=0;i<order.size();++i) now[order[i]]=i;
        std::vector<Group> sorted;
        std::vector<Box> sorted_boxes;
        auto& range=ranges[s-first];
        range.clusterOffset=uint32_t(clusters.size());
        for (uint32_t g:order) {
            sorted.push_back(groups[g]);
            sorted.back().first=uint32_t(sorted_boxes.size());
            for (uint32_t i=groups[g].first;i<ends[g];++i) {
                clusters.push_back(made[i]);
                sorted_boxes.push_back(boxes[i]);
                if (auto& r=sorted_boxes.back().refined;r!=~0u) r=now[r];
            }
        }
        range.clusterCount=uint32_t(made.size());
        if (getenv("ARA_LEVELS")) { // how many triangles are left when they may be off by 1/2000 of the size, and by twice as much each time
            fprintf(stderr,"clusters of %u triangles:",mesh.subsets[s].indexCount/3);
            for (float e=mesh.aabb.getRadius()/1000;e<mesh.aabb.getRadius();e*=2) {
                size_t n=0;
                for (uint32_t g=0;g<sorted.size() && sorted[g].error>e;++g) for (uint32_t i=sorted[g].first;i<(g+1<sorted.size()?sorted[g+1].first:sorted_boxes.size());++i)
                    if (sorted_boxes[i].refined==~0u || sorted[sorted_boxes[i].refined].error<=e) n+=clusters[range.clusterOffset+i].triangleCount;
                fprintf(stderr," %zu",n);
            }
            fprintf(stderr,"\n");
        }
        place={keep(ranges,sorted.data(),sorted.size()*sizeof(Group)),uint32_t(sorted.size()),keep(ranges,sorted_boxes.data(),sorted_boxes.size()*sizeof(Box)),uint32_t(sorted_boxes.size())};
    }
    std::memcpy((void*)&ranges[table],places.data(),places.size()*sizeof(Kept));
    if (key) add_clusters(key,indices,clusters,ranges);
}

void choose_clusters(const MeshComponent& mesh,uint32_t part,bool both_sides,const XMFLOAT4X4& world,const ClusterView& view,uint32_t object,std::vector<XMUINT2>& chosen) {
    uint32_t first=0,parts=0;
    mesh.GetLODSubsetRange(0,first,parts);
    Kept place;
    std::memcpy(&place,&mesh.cluster_ranges[parts+part*(sizeof(Kept)/sizeof(Range))],sizeof place);
    if (!place.group_count) return;
    auto* groups=(const Group*)&mesh.cluster_ranges[place.groups];
    auto* boxes=(const Box*)&mesh.cluster_ranges[place.clusters];
    const uint32_t offset=mesh.cluster_ranges[part].clusterOffset;

    const XMMATRIX to_world=XMLoadFloat4x4(&world);
    const XMVECTOR eye=XMLoadFloat3(&view.eye),forward=XMLoadFloat3(&view.forward);
    XMVECTOR planes[6];
    for (int i=0;i<6;++i) planes[i]=XMLoadFloat4(&view.planes[i]);
    const float x=XMVectorGetX(XMVector3Length(to_world.r[0])),y=XMVectorGetX(XMVector3Length(to_world.r[1])),z=XMVectorGetX(XMVector3Length(to_world.r[2]));
    const float size=std::max(x,std::max(y,z)),least=std::min(x,std::min(y,z));
    const float allowed=view.allowed/std::max(size,1e-9f); // in units of the mesh, for each metre of distance
    // Sizes that differ between the axes bend the cone of directions, then it says nothing. In a mirror image it points the other way.
    const bool cones=!both_sides && least>size*.98f;
    const XMFLOAT3 middle=mesh.aabb.getCenter();
    const float turned=XMVectorGetX(XMMatrixDeterminant(to_world))<0?-1/size:1/size;
    auto inside=[&](FXMVECTOR center,float radius) {
        for (auto& p:planes) if (XMVectorGetX(XMPlaneDotCoord(p,center))<-radius) return false;
        return true;
    };

    // Clusters that were simplified together share their sphere and their error, so all of them decide alike and no gap opens between them.
    static thread_local std::vector<uint8_t> state; // 1: fine enough once simplified, so what it was made from is not needed. 2: out of sight
    state.clear();
    const float nearest=view.flat?1:XMVectorGetX(XMVector3Length(XMVector3Transform(XMLoadFloat3(&middle),to_world)-eye))-mesh.aabb.getRadius()*size; // no part of the object is closer
    for (uint32_t g=0;g<place.group_count;++g) {
        auto& a=groups[g];
        if (a.error<=allowed*nearest) break; // and so are all that follow
        const XMVECTOR center=XMVector3Transform(XMLoadFloat3(&a.center),to_world);
        const float away=view.flat?1:std::max(nearest,XMVectorGetX(XMVector3Length(center-eye))-a.radius*size);
        const bool fine=a.error<=allowed*std::max(away,0.f);
        state.push_back(uint8_t(fine)|(inside(center,a.radius*size*1.01f)?0:2));
    }
    for (uint32_t g=0;g<state.size();++g) {
        if (state[g]) continue;
        const uint32_t end=g+1<place.group_count?groups[g+1].first:place.cluster_count;
        for (uint32_t i=groups[g].first;i<end;++i) {
            auto& b=boxes[i];
            if (b.refined<state.size() && !(state[b.refined]&1)) continue; // still too coarse here
            const XMVECTOR center=XMVector3Transform(XMLoadFloat3(&b.center),to_world);
            const float radius=b.radius*size*1.01f;
            if (cones) {
                const XMVECTOR axis=XMVector3TransformNormal(XMLoadFloat3(&b.axis),to_world)*turned;
                const XMVECTOR to=center-eye;
                if (view.flat?XMVectorGetX(XMVector3Dot(forward,axis))>=b.cutoff+.01f:XMVectorGetX(XMVector3Dot(to,axis))>=b.cutoff*XMVectorGetX(XMVector3Length(to))+radius) continue;
            }
            if (inside(center,radius)) chosen.push_back({object,offset+i});
        }
    }
}
} // namespace ara
