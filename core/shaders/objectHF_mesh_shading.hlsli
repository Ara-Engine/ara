// Dense models, drawn as clusters of up to 124 triangles. Every cluster is as fine as the picture needs where it stands. Which ones are drawn has been decided before,
// see choose_clusters in clusters.cpp: here comes a list with an object and one of its clusters in each entry. The colour pass leaves out what
// the depth pass has found behind other things. Takes the place of the renderer's file of this name.
#include "globals.hlsli"
#include "objectHF.hlsli"

#ifdef OBJECTSHADER_COMPILE_MS

// What the depth pass has for each triangle. The pixel shader has to be told as well that these do not come from the corners, see ARA_PER_PRIMITIVE.
struct PrimitiveAttributes
{
#ifdef PREPASS
	uint poi : INSTANCEPOINTER;
	uint primitiveID : PRIMITIVEID;
#endif
#ifdef OBJECTSHADER_USE_VIEWPORTARRAYINDEX
	uint VPIndex : SV_ViewportArrayIndex;
#endif
};

[outputtopology("triangle")]
[numthreads(128, 1, 1)] // one corner and one triangle each, the way AMD's cards like it
void main(
	uint Gid : SV_GroupID,
	uint groupIndex : SV_GroupIndex,
	out indices uint3 triangles[MESHLET_TRIANGLE_COUNT],
	out vertices PixelInput verts[MESHLET_VERTEX_COUNT]
#if defined(PREPASS) || defined(OBJECTSHADER_USE_VIEWPORTARRAYINDEX)
	,out primitives PrimitiveAttributes primitives[MESHLET_TRIANGLE_COUNT]
#endif
	)
{
	const uint2 drawn = bindless_buffers[descriptor_index(push.instances)].Load<uint2>(push.instance_offset + Gid * 8);
	ShaderMeshInstancePointer poi;
	poi.data = drawn.x;
	uint id = drawn.y, place = 0;
	bool hidden = false;
	if (id >> 31) // chosen once for the whole picture, see ChooseClusters in renderer.py
	{
		place = id & 0xFFFFFF;
		hidden = (id >> 30 & 1) && !AraSeen(place);
		id = load_meshlet(ARA_CLUSTERS + place).primitiveOffset >> 7;
	}

	const ShaderGeometry geometry = GetMesh();
	StructuredBuffer<ShaderCluster> clusters = bindless_structured_cluster[descriptor_index(geometry.vb_clu)];
	const uint corners = hidden ? 0 : clusters[id].vertexCount, count = hidden ? 0 : clusters[id].triangleCount;
	SetMeshOutputCounts(corners, count);

	if (groupIndex < corners)
	{
		VertexInput input;
		input.vertexID = clusters[id].vertices[groupIndex];
		input.instanceID = Gid * 2; // the object of this entry, when the list is read as objects
		verts[groupIndex] = vertex_to_pixel_export(input);
	}
	if (groupIndex < count)
	{
		ShaderClusterTriangle t = clusters[id].triangles[groupIndex];
		triangles[groupIndex] = t.tri();
#ifdef PREPASS
		primitives[groupIndex].poi = poi.data;
		primitives[groupIndex].primitiveID = groupIndex << 25 | (ARA_CLUSTERS + place + 1); // as PrimitiveID.unpack takes it apart
#endif
#ifdef OBJECTSHADER_USE_VIEWPORTARRAYINDEX
		primitives[groupIndex].VPIndex = poi.GetCameraIndex();
#endif
	}
}
#endif // OBJECTSHADER_COMPILE_MS
