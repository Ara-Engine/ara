// Stained glass with the evening behind it: thick, uneven, dirty towards the lead.
void Surface(inout AraSurface s)
{
	float3 tone = s.color; float2 p = s.uv; float3 cell = Cells(p * 3.1); float lead = smoothstep(0.02, 0.07, cell.y - cell.x);
	float thick = 0.7 + 0.6 * Fbm(p * 5, 3), behind = saturate(dot(s.view, float3(0, 0, -1)) * 2 + 0.3);
	s.emissive = tone * tone * thick * lead * lerp(0.25, 1.5, behind); s.color = tone * 0.12 * lead; s.roughness = lerp(0.7, 0.12, lead); s.shelter = 1;
	s.normal = NoiseNormal(s.up, s.position, 6, 0.25);
}
