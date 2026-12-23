namespace Ara;

/// <summary>
/// Texture synthesis, for Scan.Grow. A photo of a surface becomes a picture of any size whose edges meet: parts of the photo are laid over each other where they agree most, cut along the line on which nobody sees
/// the change, and what is left of a step in colour is spread around it. Relief, gloss and the shade in the joints follow from the picture.
/// </summary>
static class Synthesis
{
    /// <summary>A picture in floats. Colours as the eye spaces them, not linear.</summary>
    public sealed class Plane(int w, int h)
    {
        public readonly int W = w, H = h; public readonly Vector3[] At = new Vector3[w * h];
        public Vector3 this[int x, int y] { get => At[y * W + x]; set => At[y * W + x] = value; }
    }

    /// <summary>photo as one square of size by size, a power of two. even takes away light that falls from one side, 0 to 1. scale says how many pixels of the result one of the photo became.</summary>
    public static Plane Grow(Plane photo, int size, int seed, float even, out Vector2 scale)
    {
        if (even > 0) Even(photo, even);
        // What repeats, like bricks, has to fit into the square a whole number of times
        var period = new Vector2(Period(photo, true), Period(photo, false)); scale = Vector2.One;
        for (int k = 0; k < 2; ++k) if (period[k] > 0) scale[k] = size / (MathF.Max(1, MathF.Round(size / period[k])) * period[k]);
        if (scale != Vector2.One) photo = Resized(photo, (int)(photo.W * scale.X), (int)(photo.H * scale.Y));
        var grid = new Vector2(period.X > 0 ? size / MathF.Max(1, MathF.Round(size / period.X)) : 0, period.Y > 0 ? size / MathF.Max(1, MathF.Round(size / period.Y)) : 0);
        return Healed(photo, Lay(photo, size, new Random(seed), grid), size);
    }

    /// <summary>Photos are brighter on one side. Divides by what stays after a wide blur.</summary>
    static void Even(Plane p, float amount)
    {
        const int n = 64; var small = Resized(p, n, n); var mean = Vector3.Zero; foreach (var c in small.At) mean += c / small.At.Length; float reach = 11; var kernel = Enumerable.Range(-32, 65).Select(i => MathF.Exp(-i * i / (2 * reach * reach))).ToArray();
        for (int pass = 0; pass < 2; ++pass)
        {
            var from = (Vector3[])small.At.Clone();
            for (int y = 0; y < n; ++y) for (int x = 0; x < n; ++x)
                {
                    var sum = Vector3.Zero; float all = 0;
                    for (int i = -32; i <= 32; ++i) { int a = (pass == 0 ? x : y) + i; if (a < 0 || a >= n) continue; sum += from[pass == 0 ? y * n + a : a * n + x] * kernel[i + 32]; all += kernel[i + 32]; }
                    small[x, y] = sum / all;
                }
        }
        Parallel.For(0, p.H, y => { for (int x = 0; x < p.W; ++x) p[x, y] = Vector3.Clamp(p[x, y] * Vector3.Lerp(Vector3.One, mean / Vector3.Max(new(.02f), Smooth(small, (x + .5f) / p.W * n - .5f, (y + .5f) / p.H * n - .5f)), amount), Vector3.Zero, Vector3.One); });
    }
    static Vector3 Smooth(Plane p, float x, float y)
    {
        x = Math.Clamp(x, 0, p.W - 1); y = Math.Clamp(y, 0, p.H - 1); int i = Math.Min((int)x, p.W - 2), j = Math.Min((int)y, p.H - 2); x -= i; y -= j;
        return Vector3.Lerp(Vector3.Lerp(p[i, j], p[i + 1, j], x), Vector3.Lerp(p[i, j + 1], p[i + 1, j + 1], x), y);
    }
    /// <summary>Another size: averages what falls together, and curves through what lies apart.</summary>
    public static Plane Resized(Plane p, int w, int h)
    {
        static Plane Along(Plane p, int to)
        {
            var r = new Plane(p.H, to); float step = (float)p.W / to, wide = MathF.Max(1, step); // turned, so twice gives the picture again
            Parallel.For(0, p.H, y =>
            {
                for (int x = 0; x < to; ++x)
                {
                    float at = (x + .5f) * step - .5f, all = 0; var sum = Vector3.Zero;
                    for (int i = (int)MathF.Ceiling(at - 2 * wide); i <= at + 2 * wide; ++i)
                    {
                        float d = MathF.Abs(i - at) / wide, k = d < 1 ? 1 + d * d * (1.5f * d - 2.5f) : d < 2 ? 2 + d * (-4 + d * (2.5f - .5f * d)) : 0;
                        sum += p[Math.Clamp(i, 0, p.W - 1), y] * k; all += k;
                    }
                    r[y, x] = Vector3.Clamp(sum / all, Vector3.Zero, Vector3.One);
                }
            });
            return r;
        }
        return Along(Along(p, w), h);
    }
    static float Grey(Vector3 c) => c.X * .3f + c.Y * .59f + c.Z * .11f;

    /// <summary>After how many pixels the picture looks the same again to the side or upwards. 0 if it does not.</summary>
    static float Period(Plane p, bool across)
    {
        int length = across ? p.W : p.H, most = length * 6 / 10, rows = Math.Min(across ? p.H : p.W, 400), near = length / 16; float per = (across ? p.H : p.W) / (float)rows; var line = new Vector3[rows][];
        Parallel.For(0, rows, r => // in colour, for mortar is often as bright as its bricks, and without what changes slowly
        {
            int at = (int)((r + .5f) * per); var c = new Vector3[length + 1]; var l = line[r] = new Vector3[length]; for (int i = 0; i < length; ++i) c[i + 1] = c[i] + (l[i] = across ? p[i, at] : p[at, i]);
            for (int i = 0; i < length; ++i) { int a = Math.Max(0, i - near), b = Math.Min(length, i + near + 1); l[i] -= (c[b] - c[a]) / (b - a); }
        });
        var alike = new float[most];
        Parallel.For(0, most, d =>
        {
            float ab = 0, aa = 0, bb = 0; foreach (var l in line) for (int i = 0; i + d < length; i += 2) { ab += Vector3.Dot(l[i], l[i + d]); aa += l[i].LengthSquared(); bb += l[i + d].LengthSquared(); }
            alike[d] = ab / MathF.Sqrt(aa * bb + 1e-9f);
        });
        // The strongest summit after the first valley, then the last of its repeats, which tells the length most exactly
        int valley = 1; while (valley < most - 1 && alike[valley] > .15f) ++valley; if (valley >= most - 2) return 0;
        int best = 0; for (int d = Math.Max(valley, 8); d < most - 1; ++d) if (alike[d] > .3f && alike[d] >= alike[d - 1] && alike[d] >= alike[d + 1] && (best == 0 || alike[d] > alike[best] + .06f)) best = d;
        if (best == 0) return 0; float found = best;
        for (int k = 2; best * k < most - 2; ++k)
        {
            int around = (int)(found * k), reach = Math.Max(2, best / 10), top = around; for (int d = Math.Max(1, around - reach); d <= Math.Min(most - 2, around + reach); ++d) if (alike[d] > alike[top]) top = d;
            if (alike[top] < .25f) break; found = top / (float)k;
        }
        return found;
    }

    /// <summary>For each pixel of the result the one of the photo it comes from, as y * width + x. grid is the length of what repeats, which every part has to keep to.</summary>
    static int[] Lay(Plane photo, int size, Random random, Vector2 grid)
    {
        int least = Math.Min(photo.W, photo.H), across = Math.Max(2, (int)MathF.Round(size / (Math.Clamp(least * .42f, 48, size * .75f) * .75f))), step = size / across, over = Math.Max(12, step / 3);
        while (size / across + over + 2 > least) over = Math.Max(4, over * 3 / 4);
        int[] line = [.. Enumerable.Range(0, across + 1).Select(i => i * size / across)]; int coarse = 1; while (coarse * 2 <= (step + over) / 36) coarse *= 2;
        int sw = photo.W / coarse, sh = photo.H / coarse; var small = new Plane(sw, sh); Parallel.For(0, sh, y => { for (int x = 0; x < sw; ++x) { var c = Vector3.Zero; for (int j = 0; j < coarse; ++j) for (int i = 0; i < coarse; ++i) c += photo[x * coarse + i, y * coarse + j]; small[x, y] = c / (coarse * coarse); } });
        var used = new float[sw * sh]; var phase = Vector2.Zero; var from = new int[size * size]; var made = new Vector3[size * size]; Array.Fill(from, -1);
        for (int row = 0; row < across; ++row) for (int column = 0; column < across; ++column)
            {
                int left = line[column], top = line[row], w = line[column + 1] - left + over, h = line[row + 1] - top + over; int Place(int x, int y) => (top + y) % size * size + (left + x) % size;
                bool l = column > 0, t = row > 0, r = column == across - 1, b = row == across - 1;
                var (ox, oy) = row + column == 0 ? (random.Next(photo.W - w), random.Next(photo.H - h)) : Fitting();
                if (row + column == 0) phase = new(ox, oy);
                // What is there already stays on its side of each cut
                var cl = l ? Cut(h, y => x => Off(x, y)) : null; var ct = t ? Cut(w, x => y => Off(x, y)) : null; var cr = r ? Cut(h, y => x => Off(w - over + x, y)) : null; var cb = b ? Cut(w, x => y => Off(x, h - over + y)) : null;
                Parallel.For(0, h, y =>
                {
                    for (int x = 0; x < w; ++x)
                    {
                        if (cl != null && x < cl[y] || ct != null && y < ct[x] || cr != null && x >= w - over + cr[y] || cb != null && y >= h - over + cb[x]) continue;
                        int at = Place(x, y), of = (oy + y) * photo.W + ox + x; from[at] = of; made[at] = photo.At[of];
                    }
                });
                for (int y = oy / coarse; y < Math.Min(sh, (oy + h) / coarse); ++y) for (int x = ox / coarse; x < Math.Min(sw, (ox + w) / coarse); ++x) used[y * sw + x] += 1;

                float Off(int x, int y) { var d = made[Place(x, y)] - photo[ox + x, oy + y]; return Vector3.Dot(d, d) + .0004f; }
                int[] Cut(int length, Func<int, Func<int, float>> along) // the cheapest way from one end to the other through a strip as wide as the overlap
                {
                    var cost = new float[length][]; var way = new int[length]; for (int i = 0; i < length; ++i) { var off = along(i); cost[i] = new float[over]; for (int k = 0; k < over; ++k) cost[i][k] = off(k); }
                    for (int i = 1; i < length; ++i) for (int k = 0; k < over; ++k) cost[i][k] += MathF.Min(cost[i - 1][k], MathF.Min(k > 0 ? cost[i - 1][k - 1] : float.MaxValue, k < over - 1 ? cost[i - 1][k + 1] : float.MaxValue));
                    way[^1] = Array.IndexOf(cost[^1], cost[^1].Min());
                    for (int i = length - 2; i >= 0; --i) { int k = way[i + 1]; way[i] = k; if (k > 0 && cost[i][k - 1] < cost[i][way[i]]) way[i] = k - 1; if (k < over - 1 && cost[i][k + 1] < cost[i][way[i]]) way[i] = k + 1; }
                    return way;
                }
                float Astray(int x, int y) // more than 1 for what does not go on with the pattern
                {
                    float sum = 1; for (int k = 0; k < 2; ++k) if (grid[k] > 0) { float d = ((k == 0 ? x - left : y - top) - phase[k]) / grid[k]; d = (d - MathF.Round(d)) / .05f; sum += 3 * MathF.Min(1, d * d); }
                    return sum;
                }
                (int, int) Fitting()
                {
                    // Look everywhere in a small picture first, then around the best places in the whole one
                    int cw = w / coarse, ch = h / coarse; var want = new List<(int x, int y, Vector3 c)>();
                    for (int y = 0; y < ch; ++y) for (int x = 0; x < cw; ++x)
                        {
                            var sum = Vector3.Zero; bool whole = true;
                            for (int j = 0; j < coarse && whole; ++j) for (int i = 0; i < coarse; ++i) { int at = Place(x * coarse + i, y * coarse + j); if (from[at] < 0) { whole = false; break; } sum += made[at]; }
                            if (whole) want.Add((x, y, sum / (coarse * coarse)));
                        }
                    int nx = (photo.W - w) / coarse, ny = (photo.H - h) / coarse; var cost = new float[(nx + 1) * (ny + 1)]; var luck = new float[cost.Length]; for (int i = 0; i < luck.Length; ++i) luck[i] = 1 + .12f * random.NextSingle();
                    var often = new float[(sw + 1) * (sh + 1)]; for (int y = 0; y < sh; ++y) for (int x = 0; x < sw; ++x) often[(y + 1) * (sw + 1) + x + 1] = used[y * sw + x] + often[y * (sw + 1) + x + 1] + often[(y + 1) * (sw + 1) + x] - often[y * (sw + 1) + x];
                    Parallel.For(0, ny + 1, y =>
                    {
                        for (int x = 0; x <= nx; ++x)
                        {
                            float sum = 0; foreach (var (i, j, c) in want) { var d = small[x + i, y + j] - c; sum += Vector3.Dot(d, d); }
                            float again = (often[(y + ch) * (sw + 1) + x + cw] - often[y * (sw + 1) + x + cw] - often[(y + ch) * (sw + 1) + x] + often[y * (sw + 1) + x]) / (cw * ch);
                            cost[y * (nx + 1) + x] = (sum / want.Count + .0002f) * (1 + .8f * again) * luck[y * (nx + 1) + x] * Astray(x * coarse, y * coarse);
                        }
                    });
                    var starts = new List<int>(); foreach (var i in Enumerable.Range(0, cost.Length).OrderBy(i => cost[i])) { if (starts.TrueForAll(s => Math.Abs(s % (nx + 1) - i % (nx + 1)) + Math.Abs(s / (nx + 1) - i / (nx + 1)) > 2)) starts.Add(i); if (starts.Count == 6) break; }
                    int skip = Math.Max(1, coarse / 3); var points = new List<(int x, int y, Vector3 c)>(); for (int y = 0; y < h; y += skip) for (int x = 0; x < w; x += skip) { int at = Place(x, y); if (from[at] >= 0) points.Add((x, y, made[at])); }
                    float Exact(int x, int y) { float sum = 0; foreach (var (i, j, c) in points) { var d = photo[x + i, y + j] - c; sum += Vector3.Dot(d, d); } return sum / points.Count + .0002f; }
                    var tries = starts.SelectMany(s => { int x = s % (nx + 1) * coarse, y = s / (nx + 1) * coarse, reach = coarse, hop = Math.Max(1, coarse / 4); return from j in Enumerable.Range(-reach / hop, 2 * (reach / hop) + 1) from i in Enumerable.Range(-reach / hop, 2 * (reach / hop) + 1) select (x: Math.Clamp(x + i * hop, 0, photo.W - w), y: Math.Clamp(y + j * hop, 0, photo.H - h), k: cost[s] / (cost[starts[0]] + 1e-6f)); }).Distinct().ToArray();
                    var best = tries.AsParallel().Select(t => (t.x, t.y, off: Exact(t.x, t.y) * MathF.Sqrt(t.k) * Astray(t.x, t.y))).MinBy(t => t.off); int fine = Math.Max(1, coarse / 4) - 1;
                    if (fine > 0) { var near = (from j in Enumerable.Range(-fine, 2 * fine + 1) from i in Enumerable.Range(-fine, 2 * fine + 1) select (x: Math.Clamp(best.x + i, 0, photo.W - w), y: Math.Clamp(best.y + j, 0, photo.H - h))).Distinct().ToArray(); best = near.AsParallel().Select(t => (t.x, t.y, off: Exact(t.x, t.y) * Astray(t.x, t.y))).MinBy(t => t.off); }
                    return (best.x, best.y);
                }
            }
        return from;
    }

    /// <summary>Puts the picture together from its differences between neighbours, so that a step along a cut is spread over its surroundings.</summary>
    static Plane Healed(Plane photo, int[] from, int size)
    {
        const float hold = 1f / (48 * 48); var result = new Plane(size, size); var aim = new Vector3[size * size];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; ++x)
            {
                int p = from[y * size + x]; var c = photo.At[p]; var sum = c * hold;
                Toward(x + 1, y, 1, 0); Toward(x - 1, y, -1, 0); Toward(x, y + 1, 0, 1); Toward(x, y - 1, 0, -1); aim[y * size + x] = sum;
                void Toward(int nx, int ny, int dx, int dy)
                {
                    int q = from[(ny & size - 1) * size + (nx & size - 1)], px = p % photo.W, py = p / photo.W, qx = q % photo.W, qy = q / photo.W;
                    if (qx == px + dx && qy == py + dy) { sum += c - photo.At[q]; return; }
                    sum += (c - photo[Math.Clamp(px + dx, 0, photo.W - 1), Math.Clamp(py + dy, 0, photo.H - 1)] + photo[Math.Clamp(qx - dx, 0, photo.W - 1), Math.Clamp(qy - dy, 0, photo.H - 1)] - photo.At[q]) / 2;
                }
            }
        });
        var one = Waves.Filter(size, i => new(aim[i].X, aim[i].Y), Solve); var two = Waves.Filter(size, i => new(aim[i].Z, 0), Solve);
        Parallel.For(0, size * size, i => result.At[i] = Vector3.Clamp(new(one[i].X, one[i].Y, two[i].X), Vector3.Zero, Vector3.One)); return result;
        float Solve(float u, float v) => 1 / (4 - 2 * MathF.Cos(MathF.Tau * u / size) - 2 * MathF.Cos(MathF.Tau * v / size) + hold);
    }

    /// <summary>Height from colour, 0 to 1. Where pieces of one colour lie apart in a ground of another, like bricks in mortar or leaves on sand, they stand out. Else what is dark lies deep.
    /// Wide shapes count more than grain, and what reaches over the whole picture is stain, not shape.</summary>
    public static float[] Relief(Plane p)
    {
        int n = p.W; float low = 5; var h = Waves.Filter(n, i => new(Grey(p.At[i]), 0), (u, v) => { float f = MathF.Sqrt(u * u + v * v); return f == 0 ? 0 : MathF.Pow(f, -.55f) / (1 + MathF.Pow(low / f, 4)); });
        var sorted = new float[Math.Min(65536, n * n)]; for (int i = 0; i < sorted.Length; ++i) sorted[i] = h[(int)((long)i * n * n / sorted.Length)].X; Array.Sort(sorted); float a = sorted[sorted.Length / 200], b = sorted[^(sorted.Length / 200)];
        var pieces = Pieces(p); return [.. h.AsParallel().AsOrdered().Select((v, i) => { float shade = Math.Clamp((v.X - a) / MathF.Max(b - a, 1e-6f), 0, 1); return pieces == null ? shade : pieces[i] * .72f + shade * .28f; })];
    }
    /// <summary>1 on the pieces, 0 on the ground between them, or null where a picture has no two colours of that kind.</summary>
    static float[]? Pieces(Plane p)
    {
        int n = p.W, m = Math.Min(n, 512), s = n / m; Vector2 Tint(Vector3 c) => new Vector2(c.X - c.Y, c.Z - (c.X + c.Y) / 2) / (Grey(c) + .1f);
        var small = new Vector2[m * m]; Parallel.For(0, m, y => { for (int x = 0; x < m; ++x) { var c = Vector3.Zero; for (int j = 0; j < s; ++j) for (int i = 0; i < s; ++i) c += p[x * s + i, y * s + j]; small[y * m + x] = Tint(c / (s * s)); } });
        var mean = Vector2.Zero; foreach (var c in small) mean += c / small.Length; float xx = 0, xy = 0, yy = 0; foreach (var c in small) { var d = c - mean; xx += d.X * d.X; xy += d.X * d.Y; yy += d.Y * d.Y; }
        var (sin, cos) = MathF.SinCos(MathF.Atan2(2 * xy, xx - yy) / 2); var axis = new Vector2(cos, sin); var along = small.Select(c => Vector2.Dot(c - mean, axis)).ToArray();
        // The cut that leaves the least difference on both of its sides
        var sorted = along.Order().ToArray(); double all = 0, sum = 0, best = 0; foreach (var v in sorted) all += v; float total = sorted.Sum(v => v * v), cut = 0, low = 0, high = 0;
        for (int i = 1; i < sorted.Length; ++i) { sum += sorted[i - 1]; double a = sum / i, b = (all - sum) / (sorted.Length - i), between = (double)i * (sorted.Length - i) / sorted.Length * (b - a) * (b - a); if (between > best) (best, cut, low, high) = (between, sorted[i], (float)a, (float)b); }
        if (best < .72 * total || high - low < .15f) return null;
        // The ground hangs together, the pieces do not
        float Largest(bool above)
        {
            var seen = new bool[m * m]; var next = new Stack<int>(); int count = 0, most = 0; for (int i = 0; i < seen.Length; ++i) { if (along[i] >= cut == above) ++count; else seen[i] = true; }
            for (int i = 0; i < seen.Length; ++i)
            {
                if (seen[i]) continue; int size = 0; seen[i] = true; next.Push(i);
                while (next.TryPop(out int at)) { ++size; int x = at % m, y = at / m; foreach (var q in (int[])[y * m + (x + 1) % m, y * m + (x + m - 1) % m, (y + 1) % m * m + x, (y + m - 1) % m * m + x]) if (!seen[q]) { seen[q] = true; next.Push(q); } }
                most = Math.Max(most, size);
            }
            return most / MathF.Max(1, count);
        }
        float up = Largest(true), down = Largest(false); if (MathF.Max(up, down) < .5f || MathF.Min(up, down) > .4f) return null;
        float sign = down > up ? 1 : -1, wide = (high - low) * .6f; return [.. Waves.Filter(n, i => new(Math.Clamp(sign * (Vector2.Dot(Tint(p.At[i]) - mean, axis) - cut) / wide + .5f, 0, 1), 0), (u, v) => MathF.Exp(-2 * MathF.PI * MathF.PI * 2.5f * (u * u + v * v) / ((float)n * n))).AsParallel().AsOrdered().Select(v => v.X)];
    }
    /// <summary>How far each point lies below its surroundings, as wide as reach pixels. Negative on what stands out.</summary>
    public static float[] Sunken(float[] height, int n, float reach) => [.. Waves.Filter(n, i => new(height[i], 0), (u, v) => MathF.Exp(-2 * MathF.PI * MathF.PI * reach * reach * (u * u + v * v) / ((float)n * n)) - 1).AsParallel().AsOrdered().Select(v => v.X)];

    /// <summary>The fast Fourier transform, for squares whose edges meet.</summary>
    static class Waves
    {
        /// <summary>Two pictures at once, one in X and one in Y, each wave of them multiplied by what filter says for its count across and up.</summary>
        public static Vector2[] Filter(int n, Func<int, Vector2> pixel, Func<float, float, float> filter)
        {
            var a = new Vector2[n * n]; Parallel.For(0, n, y => { for (int x = 0; x < n; ++x) a[y * n + x] = pixel(y * n + x); });
            a = Turned(Rows(a, n, false), n); a = Rows(a, n, false);
            Parallel.For(0, n, y => { float v = y <= n / 2 ? y : y - n; for (int x = 0; x < n; ++x) a[y * n + x] *= filter(x <= n / 2 ? x : x - n, v) / ((float)n * n); });
            return Rows(Turned(Rows(a, n, true), n), n, true);
        }
        static Vector2[] Turned(Vector2[] a, int n) { var b = new Vector2[n * n]; Parallel.For(0, n, y => { for (int x = 0; x < n; ++x) b[y * n + x] = a[x * n + y]; }); return b; }
        static Vector2[] Rows(Vector2[] a, int n, bool back)
        {
            int bits = System.Numerics.BitOperations.Log2((uint)n); var turn = new Vector2[n / 2]; for (int i = 0; i < turn.Length; ++i) { var (s, c) = MathF.SinCos(MathF.Tau * i / n); turn[i] = new(c, back ? s : -s); }
            Parallel.For(0, n, y =>
            {
                var r = a.AsSpan(y * n, n);
                for (int i = 1, j = 0; i < n; ++i) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) (r[i], r[j]) = (r[j], r[i]); }
                for (int half = 1; half < n; half *= 2) for (int i = 0; i < n; i += 2 * half) for (int k = 0; k < half; ++k)
                        {
                            var t = turn[k * (n / (2 * half))]; var q = r[i + k + half]; q = new(q.X * t.X - q.Y * t.Y, q.X * t.Y + q.Y * t.X); var p = r[i + k]; r[i + k] = p + q; r[i + k + half] = p - q;
                        }
            });
            return a;
        }
    }
}
