// Bounced light for each pixel. The probes lie more than a metre apart, so they know a room but not the floor right behind an open door, nor the shade under a chair.
// Few rays leave from what the picture shows (rtdiffuseCS, see gather_rays in stage.py) and meet the same light as those of the probes do. Three steps make a picture of them:
// ARA_MIX adds the new rays to those of the pictures before, ARA_BLUR takes in the neighbours as long as there are few, and ARA_WIDEN brings it to the size of the picture.
// A mean of a second lags behind what moves: ARA_NOTICE keeps a quick one beside it, and where ARA_SHIFT finds that the two disagree by more than chance, ARA_MIX takes fewer pictures.
// Light is only ever averaged here, never cut off: what is left out of a mean is missing from the room.
// Beside the light a second texture keeps the way most of it comes from: the mean of the rays' ways, each as long as its light is bright. With it the last step can
// tell what the bumps of a surface get, and what a rough one mirrors.
#include "globals.hlsli"
#include "araGatherWay.hlsli"
#include "araLens.hlsli"

#include "araWiden.hlsli"
#define ara_every int(postprocess.params0.x)
#define ara_hurry postprocess.params0.y
#define ara_most postprocess.params0.z
#define ara_number uint(postprocess.params0.w)

#ifdef ARA_FACES
// First of all how far things are and which way their faces look, for the first of every four pixels: the steps below ask for a hundred of these per pixel, and side by side in one
// small texture they lie close together
RWTexture2D<uint2> output : register(u0);

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const uint2 pixel = DTid.xy * 2; const float depth = all(pixel < GetCamera().internal_resolution) ? texture_depth[pixel] : 0;
	output[DTid.xy] = depth > 0 ? uint2(asuint(AraAhead(depth)), uint(round(bindless_textures[descriptor_index(GetCamera().texture_normal_roughness_index)][pixel].a * 65535))) : 0;
}
#else
#if defined(ARA_MIX) || defined(ARA_NOTICE)
Texture2D<uint2> faces : register(t3);
#elif defined(ARA_SHIFT)
Texture2D<uint2> faces : register(t1);
#else
Texture2D<uint2> faces : register(t2);
#endif
// The place that a pixel of half the size shows
inline Spot Look(int2 at) { return Made(at, faces[at]); }
#endif

#if defined(ARA_NOTICE)
Texture2D<float4> rays : register(t0);
Texture2D<float4> quick_before : register(t1);
Texture2D<float4> slow_before : register(t2);
Texture2D<float4> sent : register(t4);
Texture2D<uint2> before_faces : register(t5);
// Two means of the rays that left from this cell. No neighbours in them: a blurred mean differs from the rays wherever light changes along a wall, and that would look like news
RWTexture2D<float4> quick : register(u0); // of the last fifth of a second, and how many pictures are in it
RWTexture2D<float4> slow : register(u1); // of the last second, and the mean square of how bright they were
RWTexture2D<float4> off : register(u2); // how far apart the two are, and at the end how much of that chance could do: a variance, or less than 0 where nothing is known. As parts of the light there

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 cell = DTid.xy, at = cell * ara_every + AraTurn(ara_number, ara_every);
	const Spot s = Look(at); const float2 size = GetCamera().internal_resolution;
	// What the cell knew in the last picture. Its ray may have left from another thing then
	const int2 there = floor((((at * 2 + 0.5) / size + texture_velocity[min(at * 2, int2(size) - 1)]) * size) * 0.5) / ara_every, at_there = there * ara_every + AraTurn(ara_number - 1, ara_every);
	const uint2 face_there = before_faces[at_there]; float4 q = quick_before[there], l = slow_before[there];
	const float3 gap = AraSpotBefore(at_there * 2, asfloat(face_there.x)) - s.P;
	if (!s.any || ara_number < 2 || face_there.x == 0 || dot(AraUnpackFace(face_there.y), s.N) < 0.9 || abs(dot(gap, s.N)) > 0.01 * s.far + 0.02) q = l = 0;

	const float4 way = sent[cell]; const float3 now = rays[cell].rgb * way.w * saturate(dot(way.xyz, s.N)) / max(0.05, dot(way.xyz, s.N)); const float bright = dot(now, ara_bright);
	if (s.any && !any(isnan(now)))
	{
		q = float4(lerp(q.rgb, now, max(5 / ara_most, 1 / (q.a + 1))), min(q.a + 1, 1000));
		l = lerp(l, float4(now, bright * bright), max(1 / ara_most, 1 / q.a));
	}
	const float most = max(0.00001, max3(l.rgb));
	quick[cell] = q; slow[cell] = l; off[cell] = q.a < 8 ? float4(0, 0, 0, -1) : clamp(float4((q.rgb - l.rgb) / most, 1.4 / ara_most * (l.a - sqr(dot(l.rgb, ara_bright))) / sqr(most)), float4(-1, -1, -1, 0), 1000);
}

#elif defined(ARA_SHIFT)
// Twice: first among the cells close by, and then (ARA_FAR) among what those found, four times as far apart. A few thousand rays tell a wall that turns red from chance.
// Every second cell of every second row is enough
#ifdef ARA_FAR
#define ARA_APART 2
#define ARA_CELL (ara_every * 2)
RWTexture2D<unorm float> output : register(u0); // how sure it is that the light has changed
#else
#define ARA_APART 1
#define ARA_CELL ara_every
RWTexture2D<float4> output : register(u0); // the mean of what came in
#endif
Texture2D<float4> input : register(t0); // see off

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	int2 size; input.GetDimensions(size.x, size.y);
#ifdef ARA_FAR
	const int2 cell = DTid.xy, turn = AraTurn(ara_number - 1, ara_every); // it runs first in the next picture
	if (ara_number == 0) { output[cell] = 0; return; }
#else
	const int2 cell = min(int2(DTid.xy) * 2, size - 1), turn = AraTurn(ara_number, ara_every);
#endif
	const Spot s = Look(cell * ARA_CELL + turn);
	float3 off = 0; float vary = 0, sum = 0;
	[branch] if (s.any)
		for (int y = -2; y <= 2; ++y)
			for (int x = -2; x <= 2; ++x)
			{
				const int2 there = cell + int2(x, y) * ARA_APART;
				if (any(there < 0) || any(there >= size)) continue;
				const float4 one = input[there]; if (one.a < 0) continue;
				const float w = Same(s, Look(there * ARA_CELL + turn)) * exp(-0.15 * (x * x + y * y));
				off += one.rgb * w; vary += one.a * w * w; sum += w;
			}
	off /= max(0.0001, sum); vary /= max(0.0001, sum * sum);
#ifdef ARA_FAR
	const float most = max3(abs(off));
	output[cell] = sum <= 0.01 ? 0 : smoothstep(1.5, 3.5, most / max(0.0001, sqrt(vary))) * smoothstep(0.01, 0.05, most);
#else
	output[DTid.xy] = sum <= 0.01 ? float4(0, 0, 0, -1) : float4(off, vary);
#endif
}

#elif defined(ARA_MIX)
#include "ShaderInterop_DDGI.h"
Texture2D<float4> rays : register(t0);
Texture2D<float4> before : register(t1);
Texture2D<float4> before_way : register(t2);
Texture2D<float4> sent : register(t4); // the way of each ray, and what it counts
Texture2D<uint2> before_faces : register(t5);
Texture2D<float> changed : register(t6); // see ARA_SHIFT
Texture2D<float4> quick : register(t7);
RWTexture2D<float4> output : register(u0);
RWTexture2D<float4> output_way : register(u1); // in the last number how close things are: the mean of 1 / distance, in which the nearest count most

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 at = DTid.xy, pixel = at * 2;
	const Spot s = Look(at);
	if (!s.any) { output[at] = 0; output_way[at] = 0; return; }

	int2 rays_size; rays.GetDimensions(rays_size.x, rays_size.y);
	const int2 turn = AraTurn(ara_number, ara_every);
	float4 now = 0, way = 0;
	const float fresh = changed.SampleLevel(sampler_linear_clamp, (at + 0.5) / (rays_size * ara_every), 0);
	for (int y = -1; y <= 1; ++y)
		for (int x = -1; x <= 1; ++x)
		{
			const int2 cell = at / ara_every + int2(x, y);
			if (any(cell < 0) || any(cell >= rays_size)) continue;
			float4 ray = rays[cell];
			const float2 apart = (cell * ara_every + turn - at) / float(ara_every);
			const Spot o = Look(cell * ara_every + turn);
			const float w = Same(s, o) * exp(-dot(apart, apart) * 0.7) + (all(int2(x, y) == 0) ? 0.0001 : 0);
			const float4 way_sent = sent[cell]; const float3 from = way_sent.xyz; const float counts = way_sent.w;
			ray.rgb *= counts * min(3, saturate(dot(from, s.N)) / max(0.05, dot(from, o.N))); // it was sent with the chances of its own face
			now += float4(lerp(ray.rgb, quick[cell].rgb, fresh * 0.5), 1) * w; way += float4(from * dot(ray.rgb, ara_bright), ray.a < 0 ? 0 : counts * rcp(max(ray.a, 0.02))) * w;
		}
	now.rgb /= now.a; way /= now.a;

	// What was here in the last picture. A pixel of this size stands for the first of its four in the full one
	const float2 size = GetCamera().internal_resolution, velocity = texture_velocity[pixel];
	const float2 from = (((pixel + 0.5) / size + velocity) * size - 0.5) * 0.5; const int2 corner = floor(from); const float2 part = from - corner;
	const float ahead = asfloat(faces[at].x);
	float4 old = 0, old_way = 0; float sum = 0, own = 0;
	const float4 stood = mul(GetCamera().previous_view_projection, float4(s.P + GetCamera().position, 1)); // where it would have been if only the camera moved
	const bool alone = any(abs(clipspace_to_uv(stood.xy / stood.w) * size - pixel - 0.5 - velocity * size) > 1);
	// The first four are those around the place. Next to an edge they may all belong to another face, and behind a thing that moved on they lie on that thing:
	// then the nearest ones around that lie in the plane of this face know its light
	static const int2 ring[] = { int2(0, 0), int2(1, 0), int2(0, 1), int2(1, 1), int2(-1, 0), int2(2, 1), int2(0, 2), int2(1, -1), int2(-1, 1), int2(2, 0), int2(1, 2), int2(0, -1), int2(-3, 0), int2(4, 1), int2(0, 4), int2(1, -3), int2(-6, 1), int2(7, 0), int2(1, 7), int2(0, -6) };
	[branch] if (ara_number > 0)
		for (int i = 0; i < (own > 0.05 ? 4 : 20); ++i)
		{
			const int2 there = corner + ring[i];
			if (any(there < 0) || any(there * 2 >= int2(size))) continue;
			const uint2 face_there = before_faces[there];
			if (face_there.x == 0) continue;
			const float ahead_there = asfloat(face_there.x); const float3 gap = AraSpotBefore(there * 2, ahead_there) - s.P; const float off = abs(dot(gap, s.N));
			float4 was = before[there]; if (was.a <= 0) continue;
			const bool facing = AraFacing(was.a, s.N); was.a = AraMany(was.a);
			// Things that move carry their light along, as long as they were about as far away
			const bool moves = alone && abs(ahead_there - ahead) < 0.02 * ahead;
			const bool near = off < 0.01 * s.far + 0.02 && dot(gap, gap) < sqr(0.05 * s.far + 0.1);
			const float plane = moves ? 1 : facing * exp(-sqr(off / (0.0006 * s.far + 0.001)));
			float w;
			if (i < 4) w = (abs(there.x - from.x) < 1 ? 1 - abs(there.x - from.x) : 0) * (abs(there.y - from.y) < 1 ? 1 - abs(there.y - from.y) : 0) * (moves || near) * (0.01 + plane);
			else w = 0.2 * plane * near / (1 + dot(there - from, there - from));
			old += was * w; old_way += before_way[there] * w; sum += w; own += w > 0 ? plane * w : 0;
		}
	float many = 0;
	if (sum > 0.005) { old /= sum; old_way /= sum; many = min(old.a, lerp(lerp(ara_most, 9, fresh), 6, ara_hurry)); }
	else if (GetScene().ddgi.probe_buffer >= 0)
	{
		// What was hidden until now has no light of its own yet, and its first rays are a handful. The probes know about how bright it is there: that counts like some pictures
		half3 way_there, light_there;
		ara_seen = -s.P;
		old = float4(ddgi_sample_irradiance(s.P + GetCamera().position, s.N, way_there, light_there) * 0.85, 1);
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
	const Spot s = Look(at);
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
		const float2 same = float2(Same(s, Look(a)), Same(s, Look(b)));
		slope[j] = (same.x * (mine.a - ways[a].a) + same.y * (ways[b].a - mine.a)) / max(1, same.x + same.y);
	}
	const float steep = length(slope); const float2 across = steep > 0.0001 ? slope / steep : float2(1, 0);
	const float edge = saturate(steep / max(0.1, mine.a) * 3 - 0.1), along = min(wide * lerp(1, 6, edge), max(wide, 12));
	const float4 chance = blue_noise(at);
	float s1, c1; sincos(chance.z * 2 * PI, s1, c1);
	float3 sum = own.rgb; float4 way = mine; float total = 1;
	const float2 run = float2(-across.y, across.x); const bool level = abs(run.x) >= abs(run.y); const float lean = level ? run.y / run.x : run.x / run.y;
	const uint on_run = uint(edge * 9 + 0.5);
	// Where many pictures are in, those have blurred each other already, and a few neighbours for each are as good, others every time
	const uint taps = many > 16 ? 5 : 9; const float each = 9.0 / taps;
	for (uint n = 0; n < taps; ++n)
	{
		const uint i = (n * 2 + ara_number) % 9;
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
		const Spot o = Look(there);
		const float off_line = on_line ? dot(there - at, across) : 0;
		const float w = Same(s, o) * exp(-reach * 1.2 - sqr(off_line / 0.15)) * min(1, (AraMany(other.a) + 1) / (many + 1)) * each;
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
	const float depth = texture_depth[pixel]; const float4 fine = bindless_textures[descriptor_index(GetCamera().texture_normal_roughness_index)][pixel];
	Spot s; s.any = depth > 0; s.P = AraSpot(pixel, AraAhead(depth)); s.N = AraUnpackFace(uint(round(fine.a * 65535))); s.far = length(s.P);
	if (!s.any) { output[pixel] = 0; output[right] = 0; return; }
	const float3 V = -s.P / max(0.0001, s.far); float3 onto, back;
	const uint lane = (pixel.x & 1) | (pixel.y & 1) << 1; AraCorner corners[4];
	for (uint i = 0; i < 4; ++i) { corners[i] = AraCornerAt(light, ways, faces, pixel / 2 + int2(i & 1, i >> 1)); corners[i].share = AraCornerShare(i, lane); }
	const bool some = AraWiden(corners, s, decode_normal((half2)fine.rg), V, fine.b, onto, back);
	output[pixel] = float4(onto, some); output[right] = float4(back, some);
}
#endif
