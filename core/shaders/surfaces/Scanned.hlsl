// One scanned material as it is, for walls, floors, roofs and rocks.
// Param 0: x size compared to life, y depth of the relief in metres, z 1 for natural stuff without a direction (blends around corners), w share of the colour's own variation (0 = all of it)
void Surface(inout AraSurface s)
{
	float size = Or(Param(0).x, 1), deep = Param(0).y;
	float3 mean = ScanMean(0), px = ToLocal(ara_px), py = ToLocal(ara_py);
	AraScan r;
	[branch] if (Param(0).z > 0) r = ScanSides(0, s.local + ObjectRandom() * 30, s.local_up, px, py, size);
	else
	{
		AraFace f = Face(s.local, s.local_up); // the sides are shifted, or a corner would mirror itself
		AraUV u = ScanUV(0, f.at + float2(f.right.z * 0.37 / ScanScale(0), 0), float2(dot(px, f.right), dot(px, f.up)), float2(dot(py, f.right), dot(py, f.up)), size);
		[branch] if (deep > 0 && !s.secondary && s.distance < 24)
		{
			// Walk down along the view until it meets the height
			float3 v = ToLocal(s.view); float down = max(0.12, dot(v, s.local_up));
			float2 way = -float2(dot(v, f.right), dot(v, f.up)) / down * deep * ScanScale(0) / size * float2(1, -1) * saturate(1.5 - s.distance / 16);
			int steps = (int)lerp(20, 8, down); float level = 1, step = 1.0 / steps, h = ScanHeight(0, u), before = h; float2 start = u.at;
			for (int i = 0; i < steps && h < level; ++i) { before = h - level; level -= step; u.at += way * step; h = ScanHeight(0, u); }
			float after = h - level; u.at -= way * step * saturate(after / max(1e-4, after - before)) * (level < 1 ? 1 : 0);
		}
		r = ScanOnce(0, u, f.right, f.up);
	}
	float keep = 1 - Param(0).w;
	r.color = lerp(mean, r.color, keep); s.color = ScanTint(r, 0, s.color); s.roughness = r.roughness; s.occlusion *= r.occlusion; s.metalness = 0;
	s.normal = ToWorld(normalize(s.local_up + r.tilt));
	s.porous = 0.85; s.soak = 0.45; s.puddle = (0.5 - r.height) * 0.8 * Detail(0.05);
}
