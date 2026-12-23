using System.Collections.Concurrent;
namespace Ara;

/// <summary>How much of the sky every cubic metre around the camera sees, so that it is dark in a cave: see araOpen.hlsli. Ground that can be dug and worlds of blocks
/// tell where they are solid. Made on other threads when the camera went a few metres or somebody dug, and not at all while everything is open.</summary>
static class Skylight
{
    internal const int W = 128, H = 64, Count = W * H * W;
    /// <summary>One cell for every cubic metre from a corner on. Index: (z * H + y) * W + x.</summary>
    internal sealed class Map
    {
        public Vector3 From; public readonly float[] Free = new float[Count]; /// <summary>True under the natural surface or under a roof.</summary>
        public readonly bool[] Inner = new bool[Count]; public readonly byte[] Bytes = new byte[Count]; public bool Any;
    }
    /// <summary>Something that can hide the sky: is asked on the main thread for a corner of the map, and returns what fills it on another thread, or null when it hides nothing there.</summary>
    static readonly List<Func<Vector3, Action<Map>?>> covers = [];
    static Task<bool>? work; static bool stale, on, once; static double made; static Vector3 middle; static long seen = -1; static Map? map;

    internal static void Add(Func<Vector3, Action<Map>?> cover) { covers.Add(cover); stale = true; }
    internal static void Remove(Func<Vector3, Action<Map>?> cover) { covers.Remove(cover); if (covers.Count == 0) { Off(); once = false; } else stale = true; }
    internal static void Changed(Vector3 low, Vector3 high) { var r = new Vector3(W, H, W) / 2 + new Vector3(8); if (Vector3.Max(low, middle - r) is var a && Vector3.Min(high, middle + r) is var b && a.X <= b.X && a.Y <= b.Y && a.Z <= b.Z) stale = true; }
    static unsafe void Off() { if (on) Native.ara_open_sky(0, 0, 0, 0); on = false; }

    /// <summary>Everything that hides the sky calls this every frame, the first one does the work.</summary>
    internal static unsafe void Frame()
    {
        if (seen == Time.Frame) return; seen = Time.Frame;
        if (work is { IsCompleted: true } || work != null && !World.Playing)
        {
            bool any = work.Result; work = null;
            if (!any) Off(); else { on = true; Native.ara_open_sky(1, (int)map!.From.X, (int)map.From.Y, (int)map.From.Z); }
        }
        if (!Camera.Seeing) return;
        var eye = Camera.Eye.at; var at = new Vector3(MathF.Round(eye.X / 8), MathF.Round(eye.Y / 8), MathF.Round(eye.Z / 8)) * 8;
        if (work != null || !stale && at == middle) return;
        if (!stale && Vector3.Abs(eye - middle) is var far && far.X < 6 && far.Y < 6 && far.Z < 6) return;
        if (once && World.Playing && Vector3.DistanceSquared(at, middle) < 1 && App.Clock - made < .2) return; // somebody digs on and on
        made = App.Clock; stale = false; middle = at; var from = at - new Vector3(W, H, W) / 2;
        var fills = new List<Action<Map>>(); foreach (var c in covers) if (c(from) is { } f) fills.Add(f);
        if (fills.Count == 0) { Off(); return; }
        map ??= new(); map.From = from;
        work = Task.Run(() => Make(map, fills));
        if (App.starting || !World.Playing || !once) { once = true; work.Wait(); seen = -1; if (!stale) Frame(); } // never begin with a bright cave
    }

    static readonly (int x, int y, int z)[] ways = [.. from z in Enumerable.Range(-1, 3) from y in Enumerable.Range(-1, 3) from x in Enumerable.Range(-1, 3) where (x, y, z) != (0, 0, 0) select (x, y, z)];
    static readonly ConcurrentBag<float[]> desks = [];
    static float[] Desk() { if (!desks.TryTake(out var d)) d = new float[Count]; Array.Clear(d); return d; }

    static unsafe bool Make(Map map, List<Action<Map>> fills)
    {
        Array.Fill(map.Free, 1f); Array.Clear(map.Inner); map.Any = false; foreach (var f in fills) f(map);
        if (!map.Any) return false;
        // Only the part with air under the surface has to be looked at
        var free = map.Free; var inner = map.Inner; int x0 = W, x1 = -1, y0 = H, y1 = -1, z0 = W, z1 = -1;
        for (int z = 0, i = 0; z < W; ++z) for (int y = 0; y < H; ++y) for (int x = 0; x < W; ++x, ++i) if (inner[i] && free[i] > .05f) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z); }
        if (x1 < 0) return false;
        var bytes = map.Bytes; for (int i = 0; i < Count; ++i) bytes[i] = inner[i] ? (byte)0 : (byte)255; // deep in the rock it is dark as well
        x0 = Math.Max(1, x0 - 1); y0 = Math.Max(1, y0 - 1); z0 = Math.Max(1, z0 - 1); x1 = Math.Min(W - 2, x1 + 1); y1 = Math.Min(H - 2, y1 + 1); z1 = Math.Min(W - 2, z1 + 1);
        int n = x1 - x0 + 1; static int At(int x, int y, int z) => (z * H + y) * W + x;
        var sees = Desk(); var many = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        // Light comes from 26 directions and is handed on from cell to cell. The open land sees the upper 9 of them.
        Parallel.For(0, ways.Length, many, () => (sum: Desk(), way: Desk()), (w, _, d) =>
        {
            var (dx, dy, dz) = ways[w]; int back = At(-dx, -dy, -dz), step = dx < 0 ? -1 : 1; var way = d.way;
            for (int k = 0; k <= z1 - z0; ++k) for (int j = 0; j <= y1 - y0; ++j)
            {
                int i = At(dx < 0 ? x1 : x0, dy < 0 ? y1 - j : y0 + j, dz < 0 ? z1 - k : z0 + k); bool edge = j == 0 && dy != 0 || k == 0 && dz != 0;
                for (int m = 0; m < n; ++m, i += step)
                {
                    float came = !inner[i] ? 1 : edge || m == 0 && dx != 0 ? inner[i + back] ? 0 : free[i + back] : way[i + back];
                    way[i] = came *= free[i]; d.sum[i] += came / 9;
                }
            }
            return d;
        }, d => { lock (sees) for (int z = z0; z <= z1; ++z) for (int y = y0; y <= y1; ++y) for (int i = At(x0, y, z), e = i + n; i < e; ++i) sees[i] += d.sum[i]; desks.Add(d.sum); desks.Add(d.way); });
        // Some of it bounces on around the corners
        var bounce = Desk();
        for (int z = z0; z <= z1; ++z) for (int y = y0; y <= y1; ++y) for (int i = At(x0, y, z), e = i + n; i < e; ++i) bounce[i] = sees[i] = inner[i] ? MathF.Min(1, sees[i]) : free[i];
        for (int turn = 0; turn < 3; ++turn)
        {
            for (int z = z0; z <= z1; ++z) for (int y = y0; y <= y1; ++y) for (int i = At(x0, y, z), e = i + n; i < e; ++i) bounce[i] = MathF.Max(bounce[i], MathF.Max(bounce[i - 1], MathF.Max(bounce[i - W], bounce[i - W * H])) * .84f * free[i]);
            for (int z = z1; z >= z0; --z) for (int y = y1; y >= y0; --y) for (int e = At(x0, y, z), i = e + n - 1; i >= e; --i) bounce[i] = MathF.Max(bounce[i], MathF.Max(bounce[i + 1], MathF.Max(bounce[i + W], bounce[i + W * H])) * .84f * free[i]);
        }
        // Softened over the neighbours that are not solid. Solid cells beside air take their value, so that walls are as bright as the air in front of them.
        Parallel.For(z0, z1 + 1, many, z =>
        {
            for (int y = y0; y <= y1; ++y) for (int i = At(x0, y, z), e = i + n; i < e; ++i)
            {
                float all = 0, light = 0;
                for (int c = -W * H; c <= W * H; c += W * H) for (int b = -W; b <= W; b += W) for (int a = -1; a <= 1; ++a) { int j = i + a + b + c; float f = free[j]; if (f < .3f) continue; all += f; light += f * (inner[j] ? MathF.Max(sees[j] > 0 ? sees[j] / f : 0, bounce[j] * .4f) : 1); }
                if (all > 0) bytes[i] = (byte)(Maths.Clamp01(light / all) * 255 + .5f);
            }
        });
        desks.Add(sees); desks.Add(bounce); fixed (byte* p = map.Bytes) Native.ara_open_fill(p); return true;
    }
}
