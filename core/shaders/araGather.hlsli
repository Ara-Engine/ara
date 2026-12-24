// Bounced light for each pixel. The probes lie more than a metre apart, so they know a room but not the floor right behind an open door, nor the shade under a chair.
// Few rays leave from what the picture shows (rtdiffuseCS, see gather_rays in stage.py) and meet the same light as those of the probes do. Three steps make a picture of them:
// ARA_MIX adds the new rays to those of the pictures before, ARA_BLUR takes in the neighbours as long as there are few, and ARA_WIDEN brings it to the size of the picture.
// Light is only ever averaged here, never cut off: what is left out of a mean is missing from the room.
// Beside the light a second texture keeps the way most of it comes from: the mean of the rays' ways, each as long as its light is bright. With it the last step can
// tell what the bumps of a surface get, and what a rough one mirrors.
#include "globals.hlsli"
#include "ShaderInterop_Postprocess.h"
#include "araGatherWay.hlsli"
PUSHCONSTANT(postprocess, PostProcess);

struct Spot { float3 P, N; float far; bool any; };
// The place that a pixel of the full picture shows
inline Spot Look(int2 pixel)
{
	Spot s; const float depth = texture_depth[pixel];
	s.any = depth > 0; s.P = AraPlace(pixel, depth); s.N = AraFace(pixel); s.far = length(s.P - GetCamera().position);
	return s;
}
// Whether two places lie on the same face, 0..1
inline float Same(Spot a, Spot b)
{
	const float off = max(abs(dot(a.N, b.P - a.P)), abs(dot(b.N, b.P - a.P))) / (0.002 * a.far + 0.003);
	return b.any ? exp(-off * off) * pow(saturate(dot(a.N, b.N)), 40) : 0;
}
// The light at a neighbour that faces another way, as if it faced ours: more if we turn towards the side it comes from. Without it a cloth of marble loses its folds. The mean of the
// ways counts slanting light less than turning towards it brings, by a half where it comes from everywhere
inline float Turned(float3 light, float3 way, float3 theirs, float3 ours) { return clamp(1 + 1.5 * dot(way, ours - theirs) / max(0.000001, dot(light, ara_bright)), 0.2, 2.5); }
#define ara_every int(postprocess.params0.x)
#define ara_hurry postprocess.params0.y
#define ara_most postprocess.params0.z
#define ara_number uint(postprocess.params0.w)

#if defined(ARA_MIX)
#include "ShaderInterop_DDGI.h"
Texture2D<float4> rays : register(t0);
Texture2D<float4> before : register(t1);
Texture2D<float4> before_way : register(t2);
RWTexture2D<float4> output : register(u0);
RWTexture2D<float4> output_way : register(u1); // in the last number how close things are: the mean of 1 / distance, in which the nearest count most

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 at = DTid.xy, pixel = at * 2;
	Spot s = (Spot)0; if (all(uint2(pixel) < GetCamera().internal_resolution)) s = Look(pixel);
	if (!s.any) { output[at] = 0; output_way[at] = 0; return; }

	int2 rays_size; rays.GetDimensions(rays_size.x, rays_size.y);
	const int2 turn = AraTurn(ara_number, ara_every);
	float4 now = 0, way = 0;
	for (int y = -1; y <= 1; ++y)
		for (int x = -1; x <= 1; ++x)
		{
			const int2 cell = at / ara_every + int2(x, y);
			if (any(cell < 0) || any(cell >= rays_size)) continue;
			float4 ray = rays[cell];
			const float2 apart = (cell * ara_every + turn - at) / float(ara_every);
			const Spot o = Look((cell * ara_every + turn) * 2);
			const float w = Same(s, o) * exp(-dot(apart, apart) * 0.7) + (all(int2(x, y) == 0) ? 0.0001 : 0);
			const int2 there = cell * ara_every + turn; float counts = 0;
			const float3 from = o.any ? AraWay(cell, o.N, ara_number > 0 ? float4(before[there].rgb, AraMany(before[there].a)) : 0, before_way[there].xyz, counts) : 0;
			ray.rgb *= counts * min(3, saturate(dot(from, s.N)) / max(0.05, dot(from, o.N))); // it was sent with the chances of its own face
			now += float4(ray.rgb, 1) * w; way += float4(from * dot(ray.rgb, ara_bright), ray.a < 0 ? 0 : counts * rcp(max(ray.a, 0.02))) * w;
		}
	now.rgb /= now.a; way /= now.a;

	// What was here in the last picture. A pixel of this size stands for the first of its four in the full one
	const float2 size = GetCamera().internal_resolution, velocity = texture_velocity[pixel];
	const float2 from = (((pixel + 0.5) / size + velocity) * size - 0.5) * 0.5; const int2 corner = floor(from); const float2 part = from - corner;
	const float ahead = dot(s.P - GetCamera().position, GetCamera().forward);
	float4 old = 0, old_way = 0; float sum = 0, own = 0;
	const float4 stood = mul(GetCamera().previous_view_projection, float4(s.P, 1)); // where it would have been if only the camera moved
	const bool alone = any(abs(clipspace_to_uv(stood.xy / stood.w) * size - pixel - 0.5 - velocity * size) > 1);
	// The first four are those around the place. Next to an edge they may all belong to another face, and behind a thing that moved on they lie on that thing:
	// then the nearest ones around that lie in the plane of this face know its light
	static const int2 ring[] = { int2(0, 0), int2(1, 0), int2(0, 1), int2(1, 1), int2(-1, 0), int2(2, 1), int2(0, 2), int2(1, -1), int2(-1, 1), int2(2, 0), int2(1, 2), int2(0, -1), int2(-3, 0), int2(4, 1), int2(0, 4), int2(1, -3), int2(-6, 1), int2(7, 0), int2(1, 7), int2(0, -6) };
	[branch] if (ara_number > 0)
		for (int i = 0; i < (own > 0.05 ? 4 : 20); ++i)
		{
			const int2 there = corner + ring[i];
			if (any(there < 0) || any(there * 2 >= int2(size))) continue;
			const float depth = texture_depth_history[there * 2];
			if (depth <= 0) continue;
			const float2 clip = uv_to_clipspace((there * 2 + 0.5) / size);
			const float4 place = mul(GetCamera().previous_inverse_view_projection, float4(clip, depth, 1));
			const float3 gap = place.xyz / place.w - s.P; const float off = abs(dot(gap, s.N));
			float4 was = before[there]; if (was.a <= 0) continue;
			const bool facing = AraFacing(was.a, s.N); was.a = AraMany(was.a);
			// Things that move carry their light along, as long as they were about as far away
			const bool moves = alone && abs(1 / place.w - ahead) < 0.02 * ahead;
			const bool near = off < 0.01 * s.far + 0.02 && dot(gap, gap) < sqr(0.05 * s.far + 0.1);
			const float plane = moves ? 1 : facing * exp(-sqr(off / (0.0006 * s.far + 0.001)));
			float w;
			if (i < 4) w = (abs(there.x - from.x) < 1 ? 1 - abs(there.x - from.x) : 0) * (abs(there.y - from.y) < 1 ? 1 - abs(there.y - from.y) : 0) * (moves || near) * (0.01 + plane);
			else w = 0.2 * plane * near / (1 + dot(there - from, there - from));
			old += was * w; old_way += before_way[there] * w; sum += w; own += w > 0 ? plane * w : 0;
		}
	float many = 0;
	if (sum > 0.005) { old /= sum; old_way /= sum; many = min(old.a, lerp(ara_most, 6, ara_hurry)); }
	else if (GetScene().ddgi.probe_buffer >= 0)
	{
		// What was hidden until now has no light of its own yet, and its first rays are a handful. The probes know about how bright it is there: that counts like some pictures
		half3 way_there, light_there;
		ara_seen = GetCamera().position - s.P;
		old = float4(ddgi_sample_irradiance(s.P, s.N, way_there, light_there) * 0.85, 1);
		old_way = float4(s.N * (2.0 / 3 * dot(old.rgb, ara_bright)), way.a);
		many = 10;
	}
	++many;
	const bool bad = any(isnan(now.rgb));
	output[at] = float4(bad ? old.rgb : lerp(old.rgb, now.rgb, 1 / many), AraKeep(many, s.N));
	output_way[at] = bad ? old_way : lerp(old_way, way, 1 / many);
}

#elif defined(ARA_BLUR)
Texture2D<float4> light : register(t0);
Texture2D<float4> ways : register(t1);
RWTexture2D<float4> output : register(u0);
RWTexture2D<float4> output_way : register(u1);

static const float2 disc[] = { float2(-0.47, -0.31), float2(-0.09, 0.42), float2(0.55, 0.13), float2(0.23, -0.55), float2(-0.86, 0.27), float2(-0.38, 0.88), float2(0.72, 0.66), float2(0.86, -0.46), float2(-0.37, -0.89) };

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 at = DTid.xy;
	const float4 own = light[at];
	if (own.a <= 0) { output[at] = 0; output_way[at] = 0; return; }
	const float many = AraMany(own.a);
	const Spot s = Look(at * 2);
	// Near a corner light changes from one hand's breadth to the next, in the middle of a wall a wide mean is as true as a narrow one. What is blurred here is mixed with the
	// next picture and blurred again, so the widths add up like the steps of a drunkard: with the root of their number.
	const float metre = GetCamera().internal_resolution.y * 0.25 * GetCamera().projection[1][1] / max(0.01, s.far); // in pixels of this size
	int2 size; light.GetDimensions(size.x, size.y);
	float near = 0;
	for (uint k = 0; k < 4; ++k) near += ways[clamp(at + int2(k & 1 ? 2 : -2, k & 2 ? 1 : -1), 0, size - 1)].a * 0.25;
	const float wide = clamp(0.35 * metre / max(0.1, near), 2 * ara_every, 80) / sqrt(many);
	// Along the edge between two walls light changes slowly, and only across it fast. How close things are tells which way the edge runs: there the blur reaches farther
	const float4 mine = ways[at]; float2 slope = 0;
	for (uint j = 0; j < 2; ++j)
	{
		const int2 side = j ? int2(0, 3) : int2(3, 0), a = clamp(at - side, 0, size - 1), b = clamp(at + side, 0, size - 1);
		const float2 same = float2(Same(s, Look(a * 2)), Same(s, Look(b * 2)));
		slope[j] = (same.x * (mine.a - ways[a].a) + same.y * (ways[b].a - mine.a)) / max(1, same.x + same.y);
	}
	const float steep = length(slope); const float2 across = steep > 0.0001 ? slope / steep : float2(1, 0);
	const float edge = saturate(steep / max(0.1, mine.a) * 3 - 0.1), along = min(wide * lerp(1, 6, edge), max(wide, 12));
	const float4 chance = blue_noise(at);
	float s1, c1; sincos(chance.z * 2 * PI, s1, c1);
	float3 sum = own.rgb; float4 way = mine; float total = 1;
	const float2 run = float2(-across.y, across.x); const bool level = abs(run.x) >= abs(run.y); const float lean = level ? run.y / run.x : run.x / run.y;
	const uint on_run = uint(edge * 9 + 0.5);
	for (uint i = 0; i < 9; ++i)
	{
		// A step of a third of a pixel is a whole one every third time
		int2 there = at + int2(floor(float2(disc[i].x * c1 - disc[i].y * s1, disc[i].x * s1 + disc[i].y * c1) * wide + frac(chance.yw + i * float2(0.7549, 0.5698)))); float reach = dot(disc[i], disc[i]);
		const bool on_line = i < on_run;
		if (on_line)
		{
			// Of three whole pixels in a row the one that lies closest to the line. Half a pixel off is a step towards the light, and after many pictures no shade would be left in the corner
			const float t = (i + chance.x) / on_run * 2 - 1; const int middle = int(round(t * along)), side = chance.y > 0.5 ? 1 : -1; float least = 1; reach = t * t;
			for (int k = 0; k < 3; ++k)
			{
				const int far = middle + (k == 0 ? 0 : k == 1 ? side : -side); const float beside = far * lean, off = abs(beside - round(beside));
				if (off < least - 0.02 && far != 0) { least = off; there = at + (level ? int2(far, round(beside)) : int2(round(beside), far)); }
			}
		}
		if (any(there < 0) || any(there >= size) || all(there == at)) continue;
		const float4 other = light[there];
		if (other.a <= 0) continue;
		const Spot o = Look(there * 2);
		const float off_line = on_line ? dot(there - at, across) : 0;
		const float w = Same(s, o) * exp(-reach * 1.2 - sqr(off_line / 0.15)) * min(1, (AraMany(other.a) + 1) / (many + 1));
		const float4 from = ways[there];
		const float turned = Turned(other.rgb, from.xyz, o.N, s.N);
		sum += other.rgb * turned * w; way += from * float4(turned.xxx, 1) * w; total += w;
	}
	output[at] = float4(sum / total, own.a); output_way[at] = way / total;
}

#elif defined(ARA_WIDEN)
Texture2D<float4> light : register(t0);
Texture2D<float4> ways : register(t1);
RWTexture2D<float4> output : register(u0); // on the left what the surface gets, on the right what comes from where it mirrors, as blurred as it is rough

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 pixel = DTid.xy, right = pixel + int2(GetCamera().internal_resolution.x, 0);
	if (any(uint2(pixel) >= GetCamera().internal_resolution)) return;
	const Spot s = Look(pixel);
	if (!s.any) { output[pixel] = 0; output[right] = 0; return; }
	int2 size; light.GetDimensions(size.x, size.y);
	const int2 corner = pixel / 2; const float2 part = frac(pixel * 0.5);
	float4 sum = 0, best = 0; float3 way = 0, best_way = 0; float least = 1e9;
	for (int i = 0; i < 4; ++i)
	{
		const int2 there = min(corner + int2(i & 1, i >> 1), size - 1);
		const float4 l = light[there];
		if (l.a <= 0) continue;
		const Spot o = Look(there * 2);
		const float turned = Turned(l.rgb, ways[there].xyz, o.N, s.N);
		const float3 from = ways[there].xyz * turned;
		const float off = abs(dot(o.P - s.P, s.N)) + 0.1 * length(o.P - s.P) + 0.1 * (1 - dot(o.N, s.N));
		if (off < least) { least = off; best = float4(l.rgb * turned, 1); best_way = from; }
		const float w = Same(s, o) * ((i & 1) ? part.x : 1 - part.x) * ((i >> 1) ? part.y : 1 - part.y);
		sum += float4(l.rgb * turned, 1) * w; way += from * w;
	}
	if (sum.a <= 0.02) { sum = best; way = best_way; }
	if (sum.a <= 0) { output[pixel] = 0; output[right] = 0; return; }
	sum.rgb /= sum.a; way /= sum.a;

	// As if one part of the light came evenly from everywhere and the rest from one way: the only split that gives this mean, as 2 / 3 of the first go along the normal
	const float bright = max(0.000001, dot(sum.rgb, ara_bright)), up = dot(way, s.N), half_b = bright - 2.0 / 3 * up;
	float even = (half_b - sqrt(max(0, half_b * half_b - 5.0 / 9 * max(0, bright * bright - dot(way, way))))) * 1.8;
	const float3 rest = way - s.N * (2.0 / 3 * even);
	float3 main = rest / max(0.000001, length(rest));
	const float share = (1 - saturate(even / bright)) * saturate(dot(main, s.N) * 4);
	even = 1 - share;

	const float4 fine = bindless_textures[descriptor_index(GetCamera().texture_normal_roughness_index)][pixel];
	const float3 N = decode_normal((half2)fine.rg), V = normalize(GetCamera().position - s.P);
	const float a = max(0.02, fine.b * fine.b), slope = max(0.15, dot(main, s.N));
	output[pixel] = float4(sum.rgb * clamp(even * (0.5 + 0.5 * dot(N, s.N)) + share * max(0, dot(main, N)) / slope, 0.1, 3), 1);
	// Rough surfaces mirror more of what is above them. The even part looks the same everywhere, the other is a spot as wide as the surface is rough, and never a point:
	// the window it stands for has a size too
	const float3 R = normalize(lerp(N, reflect(-V, N), (1 - a) * (sqrt(1 - a) + a)));
	const float narrow = 1 / (a * a * 2 + 0.125);
	output[right] = float4(sum.rgb * (even + share / slope * narrow / (2 * (1 - exp(-2 * narrow))) * exp(narrow * (dot(main, R) - 1))), 1);
}
#endif
