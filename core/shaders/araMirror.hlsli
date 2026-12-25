// What smooth surfaces mirror, for each pixel, from the rays of rtreflectionCS (or those of ssr_raytraceCS within the picture), one for every four pixels, or four where mirrors move. In place of the
// renderer's own filter, which worked at half the size, squeezed bright light away and took a ball for a flat wall. Two steps:
// ARA_MIX takes the rays around a pixel for what they are worth to it: how likely its own surface would have sent light that way. Then it adds them to those of the pictures before.
// ARA_BLUR takes in the neighbours that mirror about the same way, as far as the roughness blurs anyway.
#include "globals.hlsli"
#include "araGatherWay.hlsli"
#include "araLens.hlsli"
#define ARA_ALONE 6
#define ara_every int(postprocess.params0.x)
#define ara_hurry postprocess.params0.y
#define ara_cutoff postprocess.params0.z
#define ara_number uint(postprocess.params0.w)

struct Glass { float3 P, N, V; float rough, far; bool any; }; // P is seen from the camera
inline Glass See(int2 pixel)
{
	Glass s; const float depth = texture_depth[pixel];
	const float4 way = bindless_textures[descriptor_index(GetCamera().texture_normal_roughness_index)][pixel];
	s.any = depth > 0 && way.b <= ara_cutoff; s.rough = way.b; s.N = decode_normal((half2)way.rg);
	s.P = AraSpot(pixel, AraAhead(depth)); s.far = length(s.P); s.V = -s.P / max(0.0001, s.far);
	return s;
}
inline float Flat(Glass s, float3 P) { const float off = dot(s.N, P - s.P) / (0.004 * s.far + 0.004); return exp(-off * off); }
inline float Wide(float rough) { return sqr(max(rough, 0.045)); }

#if defined(ARA_MIX)
Texture2D<float4> rays : register(t0);		// the light, and how sure it is
Texture2D<float4> ways : register(t1);		// the way of the ray, and the chance it had
Texture2D<float4> lengths : register(t2);	// how far it went, and how what it met has moved since the last picture, in metres
Texture2D<float4> before : register(t3);	// the light times how sure it is, and how many rays it comes from
Texture2D<float2> before_reach : register(t4);	// how far it came, and how sure it is
RWTexture2D<float4> output : register(u0);
RWTexture2D<float2> output_reach : register(u1);

// What a pixel has to know about a ray. Those of the cells under and around a group of 8 x 8 pixels are read once for all of them
struct Sent { float3 P, L, light, move; float sure, chance, length; };
groupshared Sent sent[100];
groupshared uint wanted;
inline Sent Read(int2 pixel, int2 cell)
{
	Sent r; const float4 ray = rays[cell], way = ways[cell], far = lengths[cell];
	r.sure = min(1, ray.a); r.light = ray.rgb * r.sure; r.L = way.xyz; r.chance = any(isnan(r.light)) ? 0 : way.a; r.length = min(far.x, 1000); r.move = far.yzw; // one that left the picture has no length
	r.P = AraSpot(pixel, AraAhead(texture_depth[pixel]));
	return r;
}

// What the last picture had at a place, 0 where it showed something else
float Was(float2 from, Glass s, bool moves, out float4 light, out float2 reach)
{
	light = 0; reach = 0;
	const float2 size = GetCamera().internal_resolution, texel = GetCamera().internal_resolution_rcp, corner = floor(from), part = from - corner;
	const float4 x = corner.x + float4(0, 1, 1, 0), y = corner.y + float4(1, 1, 0, 0), depth = texture_depth_history.GatherRed(sampler_point_clamp, (corner + 1) * texel), kept = before.GatherAlpha(sampler_point_clamp, (corner + 1) * texel);
	const float4 all_of = float4((1 - part.x) * part.y, part.x * part.y, part.x * (1 - part.y), (1 - part.x) * (1 - part.y));
	float4 w = all_of * step(0, x) * step(x, size.x - 1) * step(0, y) * step(y, size.y - 1) * (depth > 0) * (kept > 0);
	for (uint i = 0; i < 4; ++i)
	{
		const float3 gap = AraSpotBefore(int2(x[i], y[i]), AraAhead(depth[i])) - s.P;
		w[i] *= max(abs(dot(gap, s.N)) < 0.01 * s.far + 0.01, moves && length(gap) < 0.1 * s.far + 0.3);
	}
	const float sum = dot(w, 1);
	if (sum <= 0.05) return sum;
	[branch] if (all(w > all_of - 0.004))
	{
		light = before.SampleLevel(sampler_linear_clamp, (from + 0.5) * texel, 0); reach = before_reach.SampleLevel(sampler_linear_clamp, (from + 0.5) * texel, 0);
		return sum;
	}
	for (uint k = 0; k < 4; ++k)
		if (w[k] > 0) { light += before[int2(x[k], y[k])] * w[k]; reach += before_reach[int2(x[k], y[k])] * w[k]; }
	light /= sum; reach /= sum;
	return sum;
}

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID, uint3 group : SV_GroupID, uint lane : SV_GroupIndex)
{
	const int2 pixel = DTid.xy, turn = AraTurn(ara_number, ara_every), cells = int2(GetCamera().internal_resolution) / ara_every, first_cell = int2(group.xy) * 8 / ara_every - 1; const int row = 8 / ara_every + 2;
	Glass s = (Glass)0; if (all(uint2(pixel) < GetCamera().internal_resolution)) s = See(pixel);
	if (lane == 0) wanted = 0;
	GroupMemoryBarrierWithGroupSync();
	if (s.any) InterlockedOr(wanted, 1);
	GroupMemoryBarrierWithGroupSync();
	[branch] if (wanted)
		for (int n = lane; n < row * row; n += 64)
		{
			const int2 cell = first_cell + int2(n % row, n / row);
			if (all(cell >= 0) && all(cell < cells)) sent[n] = Read(cell * ara_every + turn, cell);
		}
	GroupMemoryBarrierWithGroupSync();
	if (!s.any) { output[pixel] = 0; output_reach[pixel] = 0; return; }

	const float a = Wide(s.rough), aa = a * a, NV = max(0.0001, abs(dot(s.N, s.V)));
	const float3 R = reflect(-s.V, s.N);
	const bool dense = rays[min(pixel / ara_every, cells - 1)].a > 1.5; // every pixel here has a ray, see mirror_rays in stage.py
	const float near = lerp(1.5, 0.12, saturate(s.rough * 4)); // a mirror takes hardly more than the ray of its own pixel
	float4 now = 0; float reach = 0, sum = 0; float3 least = 1e9, most = 0; float4 top = 0; float second = 0; // the two brightest rays
	float4 moved = 0; float3 spread = 0; // of how bright the rays around are: sums of it, of its square, and how many there are
	for (int y = -1; y <= 1; ++y)
		for (int x = -1; x <= 1; ++x)
		{
			Sent r; int2 there;
			[branch] if (dense)
			{
				there = clamp(pixel + int2(x, y), 0, cells * ara_every - 1);
				const int2 field = there / ara_every, apart_from = (there - field * ara_every) ^ turn;
				if (any(apart_from != 0) && rays[field].a < 1.5) continue;
				r = Read(there, field + apart_from * cells);
			}
			else
			{
				const int2 field = clamp(pixel / ara_every + int2(x, y), 0, cells - 1), at = field - first_cell;
				there = field * ara_every + turn; r = sent[at.y * row + at.x];
			}
			if (r.chance <= 0) continue; // no ray
			const float3 L = r.L, H = normalize(L + s.V);
			const float NL = saturate(dot(s.N, L)), NH = saturate(dot(s.N, H)), VH = saturate(dot(s.V, H));
			const float D = aa / (PI * sqr(NH * NH * (aa - 1) + 1)), seen = 0.5 / max(0.0001, NL * sqrt(NV * NV * (1 - aa) + aa) + NV * sqrt(NL * NL * (1 - aa) + aa));
			const float worth = s.rough <= 0.05 ? exp(-dot(L - R, L - R) * 10000) : min(2, 4 * D * seen * NL * VH / r.chance);
			const float2 apart = there - pixel;
			const float flat = Flat(s, r.P), w = (worth + 0.0001) * exp(-dot(apart, apart) * near) * flat, about = min(1, worth) * flat;
			now += float4(r.light, r.sure) * w; reach += r.length * w * (r.sure + 0.001); sum += w;
			if (w > moved.w && dot(r.move, r.move) > 1e-7) moved = float4(r.move, w);
			if (w > 0.001) { least = min(least, r.light); most = max(most, r.light); }
			const float bright = dot(r.light, ara_bright), first = dot(top.rgb, ara_bright);
			spread += float3(bright, bright * bright, 1) * about; 
			if (bright > first) { second = first; top = float4(r.light, w); } else second = max(second, bright);
		}
	if (sum > 0) { reach /= now.a + 0.001 * sum; now /= sum; }
	const float fresh = saturate(sum);

	// A reflection moves with what is seen in it, not with the mirror. Where the surface is curved or the mirrored thing moves neither is right, so the one that looks more alike counts
	const float2 size = GetCamera().internal_resolution, velocity = texture_velocity[pixel], from = pixel + velocity * size;
	float4 old; float2 old_reach; const bool moves = any(abs(velocity * size) > 0.5);
	float known = Was(from, s, moves, old, old_reach);
	// In a ball the mirrored things stand close behind its face, however far they are: the more it curves, the closer
	float bent = 0;
	[branch] if (s.rough < 0.35 || moved.w > 0)
	{
		const Glass l = See(pixel - int2(2, 0)), r = See(pixel + int2(2, 0)), u = See(pixel - int2(0, 2)), d = See(pixel + int2(0, 2));
		const float3 px = r.P - l.P, py = d.P - u.P;
		bent = max(0, 0.5 * ((l.any && r.any ? dot(r.N - l.N, px) / max(1e-8, dot(px, px)) : 0) + (u.any && d.any ? dot(d.N - u.N, py) / max(1e-8, dot(py, py)) : 0)));
	}
	const float behind = min(reach, 200) / (1 + 2 * bent * min(reach, 200) / max(0.1, NV));
	const float3 stands = s.P + GetCamera().position; const float4 c0 = mul(GetCamera().previous_view_projection, float4(stands, 1)), c1 = mul(GetCamera().previous_view_projection, float4(stands - s.V * behind, 1));
	// How many pixels the mirror itself moved, beside what the camera did. What a rolling ball shows does not roll with it, so little of what was there before counts
	const float own = saturate(distance(velocity * size, clipspace_to_uv(c0.xy / c0.w) * size - 0.5 - pixel) - 0.5) * saturate(1.5 - s.rough * 4);
	// Where the picture before had the mirrored thing if that moved: its image moves like it, but the other way round along the normal
	const float4 c2 = mul(GetCamera().previous_view_projection, float4(stands - s.V * behind - (moved.xyz - s.N * 2 * dot(moved.xyz, s.N)) * (behind / max(0.01, min(reach, 200))), 1));
	const float2 third = (clipspace_to_uv(c2.xy / c2.w) - clipspace_to_uv(c0.xy / c0.w)) * size; const float mean = spread.z > 1.5 ? spread.x / spread.z : dot(now.rgb, ara_bright);
	const float2 other = (clipspace_to_uv(c1.xy / c1.w) - clipspace_to_uv(c0.xy / c0.w)) * size;
	[branch] if (s.rough < 0.35 && c1.w > 0 && dot(other, other) > 0.1)
	{
		float4 old2; float2 old_reach2; const float known2 = Was(from + other, s, false, old2, old_reach2);
		if (known2 > 0.05 && (known <= 0.05 || abs(dot(old2.rgb, ara_bright) - mean) < abs(dot(old.rgb, ara_bright) - mean))) { old = old2; old_reach = old_reach2; known = known2; }
	}
	[branch] if (s.rough < 0.5 && moved.w > 0 && c2.w > 0)
	{
		float4 old2; float2 old_reach2; const float known2 = Was(from + third, s, false, old2, old_reach2);
		if (known2 > 0.05 && (known <= 0.05 || abs(dot(old2.rgb, ara_bright) - mean) < abs(dot(old.rgb, ara_bright) - mean))) { old = old2; old_reach = old_reach2; known = known2; }
	}
	float many = 0;
	// A lamp as small as a lens is met by one ray in hundreds, each a flash that no blur hides. One that is alone counts at most some times what those around it and those before it saw
	const float first = dot(top.rgb, ara_bright), most_alone = ARA_ALONE * max(second, known > 0.05 ? dot(old.rgb, ara_bright) : 0) + 0.001;
	if (sum > 0 && s.rough > 0.05 && first > most_alone) now.rgb -= top.rgb * (1 - most_alone / first) * top.a / sum;
	if (known > 0.05)
	{
		many = min(old.a, lerp(lerp(8, 40, saturate(s.rough * 3)), 4, ara_hurry));
		many = lerp(many, min(many, 6), own);
		// Rays that agree with each other but not with the pictures before mean that something moved in there, as somebody who walks over a polished floor
		const float count = spread.z, unsure = sqrt(max(0, spread.y / max(1e-8, count) - mean * mean) / max(1, count - 1)), was = dot(old.rgb, ara_bright);
		many = lerp(many, min(many, 3), saturate((abs(was - mean) - 2 * unsure) / (0.3 * max(mean, was) + 0.0001) - 0.1) * saturate(count - 2));
		// In a sharp mirror the rays around tell what can be there now. On a rough surface they are a few of many, and would cut the light off
		const float3 room = (most - least) * 0.25 + 0.05 * most;
		if (fresh > 0.2) old.rgb = lerp(old.rgb, clamp(old.rgb, least - room, most + room), max(own, 0.4 * saturate(1 - s.rough * 5)));
	}
	const float all = many + fresh, share = many > 0 ? fresh / max(0.0001, all) : 1;
	output[pixel] = float4(lerp(old.rgb, now.rgb, share), max(0.01, all));
	output_reach[pixel] = lerp(old_reach, float2(reach, now.a), share);
}

#elif defined(ARA_BLUR)
Texture2D<float4> light : register(t0);
Texture2D<float2> reach : register(t1);
RWTexture2D<float4> output : register(u0);
RWTexture2D<float2> output_reach : register(u1);
RWTexture2D<float4> output_shown : register(u2);

static const float2 disc[] = { float2(-0.47, -0.31), float2(-0.09, 0.42), float2(0.55, 0.13), float2(0.23, -0.55), float2(-0.86, 0.27), float2(-0.38, 0.88), float2(0.72, 0.66), float2(0.86, -0.46), float2(-0.37, -0.89) };

[numthreads(8, 8, 1)]
void main(uint3 DTid : SV_DispatchThreadID)
{
	const int2 pixel = DTid.xy;
	const float4 own = light[pixel];
	if (own.a <= 0) { output[pixel] = 0; output_reach[pixel] = 0; output_shown[pixel] = 0; return; }
	const Glass s = See(pixel);
	const float a = Wide(s.rough);
	const float2 far = reach[pixel];
	float3 sum = own.rgb; float2 reached = far; float total = 1;
	const float metre = GetCamera().internal_resolution.y * 0.5 * GetCamera().projection[1][1] / max(0.01, s.far); // in pixels
	const float wide = min(0.5 * a * far.x * metre, 60) / sqrt(max(1, own.a)); // the widths of all pictures add up, see araGather.hlsli
	[branch] if (wide > 0.7)
	{
		const float3 R = reflect(-s.V, s.N);
		float s1, c1; sincos(blue_noise(pixel).z * 2 * PI, s1, c1);
		// Many pictures blur each other. When enough of them are in, a few places for each are as good, others every time
		const uint taps = own.a > 12 && s.rough > 0.2 ? 4 : 9; const float each = 9.0 / taps;
		for (uint k = 0; k < taps; ++k)
		{
			const uint i = (k * 2 + ara_number * 4) % 9;
			const int2 there = pixel + int2(round(float2(disc[i].x * c1 - disc[i].y * s1, disc[i].x * s1 + disc[i].y * c1) * wide));
			if (any(there < 0) || any(uint2(there) >= GetCamera().internal_resolution) || all(there == pixel)) continue;
			const float4 other = light[there];
			if (other.a <= 0) continue;
			const Glass o = See(there);
			const float3 turned = reflect(-o.V, o.N) - R;
			const float w = Flat(s, o.P) * exp(-dot(turned, turned) / (0.5 * a * a + 0.00001) - sqr((o.rough - s.rough) * 10) - dot(disc[i], disc[i]) * 1.2) * min(1, (other.a + 1) / (own.a + 1)) * each;
			sum += other.rgb * w; reached += reach[there] * w; total += w;
		}
	}
	sum /= total; reached /= total;
	output[pixel] = float4(sum, own.a);
	output_reach[pixel] = reached;
	output_shown[pixel] = float4(sum / max(0.0001, reached.y), reached.y);
}
#endif
