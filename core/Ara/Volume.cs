namespace Ara;

/// <summary>The shapes that a Volume makes from its seed.</summary>
public enum VolumeKind { Asteroid, Island, Planet }

/// <summary>Ground without a land around it: an asteroid, a floating island, a small planet, or any shape of your own. It can be placed, turned, moved, dug and built on, and is saved with the scene.</summary>
[Menu("World", "orbit")]
public sealed class Volume : Component
{
    public VolumeKind Kind { get; set { field = value; Changed(); } } = VolumeKind.Asteroid;
    /// <summary>Metres from the middle to the outside.</summary>
    [Range(3, 400)] public float Radius { get; set { field = value; Changed(); } } = 20;
    /// <summary>Another number is another shape.</summary>
    public int Seed { get; set { field = value; Changed(); } } = 1;
    /// <summary>Metres between the points of the ground. Smaller shows finer edges and costs more.</summary>
    [Range(.2f, 4)] public float Grain { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Metres of soil over the rock, on what faces up. Asteroids have none.</summary>
    [Range(0, 20)] public float SoilDepth { get; set; } = 2;
    /// <summary>What runs through the rock in veins. The first three are seen on the walls.</summary>
    public List<Earth> Ores { get; set; } = [];
    /// <summary>Set it when the volume travels or turns, so that it pushes what is in its way.</summary>
    public bool Moves { get; set; }
    /// <summary>The Volume surface: rock, soil and grass by slope. Its values are those of Surfaces.Terrain.</summary>
    public Material? Material { get; set; }
    /// <summary>Your own shape in place of Kind: gets a point in local metres and returns how far outside it lies, less than 0 inside. Set Size as well.</summary>
    [Hide] public Func<Vector3, float>? Shape { get; set; }
    /// <summary>The box around your own Shape.</summary>
    [Hide] public Vector3 Size { get; set; }
    protected internal override bool InEditor => true;

    Mass? mass; bool stale;
    Matrix4x4 Inward { get { Matrix4x4.Invert(Node.Matrix, out var m); return m; } }
    bool Round => Shape == null && Kind == VolumeKind.Planet;
    public override void Start() { Make(); }
    void Make()
    {
        mass?.Clear();
        Material ??= Kind switch
        {
            VolumeKind.Asteroid when Shape == null => new Material { Surface = "Volume", Roughness = 1 }.With(3, ((Color)"#5d5853").Linear),
            VolumeKind.Planet when Shape == null => new Material { Surface = "Volume", Roughness = 1 }.With(0, new Vector4(.75f, 0, Radius * 1.075f, 1)),
            _ => new Material { Surface = "Volume", Roughness = 1 }.With(0, new Vector4(.8f, 0, 0, 0))
        };
        Material.VertexColors = true; for (int i = 0; i < Math.Min(3, Ores.Count); ++i) Material.With(5 + i, Ores[i].Color.Linear with { W = Ores[i].Metal > 0 ? -Ores[i].Metal : Ores[i].Glow });
        using (new App.Timed("Volumes")) { mass = new(this) { Cell = Grain, Ores = Ores }; mass.Grow(); }
        if (waiting != null) { Return(waiting); waiting = null; } else if ((waits ?? (Data != null && Assets.Exists(Data) ? File.ReadAllBytes(Assets.Full(Data)) : null)) is { Length: > 0 } old) mass.Unpack(old, true);
        waits = null; mass.Step(true); Together.Here(this);
    }
    protected override void Apply() { mass?.Dress(); stale = true; }
    public override void Tick() => mass?.Step();
    public override void Frame() { if (stale && !World.Playing) { stale = false; Make(); } if (mass == null) return; if (!World.Playing) mass.Step(); if (mass.Opened) Skylight.Frame(); }
    public override void Stop() { mass?.Clear(); mass = null; }

    /// <summary>Take a ball of ground away. Returns what came out of it.</summary>
    public Haul Dig(Vector3 at, float radius) => Dig(Form.Ball(at, radius));
    /// <summary>Take ground away. All shapes are given in the world, wherever the volume is and however it is turned.</summary>
    public Haul Dig(Form form) => Change(Voxels.Do.Dig, form, 0);
    /// <summary>Put a ball of ground there.</summary>
    public Haul Fill(Vector3 at, float radius, Earth? of = null) => Fill(Form.Ball(at, radius), of);
    /// <summary>Put ground there. It is rock unless you name one of the Ores or Earth.Soil.</summary>
    public Haul Fill(Form form, Earth? of = null) => Change(Voxels.Do.Fill, form, (mass ?? throw Early).Number(of ?? Earth.Rock));
    /// <summary>Round off edges and steps.</summary>
    public void Soften(Vector3 at, float radius, float strength = .5f) => Change(Voxels.Do.Soften, Form.Ball(at, radius), 0, strength);
    /// <summary>Turn the ground in a shape into another kind.</summary>
    public void Paint(Form form, Earth of) => Change(Voxels.Do.Paint, form, (mass ?? throw Early).Number(of));
    Haul Change(Voxels.Do what, Form form, int kind, float strength = 1) { if (what == Voxels.Do.Dig) Fx.Wipe(form); return (mass ?? throw Early).Change(what, form.Seen(Inward), kind, strength, this); }
    internal void Hear(int op, Wire w) => mass?.Hear(op, w);
    /// <summary>Everything that was dug, filled and painted since it was made, in few bytes. Put it into your save, and give it back to the same volume.</summary>
    [Hide] public byte[] Changes { get => mass?.Pack() ?? []; set { if (mass == null) { waits = value; return; } mass.Unpack(value, true); mass.Step(true); Together.Replaced(this); } }
    byte[]? waits; object? waiting;
    internal override object? Keep() => mass?.Kept;
    internal override void Return(object state) { if (mass == null) waiting = state; else mass.Return((Dictionary<(int, int, int), (short[]?, byte[]?, bool)>)state); }
    /// <summary>The file in Assets that holds what was changed in the editor.</summary>
    [Hide] public string? Data { get; set; }
    internal void Store(string scene) { var changes = Changes; if (changes.Length == 0 && Data == null) return; Data ??= Path.ChangeExtension(scene, $".{Node.Name.ToLowerInvariant()}-{Node.Id}.dug"); File.WriteAllBytes(Assets.Full(Data), changes); }
    static InvalidOperationException Early => new("This volume has not started yet. Use Ready() on its component first");

    /// <summary>True in the ground, false in the air and in what was dug.</summary>
    public bool Solid(Vector3 at) => Distance(at) < 0;
    /// <summary>Metres to the surface, less than 0 in the ground. Exact only close to it.</summary>
    public float Distance(Vector3 at) => (mass ?? throw Early).At(Vector3.Transform(at, Inward));
    /// <summary>What the ground is made of at a point.</summary>
    public Earth KindAt(Vector3 at) => mass!.Named(mass.Kind(Vector3.Transform(at, Inward)));
    /// <summary>What a foot meets at a point.</summary>
    public Stuff Stuff(Vector3 at) { var local = Vector3.Transform(at, Inward); var up = Round ? local.Unit(Vector3.UnitY) : Vector3.UnitY; var kind = mass!.Named(mass.Kind(local - up * .12f)); return kind == Earth.Soil && mass.Depth(local) < .25f && mass.Touched(local - up * .12f) == 0 && (Shape != null || Kind != VolumeKind.Asteroid) ? Ara.Stuff.Grass : kind.Stuff; }
    internal bool Near(Bounds b) => mass != null && mass.Reach is var r && b.Moved(Inward) is var l && l.Max.X > r.Min.X && l.Min.X < r.Max.X && l.Max.Y > r.Min.Y && l.Min.Y < r.Max.Y && l.Max.Z > r.Min.Z && l.Min.Z < r.Max.Z;

    // ---- shapes
    static float Fbm(Vector3 p, int octaves, int seed) { float sum = 0, size = .5f; for (int i = 0; i < octaves; ++i) { sum += Noise.At(p, seed + i * 31) * size; p = p * 2.03f + new Vector3(11.7f); size *= .5f; } return sum; }
    internal (Bounds box, Func<Vector3, float> far) Plan()
    {
        float r = Radius; int seed = Seed;
        if (Shape != null) return (new(-Size / 2, Size / 2), Shape);
        switch (Kind)
        {
            case VolumeKind.Asteroid:
                var rng = new Rng((ulong)seed * 131 + 7); var stretch = new Vector3(rng.Range(.72f, 1f), rng.Range(.6f, .85f), rng.Range(.8f, 1f)); var pits = Enumerable.Range(0, 12).Select(_ => (at: rng.Direction, size: rng.Range(.12f, .42f) * rng.Range(.6f, 1f))).ToArray();
                return (new(new Vector3(-r * 1.15f), new Vector3(r * 1.15f)), p =>
                {
                    var q = p / (stretch * r); float d = q.Length(); if (d is > 1.7f or < .3f) return (d - 1) * r * .7f; var n = q / MathF.Max(d, .001f);
                    float h = 1 + Fbm(n * 1.3f, 2, seed) * .5f + (.28f - MathF.Abs(Fbm(n * 3.1f, 3, seed + 90))) * .16f;
                    foreach (var (at, size) in pits) { float c = Vector3.Distance(n, at) / size; if (c < 1.35f) h += size * .28f * (c < 1 ? c * c - 1 : 0) + size * .07f * MathF.Exp(-(c - 1) * (c - 1) * 40); }
                    return (d - h) * r * .72f + Fbm(p / 2.3f, 2, seed + 40) * .5f;
                });
            case VolumeKind.Planet:
                return (new(new Vector3(-r * 1.2f), new Vector3(r * 1.2f)), p =>
                {
                    float d = p.Length(); if (d > r * 1.4f || d < r * .6f) return d - r; var n = p / MathF.Max(d, .001f);
                    float land = Fbm(n * 1.7f, 4, seed), peaks = Maths.Smooth(.05f, .3f, land) * (.5f - MathF.Abs(Fbm(n * 4.3f, 4, seed + 60)) * 1.3f);
                    return (d - r * (1 + land * .11f + peaks * .13f)) * .85f;
                });
            default:
                return (new(new(-r * 1.15f, -r * 1.25f, -r * 1.15f), new(r * 1.15f, r * .4f, r * 1.15f)), p =>
                {
                    float a = MathF.Sqrt(p.X * p.X + p.Z * p.Z), way = MathF.Atan2(p.Z, p.X); var turn = new Vector3(MathF.Cos(way), 0, MathF.Sin(way)); float down = Maths.Clamp01(-p.Y / (r * 1.1f));
                    float shore = r * (.86f + Noise.At(turn * 1.4f, seed) * .22f + Noise.At(turn * 3.7f, seed + 3) * .08f), hills = (Noise.Fbm(p.X / (r * .6f), p.Z / (r * .6f), 4, .5f, seed) * .16f + Maths.Smooth(shore, shore * .3f, a) * .1f - .03f) * r;
                    // Below it narrows to a few roots of rock
                    float narrow = shore * MathF.Pow(1 - down, .62f + Noise.At(turn * 2.1f, seed + 9) * .3f) * (1 + Fbm(new Vector3(turn.X * 3, p.Y / r * 1.6f, turn.Z * 3), 3, seed + 5) * .5f), side = (a - narrow) * .62f + Maths.Smooth(.6f, 1, down) * r * .22f, over = p.Y - hills;
                    float edge = MathF.Max(0, 1 - MathF.Abs(over - side) / 2.5f); return MathF.Max(over, side) + edge * edge * .6f + (over < -.8f ? Fbm(p / 2.7f, 2, seed + 40) * .9f * Maths.Smooth(-.8f, -3, over) : 0);
                });
        }
    }

    sealed class Mass(Volume own) : Voxels
    {
        // The shape before anybody dug: all points of the chunks its surface runs through, and eight corners of the others
        const float Scale = 32767 / 64f; readonly Dictionary<(int, int, int), short[]> made = []; readonly Dictionary<(int, int, int), float[]> plain = [];
        readonly Func<Vector3, float> far = own.Plan().far; internal readonly Bounds Reach = own.Plan().box; internal bool Opened;
        internal void Grow()
        {
            float side = N * Cell; int Low(float v) => (int)MathF.Floor((v - Cell * 3) / side); int High(float v) => (int)MathF.Floor((v + Cell * 3) / side); var keys = new List<(int x, int y, int z)>();
            for (int z = Low(Reach.Min.Z); z <= High(Reach.Max.Z); ++z) for (int y = Low(Reach.Min.Y); y <= High(Reach.Max.Y); ++y) for (int x = Low(Reach.Min.X); x <= High(Reach.Max.X); ++x) keys.Add((x, y, z));
            var all = new (short[]? made, float[]? plain, bool cut)[keys.Count];
            Parallel.For(0, keys.Count, k =>
            {
                var (x, y, z) = keys[k]; var from = new Vector3(x, y, z) * side; float middle = far(from + new Vector3(side / 2));
                if (MathF.Abs(middle) > side * 1.9f) { var c = new float[8]; for (int i = 0; i < 8; ++i) c[i] = far(from + new Vector3(i & 1, i >> 1 & 1, i >> 2) * side); all[k].plain = c; return; }
                var a = new short[N * N * N]; bool inside = false, outside = false;
                for (int c = 0, i = 0; c < N; ++c) for (int b = 0; b < N; ++b) for (int u = 0; u < N; ++u, ++i) { float d = far(from + new Vector3(b, u, c) * Cell); a[i] = (short)Math.Clamp(d * Scale, -32767, 32767); inside |= d < 0; outside |= d >= 0; }
                all[k] = (a, null, true);
            });
            for (int k = 0; k < keys.Count; ++k) { if (all[k].made is { } m) { made[keys[k]] = m; dirty.Add(keys[k]); } else plain[keys[k]] = all[k].plain!; }
        }
        protected override void Column(int x, int y, int z, Span<float> into)
        {
            int cx = x >> 5, cz = z >> 5, held = int.MinValue; short[]? a = null; float[]? p = null;
            for (int i = 0; i < into.Length; ++i)
            {
                int v = y + i, cy = v >> 5; if (cy != held) { held = cy; if (!made.TryGetValue((cx, cy, cz), out a)) plain.TryGetValue((cx, cy, cz), out p); else p = null; }
                if (a != null) into[i] = a[((z & 31) * N + (x & 31)) * N + (v & 31)] / Scale;
                else if (p != null) { float u = (x & 31) / 32f, w = (v & 31) / 32f, s = (z & 31) / 32f; into[i] = Maths.Lerp(Maths.Lerp(Maths.Lerp(p[0], p[1], u), Maths.Lerp(p[2], p[3], u), w), Maths.Lerp(Maths.Lerp(p[4], p[5], u), Maths.Lerp(p[6], p[7], u), w), s); }
                else into[i] = 64;
            }
        }
        protected override Node Parent => own.Node;
        protected override Material? Look => own.Material;
        protected override bool Whole => true;
        protected override bool Moves => own.Moves;
        protected override void Changed(int x, int low, int high, int z) => Opened = true;
        protected override float SoilAt(Vector3 at, Vector3 up) => own.Kind == VolumeKind.Asteroid && own.Shape == null ? 0 : own.SoilDepth * (1 + Noise.At(at / 9, 5) * .5f) * Maths.Smooth(.55f, .85f, Vector3.Dot(up, own.Round ? at.Unit(Vector3.UnitY) : Vector3.UnitY));
        internal void Dress() { foreach (var c in chunks.Values) if (c.view != null) c.view.Material = own.Material; }
    }
}

public static partial class World
{
    static Volume Mass(string name, Vector3 at, VolumeKind kind, float radius, int seed, Earth[] ores) => Spawn(name, at).Add<Volume>(v => { v.Kind = kind; v.Radius = radius; v.Seed = seed; v.Ores = [.. ores]; if (radius > 60) v.Grain = 1; }).Ready();
    /// <summary>A rock in space that can be dug.</summary>
    public static Volume Asteroid(Vector3 at, float radius = 20, int seed = 1, params Earth[] ores) => Mass("Asteroid", at, VolumeKind.Asteroid, radius, seed, ores);
    /// <summary>An island in the sky: grass on top, rock below.</summary>
    public static Volume Island(Vector3 at, float radius = 30, int seed = 1, params Earth[] ores) => Mass("Island", at, VolumeKind.Island, radius, seed, ores);
    /// <summary>A small planet with hills and snow on its peaks. Up is away from its middle.</summary>
    public static Volume Planetoid(Vector3 at, float radius = 60, int seed = 1, params Earth[] ores) => Mass("Planet", at, VolumeKind.Planet, radius, seed, ores);
    /// <summary>Ground in a shape of your own: the function gets a point in local metres and returns how far outside it lies, less than 0 inside.</summary>
    public static Volume Volume(Vector3 at, Vector3 size, Func<Vector3, float> shape) => Spawn("Volume", at).Add<Volume>(v => { v.Size = size; v.Shape = shape; }).Ready();

    /// <summary>Dig whatever ground is there: the terrain and every volume that the shape touches.</summary>
    public static Haul Dig(Form form)
    {
        var got = Ara.Terrain.Main is { } land && land.Reaches(form.Bounds) ? land.Dig(form) : default;
        foreach (var b in All<Blocks>()) b.Dig(form); foreach (var v in All<Volume>()) if (v.Near(form.Bounds) && v.Dig(form) is { Total: > 0 } more && more.Total > got.Total) got = more;
        return got;
    }
}
