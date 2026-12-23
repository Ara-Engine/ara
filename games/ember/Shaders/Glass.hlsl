// Stained glass with the evening behind it: small uneven pieces between lead, each a little different in tone, dirty towards the edges.
void Surface(inout AraSurface s)
{
	float3 tone = s.color; float2 p = s.uv; float3 cell = Cells(p * 3.4); float lead = smoothstep(0.035, 0.075, cell.y), clean = smoothstep(0.03, 0.3, cell.y);
	float thick = (0.55 + 0.9 * cell.z) * (0.75 + 0.5 * Fbm(p * 7, 3)) * lerp(0.6, 1, clean), behind = saturate(dot(s.view, float3(0, 0, -1)) * 2 + 0.3);
	tone = lerp(tone, tone.gbr, cell.z > 0.86 ? 0.5 : 0);
	s.emissive = tone * tone * thick * lead * lerp(0.2, 1.3, behind); s.color = lerp(0.02, tone * 0.12, lead); s.roughness = lerp(0.6, 0.12, lead); s.shelter = 1;
	s.normal = NoiseNormal(s.up, s.position, 6, 0.25);
}
