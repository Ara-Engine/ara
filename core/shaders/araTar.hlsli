// What roads are made of, for the surfaces Road and Asphalt. Scans: 0 fresh, 1 old with its stones laid bare and its first cracks
AraScan Tar(AraUV fresh, AraUV worn, float3 right, float3 up, float wear, float broad, float patchy)
{
	AraScan r = ScanWide(0, fresh, right, up); r.color = r.color / max(0.02, ScanMean(0)) * lerp(float3(0.052, 0.053, 0.055), float3(0.078, 0.077, 0.074), broad) * lerp(0.85, 1.15, patchy);
	float old = smoothstep(0.35, 0.75, wear + (broad - 0.5) * 0.9 + (patchy - 0.5) * 0.35);
	[branch] if (old > 0.001)
	{
		AraScan q = ScanWide(1, worn, right, up); q.color = q.color / max(0.02, ScanMean(1)) * lerp(float3(0.082, 0.082, 0.08), float3(0.125, 0.12, 0.112), broad) * lerp(0.85, 1.15, patchy);
		r = ScanMix(r, q, lerp(old, ScanOver(old, q.height, r.height), Detail(0.03)));
	}
	return r;
}
