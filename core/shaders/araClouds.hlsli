#ifndef ARA_CLOUDS_HLSLI
#define ARA_CLOUDS_HLSLI
// One layer of heaped clouds. A cloud is described by how far a point lies inside it, in metres: first a smooth body with a flat base and a domed top from a map
// of the sky, then billows and small lobes that are cut out of it. The body is never smaller than the cloud, so a ray may jump as far as the body is away
// and spends its samples at the surface. Used by the clouds on the screen, those in reflections (volumetricCloud_renderCS) and their shadows.

struct AraLayer
{
	float2 way;       // along the wind
	float3 drift;     // how far the wind has carried them, and how high they have risen
	float far, time;  // how far along the wind in all, seconds
	float base;       // height of the flat bases
	float open;       // a point of the map is under a cloud where the map is above this
	float rise;       // height above them that a wide cloud reaches
	float steep;      // how quickly they get higher from the edge inwards
	float lump;       // depth of the folds between the billows
	float sigma;      // extinction per metre inside
	float ice;        // thin streaks high above them
	float size;       // 1, larger for larger clouds that are further apart
};

AraLayer AraSkyLayer()
{
	VolumetricCloudParameters c = GetWeather().volumetric_clouds; VolumetricCloudLayer l = c.layerFirst;
	AraLayer s;
	s.way = float2(cos(l.windAngle), sin(l.windAngle));
	s.far = l.gradientSmall.z; s.time = l.gradientSmall.w; s.drift = float3(l.gradientSmall.x, 1.5 * s.time, l.gradientSmall.y); // see carry_clouds in view.cpp
	s.base = c.cloudStartHeight;
	float cover = clamp(l.coverageAmount, 0.001, 0.985);
	s.open = 0.6 * (0.727 + 0.088 * log((1 - cover) / cover)) + 0.15; // the map is spread like that
	s.size = l.weatherScale;
	s.rise = c.cloudThickness * lerp(0.1, 1, pow(saturate(l.typeMinimum), 1.3));
	s.steep = lerp(1.6, 4.6, saturate(l.typeMinimum));
	s.lump = min(520, 0.42 * s.rise);
	s.sigma = l.extinctionCoefficient.x; s.ice = l.extinctionCoefficient.y;
	return s;
}

static const float ara_earth = 6371000; // metres

// Height above the bases of the clouds. The ground curves away.
float AraCloudHeight(AraLayer s, float3 p) { return p.y - s.base + dot(p.xz, p.xz) / (2 * ara_earth); }

float AraCloudInside(AraLayer s, float map) { return (map - s.open) * 5700 * s.size + s.lump * 0.25; }

// Metres inside the smooth body. Outside it is negative: how far a ray going that way may leap. roof is how much of the body lies between here and the open sky.
float AraCloudBody(AraLayer s, Texture2D<float4> sky, float3 p, float h, float3 way, out float roof)
{
	float2 at = p.xz - s.drift.xz - s.way * h * 0.3; // tops lean with the wind
	float3 map = sky.SampleLevel(sampler_linear_wrap, at / (48000 * s.size), 0).rgb;
	float inside = AraCloudInside(s, map.r), rise = s.rise * lerp(0.5, 1, map.g), top = rise * (1 - exp(-s.steep * max(0, inside) / rise));
	roof = max(0, min(top - h, inside * 1.5));
	if (inside > 0 && h < top) return min(min(inside, (top - h) * 1.6 / s.steep), h * 1.5 + 30);
	float all = AraCloudInside(s, map.b), highest = s.rise * (1 - exp(-s.steep * max(0, all) / s.rise)), near = max(-inside * 0.65, (h - top) / (1 + 1.4 * s.steep));
	if (all > 0 && h < highest) return -near;
	float leap = 1150 * s.size / max(0.3, length(way.xz)); // nothing around reaches this high
	if (all > 0 && way.y < 0) leap = min(leap, (h - highest) / -way.y);
	return -max(near, leap);
}

// The billows cut out of it. fine adds the small lobes; notch is how deep they are cut there.
float AraCloudShape(AraLayer s, Texture3D<float4> billows, Texture3D<float4> lobes, float3 p, float h, float body, float lod, bool fine, out float notch)
{
	float3 q = p - s.drift - float3(s.way.x, 0, s.way.y) * h * 0.3;
	float4 n = billows.SampleLevel(sampler_linear_wrap, q / 4800, lod);
	float up = saturate(h / 350), d = body - min(s.lump, 0.75 * h + 170) * (1 - n.r);
	notch = 40;
	[branch] if (fine && d > 0 && d < 260)
	{
		float4 m = lobes.SampleLevel(sampler_linear_wrap, q / 640 + float3(0, -s.time * 0.0040625, 0) + n.b * 0.15, max(0, lod - 0.5));
		notch = 100 * lerp(m.g, 1 - m.r, up); // rounded above, torn at the base
	}
	d -= notch;
	return d;
}

// Extinction per metre from the metres inside
float AraCloudThick(AraLayer s, float d, float h)
{
	return s.sigma * smoothstep(0, lerp(170, 32, saturate(h / 400)), d) * lerp(0.55, 1, saturate(d / 400));
}

// Where a ray enters and leaves the layer, in metres. Exact far away too, where the difference of two spheres is not.
bool AraCloudSpan(AraLayer s, float3 o, float3 d, out float2 span)
{
	span = 0;
	float a = max(1e-12, dot(d.xz, d.xz) / (2 * ara_earth)), b = d.y + dot(o.xz, d.xz) / ara_earth, under = AraCloudHeight(s, o), above = under - s.rise;
	float low = b * b - 4 * a * under, high = b * b - 4 * a * above;
	#define ARA_FAR(c, D) (b > 0 ? -2 * (c) / (b + sqrt(D)) : (sqrt(D) - b) / (2 * a))
	if (under < 0) { span = float2(ARA_FAR(under, low), ARA_FAR(above, high)); return true; } // from below
	bool falls = b < 0 && low > 0; // reaches the bases on its way down
	if (above > 0)
	{
		if (b >= 0 || high <= 0) return false;
		span = float2(2 * above / (sqrt(high) - b), falls ? 2 * under / (sqrt(low) - b) : ARA_FAR(above, high));
	}
	else span = float2(0, falls ? 2 * under / (sqrt(low) - b) : ARA_FAR(above, high));
	return span.y > span.x;
}
#endif
