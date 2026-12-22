namespace Ara;

/// <summary>Rain that runs down a landscape, takes soil along and drops it where it slows: gullies, ridges and fans instead of round noise hills.</summary>
static class Erosion
{
    const int Block = 128, Reach = 60, Brush = 3;

    /// <summary>drops per square of the grid. Heights change in place; the same seed always gives the same land.</summary>
    public static void Run(float[] h, int side, float cell, float drops, ulong seed)
    {
        var brush = new List<(int x, int y, float w)>(); float total = 0;
        for (int y = -Brush; y <= Brush; ++y) for (int x = -Brush; x <= Brush; ++x) { float w = Brush - MathF.Sqrt(x * x + y * y); if (w > 0) { brush.Add((x, y, w)); total += w; } }
        var spots = brush.Select(b => (b.y * side + b.x, b.w / total)).ToArray();
        int blocks = (side - 1 + Block - 1) / Block, rounds = Math.Max(1, (int)MathF.Ceiling(drops * 8)), each = (int)(Block * Block * drops / rounds);
        // Drops stay near the block they fell on, so blocks that are not neighbours can run at the same time without touching.
        for (int round = 0; round < rounds; ++round) for (int colour = 0; colour < 4; ++colour)
        {
            int r = round, c = colour; App.Busy("Carving the land", (round * 4 + colour) / (rounds * 4f));
            Parallel.For(0, (blocks + 1) / 2 * ((blocks + 1) / 2), k =>
            {
                int bx = k % ((blocks + 1) / 2) * 2 + c % 2, by = k / ((blocks + 1) / 2) * 2 + c / 2; if (bx >= blocks || by >= blocks) return;
                var rng = new Rng(seed * 7919 + (ulong)(by * blocks + bx) * 31 + (ulong)r * 1000003);
                for (int i = 0; i < each; ++i) Drop(h, side, cell, spots, (bx + rng.Value) * Block, (by + rng.Value) * Block, bx * Block - Reach, by * Block - Reach, (bx + 1) * Block + Reach, (by + 1) * Block + Reach);
            });
        }
    }

    static void Drop(float[] h, int side, float cell, (int, float)[] spots, float x, float y, int x0, int y0, int x1, int y1)
    {
        x0 = Math.Max(x0, Brush + 1); y0 = Math.Max(y0, Brush + 1); x1 = Math.Min(x1, side - Brush - 3); y1 = Math.Min(y1, side - Brush - 3);
        float dx = 0, dy = 0, speed = 1, water = 1, load = 0;
        for (int step = 0; step < 56; ++step)
        {
            if (x < x0 || y < y0 || x >= x1 || y >= y1) return;
            int ix = (int)x, iy = (int)y, k = iy * side + ix; float u = x - ix, v = y - iy;
            float a = h[k], b = h[k + 1], c = h[k + side], d = h[k + side + 1];
            float gx = (b - a) * (1 - v) + (d - c) * v, gy = (c - a) * (1 - u) + (d - b) * u, here = (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v;
            dx = dx * .08f - gx * .92f; dy = dy * .08f - gy * .92f;
            float l = MathF.Sqrt(dx * dx + dy * dy); if (l < 1e-6f) return;
            dx /= l; dy /= l; x += dx; y += dy;
            if (x < x0 || y < y0 || x >= x1 || y >= y1) return;
            int jx = (int)x, jy = (int)y, j = jy * side + jx; float s = x - jx, t = y - jy;
            float there = (h[j] * (1 - s) + h[j + 1] * s) * (1 - t) + (h[j + side] * (1 - s) + h[j + side + 1] * s) * t, fall = there - here;
            float can = MathF.Max(-fall / cell, .012f) * speed * water * 5 * cell;
            if (load > can || fall > 0)
            {
                float drop = fall > 0 ? MathF.Min(fall, load) : (load - can) * .3f; load -= drop;
                h[k] += drop * (1 - u) * (1 - v); h[k + 1] += drop * u * (1 - v); h[k + side] += drop * (1 - u) * v; h[k + side + 1] += drop * u * v;
            }
            else
            {
                float take = MathF.Min(MathF.Min((can - load) * .3f, -fall), .12f * cell); load += take; // bare rock gives way slowly, however steep it is
                foreach (var (o, w) in spots) h[k + o] -= take * w;
            }
            speed = MathF.Min(6, MathF.Sqrt(MathF.Max(.01f, speed * speed - fall / cell * 4))); water *= .982f;
        }
    }
}
