// The model's badge reads backwards on the car's left side. Here both sides read the right way round.
void Surface(inout AraSurface s)
{
	AraUV u = MeshUV();
	if (s.local.x < 0) { u.at.x = 1 - u.at.x; u.dx.x = -u.dx.x; u.dy.x = -u.dy.x; }
	float4 badge = Tex(0, u);
	s.color = badge.rgb;
	s.alpha = badge.a;
}
