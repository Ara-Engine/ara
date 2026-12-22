#include "araFlat.hlsli"

// values.x is 1 when drawing the light grid's copy of the world: what blocks light and what glows. values.y is then the list of those sprites.
AraFlatVertex main(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
{
	const AraFlatFrame f = load_frame();
	const bool grid = push.values.x == 1;
	const uint index = grid ? bindless_buffers[descriptor_index(push.buffer)].Load<uint>(uint(push.values.y) + instance * 4) : instance + uint(push.values.z);
	const AraSprite s = load_sprite(index);
	const float2 corner_at = grid ? f.grid_corner : f.corner, size = grid ? f.grid_size : f.target_size;
	const float scale = 1 / (grid ? f.cell : f.pixel);
	float2 corner = float2(vertex & 1, vertex >> 1), middle = (s.at - corner_at) * float2(1, -1) * scale;
	float2 right = s.right * float2(1, -1) * scale, down = -s.up * float2(1, -1) * scale;
	const bool straight = abs(s.right.y) + abs(s.up.x) < 1e-6;
	float2 grow = 0;
	if ((s.flags & 15) == KIND_IMAGE && (s.outline >> 24) > 0)
	{
		// Room for a line around the picture
		grow = 1 / max(1, abs(s.uv.zw - s.uv.xy) * s.size);
	}
	const float2 local = lerp(-grow, 1 + grow, corner);
	float2 p = middle + right * (local.x * 2 - 1) + down * (local.y * 2 - 1);
	if (straight && !grid && ((s.flags & 15) == KIND_IMAGE || (s.flags & 15) == KIND_FILL))
	{
		// The pixels of the art meet the pixels of the screen, so nothing crawls when it moves. Neighbouring tiles of smooth art share their edges.
		if (s.flags & FLAG_CRISP)
		{
			const float2 top = middle - abs(right) - abs(down);
			if (s.flags & FLAG_EDGES) p = floor(p + 0.47); // tiles share their edges at every size, also where one lies on half a pixel
			else p += round(top) - top;
		}
		else if (s.flags & FLAG_EDGES)
			p = floor(p * 16 + 0.47) / 16;
	}
	AraFlatVertex o;
	o.pos = float4(p / size * float2(2, -2) + float2(-1, 1), 0, 1);
	o.local = local;
	o.world = s.at + s.right * (local.x * 2 - 1) - s.up * (local.y * 2 - 1);
	o.index = index;
	return o;
}
