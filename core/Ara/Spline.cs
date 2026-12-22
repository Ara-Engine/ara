namespace Ara;

/// <summary>A smooth line through points: roads, rails, patrols, camera moves, rivers. Distances are in metres along it.</summary>
[Menu("World", "spline")]
public sealed class Spline : Component
{
    /// <summary>Relative to the node.</summary>
    public List<Vector3> Points { get; set { field = value; samples = null; Changed(); } } = [];
    public bool Closed { get; set { field = value; samples = null; Changed(); } }
    Vector3[]? samples; float[] along = []; Matrix4x4 from;
    /// <summary>Call after changing Points in place.</summary>
    public void Refresh() { samples = null; Changed(); Moved?.Invoke(); }
    internal event Action? Moved;
    protected override void Apply() => Moved?.Invoke();
    protected internal override bool InEditor => true;

    void Need()
    {
        var place = Node.Matrix;
        if (samples != null && from == place) return;
        from = place;
        samples = [.. Smooth([.. Points.Select(p => Vector3.Transform(p, place))], Closed)];
        along = new float[samples.Length];
        for (int i = 1; i < samples.Length; ++i) along[i] = along[i - 1] + Vector3.Distance(samples[i - 1], samples[i]);
    }
    /// <summary>Points about a metre apart on the smooth curve through a few.</summary>
    public static List<Vector3> Smooth(IReadOnlyList<Vector3> p, bool closed, float step = 1)
    {
        var r = new List<Vector3>(); int n = p.Count;
        if (n < 2) { r.AddRange(p); return r; }
        Vector3 At(int i) => closed ? p[(i % n + n) % n] : i < 0 ? p[0] * 2 - p[1] : i >= n ? p[n - 1] * 2 - p[n - 2] : p[i];
        for (int i = 0; i < (closed ? n : n - 1); ++i)
        {
            Vector3 a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
            // Centripetal, so uneven spacing never makes loops
            float t1 = MathF.Sqrt(MathF.Max(1e-4f, Vector3.Distance(a, b))), t2 = t1 + MathF.Sqrt(MathF.Max(1e-4f, Vector3.Distance(b, c))), t3 = t2 + MathF.Sqrt(MathF.Max(1e-4f, Vector3.Distance(c, d)));
            int k = Math.Max(1, (int)(Vector3.Distance(b, c) / step));
            for (int j = 0; j < k; ++j)
            {
                float t = t1 + (t2 - t1) * j / k;
                var x = Vector3.Lerp(a, b, t / t1); var y = Vector3.Lerp(b, c, (t - t1) / (t2 - t1)); var z = Vector3.Lerp(c, d, (t - t2) / (t3 - t2));
                r.Add(Vector3.Lerp(Vector3.Lerp(x, y, t / t2), Vector3.Lerp(y, z, (t - t1) / (t3 - t1)), (t - t1) / (t2 - t1)));
            }
        }
        r.Add(closed ? r[0] : p[n - 1]);
        return r;
    }
    [Hide] public float Length { get { Need(); return along.Length > 0 ? along[^1] : 0; } }
    /// <summary>The curve as points about a metre apart, in the world.</summary>
    [Hide] public IReadOnlyList<Vector3> Line { get { Need(); return samples!; } }
    (int, float) Find(float metres)
    {
        Need();
        float l = along[^1]; metres = Closed ? (metres % l + l) % l : Math.Clamp(metres, 0, l);
        int i = Array.BinarySearch(along, metres); if (i < 0) i = ~i - 1; i = Math.Clamp(i, 0, along.Length - 2);
        return (i, (metres - along[i]) / MathF.Max(1e-6f, along[i + 1] - along[i]));
    }
    public Vector3 At(float metres) { if (Points.Count < 2) return Position; var (i, t) = Find(metres); return Vector3.Lerp(samples![i], samples[i + 1], t); }
    public Vector3 Direction(float metres) => (At(metres + .75f) - At(metres - .75f)).Unit(Vector3.UnitZ);
    /// <summary>Position and heading, for placing things along it.</summary>
    public (Vector3 at, Quaternion turn) Pose(float metres, float right = 0, float up = 0)
    {
        var d = Direction(metres); var side = Vector3.Cross(Vector3.UnitY, d).Unit(Vector3.UnitX);
        return (At(metres) + side * right + Vector3.UnitY * up, Maths.Look(d));
    }
    /// <summary>Metres along the line to the point closest to a place. near limits the search to the surroundings of an earlier answer.</summary>
    public float Nearest(Vector3 to, float near = -1, float reach = 60)
    {
        Need(); float best = float.MaxValue, at = 0; int n = samples!.Length;
        int start = 0, count = n - 1;
        if (near >= 0) { start = Find(near - reach).Item1; count = Math.Min(n - 1, (int)(reach * 2) + 2); }
        for (int k = 0; k < count; ++k)
        {
            int i = start + k; if (i >= n - 1) { if (!Closed) break; i -= n - 1; }
            Vector3 a = samples[i], ab = samples[i + 1] - a; float t = Maths.Clamp01(Vector3.Dot(to - a, ab) / MathF.Max(1e-6f, ab.LengthSquared())), d = Vector3.DistanceSquared(to, a + ab * t);
            if (d < best) { best = d; at = along[i] + t * (along[i + 1] - along[i]); }
        }
        return at;
    }
    /// <summary>1 / radius of the bend in the plane, positive to the right.</summary>
    public float Bend(float metres, float span = 8)
    {
        var a = (At(metres) - At(metres - span)).Flat().Unit(); var b = (At(metres + span) - At(metres)).Flat().Unit();
        return Maths.AngleDelta(MathF.Atan2(a.X, a.Z), MathF.Atan2(b.X, b.Z)) / span;
    }
    /// <summary>Repeat something along the line, such as posts or lamps. place gets the distance, position and heading.</summary>
    public void Along(float every, Action<float, Vector3, Quaternion> place, float right = 0, float up = 0)
    {
        int n = Math.Max(1, (int)MathF.Round(Length / every));
        for (int i = 0; i < (Closed ? n : n + 1); ++i) { float s = Length * i / n; var (at, turn) = Pose(s, right, up); place(s, at, turn); }
    }
}

/// <summary>What a Traveller does at the end of its way.</summary>
public enum AtEnd { Stop, Again, Back }
/// <summary>
/// Moves its node along a Spline at a steady speed: marching soldiers, patrols, trains, lifts, birds, a flying camera. A figure with a Gait steps as fast as it moves,
/// so thousands of metres and hundreds of walkers need no code and no physics. People who find their own way use Walker, cars use Pilot.
/// </summary>
[Menu("Gameplay", "route")]
public sealed class Traveller : Component
{
    [Hide] public Spline? Route { get; set; }
    /// <summary>In m/s.</summary>
    public float Speed { get; set; } = 1.6f;
    /// <summary>Metres to the right of the line, and above it.</summary>
    public float Aside { get; set; }
    public float Above { get; set; }
    /// <summary>Stands on the land under the line instead of on the line.</summary>
    public bool OnLand { get; set; } = true;
    public AtEnd End { get; set; }
    /// <summary>Metres from the start of the line. Set it to begin somewhere else.</summary>
    [Hide] public float Along { get; set { field = value; moved = true; } }
    /// <summary>At the end of a way that stops there.</summary>
    [Hide] public bool Arrived { get; private set; }
    /// <summary>Raised at the end of the line, every time it gets there.</summary>
    public event Action? Reached;
    float way = 1, aside; bool moved = true;
    /// <summary>Where it will be in some seconds, for aiming ahead of it.</summary>
    public Vector3 Ahead(float seconds) => Route is { } r ? Place(r, Along + Speed * way * seconds) : Position;
    Vector3 Place(Spline r, float along) { var p = r.Pose(along, moved ? Aside : aside, Above).at; return OnLand && Terrain.Main is { } land ? land.On(p.X, p.Z, Above) : p; }
    public override void Start() { aside = Aside; Tick(); }
    public override void Tick()
    {
        if (Route is not { Alive: true } r || r.Points.Count < 2) return;
        bool jump = moved; float length = r.Length, to = Along + Speed * way * (jump ? 0 : Time.Step);
        if (!r.Closed && (to > length || to < 0))
        {
            to = Math.Clamp(to, 0, length); bool first = !Arrived;
            if (End == AtEnd.Again) { to = way > 0 && Speed > 0 ? 0 : length; jump = true; } else if (End == AtEnd.Back) way = -way; else Arrived = true;
            if (first) Reached?.Invoke(); if (!running) return;
        }
        else { if (r.Closed && to >= length) { to -= length; Reached?.Invoke(); if (!running) return; } Arrived = false; }
        Along = to; moved = false; aside = jump ? Aside : Maths.Damp(aside, Aside, 2, Time.Step);
        var ahead = r.Direction(to) * (Speed * way < 0 ? -1 : 1); if (OnLand) ahead = ahead.Flat(); var turn = Maths.Look(ahead.Unit(Node.Forward)); var at = Place(r, to);
        if (jump) Node.Teleport(at, turn); else { Node.Position = at; Node.Rotation = turn; }
    }
}

public enum Sides { None, Left, Right, Both }

/// <summary>A river along the Spline on the same node. It digs its own bed, runs downhill from the first point to the last, foams where it is steep, and carries whatever swims.</summary>
[Menu("World", "waves")]
public sealed class River : Component
{
    public float Width { get; set { field = value; Changed(); } } = 10;
    /// <summary>Metres from the surface to the bed in the middle.</summary>
    public float Depth { get; set { field = value; Changed(); } } = 1.6f;
    /// <summary>Metres per second on level ground.</summary>
    public float Speed { get; set { field = value; Changed(); } } = 1.2f;
    [Range(0, 1)] public float Clarity { get; set { field = value; Changed(); } } = .6f;
    [Range(0, 1)] public float Waves { get; set { field = value; Changed(); } } = .4f;
    public Color Color { get; set { field = value; Changed(); } } = new(.13f, .19f, .15f);
    /// <summary>Metres over which the bank rises to the land beside it.</summary>
    public float Bank { get; set { field = value; Changed(); } } = 8;
    /// <summary>Boulders and pebbles in the bed and along the banks.</summary>
    [Range(0, 1)] public float Stones { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Find its own height in the land. Off takes the heights of the points.</summary>
    public bool FitTerrain { get; set { field = value; Changed(); } } = true;
    protected internal override bool InEditor => true;
    internal static readonly List<River> All = [];
    readonly List<Node> made = []; List<Vector3> top = []; Spline? line; Bounds box;

    public override void Start() { line = Node.Need<Spline>(); line.Moved += Changed; All.Add(this); Build(); }
    public override void Stop() { if (line != null) line.Moved -= Changed; All.Remove(this); Clear(); Terrain.Main?.Carve(this, null); }
    protected override void Apply() { if (!First) Build(); }
    void Clear() { foreach (var n in made) { n.Get<MeshView>()?.Mesh?.Free(); n.Destroy(); } made.Clear(); }

    // The nearest point of its line within reach, or -1
    int Near(float x, float z, float reach, out float distance)
    {
        distance = reach; int found = -1;
        if (top.Count < 2 || x < box.Min.X - reach || x > box.Max.X + reach || z < box.Min.Z - reach || z > box.Max.Z + reach) return -1;
        var p = new Vector2(x, z); float best = reach * reach;
        // Points are two metres apart, so a coarse pass finds the neighbourhood.
        for (int i = 0; i < top.Count; i += 8) if (Vector2.DistanceSquared(top[i].XZ(), p) < MathF.Pow(reach + 18, 2))
            for (int k = Math.Max(0, i - 8); k < Math.Min(top.Count, i + 9); ++k) { float d = Vector2.DistanceSquared(top[k].XZ(), p); if (d < best) { best = d; found = k; } }
        distance = MathF.Sqrt(best); return found;
    }
    /// <summary>Metres from the middle of the river, or infinity further than reach.</summary>
    public float Distance(float x, float z, float reach = 40) => Near(x, z, reach, out float d) < 0 ? float.PositiveInfinity : d;
    /// <summary>The nearest water to a listener: how wild it is there, 0 to 1, or -1 when out of reach.</summary>
    internal static float Hear(Vector3 ear, float reach, out Vector3 at)
    {
        at = default; float best = reach, wild = -1;
        foreach (var r in All) if (r.Near(ear.X, ear.Z, best + r.Width / 2, out float d) is >= 0 and var i && Vector3.Distance(r.top[i], ear) is var far && far - r.Width / 2 < best)
        {
            best = MathF.Max(0, far - r.Width / 2); at = r.top[i] + (ear - r.top[i]).Flat().ClampLength(r.Width * .4f);
            wild = Maths.Clamp01(r.Steep(i) * 1.6f + (r.Speed - 1) * .12f + r.Waves * r.Width * .01f);
        }
        return wild;
    }
    /// <summary>Its surface and the way it flows in m/s, or nothing beside it.</summary>
    public (float height, Vector3 flow)? At(float x, float z)
    {
        int found = Near(x, z, Width / 2, out _); if (found < 0) return null;
        var way = top[Math.Min(found + 1, top.Count - 1)] - top[Math.Max(found - 1, 0)];
        return (top[found].Y, way.Unit() * Speed * (1 + 3 * Steep(found)));
    }
    float Steep(int i) { var d = top[Math.Min(i + 2, top.Count - 1)] - top[Math.Max(i - 2, 0)]; return Maths.Clamp01(-d.Y / MathF.Max(.1f, d.Flat().Length()) * 2.2f - .14f); }

    void Build()
    {
        Clear();
        if (line is not { Points.Count: > 1 }) { Terrain.Main?.Carve(this, null); return; }
        var land = Terrain.Main; int n = Math.Max(2, (int)(line.Length / 2) + 1);
        top = [.. Enumerable.Range(0, n).Select(i => line.At(line.Length * i / (n - 1)))];
        void Fit()
        {
            // Below both banks everywhere, and never uphill.
            for (int i = 0; i < n; ++i)
            {
                var side = Vector3.Cross(Vector3.UnitY, line.Direction(line.Length * i / (n - 1))).Unit(Vector3.UnitX) * Width * .6f; var p = top[i];
                p.Y = MathF.Min(land!.Height(p.X, p.Z), MathF.Min(land!.Height(p.X + side.X, p.Z + side.Z), land!.Height(p.X - side.X, p.Z - side.Z))) - .5f; top[i] = p;
            }
            for (int i = 1; i < n; ++i) top[i] = top[i] with { Y = MathF.Min(top[i].Y, top[i - 1].Y - .004f) };
            for (int pass = 0; pass < 6; ++pass) for (int i = 1; i < n - 1; ++i) top[i] = top[i] with { Y = MathF.Min(top[i].Y, (top[i - 1].Y + top[i].Y + top[i + 1].Y) / 3) };
        }
        bool fresh = FitTerrain; // the land as it is without this river, which the editor sees to
        land?.Carve(this, () => { if (fresh) Fit(); fresh = false; land.Level(top, Width, Bank, -.35f); Banks(land); });
        box = new(top[0], top[0]); foreach (var p in top) box = box.With(p);
        if (land != null) Shingle();
        var water = new Material(Color.White, .05f) { Surface = "Stream", Blend = Blend.Alpha, NoShadow = true, VertexColors = true, [0] = new(Speed, Width, Clarity, Waves), [1] = Color.Linear };
        const int across = 12; float wide = Width * 1.6f;
        for (int a = 0; a < n - 1; a += 32)
        {
            int b = Math.Min(n - 1, a + 32); var origin = top[(a + b) / 2]; var m = new MeshBuilder { Detail = false, Borders = true }; m.Part(water);
            for (int j = a; j <= b; ++j) for (int i = 0; i <= across; ++i)
            {
                var d = (top[Math.Min(j + 1, n - 1)] - top[Math.Max(j - 1, 0)]).Unit(); var side = Vector3.Cross(Vector3.UnitY, d).Unit(Vector3.UnitX); float u = i / (float)across;
                m.Tint = new Color(1, 1, 1); m.Tint = Color.FromLinear(new(Steep(j), 0, 0, 1));
                m.Vertex(top[j] + side * (u - .5f) * wide - origin, Vector3.Cross(d, side).Unit(), new((u - .5f) * wide + Width / 2, j * 2));
            }
            for (int j = 0; j < b - a; ++j) for (int i = 0; i < across; ++i) { int q = j * (across + 1) + i; m.Triangle(q, q + 1, q + across + 2).Triangle(q, q + across + 2, q + across + 1); }
            var node = Node.Spawn("Water"); node.Helper = true; node.Position = origin; node.Rotation = Quaternion.Identity; made.Add(node);
            node.Add<MeshView>(v => { v.Mesh = m.Create(); v.Shadows = false; });
        }
    }
    int Seed => (int)(top[0].X * 7 + top[0].Z * 3);
    /// <summary>An uneven shore: bays and bars, and gravel that comes and goes.</summary>
    void Banks(Terrain land)
    {
        float wet = Width * .62f, reach = wet + Bank * .5f; int seed = Seed;
        land.Shape(top, reach, (p, d) => (Depth + .35f) * (Maths.Smooth(Width * .16f, Width * .58f, d) - 1) + (Noise.Fbm(p.X * .16f + seed, p.Z * .16f, 3) * .9f + Noise.Fbm(p.X * .6f, p.Z * .6f + seed, 2) * .22f) * Maths.Smooth(Width * .1f, Width * .4f, d) * Maths.Smooth(reach, wet, d));
        var rng = new Rng((ulong)Math.Abs(seed));
        for (int i = 0; i < top.Count; ++i)
        {
            land.Paint(top[i], Width * .62f, new(.7f, 0, .1f, 0), .95f);
            for (int side = -1; side <= 1; side += 2)
            {
                var across = Vector3.Cross(Vector3.UnitY, line!.Direction(line.Length * i / (top.Count - 1))).Unit(Vector3.UnitX) * side;
                float n = Noise.Fbm(i * .11f + side * 40, seed, 3) * .5f + .5f;
                land.Paint(top[i] + across * (Width * .5f + n * Bank * .35f), 1.2f + n * Bank * .3f, new(rng.Range(.35f, .8f), rng.Range(0, .25f), rng.Range(0, .3f), rng.Range(.5f, 1)), n * .8f);
            }
        }
    }
    void Shingle()
    {
        if (Stones <= 0) return;
        float wet = Width * .62f, reach = wet + Bank * .5f; int seed = Seed;
        var node = Node.Spawn("Stones"); node.Helper = true; made.Add(node);
        float Share(Vector3 p, float inside, float outside, float patches) => Distance(p.X, p.Z, reach + 2) is var d && d > reach + 1 ? 0 : Maths.Lerp(inside, outside, Maths.Smooth(Width * .3f, Width * .5f, d)) * Maths.Smooth(reach + 1, wet, d) * Maths.Smooth(-patches, patches, Noise.Fbm(p.X * .09f, p.Z * .09f + seed, 2)) * Stones * 2;
        node.Add<Scatter>(s =>
        {
            var stone = Surfaces.Rock(Scan.MossRock, 1.4f);
            s.Add(new() { Meshes = [.. Enumerable.Range(0, 4).Select(i => Mesh.Rock(1.5f, 70 + i, .45f))], Material = stone, Every = 2.4f, Size = new(.35f, 1.7f), Distance = 260, MaxSlope = 80, KeepOffPaths = false, Tilt = true, Sink = .35f, Solid = Shape.Ball(.62f), Where = p => Share(p, .16f, .5f, .3f), Seed = seed + 1 });
            s.Add(new() { Meshes = [.. Enumerable.Range(0, 5).Select(i => Mesh.Rock(.36f, 80 + i, .35f, 9))], Material = stone, Every = .7f, Size = new(.4f, 1.6f), Distance = 60, MaxSlope = 80, KeepOffPaths = false, Tilt = true, Sink = .06f, Shadows = false, Where = p => Share(p, .3f, .7f, .25f), Seed = seed + 2 });
        });
    }
}

/// <summary>A road along the Spline on the same node. It levels the terrain under itself and brings kerbs, shoulders and rails.</summary>
[Menu("World", "road")]
public sealed class Road : Component
{
    public float Width { get; set { field = value; Changed(); } } = 8;
    [Range(1, 8)] public int Lanes { get; set { field = value; Changed(); } } = 2;
    /// <summary>0 new, 1 cracked and patched.</summary>
    [Range(0, 1)] public float Wear { get; set { field = value; Changed(); } } = .35f;
    /// <summary>Degrees it leans into bends, for a bend of 100 m radius.</summary>
    public float Bank { get; set { field = value; Changed(); } } = 2;
    /// <summary>Metres of gravel or dirt beside it, where the terrain blends in.</summary>
    public float Blend { get; set { field = value; Changed(); } } = 10;
    /// <summary>Crash barriers, seen in the direction of the line.</summary>
    public Sides Rails { get; set { field = value; Changed(); } }
    /// <summary>Metres from the edge of the road to the crash barrier.</summary>
    [Range(.5f, 8)] public float RailGap { get; set { field = value; Changed(); } } = 1.1f;
    /// <summary>Red and white kerbs in tight bends.</summary>
    public bool Kerbs { get; set { field = value; Changed(); } }
    public bool FitTerrain { get; set { field = value; Changed(); } } = true;
    /// <summary>Replaces the painted asphalt. Coordinates are metres across and along.</summary>
    public Material? Material { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;
    readonly List<Node> made = [];
    Spline? line;

    public override void Start()
    {
        line = Node.Need<Spline>(); line.Moved += Changed;
        Build();
    }
    public override void Stop() { if (line != null) line.Moved -= Changed; Clear(); Terrain.Main?.Carve(this, null); }
    protected override void Apply() { if (!First) Build(); }
    void Clear() { foreach (var n in made) { n.Get<MeshView>()?.Mesh?.Free(); n.Destroy(); } made.Clear(); }
    /// <summary>Lean at a distance, in radians. Positive lowers the right side.</summary>
    public float Lean(float metres) => line == null ? 0 : Math.Clamp(line.Bend(metres, 20) * 100, -2, 2) * Bank * Maths.Degrees;
    /// <summary>A point on the surface: metres along, metres right of the middle.</summary>
    public Vector3 On(float metres, float right = 0, float up = 0)
    {
        var d = line!.Direction(metres); var side = Vector3.Cross(Vector3.UnitY, d).Unit(Vector3.UnitX);
        float lean = MathF.Sin(Lean(metres)); // on a floor instead of land the lower edge stays on the line's height
        return line.At(metres) + side * right + Vector3.UnitY * (up - right * lean + (carved ? 0 : Width / 2 * MathF.Abs(lean)));
    }
    bool carved;

    void Build()
    {
        Clear();
        if (line is not { Points.Count: > 1 }) { Terrain.Main?.Carve(this, null); return; }
        float length = line.Length, half = Width / 2;
        if (carved = FitTerrain && Terrain.Main != null)
        {
            var land = Terrain.Main!;
            var path = new List<Vector3>(); var fall = new List<float>(); float along = 0;
            for (int i = 0; i < line.Line.Count; ++i)
            {
                if (i > 0) along += Vector3.Distance(line.Line[i - 1], line.Line[i]);
                if (i % 3 == 0 || i == line.Line.Count - 1) { path.Add(line.Line[i]); fall.Add(MathF.Sin(Lean(along))); }
            }
            var middle = line.Line.Where((_, i) => i % 2 == 0).ToArray();
            land.Carve(this, () => { land.Level(path, Width + 3, Blend, .06f, fall); land.PaintPath(middle, Width + 5, new Color(1, 0, 0)); });
        }
        else Terrain.Main?.Carve(this, null);
        var asphalt = Material ?? new() { Surface = "Road", Roughness = .9f, [0] = new(Width, Lanes, Wear, .45f) };
        // Pieces of 60 m, so far parts simplify and hidden ones are skipped
        int pieces = Math.Max(1, (int)MathF.Ceiling(length / 60));
        const int across = 6;
        for (int p = 0; p < pieces; ++p)
        {
            float a = length * p / pieces, b = length * (p + 1) / pieces; int rows = Math.Max(2, (int)((b - a) / 2) + 1);
            var origin = line.At((a + b) / 2);
            float S(int j) => a + (b - a) * j / (rows - 1);
            Piece("Road", new MeshBuilder { Borders = true }.Part(asphalt).Grid(across + 2, rows - 1, (i, j) =>
            {
                float s = S(j);
                // The outer rows hang down into the ground so no gap shows
                return (i == 0 ? On(s, -half - .25f, -.45f) : i == across + 2 ? On(s, half + .25f, -.45f) : On(s, -half + Width * (i - 1) / across, .02f)) - origin;
            }, (i, j) => new(i == 0 ? -.3f : i == across + 2 ? Width + .3f : Width * (i - 1) / across, S(j))), origin, .95f);
            if (Kerbs) Kerb(a, b, origin);
            if (Rails is Sides.Left or Sides.Both) Rail(a, b, origin, -1);
            if (Rails is Sides.Right or Sides.Both) Rail(a, b, origin, 1);
        }
    }
    void Piece(string name, MeshBuilder b, Vector3 at, float friction)
    {
        var n = Node.Spawn(name); n.Helper = true; n.Position = at; n.Rotation = Quaternion.Identity; made.Add(n);
        var mesh = b.Create();
        n.Add<MeshView>(v => v.Mesh = mesh);
        n.Add<Body>(x => { x.Kind = BodyKind.Static; x.Shapes = [Shape.Exact(mesh)]; x.Friction = friction; });
    }
    static Material KerbPaint => field ??= new() { Surface = "Kerb", Roughness = .7f };
    static Material Steel => field ??= Surfaces.Metal(0, 0, .1f, new(.56f, .58f, .60f), 1);
    void Kerb(float a, float b, Vector3 origin)
    {
        var m = new MeshBuilder { Detail = false }; m.Part(KerbPaint); int n = (int)((b - a) / 1.5f); bool any = false;
        for (int j = 0; j < n; ++j)
        {
            float s = a + (b - a) * j / n, e = a + (b - a) * (j + 1) / n, bend = line!.Bend((s + e) / 2, 12);
            if (MathF.Abs(bend) < 1 / 90f) continue;
            foreach (int side in (int[])[-1, 1])
            {
                float x = Width / 2 * side, w = .9f * side; any = true;
                Vector3 p = On(s, x, .02f) - origin, q = On(e, x, .02f) - origin, r = On(s, x + w * .5f, .09f) - origin, t = On(e, x + w * .5f, .09f) - origin, u = On(s, x + w, -.1f) - origin, v = On(e, x + w, -.1f) - origin;
                void Strip(Vector3 i0, Vector3 i1, Vector3 o0, Vector3 o1)
                {
                    var normal = Vector3.Cross(i1 - i0, o0 - i0).Unit(Vector3.UnitY) * side; if (normal.Y < 0) normal = -normal;
                    int k = m.Vertex(i0, normal, new(0, s)); m.Vertex(i1, normal, new(0, e)); m.Vertex(o0, normal, new(1, s)); m.Vertex(o1, normal, new(1, e));
                    if (side > 0) m.Triangle(k, k + 2, k + 1).Triangle(k + 1, k + 2, k + 3); else m.Triangle(k, k + 1, k + 2).Triangle(k + 1, k + 3, k + 2);
                }
                Strip(p, q, r, t); Strip(r, t, u, v);
            }
        }
        if (any) Piece("Kerbs", m, origin, .8f);
    }
    void Rail(float a, float b, Vector3 origin, int side)
    {
        float x = (Width / 2 + RailGap) * side; int rows = Math.Max(2, (int)((b - a) / 3) + 1);
        // The folded W profile of a real crash barrier: height and depth towards the road
        Vector2[] profile = [new(.45f, .0f), new(.49f, .04f), new(.55f, .075f), new(.60f, .02f), new(.63f, 0), new(.66f, .02f), new(.71f, .075f), new(.77f, .04f), new(.81f, 0)];
        var m = new MeshBuilder(); m.Part(Steel);
        Vector3 P(int i, int j, float back) { float s = a + (b - a) * j / (rows - 1); return On(s, x - (profile[i].Y - back) * side, profile[i].X) - origin; }
        for (int face = 0; face < 2; ++face)
        {
            float back = face * .008f; bool flip = side > 0 != (face == 1);
            m.Grid(profile.Length - 1, rows - 1, (i, j) => P(flip ? profile.Length - 1 - i : i, j, back), (i, j) => new(profile[flip ? profile.Length - 1 - i : i].X, a + (b - a) * j / (rows - 1)));
        }
        for (float s = a; s < b - .5f; s += 3)
        {
            var at = On(s, x + .09f * side, .3f) - origin; var turn = Maths.Look(line!.Direction(s));
            m.Place = Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(at); m.Box(default, new(.1f, 1.02f, .06f)); m.Place = Matrix4x4.Identity;
        }
        Piece("Rail", m, origin, .3f);
    }
}
