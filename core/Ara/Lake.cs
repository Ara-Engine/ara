namespace Ara;

/// <summary>Still water at the height of its node: a pond, a mountain lake, a swimming pool, a flooded cellar. On a Terrain it digs its own bed with an uneven shore; anywhere else it fills
/// the basin you build around it. Move the node up or down and the water rises or falls.</summary>
[Menu("World", "droplets")]
public sealed class Lake : Component
{
    /// <summary>Metres across and along.</summary>
    public Vector2 Size { get; set { field = value; Changed(); } } = new(60, 40);
    /// <summary>Straight edges and corners, for pools, tanks and canals.</summary>
    public bool Square { get; set { field = value; Changed(); } }
    /// <summary>Metres of water in the middle, where it digs.</summary>
    public float Depth { get; set { field = value; Changed(); } } = 4;
    [Range(0, 1)] public float Clarity { get; set { field = value; Changed(); } } = .6f;
    /// <summary>0 a mirror, .3 a light wind, 1 ruffled all over.</summary>
    [Range(0, 1)] public float Waves { get; set { field = value; Changed(); } } = .3f;
    public Color Color { get; set { field = value; Changed(); } } = new(.10f, .20f, .19f);
    /// <summary>Metres over which the shore rises to the land around it.</summary>
    public float Bank { get; set { field = value; Changed(); } } = 10;
    /// <summary>Boulders and pebbles along the shore.</summary>
    [Range(0, 1)] public float Stones { get; set { field = value; Changed(); } } = .4f;
    /// <summary>Tall grass that stands in the shallows, in groups.</summary>
    [Range(0, 1)] public float Reeds { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Shapes the Terrain. Off fills the land only where it already lies lower.</summary>
    public bool Dig { get; set { field = value; Changed(); } } = true;
    protected internal override bool InEditor => true;
    internal static readonly List<Lake> All = [];
    readonly List<Node> made = []; Mesh? mesh;

    public override void Start() { All.Add(this); Build(); }
    public override void Stop() { All.Remove(this); Clear(); Terrain.Main?.Carve(this, null); }
    protected override void Apply() { if (!First) Build(); }
    public override void Guide() => Sketch.Box(default, new(Size.X, .1f, Size.Y), Node.Matrix, new(.3f, .8f, 1));
    void Clear() { mesh?.Free(); mesh = null; foreach (var n in made) n.Destroy(); made.Clear(); }

    /// <summary>Metres from the shore: positive on the water, negative on land. The shore on a terrain has bays.</summary>
    public float Inside(float x, float z)
    {
        var p = Node.ToLocal(new(x, Position.Y, z)); float a = Size.X / 2, b = Size.Y / 2, small = MathF.Min(a, b);
        if (Square) return MathF.Min(a - MathF.Abs(p.X), b - MathF.Abs(p.Z));
        float r = MathF.Sqrt(p.X * p.X / (a * a) + p.Z * p.Z / (b * b)), far = (1 - r) * small;
        if (Dig && Terrain.Main != null && MathF.Abs(far) < small * .6f) far += (Noise.Fbm(x * 1.7f / small + 7, z * 1.7f / small, 3) * .34f + Noise.Fbm(x * .22f, z * .22f + 3, 2) * MathF.Min(.1f, 1.2f / small)) * small * (1 - MathF.Abs(far) / (small * .6f));
        return far;
    }
    /// <summary>Its surface, or nothing beside it.</summary>
    public float? At(float x, float z) => Vector2.DistanceSquared(new(x, z), Position.XZ()) < Size.LengthSquared() / 2 && Inside(x, z) > 0 ? Position.Y : null;
    /// <summary>The lake that a point is under, if any.</summary>
    internal static Lake? Over(Vector3 at) { foreach (var l in All) if (at.Y < l.Position.Y && at.Y > l.Position.Y - 200 && l.At(at.X, at.Z) != null && !(Terrain.Main is { } land && land.Covers(at.X, at.Z) && land.Height(at.X, at.Z) > at.Y)) return l; return null; }
    /// <summary>What the eye sees through it: the share of red, green and blue lost per metre. The same as in surfaces/Lake.hlsl.</summary>
    internal Vector3 Loss => Vector3.Lerp(new(1.9f, 1.3f, 1.7f), new(.33f, .085f, .07f), Clarity);

    void Build()
    {
        Clear();
        var land = Dig ? Terrain.Main : null; float a = Size.X / 2, b = Size.Y / 2, small = MathF.Min(a, b); float level = Position.Y;
        if (land != null) Shore(land, level, small); else Terrain.Main?.Carve(this, null);
        var water = new Material(Color.White, .05f) { Name = "lake", Surface = "Lake", Blend = Blend.Alpha, NoShadow = true, TwoSided = true, Weathering = 0, [0] = new(Clarity, Waves, 0, 0), [1] = Color.Linear };
        mesh = Mesh.Build(m =>
        {
            m.Detail = false; m.Borders = true; m.Part(water);
            // Squares of a bearable size, so that it sorts and fades well against other things you can see through
            int nx = Math.Clamp((int)(a / 16), 1, 24), nz = Math.Clamp((int)(b / 16), 1, 24);
            if (Square) m.Grid(nx, nz, (x, z) => new(((float)x / nx * 2 - 1) * a, 0, ((float)z / nz * 2 - 1) * b));
            else
            {
                // Up to the shore and a little into the land behind it, wherever the bays put it
                const int round = 180; int rings = Math.Max(2, nx); var edge = new float[round + 1];
                for (int i = 0; i <= round; ++i)
                {
                    var d = Maths.Around(-i * 360f / round); d = new(d.X * a, 0, d.Z * b); edge[i] = 1; if (land == null) continue;
                    for (float r = 1.6f; r > .2f; r -= .01f) { var p = Node.ToWorld(d * r); if (Inside(p.X, p.Z) > -1.3f) { edge[i] = r; break; } }
                }
                m.Grid(round, rings, (x, z) => { var d = Maths.Around(-x * 360f / round) * ((float)z / rings * edge[x]); return new(d.X * a, 0, d.Z * b); });
            }
        });
        var node = Node.Spawn("Water"); node.Helper = true; made.Add(node); node.Add<MeshView>(v => { v.Mesh = mesh; v.Shadows = false; });
    }
    void Shore(Terrain land, float level, float small)
    {
        float reach = Size.Length() / 2 + Bank + small * .5f, basin = small * (Square ? .1f : .75f), y = land.Position.Y; var at = Position;
        land.Carve(this, () =>
        {
            land.Edit(at, reach, (h, _, w) =>
            {
                float far = Inside(w.X, w.Y), old = h + y;
                if (far > 0)
                {
                    // A beach that slopes slowly, then falls away to the middle. A basin that is deeper already stays.
                    float u = Maths.Clamp01(far / basin), bed = level - Depth * (u * u * (3 - 2 * u) * .75f + u * .25f) + Noise.Fbm(w.X * .3f, w.Y * .3f, 3) * .25f * u;
                    return (old > bed ? bed : Maths.Lerp(bed, old, Maths.Smooth(0, basin, far))) - y;
                }
                float shore = level + .06f + MathF.Min(-far * .12f, .8f) + Noise.Fbm(w.X * .4f, w.Y * .4f, 2) * .12f * Maths.Smooth(0, 3, -far);
                return Maths.Lerp(shore, old, Maths.Smooth(0, Bank, -far)) - y;
            });
            // Mud below the water, then gravel and bare earth that come and go
            land.Paint(at, reach, w =>
            {
                float far = Inside(w.X, w.Y), n = Noise.Fbm(w.X * .16f, w.Y * .16f, 3) * .5f + .5f;
                if (far > -.4f) return (new(.7f, 0, .1f, 0), .95f);
                return (new(.6f, .1f, .12f, .5f + n * .5f), Maths.Smooth(1 + n * Bank * .45f, .2f, -far) * .9f);
            });
        });
        if (Stones <= 0 && Reeds <= 0) return;
        var node = Node.Spawn("Shore"); node.Helper = true; made.Add(node); node.Position = default; node.Rotation = Quaternion.Identity;
        float Near(Vector3 p, float inside, float outside) { if (Vector2.DistanceSquared(p.XZ(), at.XZ()) > reach * reach) return 0; float far = Inside(p.X, p.Z); return far > 0 ? Maths.Smooth(inside, inside * .3f, far) : Maths.Smooth(outside, outside * .2f, -far); }
        node.Add<Scatter>(s =>
        {
            if (Stones > 0)
            {
                var stone = Surfaces.Rock(Scan.MossRock, 1.4f);
                s.Crops.Add(new() { Meshes = [.. Enumerable.Range(0, 4).Select(i => Mesh.Rock(1.5f, 170 + i, .45f))], Material = stone, Every = 2.6f, Size = new(.3f, 1.5f), Distance = 260, MaxSlope = 80, KeepOffPaths = false, Tilt = true, Sink = .35f, Where = p => Near(p, 5, Bank * .6f) * Stones * Maths.Smooth(.52f, .8f, Noise.Fbm(p.X * .06f, p.Z * .06f + 9, 2) * .5f + .5f) });
                s.Crops.Add(new() { Meshes = [.. Enumerable.Range(0, 5).Select(i => Mesh.Rock(.36f, 180 + i, .35f, 9))], Material = stone, Every = .7f, Size = new(.4f, 1.6f), Distance = 60, MaxSlope = 80, KeepOffPaths = false, Tilt = true, Sink = .06f, Where = p => Near(p, 4, Bank * .4f) * Stones * Maths.Smooth(.35f, .75f, Noise.Fbm(p.X * .1f + 5, p.Z * .1f, 2) * .5f + .5f) });
            }
            if (Reeds > 0)
                s.Crops.Add(new() { Meshes = [.. Enumerable.Range(0, 4).Select(i => Flora.Grass(60 + i, 1.7f, 34))], Every = .55f, Size = new(.6f, 1.15f), Distance = 130, KeepOffPaths = false, Where = p => Near(p, 3.2f, .7f) * (level - p.Y < 1.1f ? 1 : 0) * Reeds * 1.6f * Maths.Smooth(.42f, .62f, Noise.Fbm(p.X * .07f + 40, p.Z * .07f, 2) * .5f + .5f) });
        });
    }
}
