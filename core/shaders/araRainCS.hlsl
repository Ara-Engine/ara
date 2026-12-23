// Falling rain and its splashes, drawn straight into the finished picture. Nothing is simulated: drops fall along straight lines
// that all run parallel to the air's speed relative to the camera, so each pixel works out which of them its view ray passes.
#include "globals.hlsli"
#include "ShaderInterop_Postprocess.h"
#include "shadingHF.hlsli"

PUSHCONSTANT(postprocess, PostProcess);
Texture2D<float4> input : register(t0);
RWTexture2D<float4> output : register(u0);

static const float shutter = 1.0 / 55; // seconds a drop smears over

// Chance numbers from fractions only: whole-number multiplication takes four times as long, and every pixel needs dozens of them.
inline float Rand(float3 p)
{
	float3 q = frac(p * float3(0.1031, 0.1130, 0.0973)); q += dot(q, q.yzx + 33.33);
	return frac((q.x + q.y) * q.z);
}
inline float4 Rand4(float3 p)
{
	float4 q = frac(p.xyzx * float4(0.1031, 0.1130, 0.0973, 0.1099)); q += dot(q, q.wzxy + 33.33);
	return frac((q.xxyz + q.yzzw) * q.zywx);
}

inline bool Sheltered(float3 P)
{
	[branch] if (GetFrame().texture_shadowatlas_index < 0 || !any(GetFrame().rain_blocker_mad)) return false;
	float3 at = mul(GetFrame().rain_blocker_matrix, float4(P + float3(0, 0.08, 0), 1)).xyz, uv = clipspace_to_uv(at);
	if (!is_saturated(uv)) return false;
	uv.xy = mad(uv.xy, GetFrame().rain_blocker_mad.xy, GetFrame().rain_blocker_mad.zw);
	return any(bindless_textures[descriptor_index(GetFrame().texture_shadowatlas_index)].GatherRed(sampler_point_clamp, uv.xy) > at.z); // four of its coarse squares, or it would rain along the walls of a room
}

// Light that a drop sends to the camera: strongest from lamps behind it. The second half of the tile list holds the lamps for things in
// the air; the first half only those that reach the surface behind them.
inline float3 Lamps(float3 P, float3 D, uint tile)
{
	float3 sum = 0;
	ShaderCamera camera = GetCamera();
	[branch] if (camera.buffer_entitytiles_index < 0 || lights().empty()) return 0;
	ShaderEntityIterator all = lights();
	for (uint bucket = all.first_bucket(); bucket <= all.last_bucket(); ++bucket)
	{
		uint bits = all.mask_entity(bucket, load_entitytile(camera, camera.entity_culling_tile_bucket_count_flat + tile + bucket));
		while (bits != 0)
		{
			uint bit = firstbitlow(bits); bits ^= 1u << bit;
			ShaderEntity light = load_entity(bucket * 32 + bit);
			uint type = light.GetType();
			if (type != ENTITY_TYPE_POINTLIGHT && type != ENTITY_TYPE_SPOTLIGHT) continue;
			float3 to = light.position - P;
			float d2 = dot(to, to), range = light.GetRange();
			if (d2 > range * range) continue;
			float3 L = to / sqrt(d2);
			float amount = attenuation_pointlight(max(d2, 0.3), range, light.GetRange2Rcp());
			if (type == ENTITY_TYPE_SPOTLIGHT) amount = attenuation_spotlight(max(d2, 0.3), range, light.GetRange2Rcp(), dot(L, light.GetDirection()), light.GetAngleScale(), light.GetAngleOffset());
			[branch] if (type == ENTITY_TYPE_SPOTLIGHT && light.GetTextureIndex() > 0)
			{
				float4 at = mul(load_entitymatrix(light.GetMatrixIndex()), float4(P, 1));
				amount *= bindless_textures_half4[descriptor_index(light.GetTextureIndex())].SampleLevel(sampler_linear_clamp, clipspace_to_uv(at.xy / at.w), 0).g;
			}
			float ahead = saturate(dot(L, D));
			sum += light.GetColor().rgb * amount * (0.12 + 1.6 * pow(ahead, 5));
		}
	}
	return sum;
}

[numthreads(POSTPROCESS_BLOCKSIZE, POSTPROCESS_BLOCKSIZE, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
	if (any(id.xy >= postprocess.resolution)) return;
	const float2 uv = (id.xy + 0.5) * postprocess.resolution_rcp;
	float4 scene = input[id.xy];
	const float3 fall = postprocess.params0.xyz; // speed of the drops seen from the camera
	const float travel = postprocess.params0.w, amount = postprocess.params1.x, time = postprocess.params1.y;
	const float4 tint = unpack_rgba(asuint(postprocess.params1.z));

	ShaderCamera camera = GetCamera();
	const float raw = texture_depth.SampleLevel(sampler_point_clamp, uv, 0);
	const float3 eye = camera.position, seen = reconstruct_position(uv, raw), far_point = reconstruct_position(uv, 0.5), D = normalize(far_point - eye);
	const float reach = raw > 0 ? length(seen - eye) : 1e6;
	const float pixel = length(reconstruct_position(uv + float2(0, postprocess.resolution_rcp.y), 0.5) - far_point) / max(1e-4, length(far_point - eye)); // size of a pixel at one metre

	const float speed = max(0.5, length(fall));
	const float3 w = fall / speed, u = normalize(cross(abs(w.y) > 0.9 ? float3(1, 0, 0) : float3(0, 1, 0), w)), v = cross(w, u);
	const float2 d2 = float2(dot(D, u), dot(D, v));
	const float across = max(1e-3, length(d2)), along = dot(D, w);
	const float2 dir = d2 / across;
	const float streak = max(0.05, speed * shutter);
	const float gap = 1.1 * exp2(ceil(log2(max(1, streak * 2.2 / 1.1)))); // metres from one drop to the next on its line

	float cover = 0, weight = 0, middle = 0;
	static const float cells[3] = {0.15, 0.40, 1.1}, from[3] = {0.7, 3.2, 8.5}, to[3] = {4, 10.5, 30}, sizes[3] = {0.0009, 0.0016, 0.0030};
	for (int k = 0; k < 3; ++k)
	{
		const float cell = cells[k], a = from[k], b = min(to[k], reach);
		if (a >= b) break;
		[branch] if (Sheltered(eye + D * a) && Sheltered(eye + D * b) && Sheltered(eye + D * (a + b) * 0.5)) continue; // all of it under a roof
		// Walk through the squares the ray crosses, seen along the fall.
		float2 p = dir * (a * across / cell);
		float2 square = floor(p), step_to = float2(dir.x < 0 ? -1 : 1, dir.y < 0 ? -1 : 1), grow = 1 / max(1e-4, abs(dir));
		float2 next = select(dir > 0, square + 1 - p, p - square) * grow;
		const float end = (b - a) * across / cell;
		float went = 0, layer = 0, layer_at = 0;
		for (int i = 0; i < 24 && went <= end; ++i)
		{
			float3 key = float3(square, k * 17.3 + 1);
			float2 mid = square + 0.5;
			float phase = Rand(key), t0 = dot(mid, dir) * cell / across;
			float turn = (t0 * along - travel) / gap + phase * 7, n = floor(turn);
			float4 r = Rand4(key + float3(0, 0, n * 3.1));
			if (r.x < amount)
			{
				float2 q = (mid + (r.yz - 0.5) * 0.86) * cell;
				float t = dot(q, dir) / across;
				if (t > a && t < b)
				{
					float s = (frac((t * along - travel) / gap + phase * 7)) * gap;
					float size = sizes[k] * (0.6 + 0.9 * r.w), wide = max(size, pixel * t * 0.75), off = abs(q.x * dir.y - q.y * dir.x);
					float body = saturate(s / (streak * 0.25)) * saturate((streak - s) / (streak * 0.6));
					float c = saturate(1.3 - off / wide) * body * (size / wide);
					c *= smoothstep(a, a * (k == 0 ? 2.4 : 1.25), t) * (1 - smoothstep(to[k] * 0.86, to[k], t));
					layer += c; layer_at += c * t;
				}
			}
			if (next.x < next.y) { went = next.x; next.x += grow.x; square.x += step_to.x; } else { went = next.y; next.y += grow.y; square.y += step_to.y; }
		}
		[branch] if (layer > 0.002)
		{
			layer_at /= layer;
			if (Sheltered(eye + D * layer_at)) continue;
			cover += layer; middle += layer_at * layer; weight += layer;
		}
	}
	cover *= 1.5 * sqrt(min(1, 8.5 * shutter / streak)); // a drop that smears over more of the picture hides less of each part of it

	// Drops bursting on whatever faces up nearby
	float burst = 0;
	[branch] if (raw > 0 && reach < 26 && D.y < -0.004)
	{
		float2 px = postprocess.resolution_rcp;
		float3 sx = reconstruct_position(uv + float2(px.x, 0), texture_depth.SampleLevel(sampler_point_clamp, uv + float2(px.x, 0), 0)) - seen;
		float3 sy = reconstruct_position(uv + float2(0, px.y), texture_depth.SampleLevel(sampler_point_clamp, uv + float2(0, px.y), 0)) - seen;
		float3 normal = normalize(cross(sy, sx) + 1e-9);
		[branch] if (abs(normal.y) > 0.8 && !Sheltered(seen))
		{
			const float cell = 0.17, flat_speed = max(1e-3, length(D.xz));
			float2 way = D.xz / flat_speed, square = floor(seen.xz / cell), last = 1e9;
			float rise = -D.y / flat_speed; // how much higher the ray is per metre towards the camera
			for (int i = 0; i < 5; ++i)
			{
				float2 at = seen.xz - way * (i * cell * 0.8), s = floor(at / cell);
				if (all(s == last)) continue;
				last = s;
				float beat = time * 3.2 + Rand(float3(s, 5.1)) * 9, n = floor(beat), age = (beat - n) * 3.4;
				float4 r = Rand4(float3(s, n * 1.7 + 0.3));
				if (age > 1 || r.x > amount * 0.9) continue;
				float2 q = (s + 0.5 + (r.yz - 0.5) * 0.7) * cell, away = seen.xz - q;
				float back = dot(away, way), height = back * rise, side = abs(away.x * way.y - away.y * way.x);
				float big = 0.6 + 0.8 * r.w, tall = 0.024 * big * 4 * age * (1 - age), wide = (0.005 + 0.016 * age) * big, blur = pixel * reach * 0.8;
				if (height < -blur || height > tall + blur) continue;
				// A crown: thin walls that lean outwards and tear into drops at the top
				float up = saturate(height / max(1e-4, tall)), wall = wide * (0.45 + 0.75 * up), thin = 0.0018 + blur * 0.6;
				float edge = (side - wall) / thin, torn = 0.45 + 0.55 * Rand(float3(floor(away * 420), n));
				float drop = exp(-edge * edge) * (1 - up * up) * lerp(1, torn, up) + 0.3 * saturate(1 - side / wall) * (1 - up);
				burst += drop * (1 - age) * 0.0018 / thin * 1.6;
			}
		}
		burst *= 1 - smoothstep(16, 26, reach);
	}

	float total = saturate(cover * tint.a * 2.4), splash = saturate(burst * tint.a * 1.9) * 0.75;
	[branch] if (total + splash > 0.002)
	{
		float3 P = splash > total ? seen : eye + D * (weight > 0 ? middle / weight : 1);
		uint tile = GetFlatTileIndex(uint2(uv * camera.internal_resolution));
		// A drop shows the whole surroundings upside down: mostly sky, and a little of what lies behind it.
		float3 around = input.SampleLevel(sampler_linear_clamp, float2(uv.x, saturate(uv.y * 0.35 + 0.05)), 0).rgb;
		[branch] if (GetScene().globalprobe >= 0) around = bindless_cubemaps_half4[descriptor_index(GetScene().globalprobe)].SampleLevel(sampler_linear_clamp, normalize(D * float3(1, 0.2, 1) + float3(0, 0.75, 0)), 4).rgb;
		float3 light = (around * 0.85 + min(Lamps(P, D, tile) * 0.35, around * 5 + 0.4)) * tint.rgb;
		scene.rgb = lerp(scene.rgb, max(light, scene.rgb * 0.8), saturate(total + splash));
	}
	output[id.xy] = scene;
}
