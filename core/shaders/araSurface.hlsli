#ifndef ARA_SURFACE_HLSLI
#define ARA_SURFACE_HLSLI
#include "globals.hlsli"
// What a game's surface function sees, plus the weather that settles on every surface afterwards.
// A function is written once and runs for the picture itself, for reflections and for bounced light.

// Rays meet any surface, so their shaders carry every function, with the fine detail compiled out.
// ARA_ONLY_LIGHT: rays of the light probes, which blur all they see. Scans give them their average.
#ifdef ARA_EVERY_SURFACE
#define ARA_LAYERS 2
#define ARA_ROUGH(value) return value;
#else
#define ARA_LAYERS 8
#define ARA_ROUGH(value)
#endif

// ARA_LEAN: the picture itself, for a material without weathering in a view without decals, see Once::look in once.cpp
#ifdef ARA_ONLY_LIGHT
#define ARA_BUMPS false
#else
#define ARA_BUMPS true
#endif
#ifdef ARA_LEAN
#define ARA_RICH false
#else
#define ARA_RICH true
#endif

struct AraSurface
{
	// Inputs
	float3 position;    // world space, metres
	float3 view;        // towards the camera
	float3 up;          // the smooth surface normal before any detail
	float2 uv;          // mesh coordinates
	float3 local;       // the same point in the object's own space, in metres. Patterns made from it move with the object
	float3 local_up;    // up in that space
	float distance;     // from the camera
	bool secondary;     // seen by a ray or a probe: skip fine detail
	// Outputs. They arrive filled in from the material's own values and maps.
	float3 color;       // linear
	float alpha;
	float3 normal;      // world space
	float roughness, metalness, reflectance, occlusion;
	float3 emissive;
	// Weather response
	float porous;       // how much water darkens it: 1 soil and concrete, 0 metal and glass
	float soak;         // how much of that water it takes in: 1 earth and cloth stay dull, 0 asphalt carries a shiny film
	float puddle;       // -1 never, 0 natural, 1 always under water when it rains
	float shelter;      // 1 keeps rain and snow away
};

struct AraVertex
{
	float3 position;    // world space
	float3 normal;
	float2 uv;
	float4 color;       // material and vertex colour
	float sway;         // how much this point may move, from MeshBuilder.Wind
	float time;
};

struct AraUV { float2 at, dx, dy; }; // coordinates with their screen footprint, so filtering stays sharp and stable

static int ara_buffer = -1;
static uint ara_block = 0;
static float3 ara_px = 0, ara_py = 0, ara_at = 0;
static float2 ara_uv = 0, ara_ux = 0, ara_uy = 0;
static float3x3 ara_axes = float3x3(1, 0, 0, 0, 1, 0, 0, 0, 1); // rows are the object's axes in the world
static uint ara_object = 0;
static float4 ara_tint = 1;
static float3 ara_beads = 0;    // how drops of water bend the normal here; the clear coat follows it too
static float ara_unseen = 0;     // how much the bumps vary that were too small to draw, see Bumps
static SamplerState ara_sampler = bindless_samplers[0];

static const uint ARA_GLOBALS = 1408, ARA_BLOCK = 272;

inline ByteAddressBuffer AraBuffer() { return bindless_buffers[NonUniformResourceIndex(max(0, ara_buffer))]; }
inline float4 AraGlobal(uint row) { return AraBuffer().Load<float4>(row * 16); }

// ---- for games
inline float4 Param(uint i) { return AraBuffer().Load<float4>(ara_block + i * 16); }          // Material.Params[i]
inline float4 Global(uint i) { return AraGlobal(i); }                                          // World.Globals[i]
inline float4 VertexColor(AraSurface s) { return saturate(float4(s.color, s.alpha) / max(0.001, ara_tint)); } // while s.color is still as it arrived
inline float Time() { return AraGlobal(32).x; }
inline float Wetness() { return AraGlobal(32).y; }
inline float Rain() { return AraGlobal(33).y; }
inline float4 Wind() { return AraGlobal(35); }

inline AraUV MeshUV(float2 scale = 1, float2 offset = 0)
{
	AraUV u; u.at = ara_uv * scale + offset; u.dx = ara_ux * scale; u.dy = ara_uy * scale; return u;
}
// World coordinates in repeats per metre
inline AraUV GroundUV(float scale) { AraUV u; u.at = ara_at.xz * scale; u.dx = ara_px.xz * scale; u.dy = ara_py.xz * scale; return u; }
inline AraUV WallUV(float scale, bool along_z)
{
	AraUV u;
	u.at = (along_z ? ara_at.zy : ara_at.xy) * float2(scale, -scale);
	u.dx = (along_z ? ara_px.zy : ara_px.xy) * float2(scale, -scale);
	u.dy = (along_z ? ara_py.zy : ara_py.xy) * float2(scale, -scale);
	return u;
}
inline AraUV Shift(AraUV u, float2 by) { u.at += by; return u; }
inline AraUV Turn(AraUV u, float angle)
{
	float s, c; sincos(angle, s, c);
	float2x2 m = float2x2(c, -s, s, c);
	u.at = mul(m, u.at); u.dx = mul(m, u.dx); u.dy = mul(m, u.dy); return u;
}
inline bool HasTex(uint slot) { return AraBuffer().Load<int>(ara_block + 128 + slot * 4) >= 0; }
inline float4 Tex(uint slot, AraUV u)
{
	int id = AraBuffer().Load<int>(ara_block + 128 + slot * 4);
	[branch] if (id < 0) return 1;
	return bindless_textures[NonUniformResourceIndex(id)].SampleGrad(ara_sampler, u.at, u.dx, u.dy);
}
inline float3 TexNormal(uint slot, AraUV u, float strength = 1)
{
	if (!HasTex(slot)) return float3(0, 0, 1);
	float2 n = (Tex(slot, u).rg * 2 - 1) * strength;
	return float3(n, sqrt(saturate(1 - dot(n, n))));
}
inline float3 AraWeights(float3 n) { n = pow(abs(n), 6); return n / max(1e-5, n.x + n.y + n.z); }
// One texture projected from three sides, for rock, cliffs and anything without coordinates
inline float4 Triplanar(uint slot, float scale, float3 normal)
{
	float3 w = AraWeights(normal);
	float4 r = 0;
	[branch] if (w.y > 0.01) r += Tex(slot, GroundUV(scale)) * w.y;
	[branch] if (w.x > 0.01) r += Tex(slot, WallUV(scale, true)) * w.x;
	[branch] if (w.z > 0.01) r += Tex(slot, WallUV(scale, false)) * w.z;
	return r;
}
inline float3 TriplanarNormal(uint slot, float scale, float3 normal, float strength = 1)
{
	float3 w = AraWeights(normal), r = 0;
	[branch] if (w.y > 0.01) { float3 n = TexNormal(slot, GroundUV(scale), strength); r += float3(n.x, 0, -n.y) * w.y; }
	[branch] if (w.x > 0.01) { float3 n = TexNormal(slot, WallUV(scale, true), strength); r += float3(0, n.y, n.x) * w.x; }
	[branch] if (w.z > 0.01) { float3 n = TexNormal(slot, WallUV(scale, false), strength); r += float3(n.x, n.y, 0) * w.z; }
	return normalize(normal + r);
}
// What this material's own Keep(way) gave, for looks that depend on a direction alone: skies, planets. Keep runs once, when the material changes, and may be slow
inline float4 Kept(float3 way)
{
	int id = AraBuffer().Load<int>(ara_block + 128 + 7 * 4);
	[branch] if (id < 0) return 0;
	Texture2D map = bindless_textures[NonUniformResourceIndex(id)];
	float2 size; map.GetDimensions(size.x, size.y);
	float3 n = way.xzy / (abs(way.x) + abs(way.y) + abs(way.z));
	float2 p = n.z >= 0 ? n.xy : (1 - abs(n.yx)) * float2(n.x >= 0 ? 1 : -1, n.y >= 0 ? 1 : -1);
	return map.SampleLevel(sampler_linear_clamp, ((p * 0.5 + 0.5) * (size - 1) + 0.5) / size, 0); // the outer pixels lie on the fold, so it cannot be seen
}
// Tilt a surface that faces up by a tangent-space normal made with GroundUV
inline float3 GroundNormal(float3 normal, float3 tangent_normal) { return normalize(normal + float3(tangent_normal.x, 0, -tangent_normal.y)); }

// Random numbers 0..1 from any position. They work on the bits, so they stay random kilometres from the origin.
inline float2 Hash2(float2 p)
{
	uint2 v = asuint(p + 0.0) * 1664525u + 1013904223u; // pcg2d by Mark Jarzynski and Marc Olano
	v.x += v.y * 1664525u; v.y += v.x * 1664525u; v ^= v >> 16; v.x += v.y * 1664525u; v.y += v.x * 1664525u; v ^= v >> 16;
	return (v >> 8) * (1.0 / 16777216);
}
inline float Hash(float2 p) { return Hash2(p).x; }
inline float Hash(float p) { return Hash2(float2(p, p * 0.37 + 5.1)).x; }
inline float Hash(float3 p)
{
	uint3 v = asuint(p + 0.0) * 1664525u + 1013904223u;
	v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y; v ^= v >> 16; v.x += v.y * v.z;
	return (v.x >> 8) * (1.0 / 16777216);
}
// Hash2 of whole numbers comes from a texture of 256 by 256, see random_grid in renderer.py: reading four neighbours at once takes a tenth of the time. After 256 it starts over.
#ifndef ARA_GRID
#define ARA_GRID texture_random64x64
#endif
inline float2 AraGrid(float2 i) { return ARA_GRID.Load(int3(int2(i) & 255, 0)).rg; }
inline float AraGrid(float2 i, float2 f)
{
	const float4 four = ARA_GRID.GatherRed(sampler_point_wrap, (i + 1) * (1.0 / 256));
	return lerp(lerp(four.w, four.z, f.x), lerp(four.x, four.y, f.x), f.y);
}
inline float Noise(float2 p)
{
	float2 i = floor(p), f = p - i;
	return AraGrid(i, f * f * f * (f * (f * 6 - 15) + 10));
}
inline float Noise(float3 p)
{
	float3 i = floor(p), f = p - i;
	f = f * f * (3 - 2 * f);
	const float2 at = i.xy + i.z * float2(37, 113);
	return lerp(AraGrid(at, f.xy), AraGrid(at + float2(37, 113), f.xy), f.z);
}
inline float Fbm(float2 p, int octaves = 4)
{
	octaves = min(octaves, ARA_LAYERS);
	float sum = 0, size = 0.5, total = 0;
	for (int i = 0; i < octaves; ++i) { sum += Noise(p) * size; total += size; size *= 0.5; p = mul(float2x2(1.6, 1.2, -1.2, 1.6), p) + 17.3; }
	return sum / total;
}
// Every layer of noise lies turned to the last, or their grids line up and draw straight creases.
static const float3x3 ara_turn = float3x3(0, 0.8, 0.6, -0.8, 0.36, -0.48, -0.6, -0.48, 0.64);
inline float Fbm(float3 p, int octaves = 4)
{
	octaves = min(octaves, ARA_LAYERS);
	float sum = 0, size = 0.5, total = 0;
	for (int i = 0; i < octaves; ++i) { p = mul(ara_turn, p); sum += Noise(p) * size; total += size; size *= 0.5; p = p * 2.03 + 11.7; }
	return sum / total;
}
// Distance to the nearest random point, distance to the nearest border, and the cell's own random value
inline float3 Cells(float2 p)
{
	float2 i = floor(p), f = p - i;
	float best = 8, second = 8; float2 own = 0;
	for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		float2 g = float2(x, y), r = g + AraGrid(i + g) - f;
		float d = dot(r, r);
		if (d < best) { second = best; best = d; own = g; }
		else if (d < second) second = d;
	}
	return float3(sqrt(best), sqrt(second) - sqrt(best), Hash(i + own + 3.1));
}
// How wide a pixel is at this point, in metres. Fade detail out when it gets smaller than this.
inline float PixelSize() { return max(length(ara_px), length(ara_py)); }
inline float Detail(float metres) { ARA_ROUGH(0) return saturate(metres / max(1e-5, PixelSize()) * 0.5 - 0.5); }
// The same for the normal: how much of bumps this wide and this steep can be drawn without sparkling. What cannot be seen one by
// one makes the surface rougher instead, so a wet road keeps its long reflections at any distance.
inline float Bumps(float metres, float slope)
{
	float k = saturate(metres / max(1e-5, PixelSize()) * 0.4 - 0.8);
	ara_unseen += slope * slope * (1 - k * k);
	return k;
}
// Bumps from noise without a texture. Fades out with distance instead of shimmering.
inline float3 NoiseNormal(float3 normal, float3 position, float scale, float strength)
{
	ARA_ROUGH(normal)
	float fade = Detail(1 / scale) * strength;
	[branch] if (fade <= 0.001) return normal;
	float e = 0.15;
	float3 p = position * scale;
	float c = Noise(p);
	float3 g = float3(Noise(p + float3(e, 0, 0)), Noise(p + float3(0, e, 0)), Noise(p + float3(0, 0, e))) - c;
	return normalize(normal - (g - normal * dot(g, normal)) / e * fade);
}

// ---- building blocks of the engine's own surfaces, free to use in games
inline float3 ToLocal(float3 v) { return mul(ara_axes, v); }
inline float3 ToWorld(float3 v) { return mul(v, ara_axes); }
inline float Or(float v, float other) { return v == 0 ? other : v; }
// A different number for every object, so copies do not look like copies
inline float ObjectRandom() { return Hash(float2(ara_object * 0.137, ara_object * 0.0713 + 3.7)); }
// Noise with its slope: xyz gradient, w value
inline float4 NoiseD(float3 p)
{
	float3 i = floor(p), f = p - i;
	float3 u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
	float a = Hash(i), b = Hash(i + float3(1, 0, 0)), c = Hash(i + float3(0, 1, 0)), d = Hash(i + float3(1, 1, 0));
	float e = Hash(i + float3(0, 0, 1)), g = Hash(i + float3(1, 0, 1)), h = Hash(i + float3(0, 1, 1)), k = Hash(i + 1);
	float k1 = b - a, k2 = c - a, k3 = e - a, k4 = a - b - c + d, k5 = a - c - e + h, k6 = a - b - e + g, k7 = -a + b + c - d + e - g - h + k;
	return float4(du * float3(k1 + k4 * u.y + k6 * u.z + k7 * u.y * u.z, k2 + k5 * u.z + k4 * u.x + k7 * u.z * u.x, k3 + k6 * u.x + k5 * u.y + k7 * u.x * u.y),
		a + k1 * u.x + k2 * u.y + k3 * u.z + k4 * u.x * u.y + k5 * u.y * u.z + k6 * u.z * u.x + k7 * u.x * u.y * u.z);
}
// Layered noise. The gradient is per metre, so gradient * height in metres is a real slope.
// Layers finer than a pixel fade away instead of shimmering.
inline float4 FbmD(float3 p, float scale, int octaves = 5, float gain = 0.5)
{
	ARA_ROUGH(float4(0, 0, 0, lerp(0.5, Noise(p * scale), 0.8)))
	float4 sum = 0;
	float size = 1, total = 0;
	float3x3 turned = float3x3(1, 0, 0, 0, 1, 0, 0, 0, 1);
	for (int i = 0; i < octaves; ++i)
	{
		float fade = i ? Detail(1 / scale) : max(Detail(1 / scale), 0.0001);
		total += size;
		turned = mul(ara_turn, turned);
		[branch] if (fade > 0) { float4 n = NoiseD(mul(turned, p) * scale + i * 19.7); sum += float4(mul(n.xyz, turned) * scale, n.w - 0.5) * size * fade; }
		scale *= 2.07; size *= gain;
	}
	return float4(sum.xyz / total, 0.5 + sum.w / total * 1.35);
}
// Tilt a normal by a slope measured in the same space
// ---- the picture behind a see-through surface. Only for materials that blend; 0 and far away for rays and probes.
inline float2 ScreenAt(float3 world) { float4 p = mul(GetCamera().view_projection, float4(world, 1)); return p.w > 0 ? clipspace_to_uv(p.xy / p.w) : -1; }
inline float AheadOf(float3 world) { return dot(world - GetCamera().position, GetCamera().forward); }                        // metres in front of the camera's plane
inline float SceneAhead(float2 uv) { return compute_lineardepth(texture_depth.SampleLevel(sampler_point_clamp, uv, 0).r); }  // the same for whatever is already drawn there
inline float3 SceneColor(float2 uv, float blur = 0) { return GetCamera().texture_refraction_index < 0 ? 0 : bindless_textures[descriptor_index(GetCamera().texture_refraction_index)].SampleLevel(sampler_linear_clamp, uv, blur).rgb; }
// Follow a ray through what is on the screen: rgb and how sure it is. For reflections in water and glass.
// A mirrored ray stays in its column of the screen or close to it, so a little beyond the sides the last column is a better answer than none.
inline float2 AraOnScreen(float2 uv, out float sure)
{
	float2 rim = min(uv, 1 - uv);
	sure = saturate(rim.x * 6 + 1.5) * saturate(rim.y * 14) * (uv.y < 0 ? 0 : 1); return float2(clamp(uv.x, 0.002, 0.998), uv.y);
}
inline float4 SceneAlong(float3 from, float3 way, float reach = 60, int steps = 14)
{
	float last = 0, step = reach / 60, sure;
	for (int i = 0; i < steps; ++i)
	{
		float t = last + step; step *= 1.45;
		float3 p = from + way * t; float2 uv = AraOnScreen(ScreenAt(p), sure);
		if (sure <= 0) return 0;
		float mine = AheadOf(p), there = SceneAhead(uv);
		if (mine > there)
		{
			if (mine - there > max(1.5, (t - last) * 1.6)) { last = t; continue; } // passes behind something thin
			for (int k = 0; k < 4; ++k) { float m = (last + t) * 0.5; float3 q = from + way * m; if (AheadOf(q) > SceneAhead(AraOnScreen(ScreenAt(q), sure))) t = m; else last = m; }
			uv = AraOnScreen(ScreenAt(from + way * t), sure);
			return float4(SceneColor(uv), sure);
		}
		last = t;
	}
	// Nothing near: mountains and sky, where the screen holds them, or whatever stands before them there
	float2 uv = AraOnScreen(ScreenAt(from + way * 30000), sure);
	return sure > 0 ? float4(SceneColor(uv), sure) : 0;
}
inline float3 Bump(float3 normal, float3 slope) { return normalize(normal - (slope - normal * dot(slope, normal))); }
// The flat face a point lies on, for bricks, planks and panels. at is in metres, right and down the face.
struct AraFace { float2 at; float3 right, up; };
inline AraFace Face(float3 p, float3 n)
{
	AraFace f;
	float3 a = abs(n);
	if (a.y > max(a.x, a.z)) { f.at = p.xz; f.right = float3(1, 0, 0); f.up = float3(0, 0, 1); }
	else if (a.x > a.z) { f.at = p.zy; f.right = float3(0, 0, 1); f.up = float3(0, 1, 0); }
	else { f.at = p.xy; f.right = float3(1, 0, 0); f.up = float3(0, 1, 0); }
	return f;
}
inline float3 Bump(float3 normal, AraFace f, float2 slope) { return normalize(normal - f.right * slope.x - f.up * slope.y); }
// Rounded stones: xy slope towards the middle, z height 0..1, w the stone's own random value
inline float4 Pebbles(float2 p, float round)
{
	ARA_ROUGH(float4(0, 0, 0.65, 0.5))
	float2 i = floor(p), f = p - i, to = 0;
	float best = 8, second = 8, id = 0;
	for (int y = -1; y <= 1; ++y) for (int x = -1; x <= 1; ++x)
	{
		float2 g = float2(x, y), r = g + 0.15 + 0.7 * Hash2(i + g) - f;
		float d = dot(r, r);
		if (d < best) { second = best; best = d; id = Hash(i + g + 3.1); to = r; }
		else if (d < second) second = d;
	}
	float edge = sqrt(second) - sqrt(best), h = smoothstep(0, round, edge);
	return float4(-to * (1 - h) * 1.6, h, id);
}
// Fine grain that stays visible at any distance: far away it is the uneven mix of what is too small to see. About -1..1
inline float Speckle(float2 p, float size)
{
	ARA_ROUGH(0)
	float level = max(0, log2(sqrt(length(ara_px) * length(ara_py)) * 1.3 / size)), k = floor(level), next = level - k;
	float a = size * exp2(k);
	return (lerp(Noise(p / a + k * 7.7), Noise(p / (a * 2) + k * 7.7 + 7.7), next) * 2 - 1) * (1 + 0.45 * next * (1 - next) * 4) / (1 + 0.12 * level);
}
// Thin wandering cracks: 1 in the crack
inline float Cracks(float2 p, float width, float amount)
{
	ARA_ROUGH(0)
	p += (float2(Fbm(p * 1.7, 3), Fbm(p * 1.7 + 31, 3)) - 0.5) * 0.9;
	float3 c = Cells(p);
	float here = smoothstep(1 - amount, 1.1 - amount, Noise(p * 0.45 + 7) * 0.8 + 0.2 * Noise(p * 2));
	float w = max(width, PixelSize() * 0.5);
	return (1 - smoothstep(w * 0.4, w, c.y)) * here * saturate(width / w);
}

// ---- scanned materials, Material.Scans in C#
// tilt is how the bumps lean, in the space of the axes they were read with: normal = normalize(up + tilt)
struct AraScan { float3 color; float height; float3 tilt; float roughness, occlusion; };
inline bool HasScan(uint slot) { return AraBuffer().Load<int>(ara_block + 176 + slot * 8) >= 0; }
inline float ScanScale(uint slot) { return AraBuffer().Load<float>(ara_block + 240 + slot * 4); }
// The colour of the whole scan, to tint it without losing its own variation
inline float3 ScanMean(uint slot)
{
	int id = AraBuffer().Load<int>(ara_block + 176 + slot * 8);
	[branch] if (id < 0) return 0.5;
	return bindless_textures[NonUniformResourceIndex(id)].SampleLevel(sampler_linear_wrap, 0.5, 16).rgb;
}
inline float ScanHeight(uint slot, AraUV u)
{
	int id = AraBuffer().Load<int>(ara_block + 176 + slot * 8);
	[branch] if (id < 0) return 0.5;
	return bindless_textures[NonUniformResourceIndex(id)].SampleGrad(sampler_linear_wrap, u.at, u.dx, u.dy).a;
}
// Coordinates on a face, in metres to repeats. Images count down, so the second axis turns around.
inline AraUV ScanUV(uint slot, float2 at, float2 dx, float2 dy, float size = 1)
{
	float2 k = ScanScale(slot) / size * float2(1, -1);
	AraUV u; u.at = at * k; u.dx = dx * k; u.dy = dy * k; return u;
}
inline AraScan ScanOnce(uint slot, AraUV u, float3 right, float3 up)
{
	AraScan r;
#ifdef ARA_ONLY_LIGHT
	r.color = ScanMean(slot); r.height = 0.5; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1; return r;
#endif
	int2 id = AraBuffer().Load<int2>(ara_block + 176 + slot * 8);
	[branch] if (id.x < 0) { r.color = 0.5; r.height = 0.5; r.tilt = 0; r.roughness = 0.9; r.occlusion = 1; return r; }
	float4 a = bindless_textures[NonUniformResourceIndex(id.x)].SampleGrad(ara_sampler, u.at, u.dx, u.dy);
	float4 b = bindless_textures[NonUniformResourceIndex(id.y)].SampleGrad(ara_sampler, u.at, u.dx, u.dy);
	float2 n = b.rg * 2 - 1; n /= max(0.25, sqrt(saturate(1 - dot(n, n))));
	r.color = a.rgb; r.height = a.a; r.tilt = right * n.x + up * n.y; r.roughness = b.b; r.occlusion = b.a;
	return r;
}
inline AraScan ScanMix(AraScan a, AraScan b, float t)
{
	a.color = lerp(a.color, b.color, t); a.height = lerp(a.height, b.height, t); a.tilt = lerp(a.tilt, b.tilt, t);
	a.roughness = lerp(a.roughness, b.roughness, t); a.occlusion = lerp(a.occlusion, b.occlusion, t); return a;
}
// How far a layer covers the one below it. Between the extremes the higher grains win, as real grounds mix.
inline float ScanOver(float share, float height, float below) { return smoothstep(0.3, 0.7, share + (height - below) * 0.9 * (1 - abs(share * 2 - 1))); }
// Without visible repeats: the scan is shifted to another place every few metres, changing over where one grain hides the other.
inline AraScan ScanWide(uint slot, AraUV u, float3 right, float3 up)
{
	float l = Noise(u.at * 0.55 + slot * 17.3) * 9, i = floor(l), f = l - i;
	float2 a = Hash2(float2(i, slot + 0.5)), b = Hash2(float2(i + 1, slot + 0.5));
	AraUV ua = Shift(u, a), ub = Shift(u, b);
	ARA_ROUGH(ScanOnce(slot, ua, right, up))
	[branch] if (f < 0.3) return ScanOnce(slot, ua, right, up);
	[branch] if (f > 0.7) return ScanOnce(slot, ub, right, up);
	AraScan p = ScanOnce(slot, ua, right, up), q = ScanOnce(slot, ub, right, up);
	return ScanMix(p, q, ScanOver((f - 0.3) * 2.5, q.height, p.height));
}
// On ground seen from above, in world space
inline AraScan ScanGround(uint slot, float size = 1) { return ScanWide(slot, ScanUV(slot, ara_at.xz, ara_px.xz, ara_py.xz, size), float3(1, 0, 0), float3(0, 0, 1)); }
// From three sides, for rock, cliffs and anything without coordinates. Pass a point, its normal and its steps to the next pixels in the same space.
inline AraScan ScanSides(uint slot, float3 p, float3 n, float3 px, float3 py, float size = 1)
{
	float3 w = AraWeights(n); w = saturate(w - 0.06); w /= w.x + w.y + w.z;
	AraScan r; r.color = 0; r.height = 0; r.tilt = 0; r.roughness = 0; r.occlusion = 0; AraScan q;
	const float3 back = step(n, 0) * 7.37; // two walls that face each other are not mirror images
	[branch] if (w.y > 0) { q = ScanWide(slot, ScanUV(slot, p.xz + back.y, px.xz, py.xz, size), float3(1, 0, 0), float3(0, 0, 1)); r.color += q.color * w.y; r.height += q.height * w.y; r.tilt += q.tilt * w.y; r.roughness += q.roughness * w.y; r.occlusion += q.occlusion * w.y; }
	[branch] if (w.x > 0) { q = ScanWide(slot, ScanUV(slot, p.zy + float2(0.37 / ScanScale(slot), 0) + back.x, px.zy, py.zy, size), float3(0, 0, 1), float3(0, 1, 0)); r.color += q.color * w.x; r.height += q.height * w.x; r.tilt += q.tilt * w.x; r.roughness += q.roughness * w.x; r.occlusion += q.occlusion * w.x; }
	[branch] if (w.z > 0) { q = ScanWide(slot, ScanUV(slot, p.xy + back.z, px.xy, py.xy, size), float3(1, 0, 0), float3(0, 1, 0)); r.color += q.color * w.z; r.height += q.height * w.z; r.tilt += q.tilt * w.z; r.roughness += q.roughness * w.z; r.occlusion += q.occlusion * w.z; }
	return r;
}
// A colour other than white takes the place of the scan's average colour
inline float3 ScanTint(AraScan r, uint slot, float3 wanted)
{
	return lerp(r.color / max(0.02, ScanMean(slot)) * wanted, r.color * wanted, smoothstep(0.9, 1, min(wanted.r, min(wanted.g, wanted.b))));
}
inline AraScan ScanWorld(uint slot, float3 n, float size = 1) { return ScanSides(slot, ara_at, n, ara_px, ara_py, size); }

#if defined(ARA_SURFACE_FILE)
// The picture itself: one shader per surface function
#define ARA_SURFACE_FUNCTIONS 1
namespace ara_own
{
#include ARA_SURFACE_FILE
}
inline void AraCall(uint id, inout AraSurface s) { ara_own::Surface(s); }
inline void AraCallVertex(uint id, inout AraVertex v) { ara_own::Vertex(v); }
#elif defined(ARA_EVERY_SURFACE)
#include "araGame.hlsli"
#else
#define ARA_SURFACE_FUNCTIONS 0
#endif

// ---- weather
#include "araOpen.hlsli"
inline float AraShelter(float3 P, float3 N)
{
	// The renderer keeps a depth map from above while it rains, to stop drops under roofs.
	if (GetFrame().texture_shadowatlas_index < 0 || !any(GetFrame().rain_blocker_mad)) return 0;
	float3 at = mul(GetFrame().rain_blocker_matrix, float4(P + float3(N.x * 0.4, 0.15, N.z * 0.4), 1)).xyz; // a wall belongs to the side it faces
	float3 uv = clipspace_to_uv(at);
	if (any(uv.xy < 0.0) || any(uv.xy > 1.0)) return 0;
	uv.xy = mad(uv.xy, GetFrame().rain_blocker_mad.xy, GetFrame().rain_blocker_mad.zw);
	Texture2D map = bindless_textures[descriptor_index(GetFrame().texture_shadowatlas_index)];
	float2 texel; map.GetDimensions(texel.x, texel.y); texel = 1.4 / texel;
	float open = 0;
	for (int i = 0; i < 4; ++i) open += map.SampleCmpLevelZero(sampler_cmp_depth, uv.xy + texel * float2(i & 1 ? 1 : -1, i & 2 ? 1 : -1), at.z).r;
	return saturate(2 - open * 0.5); // dry up to the edge of the roof, and a little beyond
}

inline float2 AraRipples(float2 p, float amount)
{
	float2 sum = 0;
	for (int layer = 0; layer < 2; ++layer)
	{
		float2 q = p * (layer ? 3.1 : 2.3) + layer * 7.7, cell = floor(q);
		float2 h = Hash2(cell + layer * 31);
		float t = Time() * (1.1 + h.x * 0.5) + h.y * 7, beat = floor(t), age = t - beat;
		float2 r = Hash2(cell + beat * 1.7);
		if (r.x > amount) continue;
		float2 d = q - cell - (0.25 + 0.5 * r.yx);
		float l = length(d), ring = l - age * 0.42;
		sum += d / max(0.001, l) * sin(ring * 48) * exp(-ring * ring * 420) * (1 - age) * (1 - age);
	}
	return sum;
}

// Rain on something smooth: beads that sit still, and on steep sides a few that run down.
inline float2 AraDrops(float2 p, float size, float amount, float run)
{
	float2 q = p / size;
	[branch] if (run > 0) q.y += (Time() * (0.25 + 0.5 * Hash(float2(floor(q.x), 3.7))) + Hash(float2(floor(q.x), 9.1)) * 40) * run;
	float2 cell = floor(q), h = Hash2(cell + size * 977);
	if (h.x > amount) return 0;
	float2 d = q - cell - 0.5 - (Hash2(cell + 5.3) - 0.5) * 0.4;
	d.y *= run > 0 ? (d.y > 0 ? 0.45 : 1) : 1;
	float radius = 0.12 + 0.2 * h.y, r = length(d) / radius;
	return r < 1 ? d / radius * smoothstep(1, 0.8, r) * 0.9 : 0;
}
inline float3 AraBeads(AraSurface s, float4x4 m, float wet)
{
	float3x3 axes = float3x3(normalize(float3(m[0].x, m[1].x, m[2].x)), normalize(float3(m[0].y, m[1].y, m[2].y)), normalize(float3(m[0].z, m[1].z, m[2].z)));
	AraFace f = Face(mul(axes, s.position - float3(m[0].w, m[1].w, m[2].w)), mul(axes, s.up));
	float steep = saturate(1.1 - s.up.y);
	float2 slope = AraDrops(f.at, 0.011, wet * 0.75, 0) * Detail(0.004) + AraDrops(f.at + 0.37, 0.026, wet * 0.6, 0) * Detail(0.009);
	[branch] if (steep > 0.2) slope += AraDrops(f.at * float2(1, 0.4), 0.02, wet * 0.16 * steep, 1) * Detail(0.007);
	return mul(f.right * slope.x + f.up * slope.y, axes);
}

// Bright threads where two drifting patterns meet: sunlight that ripples gather on the bed
inline float AraDance(float2 p)
{
	float t = Time(); float2 bend = float2(Noise(float3(p * 0.7, t * 0.4)), Noise(float3(p * 0.7 + 31, t * 0.4))) * 1.1;
	float a = Noise(float3(p * 1.5 + bend, t * 0.55)), b = Noise(float3(p * 1.5 - bend + 17, t * 0.6)), c = Noise(float3(p * 2.7 + bend.yx, t * 0.8));
	return pow(saturate(1 - abs(a - b) * 2.4), 5) * 0.75 + pow(saturate(1 - abs(b - c) * 2.2), 5) * 0.55;
}
// What the nearest lake or the sea does to the ground: wet along the edge, and light dancing on the bed.
inline void AraShallows(inout AraSurface s)
{
	const float4 water = AraGlobal(37), place = AraGlobal(38);
	[branch] if (place.z <= 0) return;
	float under = water.x - s.position.y; float2 d = s.position.xz - place.xy; d = abs(float2(d.x * water.w - d.y * water.z, d.x * water.z + d.y * water.w)) - place.zw;
	[branch] if (under < -0.35 || max(d.x, d.y) > 0) return;
	float wet = smoothstep(-0.05 - 0.25 * Noise(s.position.xz * 0.8), 0.02, under);
	s.color *= lerp(1, 0.6, wet * s.porous); s.roughness = lerp(s.roughness, min(s.roughness, 0.3), wet * (1 - s.soak * 0.6)); s.shelter = max(s.shelter, saturate(under * 20));
	[branch] if (under > 0 && !s.secondary)
	{
		float light = saturate(under * 4) * exp(-under * 0.3) * Detail(0.6) * saturate(water.y * 5) * saturate(s.up.y * 0.6 + 0.4);
		[branch] if (light > 0.005) { float2 p = s.position.xz * 1.3 / (1 + under * 0.12) + s.position.y * 0.3; s.color *= 1 + (AraDance(p) - 0.28) * 1.5 * light; }
	}
}

inline void AraWeather(inout AraSurface s, float4x4 m, float amount)
{
	float4 sky = AraGlobal(32);
	float wet = sky.y * amount, pools = sky.z * amount, snow = sky.w * amount;
	[branch] if (wet + pools + snow <= 0.001) return;
	float open = saturate(1 - s.shelter);
	[branch] if (!s.secondary) open *= 1 - AraShelter(s.position, s.up);
	open *= smoothstep(0.3, 0.65, AraOpen(s.position, s.up)); // neither falls into caves and dug rooms
	float flat_ground = smoothstep(0.93, 0.995, s.up.y);
	float faces_up = saturate(s.up.y * 0.7 + 0.5);
	wet *= open * faces_up;
	// Standing water gathers in broad dips, never as polka dots.
	float pool = 0;
	[branch] if (pools > 0 && flat_ground > 0)
	{
		float2 p = s.position.xz;
		float dip = Fbm(p * 0.16, 3) * 0.75 + Noise(p * 0.9) * 0.25 + s.puddle * 0.6;
		float edge = 1 - pools * 0.62;
		pool = smoothstep(edge - 0.02, edge + 0.1, dip) * flat_ground * open * (s.puddle > -0.99 ? 1 : 0);
	}
	float film = saturate(max(wet, pool));
	s.color *= lerp(1, lerp(0.95, 0.55, s.porous), film);
	s.color = lerp(s.color, pow(max(s.color, 1e-4), 1.08), film * s.porous);
	s.roughness = lerp(s.roughness, min(s.roughness, lerp(lerp(0.1, 0.27, s.porous * s.porous), 0.68, s.soak)), wet);
	float filled = wet * (0.35 + 0.3 * flat_ground) * (1 - 0.8 * s.soak); // the film fills the gaps between grains
	s.normal = normalize(lerp(s.normal, s.up, filled));
	ara_unseen *= sqr((1 - filled) * (1 - pool));
	[branch] if (wet > 0.05 && s.porous < 0.3 && s.roughness < 0.6 && !s.secondary)
	{
		ara_beads = AraBeads(s, m, wet) * saturate(1.5 - s.porous * 5);
		s.normal = normalize(s.normal + ara_beads);
	}
	[branch] if (pool > 0.001)
	{
		s.roughness = lerp(s.roughness, 0.035, pool);
		s.reflectance = lerp(s.reflectance, 0.02, pool);
		s.metalness *= 1 - pool;
		s.occlusion = lerp(s.occlusion, 1, pool); // the gaps between stones are below the water. They would hide what it mirrors
		float3 n = s.up;
		[branch] if (!s.secondary)
		{
			float fade = saturate(1.4 - s.distance / 30);
			float2 r = 0;
			[branch] if (sky.x >= 0 && AraGlobal(33).x > 0 && fade > 0) r = AraRipples(s.position.xz, AraGlobal(33).x) * fade * 0.45;
			// Wind shivers across open water
			float2 q = s.position.xz * 2.2 + Wind().xz * Time() * 0.35;
			r += (float2(Noise(q), Noise(q + 31.7)) - 0.5) * 0.05 * saturate(length(Wind().xz) * 0.1) * Detail(0.4);
			n = normalize(s.up + float3(r.x, 0, r.y));
		}
		s.normal = normalize(lerp(s.normal, n, pool));
	}
	[branch] if (snow > 0)
	{
		float lies = s.up.y + (Fbm(s.position * 0.7, 3) - 0.5) * 0.7 + (s.normal.y - s.up.y) * 0.5;
		float cover = smoothstep(1 - snow, 1.12 - snow * 0.75, lies) * open;
		s.color = lerp(s.color, float3(0.82, 0.86, 0.92), cover);
		s.roughness = lerp(s.roughness, 0.62, cover);
		s.metalness *= 1 - cover; s.occlusion = lerp(s.occlusion, 1, cover);
		s.normal = normalize(lerp(s.normal, NoiseNormal(s.up, s.position, 9, 0.12), cover));
	}
}

// ---- called from the renderer's shaders
void AraApply(ShaderMaterial material, float4x4 m, uint object, float3 P, float3 V, float distance, float3 facing, float2 uv, float3 px, float3 py, float2 ux, float2 uy, int kind,
	inout half4 color, inout half4 surface, inout float3 normal, inout half3 emissive)
{
	const uint4 data = material.userdata;
	[branch] if (data.z == 0 || kind == 2) return;
	ara_buffer = int(data.z) - 1;
	ara_block = ARA_GLOBALS + data.y * ARA_BLOCK;
	ara_px = px; ara_py = py; ara_at = P;
	ara_uv = uv; ara_ux = ux; ara_uy = uy; ara_tint = material.GetBaseColor();
	ara_sampler = bindless_samplers[NonUniformResourceIndex(descriptor_index(material.sampler_descriptor))];
	AraSurface s;
	s.local = P; s.local_up = facing;
#if ARA_SURFACE_FUNCTIONS
	[branch] if (data.x)
	{
		ara_object = object;
		ara_axes = float3x3(normalize(float3(m[0].x, m[1].x, m[2].x)), normalize(float3(m[0].y, m[1].y, m[2].y)), normalize(float3(m[0].z, m[1].z, m[2].z)));
		s.local = ToLocal(P - float3(m[0].w, m[1].w, m[2].w)); s.local_up = ToLocal(facing);
	}
#endif
	s.position = P; s.view = V; s.up = facing; s.uv = uv; s.distance = distance; 
#ifdef ARA_EVERY_SURFACE
	s.secondary = true;
#else
	s.secondary = kind == 1;
#endif
	s.color = color.rgb; s.alpha = color.a; s.normal = normal;
	s.occlusion = AraBuffer().Load<float>(ara_block + 164) > 0 ? surface.r : 1; s.roughness = surface.g; s.metalness = surface.b; s.reflectance = surface.a;
	s.emissive = emissive;
	s.porous = 1 - surface.b; s.soak = 0; s.puddle = 0; s.shelter = 0;
#if ARA_SURFACE_FUNCTIONS
	[branch] if (data.x) AraCall(data.x, s);
#endif
#ifndef ARA_PICTURE // taken dry, once
	float weathering = AraBuffer().Load<float>(ara_block + 160);
	[branch] if (ARA_RICH && weathering > 0) { AraShallows(s); AraWeather(s, m, weathering); }
#endif
	s.roughness = sqrt(sqrt(saturate(pow(max(0, s.roughness), 4) + min(2 * ara_unseen, 0.2))));
	color = half4(s.color, s.alpha);
	surface = half4(s.occlusion, s.roughness, s.metalness, s.reflectance);
	normal = s.normal;
	emissive = s.emissive;
}

void AraMove(ShaderMaterial material, inout float3 position, inout float3 normal, inout float2 uv, inout half4 color, float sway, int previous)
{
#if ARA_SURFACE_FUNCTIONS
	const uint4 data = material.userdata;
	[branch] if (data.z == 0 || data.x == 0) return;
	ara_buffer = int(data.z) - 1;
	ara_block = ARA_GLOBALS + data.y * ARA_BLOCK;
	AraVertex v;
	v.position = position; v.normal = normal; v.uv = uv; v.color = color; v.sway = sway;
	v.time = Time() - (previous ? AraGlobal(33).z : 0);
	AraCallVertex(data.x, v);
	position = v.position; normal = v.normal; uv = v.uv; color = half4(v.color);
#endif
}
void AraMovePoint(ShaderMaterial material, inout float3 position, float sway, int previous)
{
	float3 normal = float3(0, 1, 0);
	float2 uv = 0;
	half4 color = 1;
	AraMove(material, position, normal, uv, color, sway, previous);
}
#endif
