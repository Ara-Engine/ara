// Flowing water over a bed that shows through. Coordinates are metres across and along; vertex colour red is how steep it falls.
// Param 0: x speed m/s, y width, z clarity 0..1, w waves. Param 1: rgb colour of the water itself
float2 Ripples(float2 p, float2 stretch, float speed, float t)
{
	// Two copies of the pattern drift for a while and take turns, so it flows for ever without tearing.
	float2 slope = 0;
	for (int k = 0; k < 2; ++k)
	{
		float phase = frac(t * 0.6 + k * 0.5), weight = 1 - abs(phase * 2 - 1);
		float2 q = p * stretch + float2(k * 17.3, k * 5.1) - float2(0, (phase - 0.5) * speed * stretch.y / 0.6);
		float2 e = float2(0.08, 0);
		float h = Fbm(q, 4), hx = Fbm(q + e.xy, 4), hy = Fbm(q + e.yx, 4);
		slope += float2(hx - h, hy - h) / e.x * weight;
	}
	return slope;
}
// White water: bubbles gather in threads between dark holes, more of them the higher the share
float Froth(float2 p, float share, float speed, float t, float fine)
{
	float sum = 0;
	for (int k = 0; k < 2; ++k)
	{
		float phase = frac(t * 0.45 + k * 0.5), weight = 1 - abs(phase * 2 - 1);
		float2 q = p + float2(k * 23.7, k * 9.1) - float2(0, (phase - 0.5) * speed / 0.45);
		q += (float2(Noise(q * 0.9), Noise(q * 0.9 + 31)) - 0.5) * 1.5;
		float rag = Fbm(q * float2(0.75, 0.42), 4), threads = 1 - Cells(q * float2(1.7, 1.1)).y * 1.5, small = 1 - Cells(q * float2(6.3, 4.6)).y * 1.6;
		float at = rag * 0.62 + threads * 0.26 + lerp(0.12, small * 0.24, fine);
		sum += smoothstep(1 - share, 1.16 - share * 0.9, at) * weight;
	}
	return sum;
}
void Surface(inout AraSurface s)
{
	float speed = Or(Param(0).x, 1.2), width = Or(Param(0).y, 10), clear = Or(Param(0).z, 0.6), waves = Or(Param(0).w, 0.5), steep = s.color.r;
	float3 body = any(Param(1).rgb) ? Param(1).rgb : float3(0.02, 0.05, 0.045);
	float2 m = s.uv; float t = Time(), rush = speed * (1 + steep * 3);
	float3 along = normalize(cross(float3(1, 0, 0), s.up)); // replaced below when the strip bends
	float2 du = ddx_coarse(m), dv = ddy_coarse(m); float3 px = ddx_coarse(s.position), py = ddy_coarse(s.position);
	float det = du.x * dv.y - du.y * dv.x;
	float3 across = abs(det) > 1e-12 ? normalize((px * dv.y - py * du.y) / det) : float3(1, 0, 0);
	along = abs(det) > 1e-12 ? normalize((py * du.x - px * dv.x) / det) : float3(0, 0, 1);
	float2 slope = Ripples(m, float2(0.9, 0.45), rush, t) * 0.55 * Detail(1) + Ripples(m + 40, float2(3.1, 1.7), rush * 1.15, t) * 0.4 * Detail(0.3);
	slope *= (0.18 + 0.7 * waves) * (0.6 + 1.6 * steep);
	s.normal = normalize(s.up - across * slope.x - along * slope.y);
	s.roughness = 0.05 + steep * 0.1; s.metalness = 0; s.reflectance = 0.02; s.porous = 0; s.puddle = -1; s.alpha = 1;

	float edge = width * 0.5 - abs(m.x - width * 0.5);
	float deep = 1.2;
	float3 behind = 0;
	if (!s.secondary)
	{
		float2 uv = ScreenAt(s.position); float mine = AheadOf(s.position), there = SceneAhead(uv);
		deep = max(0, there - mine) * s.distance / max(0.01, mine);
		float2 bent = uv + float2(dot(s.normal - s.up, normalize(cross(s.up, s.view))), dot(s.normal - s.up, along)) * 0.06 * saturate(deep) / max(1, s.distance * 0.15);
		float further = SceneAhead(bent);
		if (further > mine) { uv = bent; deep = max(0, further - mine) * s.distance / max(0.01, mine); }
		behind = SceneColor(uv);
	}
	float3 through = exp(-deep * lerp(float3(2.4, 1.6, 2.2), float3(0.55, 0.24, 0.34), clear));
	float fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(s.normal, s.view)), 5);
	s.color = body * (1 - through.g);
	s.emissive = behind * through * (1 - fresnel);
	if (!s.secondary)
	{
		// What stands on the banks. The sky comes from the renderer's own reflection, which this replaces where something was found.
		float3 way = reflect(-s.view, normalize(lerp(s.up, s.normal, 0.45))); way.y = max(way.y, 0.02);
		float4 seen = SceneAlong(s.position + s.up * 0.05, way);
		s.emissive += seen.rgb * seen.a * fresnel;
		s.occlusion *= 1 - seen.a;
	}
	// Foam where it falls, rubs along the banks and breaks on stones.
	float shore = saturate(1 - deep * 2.6) * step(0.001, deep) * (s.secondary ? 0 : 1);
	float foam = Froth(m, saturate(0.1 + waves * 0.1 + steep * 0.5 + shore * 0.22), min(rush, 3), t, Detail(0.12)) * saturate(0.2 + steep * 2 + shore);
	s.color = lerp(s.color, 0.72, foam); s.emissive *= 1 - foam; s.roughness = lerp(s.roughness, 0.7, foam); s.occlusion = lerp(s.occlusion, 1, foam);
	s.alpha = saturate(max(deep * 6, s.secondary ? 1 : 0)) ;
}
