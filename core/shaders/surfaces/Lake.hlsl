// Still water: ripples that the wind drives, calm patches between them, the bed seen through it with sunlight dancing on it.
// Param 0: x clarity 0..1, y waves 0..1. Param 1: rgb colour of the water itself. Coordinates are metres.
float2 Ripples(float2 p, float2 wind, float t, out float lost)
{
	// Each layer runs at the speed that waves of its length have in deep water, spread a little to both sides of the wind.
	static const float4 layer[5] = { float4(4.7, 0.35, 0.030, 0), float4(2.3, -0.5, 0.036, 3.1), float4(1.05, 0.7, 0.042, 7.7), float4(0.46, -0.25, 0.045, 1.9), float4(0.2, 0.15, 0.04, 5.3) };
	float2 slope = 0; lost = 0;
	for (int i = 0; i < 5; ++i)
	{
		float s, c; sincos(layer[i].y, s, c); float2 way = float2(wind.x * c - wind.y * s, wind.x * s + wind.y * c), side = float2(-way.y, way.x);
		float length = layer[i].x, seen = Detail(length * 0.6);
		lost += layer[i].z * layer[i].z * (1 - seen * seen);
		[branch] if (seen > 0)
		{
			float2 q = float2(dot(p, way) - sqrt(1.56 * length) * t, dot(p, side) * 0.42) / length * 2;
			float2 d = NoiseD(float3(q + layer[i].w * 13.7, t * 0.35 + i * 5.3)).xy;
			slope += (way * d.x + side * d.y * 0.42) * layer[i].z * seen * 1.9;
		}
	}
	return slope;
}
void Surface(inout AraSurface s)
{
	float clear = Param(0).x, waves = Param(0).y, t = Time(); float2 p = s.position.xz; bool below = s.view.y < 0;
	float3 body = any(Param(1).rgb) ? Param(1).rgb : float3(0.02, 0.05, 0.045);
	float2 wind = Wind().xz; float blow = length(wind); wind = blow > 0.05 ? wind / blow : float2(0.8, 0.6);
	// The wind touches the water in patches that wander with it.
	float patch = smoothstep(0.32, 0.68, Fbm(p * 0.035 - wind * t * 0.05, 3)), force = waves * lerp(0.45, 1.5, patch), lost;
	float2 slope = Ripples(p, wind, t, lost) * force; lost *= force * force;
	float3 up = float3(0, 1, 0);
	s.normal = normalize(float3(-slope.x, 1, -slope.y));
	s.roughness = pow(2 * lost + 0.0004, 0.25); s.metalness = 0; s.reflectance = 0.02; s.porous = 0; s.puddle = -1; s.alpha = 1;

	float deep = 2, facing = abs(dot(s.normal, s.view)); float3 behind = 0;
	if (!s.secondary)
	{
		float2 uv = ScreenAt(s.position); float mine = AheadOf(s.position), scale = s.distance / max(0.01, mine);
		deep = max(0, SceneAhead(uv) - mine) * scale;
		float3 right = normalize(cross(up, s.view + float3(1e-4, 0, 0))), away = normalize(cross(right, up));
		float2 bent = uv + float2(dot(float3(slope.x, 0, slope.y), right), dot(float3(slope.x, 0, slope.y), away)) * 0.22 * saturate(deep * 0.6) / max(1, s.distance * 0.2);
		float further = SceneAhead(bent);
		if (further > mine) { uv = bent; deep = max(0, further - mine) * scale; }
		behind = SceneColor(uv);
		if (!below)
		{
			float under = deep * max(0, s.view.y);
			deep += under; // the light came down through it too
		}
	}
	if (below)
	{
		// Seen from inside: the world above through a round window, and around it the water mirrors itself.
		float mirror = smoothstep(0.72, 0.6, facing); s.normal = -s.normal;
		float3 back = reflect(-s.view, s.normal); back.y = min(back.y, -0.02); float4 seen = s.secondary ? 0 : SceneAlong(s.position - up * 0.05, normalize(back), 60, 14);
		s.emissive = behind * (1 - mirror) + seen.rgb * seen.a * mirror; mirror *= 1 - seen.a;
		[branch] if (GetWeather().fog.height_end < 0) { s.emissive += GetHorizonColor() * mirror; mirror = 0; } // the eye is in it: what the screen does not hold is far water
		s.color = body * mirror; s.occlusion = mirror; s.roughness = max(s.roughness, 0.3); s.reflectance = 0;
		return;
	}
	float3 through = exp(-deep * lerp(float3(1.9, 1.3, 1.7), float3(0.33, 0.085, 0.07), clear));
	float fresnel = 0.02 + 0.98 * pow(1 - saturate(facing), 5);
	s.color = body * (1 - through.g);
	s.emissive = behind * through * (1 - fresnel);
	if (!s.secondary)
	{
		// What stands on the shore. The sky comes from the renderer's own reflection, which this replaces where something was found.
		float3 way = reflect(-s.view, normalize(lerp(up, s.normal, 0.7))); way.y = max(way.y, 0.004);
		float4 seen = SceneAlong(s.position + up * 0.05, normalize(way), 400, 20);
		s.emissive += seen.rgb * seen.a * fresnel;
		s.occlusion *= 1 - seen.a;
	}
	s.alpha = saturate(deep * 5 + (s.secondary ? 1 : 0));
}
