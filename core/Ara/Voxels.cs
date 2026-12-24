using System.Collections.Concurrent;
namespace Ara;

/// <summary>Ground that can be dug: distances to its surface on a grid, less than 0 inside. Only points that somebody changed are stored, all others follow from
/// how the ground was made. Changes count at once; what is seen and what is solid is made again on other threads and appears two ticks later, the same on every machine.</summary>
abstract partial class Voxels
{
    /// <summary>Squares along a chunk, and points along what a chunk has to know: one more on this side and two on the other.</summary>
    internal const int N = 32, Wide = N + 3;
    internal const short Same = short.MinValue; const float Full = 32767;
    internal sealed class Chunk { public short[]? at; public byte[]? kind; public bool changed; public Node? node; public MeshView? view; public Body? body; }
    internal readonly Dictionary<(int x, int y, int z), Chunk> chunks = [];
    /// <summary>Metres between two points.</summary>
    internal float Cell = .5f;
    /// <summary>Where point 0 lies.</summary>
    internal Vector3 Origin;
    /// <summary>Distances further than this are all the same.</summary>
    internal float Band => Cell * 2;
    internal readonly HashSet<(int x, int y, int z)> dirty = [];
    internal List<Earth> Ores = [];
    internal bool Any => chunks.Count > 0;

    // ---- how the ground was made
    /// <summary>Untouched distances for a run of points upwards.</summary>
    protected abstract void Column(int x, int y, int z, Span<float> into);
    /// <summary>Points that may be changed.</summary>
    protected virtual bool Inside(int x, int z) => true;
    /// <summary>Whether the untouched surface over this square is drawn here, and not by something else.</summary>
    protected virtual bool Open(int x, int z) => true;
    /// <summary>The normal of the untouched surface over a point, when something smoother is known than the distances around it.</summary>
    protected virtual Vector3 Smooth(int x, int z) => default;
    protected virtual Vector2 Uv(Vector3 at) => default;
    /// <summary>Points of a column between these heights changed.</summary>
    protected virtual void Changed(int x, int low, int high, int z) { }
    /// <summary>Metres of soil over the rock at a place.</summary>
    protected virtual float SoilAt(Vector3 at, Vector3 up) => 2;
    /// <summary>Metres of living ground on top, 0 for bare rock.</summary>
    protected virtual float Turf => .12f;
    protected abstract Node Parent { get; }
    protected abstract Material? Look { get; }
    protected virtual void Fitted(Chunk c) { }
    /// <summary>True when every chunk has the space of all of the ground, for patterns that are made in it. Otherwise each lies in the middle of its node.</summary>
    protected virtual bool Whole => false;
    /// <summary>True when the ground travels or turns.</summary>
    protected virtual bool Moves => false;
    /// <summary>A batch took everything that was waiting.</summary>
    protected virtual void Began() { }
    /// <summary>What was made is in place now.</summary>
    protected virtual void Landed() { }

    static int Index(int x, int y, int z) => (z * N + x) * N + y;
    static int Down(int v) => v >> 5;
    static short Pack(float d, float band) => (short)Math.Clamp(d / band * Full, -Full, Full);
    /// <summary>The distance at a point of the grid.</summary>
    internal float At(int x, int y, int z)
    {
        if (chunks.TryGetValue((Down(x), Down(y), Down(z)), out var c) && c.at != null && c.at[Index(x & 31, y & 31, z & 31)] is not Same and var v) return v * Band / Full;
        Span<float> one = stackalloc float[1]; Column(x, y, z, one); return one[0];
    }
    /// <summary>The distance anywhere, in metres, less than 0 in the ground.</summary>
    internal float At(Vector3 local)
    {
        var p = (local - Origin) / Cell; int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z); float u = p.X - x, v = p.Y - y, w = p.Z - z;
        float Up(int a, int b) => Maths.Lerp(At(a, y, b), At(a, y + 1, b), v);
        return Maths.Lerp(Maths.Lerp(Up(x, z), Up(x + 1, z), u), Maths.Lerp(Up(x, z + 1), Up(x + 1, z + 1), u), w);
    }
    internal Vector3 Slope(Vector3 local)
    {
        float e = Cell; return new Vector3(At(local + new Vector3(e, 0, 0)) - At(local - new Vector3(e, 0, 0)), At(local + new Vector3(0, e, 0)) - At(local - new Vector3(0, e, 0)), At(local + new Vector3(0, 0, e)) - At(local - new Vector3(0, 0, e))).Unit(Vector3.UnitY);
    }
    /// <summary>Metres under the untouched surface.</summary>
    internal float Depth(Vector3 local) { var p = (local - Origin) / Cell; Span<float> one = stackalloc float[1]; Column((int)MathF.Round(p.X), (int)MathF.Round(p.Y), (int)MathF.Round(p.Z), one); return -one[0]; }
    /// <summary>What is there: 1 soil, 2 rock, from 3 on the ores.</summary>
    internal int Kind(Vector3 local)
    {
        var p = (local - Origin) / Cell; int x = (int)MathF.Round(p.X), y = (int)MathF.Round(p.Y), z = (int)MathF.Round(p.Z);
        if (chunks.TryGetValue((Down(x), Down(y), Down(z)), out var c) && c.kind != null && c.kind[Index(x & 31, y & 31, z & 31)] is not 0 and var k) return k;
        return Natural(local, Depth(local), Vector3.UnitY);
    }
    /// <summary>The kind that somebody put there, 0 for none.</summary>
    internal int Touched(Vector3 local) { var p = (local - Origin) / Cell; int x = (int)MathF.Round(p.X), y = (int)MathF.Round(p.Y), z = (int)MathF.Round(p.Z); return chunks.TryGetValue((Down(x), Down(y), Down(z)), out var c) && c.kind != null ? c.kind[Index(x & 31, y & 31, z & 31)] : 0; }
    int Natural(Vector3 at, float depth, Vector3 up)
    {
        for (int i = 0; i < Ores.Count; ++i) if (Vein(Ores[i], i, at, depth) > .5f) return 3 + i;
        return depth < SoilAt(at, up) ? 1 : 2;
    }
    internal Earth Named(int kind) => kind == 1 ? Earth.Soil : kind == 2 || kind - 3 >= Ores.Count ? Earth.Rock : Ores[kind - 3];
    internal int Number(Earth? of) { if (of == null || of == Earth.Soil) return 1; if (of == Earth.Rock) return 2; int i = Ores.IndexOf(of); return i >= 0 ? 3 + i : throw new ArgumentException($"{of.Name} is not one of the Ores of this ground"); }
    // Veins run where two noises are both close to nothing
    static float Vein(Earth g, int seed, Vector3 at, float depth)
    {
        if (g.Share <= 0 || depth < g.From - 1 || depth > g.To + 1) return 0;
        float r = MathF.Sqrt(g.Share * .27f), a = Noise.At(at / g.Size, 311 + seed * 17); if (MathF.Abs(a) > r * 1.3f) return 0;
        float b = Noise.At(at / g.Size + new Vector3(31.7f), 911 + seed * 17);
        return Maths.Smooth(r * 1.3f, r * .7f, MathF.Sqrt(a * a + b * b)) * Maths.Smooth(g.From - 1, g.From + .5f, depth) * Maths.Smooth(g.To + 1, g.To - .5f, depth);
    }

    // ---- change
    internal enum Do { Dig, Fill, Soften, Paint }
    sealed class Part { public (int x, int y, int z) key; public short[]? at; public byte[]? kind; public int x0 = N, x1 = -1, y0 = N, y1 = -1, z0 = N, z1 = -1; public float[] moved = []; public List<(int x, int low, int high, int z)> columns = []; }
    /// <summary>Change the ground inside a shape given in local metres.</summary>
    internal Haul Change(Do what, Form form, int kind = 0, float strength = 1, Component? tell = null)
    {
        var b = form.Bounds; var wide = new Vector3(what is Do.Dig or Do.Fill ? Band : 0); Vector3 low = (b.Min - wide - Origin) / Cell, high = (b.Max + wide - Origin) / Cell;
        int x0 = (int)MathF.Ceiling(low.X), x1 = (int)MathF.Floor(high.X), y0 = (int)MathF.Ceiling(low.Y), y1 = (int)MathF.Floor(high.Y), z0 = (int)MathF.Ceiling(low.Z), z1 = (int)MathF.Floor(high.Z);
        var parts = new List<Part>();
        for (int z = Down(z0); z <= Down(z1); ++z) for (int x = Down(x0); x <= Down(x1); ++x) for (int y = Down(y0); y <= Down(y1); ++y) parts.Add(new() { key = (x, y, z) });
        void One(int i) => Change(parts[i], what, form, kind, strength, x0, x1, y0, y1, z0, z1);
        // Softening looks at its neighbours, so nothing is written before all is read
        if ((long)(x1 - x0) * (y1 - y0) * (z1 - z0) > 60000) Parallel.For(0, parts.Count, One); else for (int i = 0; i < parts.Count; ++i) One(i);
        var moved = new float[2 + Ores.Count]; bool touched = false; var keys = new List<(int, int, int)>();
        foreach (var p in parts)
        {
            if (p.x1 < 0) continue;
            if (!chunks.TryGetValue(p.key, out var c)) c = chunks[p.key] = new();
            c.at = p.at ?? c.at; c.kind = p.kind ?? c.kind; c.changed = true; keys.Add(p.key);
            for (int i = 0; i < p.moved.Length; ++i) moved[i] += p.moved[i];
            Mark(p.key.x * N + p.x0 - 2, p.key.x * N + p.x1 + 1, p.key.y * N + p.y0 - 2, p.key.y * N + p.y1 + 1, p.key.z * N + p.z0 - 2, p.key.z * N + p.z1 + 1);
            touched = true; foreach (var (x, from, to, z) in p.columns) Changed(p.key.x * N + x, p.key.y * N + from, p.key.y * N + to, p.key.z * N + z);
        }
        if (touched) { Vector3 a = Vector3.Transform(b.Min, Parent.Matrix), c = Vector3.Transform(b.Max, Parent.Matrix), half = Vector3.Abs(a - c) / 2 + Vector3.One; Skylight.Changed((a + c) / 2 - half, (a + c) / 2 + half); }
        if (tell != null) Tell(tell, what, form, kind, strength, keys);
        return new(moved, Ores);
    }
    /// <summary>Everything that shows these squares has to be made again.</summary>
    internal void Mark(int x0, int x1, int y0, int y1, int z0, int z1)
    {
        for (int z = Down(z0); z <= Down(z1); ++z) for (int x = Down(x0); x <= Down(x1); ++x) for (int y = Down(y0); y <= Down(y1); ++y) dirty.Add((x, y, z));
    }
    void Change(Part part, Do what, Form form, int kind, float strength, int x0, int x1, int y0, int y1, int z0, int z1)
    {
        var (cx, cy, cz) = part.key; float band = Band, one = Cell * Cell * Cell; int from = Math.Max(0, y0 - cy * N), to = Math.Min(N - 1, y1 - cy * N);
        chunks.TryGetValue(part.key, out var old); Span<float> far = stackalloc float[N], made = stackalloc float[N];
        float reach = what is Do.Dig or Do.Fill ? band : 0;
        for (int z = Math.Max(0, z0 - cz * N); z <= Math.Min(N - 1, z1 - cz * N); ++z) for (int x = Math.Max(0, x0 - cx * N); x <= Math.Min(N - 1, x1 - cx * N); ++x)
        {
            if (!Inside(cx * N + x, cz * N + z)) continue;
            var at = Origin + new Vector3(cx * N + x, cy * N, cz * N + z) * Cell; int first = N, last = -1, low = N, high = -1;
            for (int y = from; y <= to; ++y) { far[y] = form.Distance(at with { Y = at.Y + y * Cell }); if (far[y] <= reach) { if (first == N) first = y; last = y; } }
            if (last < 0) continue;
            Column(cx * N + x, cy * N + first, cz * N + z, made[first..(last + 1)]);
            for (int y = first; y <= last; ++y)
            {
                if (far[y] > reach) continue;
                int i = Index(x, y, z); var stored = (part.at ?? old?.at)?[i] ?? Same; float was = stored == Same ? made[y] : stored * band / Full, now = was; byte mine = (part.kind ?? old?.kind)?[i] ?? 0, make = mine;
                switch (what)
                {
                    case Do.Dig: now = MathF.Max(was, -far[y]); break;
                    case Do.Fill:
                        now = MathF.Min(was, far[y]); if (now < 0) { float h = MathF.Max(0, 1 - MathF.Abs(was - far[y]) / band); now -= h * h * band * .25f; } // no weak spot stays where the two meet
                        if (now < 0 && was >= 0 || now < was && now < band * .5f && was > -Cell) make = (byte)kind; break;
                    case Do.Paint: if (was < band && was > -band) make = (byte)kind; break;
                    case Do.Soften:
                        if (MathF.Abs(was) >= band) break;
                        int X = cx * N + x, Y = cy * N + y, Z = cz * N + z; float Near(int a, int b, int c) => Math.Clamp(At(a, b, c), -band, band);
                        float mean = (Near(X - 1, Y, Z) + Near(X + 1, Y, Z) + Near(X, Y - 1, Z) + Near(X, Y + 1, Z) + Near(X, Y, Z - 1) + Near(X, Y, Z + 1)) / 6;
                        now = Maths.Lerp(was, mean, strength * Maths.Smooth(0, -form.radius * .6f, far[y])); break;
                }
                if (now == was && make == mine) continue;
                part.at ??= old?.at != null ? (short[])old.at.Clone() : Empty(); part.at[i] = Pack(now, band);
                if (make != mine) { part.kind ??= old?.kind != null ? (byte[])old.kind.Clone() : new byte[N * N * N]; part.kind[i] = make; }
                float gone = Maths.Clamp01(.5f - was / Cell) - Maths.Clamp01(.5f - now / Cell);
                if (gone != 0)
                {
                    if (part.moved.Length == 0) part.moved = new float[2 + Ores.Count];
                    int k = gone < 0 ? kind : mine != 0 ? mine : Natural(at with { Y = at.Y + y * Cell }, -made[y], Vector3.UnitY); part.moved[Math.Clamp(k - 1, 0, part.moved.Length - 1)] += MathF.Abs(gone) * one;
                }
                if (low == N) low = y; high = y;
            }
            if (high < 0) continue;
            part.columns.Add((x, low, high, z));
            part.x0 = Math.Min(part.x0, x); part.x1 = Math.Max(part.x1, x); part.y0 = Math.Min(part.y0, low); part.y1 = Math.Max(part.y1, high); part.z0 = Math.Min(part.z0, z); part.z1 = Math.Max(part.z1, z);
        }
    }
    static short[] Empty() { var a = new short[N * N * N]; Array.Fill(a, Same); return a; }

    // ---- make it visible and solid
    /// <summary>What the next batch makes besides chunks: work on another thread that returns how to put its result in place.</summary>
    internal readonly List<Func<Action>> also = [];
    sealed class Batch { public required Task work; public required Action?[] place; public long due; public Vector3 middle; public float wide; }
    Batch? batch; bool hides; Func<Vector3, Action<Skylight.Map>?>? hide;
    /// <summary>Show what is due and begin with what changed since. Call it every tick; now waits for everything, for the start and for tools.</summary>
    internal void Step(bool now = false)
    {
        if (chunks.Count > 0 && !hides) { hides = true; Skylight.Add(hide ??= Hide); }
        if (batch is { } b && (now || (World.Playing ? Time.Tick >= b.due : b.work.IsCompleted)))
        {
            using (new App.Timed("Waiting for dug ground")) b.work.Wait();
            batch = null; foreach (var place in b.place) place?.Invoke(); Landed(); if (World.Playing) Nav.Clear(b.middle, b.wide);
        }
        if (batch != null || dirty.Count + also.Count == 0) return;
        var work = new List<Func<Action>>(also); also.Clear();
        var look = Look; foreach (var key in dirty) { var piece = Gather(key); work.Add(() => Make(piece, look)); }
        Vector3 low = new(float.MaxValue), high = new(float.MinValue); foreach (var (x, y, z) in dirty) { low = Vector3.Min(low, new(x, y, z)); high = Vector3.Max(high, new(x + 1, y + 1, z + 1)); }
        dirty.Clear(); Began(); _ = Look?.Ready;
        var place2 = new Action?[work.Count];
        batch = new() { middle = low.X > high.X ? default : Vector3.Transform(Origin + (low + high) / 2 * N * Cell, Parent.Matrix), wide = low.X > high.X ? 0 : (high - low).Length() / 2 * N * Cell * Parent.LocalScale.X, place = place2, due = Time.Tick + 2 + work.Count / 8, work = Task.Run(() => Parallel.For(0, work.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount - 2) }, i => place2[i] = work[i]())) };
        if (now) Step(true);
    }
    // For caves: what is solid and what lies under the old surface, see Skylight. The chunks never change in place, so another thread can read them.
    protected Action<Skylight.Map>? Hide(Vector3 from)
    {
        if (chunks.Count == 0) return null;
        var parent = Parent; Vector3 low = new(float.MaxValue), high = new(float.MinValue); bool turned = parent.Rotation != Quaternion.Identity || parent.LocalScale != Vector3.One; Matrix4x4.Invert(parent.Matrix, out var inward);
        for (int i = 0; i < 8; ++i) { var p = Vector3.Transform(from + new Vector3((i & 1) * Skylight.W, (i >> 1 & 1) * Skylight.H, (i >> 2) * Skylight.W), inward); low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
        (int, int, int) Key(Vector3 p) { p = (p - Origin) / (Cell * N); return ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z)); }
        var (x0, y0, z0) = Key(low); var (x1, y1, z1) = Key(high); var near = new Dictionary<(int, int, int), short[]>();
        foreach (var (key, c) in chunks) if (c.at != null && key.x >= x0 && key.x <= x1 && key.y >= y0 && key.y <= y1 && key.z >= z0 && key.z <= z1) near[key] = c.at;
        if (near.Count == 0) return null;
        float band = Band, cell = Cell; var origin = Origin;
        return map => Parallel.For(0, Skylight.W, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, mz =>
        {
            Span<float> made = stackalloc float[1]; bool any = false; int step = turned ? 0 : (int)MathF.Round(1 / cell); Span<float> run = stackalloc float[turned ? 1 : Skylight.H * Math.Max(1, step)];
            for (int mx = 0; mx < Skylight.W; ++mx)
            {
                // Most ground stands upright, so a whole column can be asked at once
                (int, int, int) held = (int.MinValue, 0, 0); short[]? at = null; bool roof = false; int bx = 0, by = 0, bz = 0;
                if (step > 0) { var p = (Vector3.Transform(from + new Vector3(mx + .5f, .5f, mz + .5f), inward) - origin) / cell; bx = (int)MathF.Round(p.X); by = (int)MathF.Round(p.Y); bz = (int)MathF.Round(p.Z); Column(bx, by, bz, run); }
                for (int my = Skylight.H - 1; my >= 0; --my)
                {
                    float was; int x, y, z;
                    if (step > 0) { x = bx; y = by + my * step; z = bz; was = run[my * step]; }
                    else { var p = (Vector3.Transform(from + new Vector3(mx + .5f, my + .5f, mz + .5f), inward) - origin) / cell; x = (int)MathF.Round(p.X); y = (int)MathF.Round(p.Y); z = (int)MathF.Round(p.Z); Column(x, y, z, made); was = made[0]; }
                    var key = (Down(x), Down(y), Down(z)); if (key != held) { held = key; near.TryGetValue(key, out at); }
                    float now = at != null && at[Index(x & 31, y & 31, z & 31)] is not Same and var s ? s * band / Full : was; int i = (mz * Skylight.H + my) * Skylight.W + mx;
                    float free = Maths.Clamp01(.5f + now); if (free < map.Free[i]) map.Free[i] = free;
                    if (was < 0 || roof) { map.Inner[i] = true; if (free > .05f && was < -.6f) any = true; } else if (now < -.5f && !turned) { roof = true; any = true; }
                }
            }
            if (any) map.Any = true;
        });
    }

    internal void Clear() { batch?.work.Wait(); batch = null; if (hides) Skylight.Remove(hide!); hides = false; foreach (var c in chunks.Values) c.node?.Destroy(); chunks.Clear(); dirty.Clear(); also.Clear(); }

    sealed class Piece { public (int x, int y, int z) key; public required short[] at; public byte[]? kind; }
    static readonly ConcurrentBag<short[]> spare = [];
    static int Where(int x, int y, int z) => (z * Wide + x) * Wide + y;
    // A copy of the points in and around a chunk, so that digging can go on while it is made
    Piece Gather((int x, int y, int z) key)
    {
        if (!spare.TryTake(out var all)) all = new short[Wide * Wide * Wide];
        byte[]? kinds = null; var p = new Piece { key = key, at = all }; Array.Fill(all, Same);
        for (int cz = -1; cz <= 1; ++cz) for (int cx = -1; cx <= 1; ++cx) for (int cy = -1; cy <= 1; ++cy)
        {
            if (!chunks.TryGetValue((key.x + cx, key.y + cy, key.z + cz), out var c) || c.at == null) continue;
            static (int from, int to) Range(int side) => side < 0 ? (-1, -1) : side > 0 ? (N, N + 1) : (0, N - 1);
            var (x0, x1) = Range(cx); var (y0, y1) = Range(cy); var (z0, z1) = Range(cz); int run = y1 - y0 + 1;
            for (int z = z0; z <= z1; ++z) for (int x = x0; x <= x1; ++x)
            {
                int from = Index(x & 31, y0 & 31, z & 31), to = Where(x + 1, y0 + 1, z + 1);
                c.at.AsSpan(from, run).CopyTo(all.AsSpan(to));
                if (c.kind != null) c.kind.AsSpan(from, run).CopyTo((kinds ??= new byte[Wide * Wide * Wide]).AsSpan(to));
            }
        }
        p.kind = kinds; return p;
    }

    sealed class Scratch
    {
        public readonly float[] v = new float[Wide * Wide * Wide], made = new float[Wide * Wide * Wide]; public readonly int[] edges = new int[3 * (N + 1) * (N + 1) * (N + 1)];
        public readonly List<Vector3> points = [], normals = []; public readonly List<Vector2> uvs = []; public readonly List<uint> colors = [], index = [];
        public readonly Vector3[] smooth = new Vector3[Wide * Wide]; public readonly bool[] open = new bool[(N + 2) * (N + 2)];
    }
    static readonly ConcurrentBag<Scratch> desks = [];
    // Marching cubes. Runs on any thread.
    Action Make(Piece piece, Material? look)
    {
        if (!desks.TryTake(out var s)) s = new();
        s.points.Clear(); s.normals.Clear(); s.uvs.Clear(); s.colors.Clear(); s.index.Clear(); Array.Clear(s.edges); Array.Clear(s.smooth);
        var (kx, ky, kz) = piece.key; var at = piece.at; var v = s.v; float band = Band, cell = Cell, half = N * cell / 2;
        for (int z = 0; z < Wide; ++z) for (int x = 0; x < Wide; ++x)
        {
            int row = Where(x, 0, z); var made = s.made.AsSpan(row, Wide); Column(kx * N + x - 1, ky * N - 1, kz * N + z - 1, made);
            for (int y = 0; y < Wide; ++y) v[row + y] = at[row + y] == Same ? made[y] : at[row + y] * band / Full;
        }
        for (int z = 0; z < N + 2; ++z) for (int x = 0; x < N + 2; ++x) s.open[z * (N + 2) + x] = Open(kx * N + x - 1, kz * N + z - 1);
        int stepX = Wide, stepZ = Wide * Wide; ReadOnlySpan<int> step = [stepX, 1, stepZ];
        ReadOnlySpan<int> corner = [0, stepX, 1, stepX + 1, stepZ, stepZ + stepX, stepZ + 1, stepZ + stepX + 1];
        var from = Origin + new Vector3(kx, ky, kz) * (N * cell);

        Vector3 Gradient(int i)
        {
            if (at[i] == Same && at[i - 1] == Same && at[i + 1] == Same && at[i - Wide] == Same && at[i + Wide] == Same && at[i - Wide * Wide] == Same && at[i + Wide * Wide] == Same)
            {
                int column = i / Wide; ref var known = ref s.smooth[column]; if (known == default) known = Smooth(kx * N + column % Wide - 1, kz * N + column / Wide - 1);
                if (known != default) return known;
            }
            float C(int j) => Math.Clamp(v[j], -band, band);
            return new Vector3(C(i + Wide) - C(i - Wide), C(i + 1) - C(i - 1), C(i + Wide * Wide) - C(i - Wide * Wide)).Unit(Vector3.UnitY);
        }
        // Which way the ground faced before anybody dug
        Vector3 Untouched(int i)
        {
            int column = i / Wide; ref var known = ref s.smooth[column]; if (known == default) known = Smooth(kx * N + column % Wide - 1, kz * N + column / Wide - 1);
            if (known != default || Beyond(i)) return known; var m = s.made; return new Vector3(m[i + Wide] - m[i - Wide], m[i + 1] - m[i - 1], m[i + Wide * Wide] - m[i - Wide * Wide]).Unit(Vector3.UnitY);
        }
        int Vertex(int x, int y, int z, int axis, int low, ReadOnlySpan<int> step)
        {
            x += low & 1; y += low >> 1 & 1; z += low >> 2; ref int slot = ref s.edges[((z * (N + 1) + x) * (N + 1) + y) * 3 + axis]; if (slot != 0) return slot - 1;
            int i = Where(x + 1, y + 1, z + 1), j = i + step[axis]; float a = v[i], b = v[j], t = a / (a - b);
            var p = new Vector3(x, y, z); if (axis == 0) p.X += t; else if (axis == 1) p.Y += t; else p.Z += t; p *= cell;
            // At the rim of the grid there is no point beyond to take a slope from
            Vector3 na = Gradient(i), nb = Beyond(j) ? na : Gradient(j), n = Vector3.Lerp(na, nb, t).Unit(Vector3.UnitY); var place = from + p;
            float depth = -Maths.Lerp(s.made[i], s.made[j], t); int solid = a < 0 ? i : j;
            s.points.Add(Whole ? place : p - new Vector3(half)); s.normals.Add(n); s.uvs.Add(Uv(place)); s.colors.Add(Shade(place, depth, piece.kind?[solid] ?? 0, n, at[i] != Same || at[j] != Same ? Untouched(solid) : n));
            return (slot = s.points.Count) - 1;
        }
        static bool Beyond(int i) { int y = i % Wide, x = i / Wide % Wide, z = i / (Wide * Wide); return x == 0 || y == 0 || z == 0 || x == Wide - 1 || y == Wide - 1 || z == Wide - 1; }

        Span<int> loop = stackalloc int[12];
        for (int z = 0; z < N; ++z) for (int x = 0; x < N; ++x)
        {
            bool open = s.open[(z + 1) * (N + 2) + x + 1]; int row = Where(x + 1, 1, z + 1);
            for (int y = 0; y < N; ++y)
            {
                int i = row + y, mask = 0; for (int k = 0; k < 8; ++k) if (v[i + corner[k]] < 0) mask |= 1 << k;
                if (mask is 0 or 255) continue;
                if (!open) { bool touched = false; for (int k = 0; k < 8 && !touched; ++k) touched = at[i + corner[k]] != Same; if (!touched) continue; }
                var t = table[mask];
                for (int k = 0; k < t.Length; k += 3)
                {
                    int a = Vertex(x, y, z, t[k] >> 3, t[k] & 7, step), b = Vertex(x, y, z, t[k + 1] >> 3, t[k + 1] & 7, step), c = Vertex(x, y, z, t[k + 2] >> 3, t[k + 2] & 7, step);
                    if (a != b && b != c && a != c) { s.index.Add((uint)a); s.index.Add((uint)b); s.index.Add((uint)c); }
                }
                // Along the edge of what is drawn here the neighbour has fewer points. A flap down into the ground hides the hairline between them.
                if (open) Flaps(s, x, y, z, i, mask, step);
            }
        }
        void Flaps(Scratch s, int x, int y, int z, int i, int mask, ReadOnlySpan<int> step)
        {
            for (int side = 0; side < 4; ++side)
            {
                int nx = x + (side == 0 ? -1 : side == 1 ? 1 : 0), nz = z + (side == 2 ? -1 : side == 3 ? 1 : 0); if (s.open[(nz + 1) * (N + 2) + nx + 1]) continue;
                var f = faces[side switch { 0 => 0, 1 => 1, 2 => 4, _ => 5 }]; int into = -1, first = -1;
                for (int k = 0; k < 8; ++k)
                {
                    int a = f[k & 3], b = f[k + 1 & 3]; bool ina = (mask >> a & 1) != 0, inb = (mask >> b & 1) != 0; if (ina == inb) continue;
                    int low = Math.Min(a, b), axis = (a ^ b) == 1 ? 0 : (a ^ b) == 2 ? 1 : 2, vertex = Vertex(x, y, z, axis, low, step);
                    if (inb) { if (k >= 4 && vertex == first) break; into = vertex; if (first < 0) first = vertex; }
                    else if (into >= 0)
                    {
                        int p = Lowered(s, into), q = Lowered(s, vertex); uint u = (uint)into, w = (uint)vertex; ReadOnlySpan<uint> both = [u, w, (uint)q, u, (uint)q, (uint)p, w, u, (uint)p, w, (uint)p, (uint)q];
                        foreach (var n in both) s.index.Add(n); if (k >= 4) break; into = -1;
                    }
                }
            }
        }
        int Lowered(Scratch s, int k) { s.points.Add(s.points[k] - s.normals[k] * (cell * .12f)); s.normals.Add(s.normals[k]); s.uvs.Add(s.uvs[k]); s.colors.Add(s.colors[k]); return s.points.Count - 1; }

        Mesh? mesh = null; Shape? shape = null;
        if (s.index.Count > 0)
        {
            var b = new MeshBuilder { Borders = true }; if (look != null) b.Part(look); b.Take(s.points, s.normals, s.uvs, s.colors, s.index);
            mesh = b.Create();
            // A millimetre wider than it is drawn: physics rounds the corners of every piece on its own, and a ray would slip through exactly where two pieces meet
            var middle = Whole ? Origin + (new Vector3(piece.key.x, piece.key.y, piece.key.z) + new Vector3(.5f)) * (N * Cell) : default; var points = s.points.ToArray(); foreach (ref var p in points.AsSpan()) p += (p - middle) * 1e-4f;
            shape = Shape.Exact(points, [.. s.index]).Baked();
        }
        desks.Add(s); spare.Add(piece.at);
        return () => Place(piece.key, mesh, shape);
    }
    void Place((int x, int y, int z) key, Mesh? mesh, Shape? shape)
    {
        if (!chunks.TryGetValue(key, out var c)) { if (mesh == null) return; c = chunks[key] = new(); }
        if (mesh == null || shape == null) { c.node?.Destroy(); c.view?.Mesh?.Free(); c.node = null; c.view = null; c.body = null; return; }
        if (c.node == null)
        {
            c.node = Parent.Spawn($"Dug {key.x} {key.y} {key.z}", Whole ? default : Origin + (new Vector3(key.x, key.y, key.z) + new Vector3(.5f)) * (N * Cell)); c.node.Helper = true;
            c.view = c.node.Add<MeshView>(v => v.Mesh = mesh); c.body = c.node.Add<Body>(b => { b.Kind = Moves ? BodyKind.Kinematic : BodyKind.Static; b.Shapes = [shape]; b.Friction = .8f; });
        }
        else { c.view!.Mesh?.Free(); c.view.Mesh = mesh; c.body!.Shapes = [shape]; }
        Fitted(c);
    }

    /// <summary>What the surface needs to know, as a colour. White is living ground. Red falls from 1 on the turf over a half in soil to 0 in rock, the others from 1 to 0 where there is one of the first three ores.</summary>
    uint Shade(Vector3 at, float depth, int own, Vector3 up, Vector3 before)
    {
        float layer = own switch { 1 => .5f, >= 2 => 1, _ => 0 }; Span<float> ore = stackalloc float[3]; ore.Clear();
        if (own == 0)
        {
            float soil = SoilAt(at, before), cut = Maths.Smooth(.97f, .75f, Vector3.Dot(up, before)); // a cut shows what is under the turf, however shallow it is
            float opened = Turf > 0 && (soil > 0 || !Whole) ? MathF.Max(cut, Maths.Smooth(Turf, Turf + .3f, depth)) : 1; // a slope of a landscape without soil is not opened by that: there it goes on into the ground beside it
            layer = opened * (soil > 0 ? .5f + .5f * Maths.Smooth(soil - .25f, soil + .25f, depth) : 1);
            for (int i = 0; i < Math.Min(3, Ores.Count); ++i) ore[i] = Vein(Ores[i], i, at, depth);
        }
        else if (own >= 3 && own < 6) ore[own - 3] = 1;
        static uint B(float v) => (uint)((1 - Maths.Clamp01(v)) * 255 + .5f);
        return B(layer) | B(ore[0]) << 8 | B(ore[1]) << 16 | B(ore[2]) << 24;
    }

    // ---- the triangles for each of the 256 ways in which the corners of a cube can lie inside and outside
    // Corners count x, y, z as bits. Every face lists its corners in the same turn seen from outside, so neighbours always agree where to cut.
    static readonly int[][] faces = [[0, 2, 6, 4], [1, 5, 7, 3], [0, 4, 5, 1], [2, 3, 7, 6], [0, 1, 3, 2], [4, 6, 7, 5]];
    static readonly byte[][] table = Table();
    static byte[][] Table()
    {
        var all = new byte[256][];
        for (int mask = 0; mask < 256; ++mask)
        {
            var next = new Dictionary<int, int>(); bool In(int c) => (mask >> c & 1) != 0;
            static int Edge(int a, int b) => ((a ^ b) >> 1) * 8 + Math.Min(a, b); // 1, 2, 4 become the axes 0, 1, 2
            foreach (var f in faces) for (int i = 0; i < 4; ++i)
            {
                if (In(f[i]) || !In(f[(i + 1) % 4])) continue;
                int j = i + 1; while (In(f[(j + 1) % 4])) ++j;
                next[Edge(f[i], f[(i + 1) % 4])] = Edge(f[j % 4], f[(j + 1) % 4]);
            }
            var made = new List<byte>();
            while (next.Count > 0)
            {
                var loop = new List<int>(); int at = next.Keys.First(); while (next.Remove(at, out int to)) { loop.Add(at); at = to; }
                for (int i = 1; i + 1 < loop.Count; ++i) { made.Add((byte)loop[0]); made.Add((byte)loop[i]); made.Add((byte)loop[i + 1]); }
            }
            all[mask] = [.. made];
        }
        return all;
    }
}
