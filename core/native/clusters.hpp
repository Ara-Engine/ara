#pragma once
// See clusters.cpp. Also for the changed renderer files, see dense_models in core/renderer.py.
#include "wiScene.h"
#include <vector>

namespace ara {
// From where clusters are looked at: a camera, or one map of a light.
struct ClusterView {
    XMFLOAT3 eye{},forward{};
    float allowed=0;      // how many metres a point may be off, for each metre of distance
    bool flat=false;      // a view without perspective
    XMFLOAT4 planes[6]{};
};
// Clusters for the finest level of a mesh. ranges gets an entry for each part, and what choosing needs.
void build_clusters(const wi::scene::MeshComponent& mesh,wi::vector<ShaderCluster>& clusters,wi::vector<wi::scene::MeshComponent::SubsetClusterRange>& ranges);
// Add the clusters of a part that this view of an object needs, each behind the word that says which object it is.
void choose_clusters(const wi::scene::MeshComponent& mesh,uint32_t part,bool both_sides,const XMFLOAT4X4& world,const ClusterView& view,uint32_t object,std::vector<XMUINT2>& chosen);
} // namespace ara
