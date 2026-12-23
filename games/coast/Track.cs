/// <summary>The circuit and its island: road, land, sea and everything beside the road. All of it grows from the points below.</summary>
[Menu("Coast", "map")]
public sealed class Track : Component
{
    /// <summary>x east, y height, z north, driven in this order. Land lies on the left, the sea on the right.</summary>
    static readonly Vector3[] Points =
    [
        new(-430, 7, -330), new(-200, 7, -338), new(60, 7, -345), new(270, 8, -350), new(420, 10, -322), new(540, 14, -235), new(600, 18, -110),
        new(545, 21, 15), new(420, 24, 20), new(330, 27, -45), new(225, 30, -20), new(215, 33, 95), new(320, 34, 165), new(450, 35, 185),
        new(565, 38, 265), new(560, 40, 400), new(430, 39, 465), new(275, 36, 410), new(130, 33, 440), new(-20, 30, 395), new(-170, 28, 425),
        new(-330, 27, 405), new(-480, 24, 330), new(-520, 20, 205), new(-440, 17, 95), new(-475, 14, -20), new(-590, 11, -95), new(-640, 8, -215), new(-570, 7, -318)
    ];
    public const float Width = 11, Half = Width / 2;
    /// <summary>Metres from the first point to the start line, so the grid sits on the straight.</summary>
    public const float StartAt = 190;
    static readonly Vector3 Lighthouse = new(628, 41.5f, 455);
    protected override bool InEditor => true;

    [Hide] public Spline Line { get; private set; } = null!;
    [Hide] public Road Road { get; private set; } = null!;
    public float Length => Line.Length;
    /// <summary>The five pairs of lamps over the start line: how many are red, and whether they are green.</summary>
    [Hide] public int Red { get; set; }
    [Hide] public bool Green { get; set; }
    readonly Material[] lamps = [.. Enumerable.Range(0, 5).Select(_ => new Material(new(.05f, .05f, .05f), .3f))];
    Node beam = null!;

    /// <summary>A place beside the road, by metres after the start line.</summary>
    public (Vector3 at, Quaternion turn) Pose(float lap, float right = 0) => (Road.On(lap + StartAt, right), Line.Pose(lap + StartAt).turn);

    public override void Start()
    {
        Line = Node.Add<Spline>(s => { s.Points = [.. Points]; s.Closed = true; }).Ready();
        Land();
        Road = Node.Add<Road>(r => { r.Width = Width; r.Lanes = 2; r.Wear = .3f; r.Bank = 2; r.Blend = 5; r.Kerbs = true; r.Rails = Sides.Right; r.RailGap = 2.8f; }).Ready();
        Boards(); Poles(); Straight(); Tower(); Plants();
    }

    // ---- land

    static float N(float x, float z, float metres, int seed) => .5f + .5f * Noise.At(x / metres, z / metres, seed);
    static float Fbm(float x, float z, float metres, int seed) => .5f + .5f * Noise.Fbm(x / metres, z / metres, 4, .5f, seed);
    static float Ridge(float x, float z, float metres, int seed) => 1 - MathF.Abs(N(x, z, metres, seed) * 2 - 1);

    /// <summary>Where a point of the map lies: metres from the edge of the road, the height of the road there, and the mean height of the road around.</summary>
    readonly record struct Spot(float Edge, float Road, float Land, bool Sea);
    Vector3[] coarse = [];
    Spot Find(float x, float z)
    {
        var line = Line.Line; int n = line.Count - 1; float best = float.MaxValue, sum = 0, weight = 0; int near = 0;
        for (int i = 0; i < coarse.Length; ++i)
        {
            float dx = coarse[i].X - x, dz = coarse[i].Z - z, d = dx * dx + dz * dz + 1, w = 1 / (d * MathF.Sqrt(d)); if (d < best) { best = d; near = i; }
            sum += coarse[i].Y * w; weight += w;
        }
        best = float.MaxValue; int at = 0; for (int k = -9; k <= 9; ++k) { int i = ((near * 8 + k) % n + n) % n; float dx = line[i].X - x, dz = line[i].Z - z, d = dx * dx + dz * dz; if (d < best) { best = d; at = i; } }
        var way = line[(at + 1) % n] - line[(at + n - 1) % n]; float side = (x - line[at].X) * way.Z - (z - line[at].Z) * way.X;
        return new(MathF.Sqrt(best) - Half, line[at].Y, sum / weight, side > 0);
    }

    /// <summary>Metres from the edge of the road at which the ground breaks off into the sea.</summary>
    static float Shoulder(in Spot p, float x, float z) => 4.6f + Fbm(x, z, 16, 2) * 6 + Maths.Smooth(.42f, .8f, N(x, z, 170, 4)) * 34 * Maths.Smooth(8, 16, p.Road);

    static float Height(in Spot p, float x, float z)
    {
        float d = p.Edge, ground = Maths.Lerp(p.Road - .1f, p.Land, Maths.Smooth(10, 45, d)), rough = (Fbm(x, z, 14, 1) - .5f) * 1.8f * Maths.Smooth(3, 12, d);
        if (!p.Sea) return ground + rough + Maths.Smooth(6, 130, d) * (Fbm(x, z, 190, 9) * 52 - 9) + Maths.Smooth(4, 16, d) * (Ridge(x, z, 60, 5) - .35f) * 5;
        // Low coast is a rocky beach, high coast a cliff with ledges.
        float past = d - Shoulder(p, x, z), low = Maths.Smooth(12, 6, ground), width = Maths.Lerp(9 + N(x, z, 80, 3) * 26, 16, low), fall = Maths.Clamp01(past / width);
        float rocks = (Ridge(x, z, 21, 6) * .6f + Ridge(x, z, 8, 8) * .4f - .55f) * Maths.Lerp(13, 4.5f, low) * MathF.Sin(MathF.PI * Maths.Clamp01(past / (width * 1.7f))), floor = -7 - Maths.Smooth(0, 220, past) * 18;
        float h = Maths.Lerp(ground + rough * Maths.Smooth(0, 3, past + 2), floor, fall * fall * (3 - 2 * fall)) + rocks;
        float bend = N(x, z, 60, 11) * 1.5f, layer = h / 5.5f + bend, step = MathF.Floor(layer) + Maths.Smooth(.3f, .85f, layer - MathF.Floor(layer));
        h = Maths.Lerp(h, (step - bend) * 5.5f, .75f * N(x, z, 34, 12) * Maths.Clamp01(past * .4f) * Maths.Smooth(-4, 2, h));
        float point = Vector2.Distance(new(x, z), new(Lighthouse.X, Lighthouse.Z)) + (Fbm(x, z, 24, 2) - .5f) * 16; // the lighthouse has a point of its own
        return MathF.Max(h, Maths.Lerp(Lighthouse.Y, floor, Maths.Smooth(24, 62, point)) + rough * Maths.Smooth(8, 20, point));
    }

    void Land()
    {
        coarse = [.. Line.Line.Where((_, i) => i % 8 == 0)];
        var look = Surfaces.Terrain(rock: .2f, sand: 2.2f, dry: .12f, grassScan: Scan.Turf, pathScan: Scan.Stones, stoneScan: Scan.Cliff, sandScan: Scan.Beach);
        var land = World.Terrain(2048, 1024, (x, z) => { var p = Find(x, z); return Height(p, x, z); }, look).Ready(); land.Node.Helper = true; land.Node.Parent = Node;
        // Bare ground from the road to the rail, and a narrower strip on the other side.
        List<Vector3> Beside(float right) => [.. Enumerable.Range(0, (int)(Line.Length / 2)).Select(i => Line.Pose(i * 2, right).at)];
        land.PaintPath(Beside(Half + 1.8f), 5.4f, new Color(1, 0, 0)); land.PaintPath(Beside(-Half - 1.2f), 4.2f, new Color(1, 0, 0));
    }

    void Plants()
    {
        var land = Terrain.Main!; Material stone = Surfaces.Rock(Scan.Boulder, 1, .3f), wet = Surfaces.Rock(Scan.Cliff, 1, 0, new(.27f, .25f, .23f));
        Mesh Stone(int seed, float rough, Material m) => new MeshBuilder().Part(m).Rock(default, 1, seed, rough, 20).Create();
        Mesh[] rocks = [.. Enumerable.Range(1, 5).Select(i => Stone(i, .55f, stone))], reef = [.. Enumerable.Range(7, 4).Select(i => Stone(i, .8f, wet))];
        float Beside(Vector3 at, float from, float to, float sea) { var p = Find(at.X, at.Z); return p.Edge < from || p.Edge > to || Vector3.Distance(at, Lighthouse) < 22 ? 0 : p.Sea ? sea : 1; }
        World.Spawn<Scatter>(default, s =>
        {
            s.Node.Name = "Plants"; s.Node.Helper = true;
            s.Add(new() { Meshes = rocks, Every = 11, Size = new(.25f, 1.5f), Distance = 420, MaxSlope = 50, Tilt = true, Sink = .22f, Groves = .55f, GroveSize = 45, Where = at => Beside(at, 5, 190, .6f), Solid = Shape.Ball(.42f), Seed = 3 });
            s.Add(new() { Meshes = reef, Every = 17, Size = new(2, 9), Distance = 900, MaxSlope = 80, Tilt = true, Sink = .8f, Heights = new(-6, 9), Where = at => Beside(at, 9, 150, 1), Seed = 5 });
            s.Add(new() { Meshes = [Flora.Bush(1, 1.1f), Flora.Bush(2, .8f), Flora.Bush(3, 1.4f)], Every = 9, Size = new(.6f, 1.3f), Distance = 260, MaxSlope = 38, Groves = .5f, GroveSize = 30, Sink = .06f, Where = at => Beside(at, 4.5f, 120, .8f), Seed = 7 });
            s.Add(new() { Meshes = [Flora.Grass(1, .17f), Flora.Grass(2, .22f), Flora.Grass(3, .14f)], Far = [Flora.Grass(1, .17f, 40), Flora.Grass(2, .22f, 40)], Near = 14, Every = 1.7f, Size = new(.9f, 1.4f), Distance = 75, MaxSlope = 38, Tilt = true, Shadows = false, Material = Flora.Blades(new(.50f, .54f, .34f)), Heights = new(3.2f, 200), Where = at => Beside(at, 2.6f, 110, 1), Seed = 9 });
        });
    }

    // ---- beside the road

    Node Put(string name, Mesh mesh, Vector3 at, Quaternion turn, Shape? solid = null)
    {
        var n = Node.Spawn(name, at, turn); n.Helper = true; n.Add<MeshView>(v => v.Mesh = mesh);
        if (solid != null) n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [solid]; b.Friction = .3f; });
        return n;
    }
    static Material Picture(string file, float glow = 0) => new(Color.White, .5f) { Map = Texture.Load(file), GlowMap = glow > 0 ? Texture.Load(file) : null, Name = file, Glow = glow > 0 ? Color.White : Color.Black, GlowPower = glow };
    static readonly Material Steel = Surfaces.Metal(0, 0, .1f, new(.56f, .58f, .60f), 1), Dark = new(new(.13f, .125f, .12f), .6f), Tar = Surfaces.Wood(-1, 0, 0, .8f, new(.12f, .10f, .085f));

    /// <summary>A flat sign on posts, facing against the direction of travel. Its foot is at the origin.</summary>
    static Mesh Board(Material face, float width, float height, float foot, params float[] posts)
    {
        var m = new MeshBuilder(); m.Part(face).Quad(new(-width / 2, foot, -.02f), new(width, 0, 0), new(0, height, 0), new(1, 1));
        m.Part(Steel).Quad(new(width / 2, foot, .01f), new(-width, 0, 0), new(0, height, 0));
        foreach (float x in posts) m.Box(new(x, (foot + height) / 2 - .25f, .045f), new(.07f, foot + height + .5f, .05f));
        return m.Create();
    }

    void Boards()
    {
        var arrows = new Mesh[2]; for (int i = 0; i < 2; ++i) { var face = Picture("Chevron.png"); face.Tiling = new(i == 0 ? 1 : -1, 1); arrows[i] = Board(face, 2.2f, .62f, .55f, -.75f, .75f); }
        Mesh[] distance = [.. ((int[])[150, 100, 50]).Select(d => Board(Picture($"Board{d}.png"), .8f, 1.05f, 1.1f, 0))];
        // Chevrons on the outside of tight bends, braking boards before them.
        for (float s = 0, last = -999; s < Length; s += 4)
        {
            float bend = Line.Bend(s, 14); if (MathF.Abs(bend) < 1 / 85f) { if (s - last > 60) last = -999; continue; }
            bool first = last < 0; last = s; if (!first) continue;
            float outside = -MathF.Sign(bend), gap = outside > 0 ? 3.9f : 4.4f, lead = s; while (lead < s + 60 && MathF.Abs(Line.Bend(lead + 4, 14)) > MathF.Abs(Line.Bend(lead, 14))) lead += 4;
            for (int i = 0; i < 6; ++i)
            {
                float at = lead - 14 + i * 7; var p = Road.On(at, (Half + gap) * outside); var to = Road.On(at - 24, 0) - p;
                Put("Chevrons", arrows[bend > 0 ? 0 : 1], Ground(p), Maths.Look(-to.Flat()), Shape.Box(new(2.2f, 1.2f, .1f)).At(new(0, .6f, 0)));
            }
            if (MathF.Abs(bend) > 0 && Quiet(s - 30, 130)) for (int i = 0; i < 3; ++i) { float at = s - 150 + i * 50; Put("Braking board", distance[i], Ground(Road.On(at, -Half - 2.4f)), Line.Pose(at).turn); }
        }
        bool Quiet(float to, float metres) { for (float s = to - metres; s < to; s += 8) if (MathF.Abs(Line.Bend(s, 14)) > 1 / 160f) return false; return true; }
    }
    static Vector3 Ground(Vector3 at) => Terrain.Main!.On(at.X, at.Z);

    void Poles()
    {
        var m = new MeshBuilder(); m.Part(Tar).Cylinder(new(0, 3.6f, 0), .14f, .10f, 9.2f, 10).Box(new(0, 7.75f, .1f), new(1.9f, .11f, .09f));
        m.Part(new(new(.35f, .22f, .16f), .25f)); foreach (float x in (float[])[-.85f, 0, .85f]) m.Cylinder(new(x, 7.9f, .1f), .035f, .045f, .16f, 8);
        var pole = m.Create(); Node? last = null; var wire = new Material(new(.03f, .03f, .03f), .5f);
        for (float lap = 1330; lap <= 3950; lap += 46)
        {
            var (at, turn) = Pose(lap, -Half - 8.5f); var n = Put("Pole", pole, Ground(at), turn, Shape.Capsule(.14f, 8).At(new(0, 4, 0)));
            if (last != null)
            {
                var w = new MeshBuilder { Detail = false }; w.Part(wire); var middle = (last.Position + n.Position) / 2;
                foreach (float x in (float[])[-.85f, 0, .85f])
                {
                    Vector3 a = last.ToWorld(new(x, 7.98f, .1f)) - middle, b = n.ToWorld(new(x, 7.98f, .1f)) - middle;
                    w.Tube([.. Enumerable.Range(0, 13).Select(i => { float k = i / 12f; return Vector3.Lerp(a, b, k) - Vector3.UnitY * (4 * k * (1 - k) * .9f); })], _ => .014f, 4, false);
                }
                Put("Wires", w.Create(), middle, Quaternion.Identity).Get<MeshView>()!.Shadows = false;
            }
            last = n;
        }
    }

    /// <summary>The start: concrete barriers, street lamps and the gantry with its lights.</summary>
    void Straight()
    {
        var m = new MeshBuilder(); m.Part(Surfaces.Concrete(4, .5f, new(.52f, .51f, .49f)));
        m.Place = Matrix4x4.CreateTranslation(0, 0, -1.985f); m.Extrude([new(-.31f, -.3f), new(.31f, -.3f), new(.31f, .08f), new(.15f, .33f), new(.09f, .84f), new(-.09f, .84f), new(-.15f, .33f), new(-.31f, .08f)], 3.97f); var block = m.Create();
        for (float lap = -170; lap < 520; lap += 4) { var (at, turn) = Pose(lap, -Half - 1.9f); Put("Barrier", block, at - Vector3.UnitY * .03f, turn, Shape.Box(new(.5f, 1.1f, 3.98f)).At(new(0, .3f, 0))); }

        var glass = new Material(new(.3f, .25f, .2f), .3f) { Glow = new(1, .78f, .52f), GlowPower = 24 }; m = new(); m.Part(Dark).Cylinder(new(0, 3.9f, 0), .085f, .055f, 8.4f, 10);
        m.Tube([new(0, 8, 0), new(.25f, 8.25f, 0), new(.9f, 8.38f, 0), new(1.7f, 8.4f, 0)], _ => .035f, 8); m.Box(new(1.95f, 8.4f, 0), new(.62f, .09f, .2f)); m.Part(glass).Box(new(1.97f, 8.345f, 0), new(.46f, .03f, .15f)); var post = m.Create();
        for (float lap = -190; lap <= 620; lap += 45)
        {
            var (at, turn) = Pose(lap, -Half - 3.1f); var n = Put("Street lamp", post, Ground(at), turn, Shape.Capsule(.09f, 8).At(new(0, 4, 0)));
            var l = n.Spawn("Light", new(1.97f, 8.2f, 0)); l.LocalRotation = Maths.Angles(90, 0); l.Helper = true; l.Add<Light>(x => { x.Kind = LightKind.Spot; x.Angle = 140; x.Edge = .2f; x.Color = new(1, .78f, .50f); x.Power = 60; x.Range = 26; x.Shadows = false; });
        }

        var (line, along) = Pose(0); var g = new MeshBuilder(); float reach = Half + 2.2f; g.Part(Steel);
        foreach (int side in (int[])[-1, 1])
        {
            foreach (float z in (float[])[-.25f, .25f]) g.Box(new(reach * side, 3.1f, z), new(.09f, 7, .09f)); g.Box(new(reach * side, -.2f, 0), new(.8f, .5f, 1.1f));
            for (int i = 0; i < 9; ++i) { float y = .2f + i * .7f; g.Tube([new(reach * side, y, i % 2 == 0 ? -.25f : .25f), new(reach * side, y + .7f, i % 2 == 0 ? .25f : -.25f)], _ => .022f, 6); }
        }
        foreach (float y in (float[])[5.75f, 6.45f]) foreach (float z in (float[])[-.25f, .25f]) g.Box(new(0, y, z), new(reach * 2, .08f, .08f));
        for (int i = 0; i < 22; ++i) { float x = -reach + i * reach / 11; foreach (float z in (float[])[-.25f, .25f]) g.Tube([new(x, i % 2 == 0 ? 5.75f : 6.45f, z), new(x + reach / 11, i % 2 == 0 ? 6.45f : 5.75f, z)], _ => .02f, 6); }
        g.Part(Picture("Banner.png", .25f)).Quad(new(-4.2f, 5.58f, -.32f), new(8.4f, 0, 0), new(0, 1.05f, 0), new(1, 1)); g.Part(Dark).Quad(new(4.2f, 5.58f, .32f), new(-8.4f, 0, 0), new(0, 1.05f, 0)).Box(new(0, 5.15f, -.3f), new(3.3f, .66f, .16f));
        for (int i = 0; i < 5; ++i) foreach (float y in (float[])[5.3f, 5.0f]) { g.Part(lamps[i]); g.Place = Matrix4x4.CreateRotationX(-MathF.PI / 2) * Matrix4x4.CreateTranslation((i - 2) * .6f, y, -.39f); g.Cylinder(default, .12f, .12f, .03f, 20); g.Place = Matrix4x4.Identity; }
        var gantry = Put("Start gantry", g.Create(), line, along); gantry.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Box(new(.6f, 6, 1)).At(new(-reach, 3, 0)), Shape.Box(new(.6f, 6, 1)).At(new(reach, 3, 0))]; });

        // The start line itself, and the boxes of the grid.
        var white = new Material(new(.75f, .75f, .73f), .6f) { NoShadow = true }; var paint = new MeshBuilder { Detail = false }; paint.Part(white);
        void Strip(float x, float z, float w, float d) { var (o, t) = Pose(z, x); paint.Place = Matrix4x4.CreateFromQuaternion(t) * Matrix4x4.CreateTranslation(o - line + Vector3.UnitY * .026f); paint.Quad(new(-w / 2, 0, -d / 2), new(w, 0, 0), new(0, 0, d)); }
        for (int row = 0; row < 2; ++row) for (int i = 0; i < 22; ++i) if ((i + row) % 2 == 0) Strip(-Half + .25f + i * .5f, row * .5f, .5f, .5f);
        for (int i = 0; i < 8; ++i) { var (x, z) = Grid(i); Strip(x, z + 2.7f, 2.4f, .12f); Strip(x - 1.2f, z + 2.2f, .12f, 1.1f); Strip(x + 1.2f, z + 2.2f, .12f, 1.1f); }
        paint.Place = Matrix4x4.Identity; Put("Grid", paint.Create(), line, Quaternion.Identity).Get<MeshView>()!.Shadows = false;
    }
    /// <summary>Place on the starting grid: metres right of the middle and metres after the line.</summary>
    public static (float right, float lap) Grid(int place) => (place % 2 == 0 ? -2.5f : 2.5f, -8 - place * 8);

    void Tower()
    {
        Material white = Surfaces.Paint(new(.86f, .85f, .82f), .25f, .4f, .5f), red = Surfaces.Paint(new(.62f, .07f, .045f), .25f, .4f, .5f), glass = new(new(.7f, .8f, .85f, .25f), .03f) { Blend = Blend.Alpha, NoShadow = true };
        var m = new MeshBuilder(); void Shell(Material look, params Vector2[] profile) => m.Part(look).Lathe(default, [.. profile.Reverse()], 36);
        float R(float y) => Maths.Lerp(4, 2.1f, MathF.Pow(y / 21, .8f));
        Shell(white, new(R(0) + .5f, -2), new(R(0) + .5f, .5f), new(R(.5f), .8f), new(R(3), 3), new(R(7), 7)); Shell(red, new(R(7), 7), new(R(9.5f), 9.5f), new(R(12), 12)); Shell(white, new(R(12), 12), new(R(16), 16), new(R(20), 20), new(2.9f, 20.9f), new(2.9f, 21.1f), new(0, 21.1f));
        m.Part(Dark); foreach (float y in (float[])[21.6f, 22.1f]) m.Torus(new(0, y, 0), 2.8f, .035f, 36); for (int i = 0; i < 18; ++i) { var (s, c) = MathF.SinCos(i * MathF.Tau / 18); m.Cylinder(new(s * 2.8f, 21.6f, c * 2.8f), .025f, .025f, 1.1f, 6); }
        Shell(white, new(1.7f, 21.1f), new(1.7f, 21.7f), new(1.6f, 21.7f)); Shell(red, new(1.9f, 24.2f), new(1.75f, 24.5f), new(.9f, 25.4f), new(.25f, 25.7f), new(.2f, 26.1f), new(0, 26.2f));
        for (int i = 0; i < 8; ++i) { var (s, c) = MathF.SinCos(i * MathF.Tau / 8); m.Part(Dark).Box(new(s * 1.6f, 22.95f, c * 1.6f), new(.06f, 2.5f, .06f)); } Shell(glass, new(1.58f, 21.7f), new(1.58f, 24.2f));
        m.Part(white).Box(new(-6, 1.4f, 3), new(5, 3.4f, 4)); m.Part(red); m.Place = Matrix4x4.CreateRotationY(0) * Matrix4x4.CreateTranslation(-6, 3.1f, .8f); m.Extrude([new(-2.8f, 0), new(2.8f, 0), new(0, 1.7f)], 4.4f);
        var tower = Put("Lighthouse", m.Create(), Ground(Lighthouse), Quaternion.Identity, Shape.Capsule(3.5f, 21).At(new(0, 10, 0)));
        var gulls = tower.Spawn("Gulls"); gulls.Add<AmbienceZone>(z => { z.Round = true; z.Size = new(160, 160, 160); z.Blend = 50; z.Outside = 1; }); gulls.Add<StraySounds>(g => { g.Names = ["engine/sounds/gull"]; g.Gap = 1.6f; g.Gain = 1.2f; g.Near = 12; g.Far = 50; });
        beam = tower.Spawn("Lamp", new(0, 22.9f, 0)); beam.Helper = true; beam.Add<MeshView>(v => v.Mesh = new MeshBuilder().Part(new(Color.White, .2f) { Glow = new(1, .93f, .78f), GlowPower = 60 }).Ball(default, .35f, 16).Create());
        foreach (float turn in (float[])[0, 180]) { var n = beam.Spawn("Beam", default, Maths.Yaw(turn)); n.Helper = true; n.Add<Light>(l => { l.Kind = LightKind.Spot; l.Angle = 7; l.Power = 9000; l.Range = 420; l.Color = new(1, .93f, .78f); l.Beam = .25f; l.Shadows = false; }); }
    }

    public override void Frame()
    {
        if (beam == null) return;
        beam.LocalRotation = Maths.Yaw((float)(Time.Now * 26 % 360));
        for (int i = 0; i < 5; ++i) { lamps[i].Glow = Green ? new(.1f, 1, .25f) : new(1, .05f, .03f); lamps[i].GlowPower = Green || i < Red ? 6 : 0; }
    }
}
