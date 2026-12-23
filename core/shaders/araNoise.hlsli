#ifndef ARA_NOISE_HLSLI
#define ARA_NOISE_HLSLI
// Noise that repeats, for textures that are drawn once. p runs from 0 to 1 over the texture, with so many cells on each side.

uint3 AraHash(int3 cell, int cells)
{
	uint3 q = uint3((cell % cells + cells) % cells) * uint3(1597334677u, 3812015801u, 2798796415u);
	uint3 h = (q.x ^ q.y ^ q.z ^ uint(cells) * 668265263u) * uint3(1597334677u, 3812015801u, 2798796415u);
	h = (h ^ (h >> 15)) * 2246822519u; return h ^ (h >> 13);
}

// Distance to the nearest of the points scattered one in each cell, in cells
float AraCells(float3 p, int cells)
{
	p *= cells; int3 c = floor(p); float near = 4;
	for (int i = 0; i < 27; ++i)
	{
		int3 n = c + int3(i % 3, i / 3 % 3, i / 9) - 1;
		float3 v = n + (AraHash(n, cells) & 0xffff) / 65536.0 - p;
		near = min(near, dot(v, v));
	}
	return sqrt(near);
}

// Smooth waves about -1 to 1
float AraWaves(float3 p, int cells)
{
	p *= cells; int3 c = floor(p); float3 f = p - c, u = f * f * f * (f * (f * 6 - 15) + 10); float sum = 0;
	for (int i = 0; i < 8; ++i)
	{
		int3 o = int3(i & 1, i >> 1 & 1, i >> 2);
		float3 g = (AraHash(c + o, cells) & 0xffff) / 32768.0 - 1, w = lerp(1 - u, u, o);
		sum += dot(g, f - o) * w.x * w.y * w.z;
	}
	return sum * 1.3;
}

float AraFbm(float3 p, int cells, int octaves)
{
	float sum = 0, k = 1, all = 0;
	for (int i = 0; i < octaves; ++i) { sum += AraWaves(p + i * 0.37, cells) * k; all += k; k *= 0.5; cells *= 2; }
	return sum / all * 1.4;
}

// Round heaps of three sizes, 0 in the folds to 1 at the tops
float AraHeaps(float3 p, int cells)
{
	float sum = 0, k = 0.6;
	for (int i = 0; i < 3; ++i) { float d = AraCells(p, cells); sum += k * saturate(1 - d * d * 1.1); k *= 0.45; cells *= 2; }
	return saturate((sum / (0.6 * (1 + 0.45 + 0.2025)) - 0.38) / 0.52);
}
#endif
