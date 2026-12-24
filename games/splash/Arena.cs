/// <summary>Sixty-one columns of stone that rise from the sea, and the islands around them. Which of them have sunk is decided by the Match.</summary>
public sealed class Arena : Component
{
    public const int Rings = 5; public const float Size = 1.35f, Top = 2.6f;
    public static Arena Now = null!;
    public sealed class Column { public Node Node = null!; public int Ring; public Vector3 At; public float Gone = -1, Shake; public bool Solid => Gone < 0; }
    public readonly List<Column> Columns = [];
    protected override bool InEditor => true; // so it can be seen without playing
    static readonly Color[] caps = ["#f4efe6", "#2ba6a0", "#f2b134", "#e8643c", "#f4efe6"];

    public override void Start()
    {
        Now = this; var stone = new Material(new Color(.33f, .31f, .30f), .85f) { Surface = "Basalt" }.With(0, Scan.Cliff);
        var kinds = caps.Select((c, i) => (cap: Surfaces.Plastic(c, .32f), i)).Select(k => Mesh.Build(b => { b.Part(k.cap); Prism(b, Size * .97f, -.42f, 0, .07f); b.Part(stone); Prism(b, Size * .93f, -7, -.42f, .02f); })).ToArray();
        for (int q = -Rings + 1; q < Rings; ++q)
            for (int r = Math.Max(-Rings + 1, -q - Rings + 1); r <= Math.Min(Rings - 1, -q + Rings - 1); ++r)
            {
                int ring = Math.Max(Math.Abs(q), Math.Max(Math.Abs(r), Math.Abs(q + r))); var at = new Vector3(1.5f * Size * q, Top, MathF.Sqrt(3) * Size * (r + q * .5f));
                var node = Node.Spawn($"Column {Columns.Count}", at); node.Add<MeshView>(v => { v.Mesh = kinds[ring]; v.Tint = Color.Mix(Color.White, "#c9c4bd", Noise.At(at.X * 3, at.Z * 3) * .5f + .3f); });
                node.Add<Body>(b => { b.Shapes = [Shape.Hull(kinds[ring])]; b.Kind = BodyKind.Kinematic; }); Columns.Add(new() { Node = node, Ring = ring, At = at });
            }
        Around();
    }
    /// <summary>A six-sided prism with an edge that catches the light.</summary>
    static void Prism(MeshBuilder b, float radius, float low, float high, float bevel)
    {
        Vector3 P(int i, float r, float y) { float a = i * MathF.Tau / 6; return new(MathF.Cos(a) * r, y, MathF.Sin(a) * r); }
        for (int i = 0; i < 6; ++i)
        {
            Vector3 a = P(i, radius, high - bevel), c = P(i + 1, radius, high - bevel), a2 = P(i, radius - bevel, high), c2 = P(i + 1, radius - bevel, high), a0 = P(i, radius, low), c0 = P(i + 1, radius, low);
            b.Triangle(a0, c0, c).Triangle(a0, c, a).Triangle(a, c, c2).Triangle(a, c2, a2).Triangle(new(0, high, 0), a2, c2);
        }
    }
    /// <summary>Sharp rocks, palms and buoys, so that the sea has a scale.</summary>
    void Around()
    {
        var islands = Node.Spawn("Islands"); Node Put(Mesh mesh, Material? material, Vector3 at, Quaternion? turn = null) { var n = World.Show(mesh, material, at, turn); n.SetParent(islands); return n; }
        var rng = new Rng(11); var rock = Surfaces.Rock(moss: .35f); var sand = Surfaces.Sand(ripples: .3f);
        for (int i = 0; i < 9; ++i)
        {
            float turn = i * 40 + rng.Range(-14f, 14f), far = rng.Range(46f, 130f), big = rng.Range(9f, 24f); var at = Vector3.Transform(new(0, 0, far), Maths.Yaw(turn));
            for (int k = 0; k < 4; ++k) Put(Mesh.Rock(big * (1 - k * .19f), i * 7 + k, .75f, 28), rock, at + new Vector3(rng.Range(-.45f, .45f) * big, -big * .22f, rng.Range(-.45f, .45f) * big), rng.Turn).LocalScale = new(1, rng.Range(.55f, 1.5f), 1);
            if (i % 3 == 0) continue;
            var beach = at - at.Unit() * big * .85f; Put(Mesh.Ball(big * .75f, 40), sand, beach - Vector3.UnitY * big * .1f).LocalScale = new(1, .18f, 1);
            for (int k = 0; k < 5; ++k) Put(Flora.Palm(k + 1, rng.Range(6f, 9.5f)), null, beach + new Vector3(rng.Range(-.4f, .4f) * big, .3f, rng.Range(-.4f, .4f) * big), rng.Turn);
        }
        for (int i = 0; i < 10; ++i) World.Spawn("Buoy", Vector3.Transform(new(0, 0, 19), Maths.Yaw(i * 36))).Add<Buoy>(b => b.Red = i % 2 == 0);
    }

    /// <summary>The column under a place, if there is one.</summary>
    public Column? Under(Vector3 at) { Column? best = null; float near = Size * Size; foreach (var c in Columns) { float d = (c.At - at).Flat().LengthSquared(); if (d < near) (near, best) = (d, c); } return best; }
    public bool Safe(Vector3 at) => Under(at) is { Solid: true };

    public override void Tick()
    {
        var down = Match.Now?.Down ?? []; if (down.Length != Columns.Count) return;
        for (int i = 0; i < Columns.Count; ++i)
        {
            var c = Columns[i]; if (down[i] && c.Gone < 0) { c.Gone = 0; Sound.Play("engine/sounds/hit_stone", c.At, .5f); Fx.Dust(c.At, .7f, "#d8d2c4"); } else if (!down[i] && c.Gone >= 0) { if (c.Gone > 1) Sound.Play("engine/sounds/whoosh", c.At, .25f); c.Gone = -1; }
            if (c.Gone >= 0) c.Gone += Time.Step; var was = c.Node.Position; Vector3 to = c.At;
            // First it trembles, so whoever stands there can still run
            if (c.Gone >= 0 && c.Gone < 1.1f) to += new Vector3(Noise.At(c.Gone * 24, i), 0, Noise.At(i, c.Gone * 24)) * .07f - Vector3.UnitY * c.Gone * .12f;
            else if (c.Gone >= 1.1f) { float t = c.Gone - 1.1f; to.Y -= .13f + MathF.Min(7.4f, 2.2f * t + 4 * t * t); if (was.Y > 0 && to.Y <= 0) { Fx.Splash(c.At with { Y = 0 }, 1.6f); } }
            else to = was.Y < c.At.Y - .02f ? was with { X = c.At.X, Y = MathF.Min(c.At.Y, was.Y + 6 * Time.Step), Z = c.At.Z } : c.At;
            if (to != was) c.Node.Position = to;
        }
    }
}

/// <summary>Bobs on the waves.</summary>
public sealed class Buoy : Component
{
    public bool Red; protected override bool InEditor => true;
    public override void Start() { Color c = Red ? "#e2472f" : "#f4efe6"; Node.Spawn("Float").Add<MeshView>(v => v.Mesh = Mesh.Build(b => { b.Part(Surfaces.Plastic(c, .35f)); b.Lathe(default, [new(0, .62f), new(.07f, .6f), new(.1f, .36f), new(.34f, .2f), new(.42f, 0), new(.34f, -.22f), new(0, -.3f)], 28); b.Part(new(Color.Black, .3f) { Glow = Red ? "#ff6a3a" : "#8ffff0", GlowPower = 6 }); b.Ball(new(0, .68f, 0), .08f, 14); })); }
    public override void Frame() { float t = (float)Time.Now + Position.X; Node.Children[0].LocalPosition = new(0, Water.Height(Position.X, Position.Z), 0); Node.Children[0].Angles = new(MathF.Sin(t * 1.1f) * 9, 0, MathF.Cos(t * .9f) * 9); }
}
