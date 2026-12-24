/// <summary>The place: a radio station behind a wall, in a bowl of dunes and rock. Every wall, roof and tower in it can come down.</summary>
static class Base
{
    public const float Wide = 46, Deep = 38, Panel = 4, High = 3.1f;
    public static Terrain Land = null!; public static Mast Mast = null!;
    public static readonly Vector3 Start = new(-26, 0, -118), Exit = new(-58, 0, -128);
    /// <summary>What fell or broke since the start, for the score.</summary>
    public static int Broken;
    static readonly Material Wall = Surfaces.Concrete(2, .75f, new(.62f, .55f, .46f)), Inside = Surfaces.Concrete(0, 1, new(.50f, .46f, .41f)), Plaster = new(new Color(.78f, .73f, .62f), .7f) { Surface = "Plaster", Name = "Plaster" }, Core = Surfaces.Brick(new(.52f, .30f, .21f), .5f),
        Slab = Surfaces.Concrete(3, .6f, new(.55f, .52f, .47f)), Zinc = Surfaces.Metal(rust: .35f, color: "#9a9c9b", coat: 1), Rust = Surfaces.Metal(rust: .55f, color: "#5d5a55", coat: 1), Olive = Surfaces.Paint(new(.24f, .26f, .19f), .4f, 0, .6f), Timber = Surfaces.Wood(.16f, 2.4f, 0, .35f, new(.62f, .49f, .34f)),
        Glass = new(new Color(.62f, .72f, .70f, .16f), .05f) { Blend = Blend.Alpha, Name = "Glass" }, Bag = Surfaces.Fabric(new(.55f, .47f, .34f)), White = Surfaces.Paint(new(.78f, .76f, .70f), .55f, 0, .7f), Red = Surfaces.Paint(new(.58f, .13f, .09f), .4f, 0, .5f), Frame = Surfaces.Paint(new(.20f, .27f, .27f), .6f);
    static readonly Color Dust = new(.72f, .62f, .48f);

    /// <summary>Flat where the station stands, a rim of dunes around it, and table mountains behind.</summary>
    static float Height(float x, float z)
    {
        float r = new Vector2(x * .92f, z).Length(), rough = Maths.Smooth(56, 130, r), far = Maths.Smooth(170, 330, r + Noise.Fbm(x / 120, z / 120, 3) * 70);
        float dunes = (Noise.Ridged(x / 75 + 3, z / 52 + Noise.At(x / 90, z / 90) * .7f, 3) * 7 + Noise.Fbm(x / 26, z / 26, 4) * 1.6f) * rough, road = Maths.Smooth(5, 26, MathF.Abs(x - 6 * MathF.Sin(z / 60)));
        if (z < 0) dunes *= .12f + .88f * road;
        float mesa = Maths.Smooth(.05f, .22f, Noise.Fbm(x / 260 + 9, z / 260 + 2, 5) + far * .32f - .16f) * 58 * far, steps = MathF.Round(mesa / 15) * 15; // layers of harder rock
        return dunes + Maths.Lerp(mesa, steps, .55f) + far * 12 + Noise.Fbm(x / 8, z / 8, 3) * .1f * rough;
    }
    public static Vector3 On(float x, float z, float up = 0) => Land.On(x, z, up);

    public static void Make()
    {
        Broken = 0;
        Land = World.Terrain(1536, 1024, Height, Surfaces.Terrain(rock: .36f, dry: .12f, grass: new(.70f, .49f, .37f), soil: new(.62f, .47f, .34f), stone: new(.52f, .37f, .26f), sandColor: new(.70f, .56f, .39f), grassScan: Scan.Load("sand"), soilScan: Scan.Load("beach"), pathScan: Scan.Load("dirt")), erode: .5f);
        Land.PaintPath([.. Enumerable.Range(0, 30).Select(i => new Vector3(6 * MathF.Sin(-(40 + i * 12) / 60f), 0, -(40 + i * 12)))], 9, new(1, 0, 0), .9f); Land.Paint(default, 58, new(.55f, 0, 0), .8f); Land.PaintPath([new(0, 0, -44), new(1, 0, -20), new(-2, 0, 2), new(-4, 0, 14)], 6, new(1, 0, 0), .9f); Land.PaintPath([new(1, 0, -20), new(18, 0, -18), new(22, 0, 2), new(24, 0, 20)], 5, new(1, 0, 0), .9f);
        Outside(); Ring(); Station(); Barracks(); Garage(); Fuel(); Yard();
        Mast = World.Spawn<Mast>(On(20, 17));
        foreach (var (x, z, yaw) in ((float, float, float)[])[(-41, -33, 40), (41, -33, -40), (-41, 33, 140)]) Tower(On(x, z), yaw);
    }

    /// <summary>A broken thing counts, and shakes dust loose.</summary>
    static Breakable Break(this Node n, float strength, int pieces, Material? inside, Color? dust = null, float life = 0)
        => n.Add<Breakable>(b => { b.Strength = strength; b.Pieces = pieces; b.Inside = inside; b.Dust = dust ?? Dust; b.Life = life; b.Broke += _ => ++Broken; });
    static Node Put(string model, Vector3 at, float yaw, BodyKind? body = BodyKind.Static, float scale = 1, float mass = 0)
    {
        var n = World.Model($"Models/{model}/{model}.gltf", at, scale).Node; n.Rotation = Maths.Yaw(yaw); n.Name = model; if (body is { } kind) n.Add<Body>(b => { b.Kind = kind; b.Mass = mass; b.Asleep = true; if (kind == BodyKind.Dynamic) b.Fit = Fit.Box; }); return n;
    }

    // ---- the desert
    static void Outside()
    {
        foreach (var (x, z, yaw, size) in ((float, float, float, float)[])[(-78, -92, 20, .8f), (-52, 88, 200, 1.4f), (66, -96, 120, .9f), (98, 12, 260, 1.5f), (-108, 6, 80, 1.7f), (40, 108, 170, 1.6f)]) Put("namaqualand_cliff_02", On(x, z, -.8f), yaw, scale: size);
        var stones = World.Spawn<Scatter>(); stones.Clearings.Add(new(0, 0, 58));
        Mesh[] One(string name) => [Model.Load($"Models/{name}/{name}.gltf")!.MeshAt(0)!];
        stones.Add(new() { Meshes = One("namaqualand_boulder_02"), Every = 17, Size = new(.5f, 1.7f), Distance = 260, Sink = .12f, Tilt = true, KeepOffPaths = true, Groves = .55f, Solid = Shape.Box(new(1.9f, .8f, .9f)).At(new(0, .3f, 0)), Seed = 1 });
        stones.Add(new() { Meshes = One("namaqualand_boulder_05"), Every = 11, Size = new(.4f, 1.5f), Distance = 180, Sink = .1f, Tilt = true, KeepOffPaths = true, Groves = .4f, Solid = Shape.Box(new(1.2f, .5f, .7f)).At(new(0, .2f, 0)), Seed = 2 });
        var dry = Flora.Blades(new(.60f, .50f, .30f)); stones.Add(new() { Meshes = [Flora.Grass(1, .42f, 60), Flora.Grass(2, .5f, 50)], Material = dry, Every = 3.4f, Size = new(.5f, 1.15f), Distance = 80, Tilt = true, KeepOffPaths = true, Groves = .75f, GroveSize = 22, Shadows = false, Seed = 3 });
        stones.Regrow();
        World.Spawn("The front").Add<StraySounds>(f => { f.Names = ["engine/sounds/boom_far"]; f.Gap = 16; f.Near = 300; f.Far = 700; f.Height = 0; f.Gain = .5f; }); // the war is somewhere else, for now
    }

    // ---- walls
    static readonly Lazy<Mesh> Segment = new(() => Mesh.Build(b => b.Part(Wall).Box(new(0, High / 2, 0), new(Panel - .02f, High, .24f)).Box(new(0, High + .05f, 0), new(Panel - .02f, .12f, .36f)))),
        Pier = new(() => Mesh.Build(b => b.Part(Wall).Box(new(0, (High + .25f) / 2, 0), new(.42f, High + .25f, .42f)))),
        Coil = new(() => Mesh.Build(b =>
        {
            b.Part(Zinc); b.Tube([.. Enumerable.Range(0, 12 * 14).Select(i => { float a = i / 14f * MathF.Tau; return new Vector3((i / (12f * 14 - 1) - .5f) * Panel, MathF.Sin(a) * .3f, MathF.Cos(a) * .3f); })], _ => .008f, 4, false);
            foreach (int s in (int[])[-1, 1]) { b.Tube([new(s * Panel / 2, -.35f, 0), new(s * Panel / 2, .05f, 0), new(s * Panel / 2, .42f, .2f)], _ => .018f, 6); }
        }));
    static void Ring()
    {
        void Run(Vector3 from, Vector3 to, Func<float, bool>? gap = null)
        {
            var way = (to - from).Unit(); float length = Vector3.Distance(from, to); var turn = Maths.Look(Vector3.Cross(way, Vector3.UnitY)); int n = (int)MathF.Round(length / Panel);
            for (int i = 0; i <= n; ++i)
            {
                if (i < n && gap?.Invoke(i + .5f) != true)
                {
                    var p = from + way * (i + .5f) * Panel; var w = World.Show(Segment.Value, null, On(p.X, p.Z, -.12f), turn, BodyKind.Static); w.Name = "Wall"; w.Break(10, 26, Inside); w.Get<Breakable>()!.Reach = 1.2f;
                    w.Spawn("Wire", new(0, High + .42f, 0)).Add<MeshView>(v => { v.Mesh = Coil.Value; v.DrawDistance = 160; });
                }
                if (gap?.Invoke(i + .5f) == true && gap(i - .5f)) continue;
                var q = from + way * i * Panel; var post = World.Show(Pier.Value, null, On(q.X, q.Z, -.12f), turn, BodyKind.Static); post.Break(13, 12, Inside);
            }
        }
        Run(new(-Wide, 0, -Deep), new(Wide, 0, -Deep), i => i is > 10 and < 12.9f); Run(new(Wide, 0, -Deep), new(Wide, 0, Deep)); Run(new(Wide, 0, Deep), new(-Wide, 0, Deep)); Run(new(-Wide, 0, Deep), new(-Wide, 0, -Deep));
        // The gate: a barrier, blocks to drive around, a booth
        foreach (var (x, z, yaw) in ((float, float, float)[])[(-5.5f, -48, 8), (-3.4f, -48.6f, 0), (3.2f, -56, -6), (5.3f, -55.6f, 4), (-6.6f, -42.5f, 88), (7.2f, -42.5f, 92)]) Barrier(On(x, z), yaw);
        var pole = World.Show(Mesh.Build(b => { b.Part(White).Box(new(3.1f, 1.05f, 0), new(6.4f, .11f, .07f)); b.Part(Red); for (int i = 0; i < 4; ++i) b.Box(new(1 + i * 1.6f, 1.05f, 0), new(.8f, .115f, .075f)); b.Part(Rust).Box(new(-.3f, .55f, 0), new(.4f, 1.1f, .4f)).Box(new(6.35f, .5f, 0), new(.1f, 1, .1f)); }), null, On(-3.1f, -37.6f), null, BodyKind.Static); pole.Break(5, 10, null, life: 14);
        House(On(8.6f, -33), 0, 1, 1, 1, (s, i, f) => s == 0 ? Side.Door : Side.Window, White);
    }
    static void Barrier(Vector3 at, float yaw) { var n = Put("concrete_road_barrier", at, yaw, BodyKind.Dynamic, mass: 900); n.Name = "Barrier"; n.Get<Body>()!.Layer = Layers.World; }

    // ---- buildings from panels 3 m wide
    enum Side { Wall, Window, Door, Open }
    const float M = 3, F = 3.1f, T = .2f;
    static Mesh Piece(Side kind, Material outside) => Mesh.Build(b =>
    {
        const float w = M - .01f, h = F - .28f; b.Part(outside);
        void Solid(float x0, float x1, float y0, float y1) { b.Box(new((x0 + x1) / 2, (y0 + y1) / 2, 0), new(x1 - x0, y1 - y0, T)); }
        if (kind == Side.Wall) { Solid(-w / 2, w / 2, 0, h); return; }
        var (a, c, low, top) = kind == Side.Window ? (-.72f, .72f, .95f, 2.15f) : (-.6f, .6f, 0f, 2.2f);
        Solid(-w / 2, a, 0, h); Solid(c, w / 2, 0, h); Solid(a, c, top, h); if (low > 0) Solid(a, c, 0, low);
        b.Part(Frame); b.Box(new(a + .03f, (low + top) / 2, 0), new(.06f, top - low, T + .05f)).Box(new(c - .03f, (low + top) / 2, 0), new(.06f, top - low, T + .05f)).Box(new(0, top - .03f, 0), new(c - a, .06f, T + .05f)); if (low > 0) b.Box(new(0, low + .02f, .02f), new(c - a + .16f, .05f, T + .14f)).Box(new(0, (low + top) / 2, 0), new(.045f, top - low, .05f));
    });
    static readonly Dictionary<(Side, Material), Mesh> pieces = [];
    static readonly Lazy<Mesh> Pane = new(() => Mesh.Build(b => b.Part(Glass).Box(default, new(1.36f, 1.12f, .012f))));
    /// <summary>Walls carry floors, floors carry walls. Take enough away and the rest follows.</summary>
    static Node House(Vector3 at, float yaw, int nx, int nz, int floors, Func<int, int, int, Side> plan, Material skin, float strength = 9)
    {
        var root = World.Spawn("House", at, Maths.Yaw(yaw)); float w = nx * M, d = nz * M; ++Broken; --Broken;
        Node Place(Mesh mesh, Vector3 local, float turn) { var n = World.Show(mesh, null, root.ToWorld(local), Maths.Yaw(yaw + turn), BodyKind.Static); return n; }
        var foot = World.Box(root.ToWorld(new(0, -.42f, 0)), new(w + .5f, 1, d + .5f), Slab); foot.Rotation = Maths.Yaw(yaw); foot.Name = "Foundation";
        for (int f = 0; f < floors; ++f)
        {
            float y = .08f + f * F;
            for (int s = 0; s < 4; ++s) for (int i = 0; i < (s % 2 == 0 ? nx : nz); ++i)
            {
                var kind = plan(s, i, f); if (kind == Side.Open) continue;
                float along = (i + .5f) * M, inset = T / 2; var (p, turn) = s switch { 0 => (new Vector3(-w / 2 + along, y, -d / 2 + inset), 180f), 1 => (new(w / 2 - inset, y, -d / 2 + along), 90f), 2 => (new(w / 2 - along, y, d / 2 - inset), 0f), _ => (new(-w / 2 + inset, y, d / 2 - along), 270f) };
                if (!pieces.TryGetValue((kind, skin), out var mesh)) pieces[(kind, skin)] = mesh = Piece(kind, skin);
                var wall = Place(mesh, p, turn); wall.Name = kind.ToString(); wall.Break(strength, kind == Side.Wall ? 22 : 18, Core); wall.Get<Breakable>()!.Reach = 1.1f; if (f > 0) wall.Add<Supported>(x => x.Share = .4f);
                if (kind == Side.Window) { var pane = World.Show(Pane.Value, null, wall.ToWorld(new(0, 1.55f, 0)), wall.Rotation, BodyKind.Static); pane.Name = "Pane"; pane.Break(1.2f, 34, null, new(.8f, .85f, .85f, .2f), 6).Reach = 1.6f; pane.Get<MeshView>()!.Shadows = false; wall.Get<Breakable>()!.Broke += _ => { if (pane.Alive) pane.Get<Breakable>()!.Break(pane.Position); }; }
            }
            // A slab for every 3 metres, from the front wall to the back one
            for (int i = 0; i < nx; ++i)
            {
                bool roof = f == floors - 1, stairs = !roof && nx > 2 && i == nx - 1;
                var slab = Place(Mesh.Build(b =>
                {
                    b.Part(Slab); if (stairs) { b.Box(new(-.99f, 0, 0), new(.99f, .24f, d)).Box(new(1.2f, 0, 0), new(.57f, .24f, d)).Box(new(.21f, 0, -d / 2 + .45f), new(1.41f, .24f, .9f)).Box(new(.21f, 0, d / 4), new(1.41f, .24f, d / 2)); return; }
                    b.Box(default, new(M - .015f, .24f, d + (roof ? .5f : 0))); if (roof) foreach (int e in (int[])[-1, 1]) b.Box(new(0, .3f, e * (d / 2 + .13f)), new(M - .015f, .4f, .22f));
                }), new(-w / 2 + (i + .5f) * M, y + F - .28f + .125f, 0), 0);
                slab.Name = "Slab"; slab.Break(5.5f, 24, Inside).Reach = 1.3f; slab.Add<Supported>(x => x.Share = .55f);
            }
        }
        return root;
    }
    static void Stairs(Node house, Vector3 local, float yaw) { var n = World.Show(Mesh.Build(b => { b.Part(Slab); for (int i = 0; i < 12; ++i) b.Box(new(0, (i + .5f) * F / 24 + .04f, i * .27f), new(1.2f, (i + 1) * F / 12 + .001f - i * .02f, .28f)); }), null, house.ToWorld(local), house.Rotation * Maths.Yaw(yaw), BodyKind.Static); n.Name = "Stairs"; }

    static void Station()
    {
        var h = House(On(-2, 20), 0, 5, 3, 2, (s, i, f) => (s, i, f) switch { (0, 1, 0) => Side.Door, (2, 3, 0) => Side.Door, (0, _, _) => Side.Window, (2, 1 or 3, 1) => Side.Window, (1, 1, 1) => Side.Window, _ => Side.Wall }, Plaster);
        Stairs(h, new(6.2f, .08f, -3.4f), 0); // up along the east wall
        Put("metal_office_desk", h.ToWorld(new(-5.4f, .08f, 2.6f)), 180, BodyKind.Dynamic, mass: 70); var radio = Put("vintage_radio_transceiver", h.ToWorld(new(-5.2f, .88f, 2.6f)), 170, BodyKind.Dynamic, mass: 14); Put("utility_box_01", h.ToWorld(new(-1.4f, .08f, 4.05f)), 180, BodyKind.Dynamic, mass: 60);
        // A tinny tune behind the walls tells where the guards sit, and whether a wall still stands between
        radio.Add<SoundSource>(r => { r.Sound = Sound.Load("engine/sounds/music_calm.ogg"); r.Effects = Effects.Radio; r.Range = 50; r.Gain = .8f; });
        Put("metal_office_desk", h.ToWorld(new(-1.5f, F + .08f, -2.8f)), 0, BodyKind.Dynamic, mass: 70); Put("medical_box", h.ToWorld(new(-1.1f, F + .9f, -2.8f)), 20, BodyKind.Dynamic, mass: 3); Crate(h.ToWorld(new(-6, F + .08f, 3)), 30);
        for (int i = 0; i < 4; ++i) { Prop(Rack, h.ToWorld(new(-6.95f, .08f, -2.6f + i * .66f)), h.Rotation * Maths.Yaw(90), 160); if (i < 3) Prop(Rack, h.ToWorld(new(-4.2f + i * .66f, F + .08f, 3.95f)), h.Rotation * Maths.Yaw(180), 160); }
        Prop(Chair, h.ToWorld(new(-5.3f, .08f, 1.7f)), h.Rotation * Maths.Yaw(10), 6, Fit.Auto); Prop(Chair, h.ToWorld(new(-1.6f, F + .08f, -1.9f)), h.Rotation * Maths.Yaw(170), 6, Fit.Auto); Prop(Locker, h.ToWorld(new(1.2f, .08f, 4)), h.Rotation * Maths.Yaw(180), 80); Prop(Locker, h.ToWorld(new(2.6f, F + .08f, 4)), h.Rotation * Maths.Yaw(180), 80);
        foreach (var x in (float[])[-6, 0]) for (int f = 0; f < 2; ++f) Lamp(h.ToWorld(new(x, .08f + f * F + 2.62f, 0)), new(1, .80f, .55f), 26, 9);
        Put("exterior_aircon_unit", h.ToWorld(new(3.2f, 2.45f, -4.75f)), 180); var mast = World.Show(Mesh.Build(b => { b.Part(Zinc); b.Tube([default, new(0, 4.2f, 0)], _ => .035f, 8); for (int i = 0; i < 5; ++i) b.Tube([new(-.9f + i * .1f, 2.4f + i * .4f, 0), new(.9f - i * .1f, 2.4f + i * .4f, 0)], _ => .014f, 6); b.Place = Matrix4x4.CreateFromQuaternion(Maths.Angles(55, 160)) * Matrix4x4.CreateTranslation(2.4f, .9f, 0); b.Part(White).Lathe(default, [new(.95f, .3f), new(.7f, .14f), new(.35f, .04f), new(0, 0)], 26); }), null, h.ToWorld(new(-3, 2 * F + .1f, 1)), null, BodyKind.Static); mast.Name = "Antenna"; mast.Break(4, 8, null, life: 20); mast.Add<Supported>();
    }
    static void Barracks()
    {
        var h = House(On(-31, 6), 90, 6, 2, 1, (s, i, f) => (s, i) switch { (2, 1 or 4) => Side.Door, (2, _) => Side.Window, (0, 1 or 4) => Side.Window, _ => Side.Wall }, White);
        for (int i = 0; i < 4; ++i) { var bed = World.Show(Bed.Value, null, h.ToWorld(new(-7.2f + i * 4.4f, .08f, -1.5f)), h.Rotation, BodyKind.Dynamic); bed.Name = "Bed"; bed.Get<Body>()!.Mass = 45; bed.Get<Body>()!.Asleep = true; }
        for (int i = 0; i < 3; ++i) Prop(Locker, h.ToWorld(new(-8.2f + i * 1.3f, .08f, 2.5f)), h.Rotation * Maths.Yaw(180), 80);
        foreach (var x in (float[])[-5.5f, 4]) Lamp(h.ToWorld(new(x, 2.66f, 0)), new(1, .82f, .6f), 22, 8); Crate(h.ToWorld(new(8, .08f, 1.7f)), 80);
    }
    static readonly Lazy<Mesh> Bed = new(() => Mesh.Build(b => { b.Part(Rust); foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Tube([new(x * .42f, 0, z * .95f), new(x * .42f, 1.5f, z * .95f)], _ => .022f, 8); for (int f = 0; f < 2; ++f) { b.Part(Rust).Box(new(0, .38f + f * .85f, 0), new(.88f, .05f, 1.94f)); b.Part(Bag).RoundBox(new(0, .47f + f * .85f, 0), new(.82f, .13f, 1.86f), .05f, 3); b.Part(Olive).RoundBox(new(0, .5f + f * .85f, -.25f), new(.86f, .1f, 1.3f), .04f, 3); b.Part(White).RoundBox(new(0, .57f + f * .85f, .72f), new(.56f, .09f, .34f), .04f, 3); } }));

    static void Garage()
    {
        // Open to the west, steel posts and a tin roof
        var at = On(31, -8); for (int i = 0; i < 4; ++i) foreach (int s in (int[])[-1, 1]) { var post = World.Show(Mesh.Build(b => b.Part(Rust).Box(new(0, 1.9f, 0), new(.16f, 3.8f, .16f)).Box(new(0, 3.72f, 0), new(.34f, .16f, .34f))), null, at + new Vector3(s * 4.4f, .02f, -9 + i * 6), null, BodyKind.Static); post.Name = "Post"; post.Break(7, 5, null, life: 25); }
        for (int i = 0; i < 3; ++i) { var roof = World.Show(Tin.Value, null, at + new Vector3(0, 3.84f, -6 + i * 6), null, BodyKind.Static); roof.Name = "Roof"; roof.Break(6, 12, null, life: 25); roof.Add<Supported>(s => { s.Share = .7f; s.Mass = 500; }); }
        for (int i = 0; i < 6; ++i) { var back = World.Show(Mesh.Build(b => b.Part(Zinc).Grid(1, 40, (x, z) => new(MathF.Sin(z * .5f * MathF.PI) * .02f, x * 3.5f, (z / 40f - .5f) * 2.98f)).Grid(1, 40, (x, z) => new(-.012f + MathF.Sin(z * .5f * MathF.PI) * .02f, x * 3.5f, (.5f - z / 40f) * 2.98f)).Box(new(-.03f, 1, 0), new(.05f, .06f, 2.98f)).Box(new(-.03f, 2.6f, 0), new(.05f, .06f, 2.98f))), null, at + new Vector3(4.55f, .05f, -7.5f + i * 3), null, BodyKind.Static); back.Name = "Sheet"; back.Break(4.5f, 8, null, life: 25); }
        Car(at + new Vector3(-.6f, .02f, -5.4f), 84); Car(at + new Vector3(.2f, .02f, 1), 96); Put("portable_generator", at + new Vector3(3, .02f, 6.6f), 200, BodyKind.Dynamic, mass: 90); for (int i = 0; i < 5; ++i) { var t = Put("old_tyre", at + new Vector3(-3.4f, .1f + i * .175f, 7.6f), i * 70, BodyKind.Dynamic, mass: 9); t.Rotation = Maths.Angles(90, i * 70); }
        Barrel(at + new Vector3(3.4f, 0, -8), true); Barrel(at + new Vector3(2.6f, 0, -8.3f), true); Barrel(at + new Vector3(3.5f, 0, 4.4f), false); Lamp(at + new Vector3(0, 3.6f, -6), new(1, .86f, .66f), 40, 12); Lamp(at + new Vector3(0, 3.6f, 5), new(1, .86f, .66f), 40, 12);
    }
    static readonly Lazy<Mesh> Tin = new(() => Mesh.Build(b => { b.Part(Zinc); b.Grid(1, 120, (x, z) => new((x - .5f) * 10, MathF.Sin(z * .5f * MathF.PI) * .025f + .16f, (z / 120f - .5f) * 5.98f)); b.Grid(1, 120, (x, z) => new((.5f - x) * 10, MathF.Sin(z * .5f * MathF.PI) * .025f + .145f, (z / 120f - .5f) * 5.98f)); b.Part(Rust); for (int i = 0; i < 4; ++i) b.Box(new(0, .06f, -2.7f + i * 1.8f), new(9.6f, .12f, .08f)); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 4.4f, 0, 0), new(.12f, .12f, 5.98f)); }));
    static void Car(Vector3 at, float yaw) { var n = Put("covered_car", at, yaw, BodyKind.Dynamic, mass: 1250); n.Name = "Car"; n.Add<Health>(h => h.Max = 260); n.Add<Explosive>(e => { e.Radius = 6.5f; e.Damage = 130; e.Force = 17; }); n.Get<Explosive>()!.Exploded += () => Burn(at, 1.8f, 45); }
    static void Burn(Vector3 at, float size, float seconds) { var fire = Fx.Fire(On(at.X, at.Z), size); World.After(seconds, fire.Destroy, fire); }

    static void Fuel()
    {
        for (int i = 0; i < 2; ++i)
        {
            var at = On(33, 24 + i * 5); var n = World.Show(Tank.Value, null, at, null, BodyKind.Static); n.Name = "Fuel tank"; n.Add<Health>(h => { h.Max = 110; h.Armour = d => d.Whole ? d.Amount : d.Amount * .6f; });
            n.Add<Explosive>(e => { e.Radius = 12; e.Damage = 280; e.Force = 34; e.Exploded += () => { Burn(at, 4.5f, 120); for (int k = 0; k < 4; ++k) Burn(at + Maths.Around(k * 90 + 30) * 3.4f, 2, 60); ++Broken; }; });
        }
        foreach (var (x, z) in ((float, float)[])[(27.4f, 22.5f), (28.1f, 23.2f), (27.3f, 23.7f), (37.6f, 31.4f), (38.4f, 31)]) Barrel(On(x, z), true); for (int i = 0; i < 3; ++i) Put("metal_jerrycan_green", On(28.2f + i * .3f, 25.4f), 90 + i * 9, BodyKind.Dynamic, mass: 12);
    }
    static readonly Lazy<Mesh> Tank = new(() => Mesh.Build(b =>
    {
        b.Part(White); b.Place = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 2.05f, 0); b.Lathe(default, [new(0, 3.35f), new(.7f, 3.28f), new(1.2f, 3.05f), new(1.45f, 2.7f), new(1.45f, -2.7f), new(1.2f, -3.05f), new(.7f, -3.28f), new(0, -3.35f)], 40); b.Part(Red); foreach (int s in (int[])[-1, 1]) b.Cylinder(new(0, s * 2.1f, 0), 1.462f, 1.462f, .22f, 40);
        b.Place = Matrix4x4.Identity; b.Part(Rust); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 2, .42f, 0), new(.3f, .85f, 2.2f)); b.Cylinder(new(0, 3.55f, 0), .3f, .3f, .16f, 20); b.Tube([new(3.1f, 1.1f, 0), new(3.7f, 1.1f, 0), new(3.7f, .2f, 0), new(3.7f, .2f, 2.6f)], _ => .06f, 10); b.Torus(new(3.7f, .75f, 0), .13f, .018f, 20);
        for (int i = 0; i < 8; ++i) b.Tube([new(-.25f, .4f + i * .4f, -1.55f), new(.25f, .4f + i * .4f, -1.55f)], _ => .014f, 6); foreach (int s in (int[])[-1, 1]) b.Tube([new(s * .25f, 0, -1.55f), new(s * .25f, 3.6f, -1.55f)], _ => .02f, 6);
    }));
    public static void Barrel(Vector3 at, bool fuel)
    {
        var n = Put(fuel ? "Barrel_01" : "barrel_03", On(at.X, at.Z), at.X * 47, BodyKind.Dynamic, mass: fuel ? 60 : 18); n.Get<Body>()!.Fit = Fit.Cylinder; n.Name = "Barrel"; if (!fuel) return;
        n.Add<Health>(h => h.Max = 45); n.Add<Explosive>(e => { e.Radius = 6; e.Damage = 130; e.Force = 19; e.Exploded += () => { Burn(n.Position, 1.3f, 25); ++Broken; }; });
    }

    // ---- things made here
    static readonly Lazy<Mesh>[] Boxes = [.. new Material[] { Surfaces.Paint(new(.30f, .33f, .24f), .45f, 0, .7f), Surfaces.Paint(new(.62f, .50f, .34f), .5f, 0, .7f), Surfaces.Paint(new(.20f, .33f, .40f), .5f, 0, .7f) }.Select(m => new Lazy<Mesh>(() => Mesh.Build(b =>
    {
        const float w = 1.2f, h = 2.58f, l = 3.02f; b.Part(m); // a shipping container: ribbed walls in a frame of square tube
        float Rib(int i) => (i % 6) switch { 0 or 5 => 0, 1 or 4 => .0f, _ => .036f }; const int n = 126;
        foreach (int s in (int[])[-1, 1]) b.Grid(1, n, (x, z) => new(s * (w - .03f - Rib(z)), .14f + (s < 0 ? x : 1 - x) * (h - .26f), (z / (float)n - .5f) * (l * 2 - .1f)), (x, z) => new(z / (float)n * 6, x * 2.4f));
        b.Grid(1, 48, (x, z) => new(-(z / 48f - .5f) * (w * 2 - .1f), .14f + x * (h - .26f), -l + .03f + Rib(z)), (x, z) => new(z / 20f, x * 2.4f)); b.Grid(1, 60, (x, z) => new((x - .5f) * (w * 2 - .1f), h - .03f - Rib(z) * .4f, (z / 60f - .5f) * (l * 2 - .1f)));
        foreach (int s in (int[])[-1, 1]) { foreach (int e in (int[])[-1, 1]) b.Box(new(s * (w - .06f), h / 2, e * (l - .06f)), new(.12f, h, .12f)); b.Box(new(s * (w - .05f), .08f, 0), new(.1f, .16f, l * 2)).Box(new(s * (w - .04f), h - .05f, 0), new(.08f, .1f, l * 2)); }
        foreach (int e in (int[])[-1, 1]) b.Box(new(0, .08f, e * (l - .05f)), new(w * 2, .16f, .1f)).Box(new(0, h - .06f, e * (l - .05f)), new(w * 2, .12f, .1f));
        foreach (int s in (int[])[-1, 1]) b.Box(new(s * .56f, h / 2, l - .045f), new(1.08f, h - .26f, .05f)); b.Part(Zinc); foreach (float x in (float[])[-.85f, -.28f, .28f, .85f]) { b.Tube([new(x, .14f, l + .005f), new(x, h - .13f, l + .005f)], _ => .019f, 8); b.Box(new(x + .1f, 1.05f, l + .03f), new(.24f, .035f, .02f)); }
    })))];
    static Node Container(Vector3 at, float yaw, int color) { var n = World.Show(Boxes[color].Value, null, at, Maths.Yaw(yaw), BodyKind.Static); n.Name = "Container"; n.Get<Body>()!.Fit = Fit.Box; return n; }

    static readonly Material Units = new(new Color(.11f, .115f, .12f), .5f, .6f) { Name = "Units" }, Green = new(new Color(.05f, .3f, .1f), .4f) { Glow = new(.2f, 1, .35f), GlowPower = 7 }, Amber = new(new Color(.3f, .15f, .03f), .4f) { Glow = new(1, .55f, .12f), GlowPower = 7 };
    static readonly Lazy<Mesh> Rack = new(() => Mesh.Build(b =>
    {
        b.Part(Frame).Box(new(0, 1, -.02f), new(.6f, 2, .56f)); var rng = new Rng(8); float y = .16f; while (y < 1.85f) { float h = rng.Pick([.09f, .13f, .18f, .27f]); b.Part(Units).Box(new(0, y + h / 2, .27f), new(.54f, h - .008f, .03f)); b.Part(Zinc); foreach (int s in (int[])[-1, 1]) b.Box(new(s * .24f, y + h / 2, .295f), new(.012f, h * .6f, .025f)); for (int i = 0; i < 5; ++i) { b.Part(rng.Chance(.7f) ? Green : Amber).Box(new(-.18f + i * .035f, y + h - .025f, .287f), new(.007f, .007f, .004f)); } y += h; }
    })), Locker = new(() => Mesh.Build(b => { for (int i = 0; i < 3; ++i) { b.Part(Olive).Box(new((i - 1) * .4f, .95f, -.01f), new(.392f, 1.9f, .5f)).Box(new((i - 1) * .4f, .95f, .25f), new(.37f, 1.84f, .02f)); b.Part(Zinc).Box(new((i - 1) * .4f + .13f, .98f, .268f), new(.02f, .12f, .02f)); b.Part(Units); for (int k = 0; k < 4; ++k) b.Box(new((i - 1) * .4f, 1.6f + k * .035f, .261f), new(.2f, .009f, .004f)); } })),
        Chair = new(() => Mesh.Build(b => { b.Part(Frame); foreach (int s in (int[])[-1, 1]) b.Tube([new(s * .2f, 0, .2f), new(s * .2f, .44f, .2f), new(s * .2f, .46f, -.18f), new(s * .2f, .86f, -.26f)], _ => .012f, 6).Tube([new(s * .2f, .45f, -.1f), new(s * .2f, 0, -.24f)], _ => .012f, 6); b.Part(Timber).RoundBox(new(0, .475f, .01f), new(.42f, .025f, .42f), .01f, 2); b.Place = Matrix4x4.CreateRotationX(-.2f) * Matrix4x4.CreateTranslation(0, .74f, -.225f); b.RoundBox(default, new(.42f, .22f, .02f), .008f, 2); })),
        Dish = new(() => Mesh.Build(b =>
        {
            // Four metres across on a yoke, looking up at something over the horizon
            b.Part(Slab).Box(new(0, .12f, 0), new(2.2f, .5f, 2.2f)); b.Part(Zinc).Cylinder(new(0, 1.15f, 0), .26f, .18f, 1.7f, 20).Box(new(0, 2.05f, .1f), new(.7f, .35f, .5f)); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2 - .62f) * Matrix4x4.CreateTranslation(0, 2.35f, .35f);
            var bowl = Enumerable.Range(0, 13).Select(i => new Vector2(i / 12f * 2.1f, i * i / 144f * .72f)).ToList(); b.Part(White).Lathe(default, [.. bowl], 48); b.Lathe(new(0, -.03f, 0), [.. bowl.AsEnumerable().Reverse()], 48); b.Part(Zinc).Torus(new(0, .705f, 0), 2.1f, .025f, 48);
            for (int i = 0; i < 3; ++i) { var a = Maths.Around(i * 120) * 1.75f; b.Tube([a + Vector3.UnitY * .5f, new(0, 1.55f, 0)], _ => .018f, 6); } b.Cylinder(new(0, 1.5f, 0), .06f, .11f, .3f, 16); for (int i = 0; i < 8; ++i) { var a = Maths.Around(i * 45); b.Tube([a * .3f - Vector3.UnitY * .06f, a * 1.2f + Vector3.UnitY * .13f, a * 2 + Vector3.UnitY * .57f], _ => .022f, 5); }
        })), Pad = new(() => Mesh.Build(b => { b.Part(Slab).Box(new(0, -.1f, 0), new(15, .4f, 15)); b.Part(White); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 1.5f, .1f, 0), new(.6f, .012f, 5)); b.Box(new(0, .1f, 0), new(2.6f, .012f, .6f)); for (int i = 0; i < 48; ++i) { b.Place = Matrix4x4.CreateRotationY(i / 48f * MathF.Tau); b.Box(new(0, .1f, 5.6f), new(.55f, .012f, .4f)); } }));
    static Node Prop(Lazy<Mesh> mesh, Vector3 at, Quaternion turn, float mass, Fit fit = Fit.Box) { var n = World.Show(mesh.Value, null, at, turn, BodyKind.Dynamic); n.Get<Body>()!.Mass = mass; n.Get<Body>()!.Asleep = true; n.Get<Body>()!.Fit = fit; return n; }

    // ---- the yard
    static readonly Lazy<Mesh> Sack = new(() => Mesh.Build(b => b.Part(Bag).RoundBox(default, new(.62f, .19f, .36f), .085f, 4)));
    /// <summary>Two rows of sandbags in an arc, chest high.</summary>
    static void Sandbags(Vector3 at, float yaw, float arc = 100, float radius = 1.9f)
    {
        var rng = new Rng((ulong)(at.X * 31 + at.Z * 7 + 900)); var n = World.Show(Mesh.Build(b =>
        {
            for (int row = 0; row < 6; ++row) { int count = (int)(arc * Maths.Degrees * radius / .57f); for (int i = 0; i < count - row % 2; ++i) { float a = ((i + .5f + row % 2 * .5f) / count - .5f) * arc; b.Add(Sack.Value, Matrix4x4.CreateScale(rng.Range(.95f, 1.06f), 1, rng.Range(.95f, 1.1f)) * Matrix4x4.CreateFromQuaternion(Maths.Angles(rng.Range(-4f, 4f), a + rng.Range(-6f, 6f), rng.Range(-3f, 3f))) * Matrix4x4.CreateTranslation(Maths.Around(a) * (radius + rng.Range(-.03f, .03f)) + new Vector3(0, .09f + row * .165f, 0))); } }
        }), null, On(at.X, at.Z), Maths.Yaw(yaw), BodyKind.Static); n.Name = "Sandbags"; n.Get<Body>()!.Fit = Fit.Exact;
    }
    /// <summary>Holds rounds and shells for whoever opens it.</summary>
    static void Crate(Vector3 at, float yaw) { var n = Put("wooden_military_crate", at, yaw); n.Name = "Supplies"; n.Add<Supplies>(); }
    /// <summary>A lamp on a wire. A shot puts it out.</summary>
    static void Lamp(Vector3 at, Color color, float power, float range) { var n = World.Show(Bulb.Value, null, at, null, BodyKind.Static); n.Name = "Lamp"; n.Add<Lit>(l => { l.Color = color; l.Power = power; l.Range = range; }); n.Add<Health>(h => h.Max = 5); }
    static readonly Lazy<Mesh> Bulb = new(() => Mesh.Build(b => { b.Part(Frame).Lathe(new(0, 0, 0), [new(.03f, .16f), new(.05f, .12f), new(.17f, 0), new(.16f, -.005f), new(.03f, .1f)], 20); b.Part(Lit.Bulb).Ball(new(0, .02f, 0), .042f, 14); }));
    /// <summary>Two floodlights on a pole.</summary>
    static void Flood(Vector3 at, float yaw, float power = 420)
    {
        var pole = World.Show(Mesh.Build(b => { b.Part(Zinc); b.Tube([new(0, -.2f, 0), new(0, 6.2f, 0)], i => .075f - i * .02f, 12); b.Tube([new(-.6f, 6.1f, 0), new(.6f, 6.1f, 0)], _ => .035f, 8); b.Part(Slab).Box(new(0, .1f, 0), new(.55f, .3f, .55f)); }), null, at, Maths.Yaw(yaw), BodyKind.Static); pole.Name = "Pole"; pole.Break(6, 5, null, life: 20);
        for (int s = -1; s <= 1; s += 2)
        {
            var n = Put("security_light", pole.ToWorld(new(s * .48f, 6.35f, .05f)), yaw, scale: 1.25f); n.Rotation = pole.Rotation * Maths.Angles(24, s * 14); n.Name = "Floodlight"; n.Add<Health>(h => h.Max = 12);
            n.Add<Lit>(l => { l.Color = new(1, .90f, .74f); l.Power = power; l.Range = 48; l.Spot = 78; }); pole.Get<Breakable>()!.Broke += _ => { if (n.Alive) n.Get<Health>()!.Take(new(99)); };
        }
    }
    static void Yard()
    {
        Flood(On(-15, -33.5f), 20); Flood(On(16, -33.5f), -25); Flood(On(13, 8), -160, 300); Flood(On(-18, 30), 150, 300); Flood(On(40, 12), -110, 300);
        Sandbags(new(-9, 0, -26), 200); Sandbags(new(14, 0, -22), 160); Sandbags(new(-14, 0, 8), 210, 120); Sandbags(new(10, 0, 3), 180); Sandbags(new(24, 0, 9), 200, 130);
        foreach (var (x, z, yaw) in ((float, float, float)[])[(-2, -18, 12), (.2f, -17.6f, 8), (4, -8, 95), (4.2f, -5.8f, 88), (-19, -12, 40), (-10, -2, 3), (-7.8f, -2.2f, -4), (20, -2, 70), (17, 24, 20), (26, 14, 100)]) Barrier(On(x, z), yaw);
        // Stacks of boxes
        var rng = new Rng(5); foreach (var (x, z) in ((float, float)[])[(-22, -24), (22, -28), (-16, 16), (12, 12), (3, 32)]) for (int i = 0; i < 5; ++i) { float s = rng.Range(.75f, 1.05f); var b = World.Box(On(x + i % 3 * 1.15f, z + rng.Range(-.2f, .2f), (i / 3 + .5f) * 1.0f), new(s, i / 3 == 0 ? 1 : s * .8f, s), rng.Chance(.6f) ? Timber : Olive, BodyKind.Dynamic); b.Rotation = Maths.Yaw(rng.Range(-12f, 12f)); b.Name = "Box"; var body = b.Get<Body>()!; body.Asleep = true; body.Mass = 55; b.Break(6.5f, 14, null, life: 15); }
        foreach (var (x, z, yaw, c, up) in ((float, float, float, int, float)[])[(-33, -14, 84, 1, 0), (-32.6f, -17.2f, 88, 0, 0), (-32.8f, -15.4f, 80, 2, 2.6f), (3, 6, 8, 0, 0), (16.5f, -12, -62, 2, 0), (-12, 33, 92, 1, 0), (38, 5, 2, 0, 0)]) Container(On(x, z, up - .02f), yaw, c);
        World.Show(Pad.Value, null, On(-9, -9, -.02f), Maths.Yaw(8), BodyKind.Static).Name = "Pad"; foreach (var (x, z, yaw) in ((float, float, float)[])[(-15, 34, 150), (27, 33, 200)]) { var d = World.Show(Dish.Value, null, On(x, z), Maths.Yaw(yaw), BodyKind.Static); d.Name = "Dish"; d.Break(7, 14, null, life: 40); }
        Crate(On(-11.5f, -27.4f), 65); Crate(On(24, 7.6f), 10); Crate(On(-26, -30), 0); foreach (var (x, z, f) in ((float, float, bool)[])[(-20, -29, true), (-20.7f, -28.5f, false), (15.4f, 13, true), (-13, 24, true), (-36, -8, false), (4.6f, 27.6f, true)]) Barrel(On(x, z), f);
        for (int i = 0; i < 6; ++i) { var t = Put("cement_bag", On(-24.5f + i % 2 * .5f, -20 + i % 3 * .1f, .02f + i / 2 * .17f), i % 2 * 8, BodyKind.Dynamic, mass: 25); t.Name = "Bag"; }
        Put("old_military_crate", On(-30, -22), 30, BodyKind.Dynamic, mass: 40); Put("power_box_01", On(-1, 15.27f, 1.4f), 180); Car(On(-33, -27), 25);
    }

    // ---- towers
    static void Tower(Vector3 at, float yaw)
    {
        const float up = 5; var turn = Maths.Yaw(yaw); Vector3 At(float x, float y, float z) => at + Vector3.Transform(new(x, y, z), turn);
        for (int i = 0; i < 4; ++i) { float x = i % 2 * 2 - 1, z = i / 2 * 2 - 1; var leg = World.Show(Mesh.Build(b => b.Part(Timber).Box(new(0, up / 2, 0), new(.24f, up, .24f))), null, At(x * 1.2f, 0, z * 1.2f), turn, BodyKind.Static); leg.Name = "Leg"; leg.Break(7, 7, null, life: 30); }
        var top = World.Show(Mesh.Build(b =>
        {
            b.Part(Timber).Box(new(0, .06f, 0), new(3, .12f, 3)); for (int s = 0; s < 4; ++s) { b.Place = Matrix4x4.CreateRotationY(s * MathF.PI / 2); b.Box(new(s == 2 ? .55f : 0, .62f, 1.44f), new(s == 2 ? 1.9f : 3, 1, .08f)); b.Box(new(1.4f, 1.6f, 1.4f), new(.14f, 3, .14f)); } b.Place = Matrix4x4.Identity;
            b.Part(Bag); for (int i = 0; i < 5; ++i) b.Add(Sack.Value, Matrix4x4.CreateTranslation(-1.2f + i * .6f, 1.2f, 1.42f)); b.Part(Zinc); b.Place = Matrix4x4.CreateRotationX(.1f) * Matrix4x4.CreateTranslation(0, 3.1f, 0); b.Box(default, new(3.7f, .05f, 3.7f));
        }), null, at + Vector3.UnitY * up, turn, BodyKind.Static); top.Name = "Watchtower"; top.Get<Body>()!.Fit = Fit.Exact; top.Add<Supported>(s => { s.Share = .6f; s.Mass = 900; }); top.Break(6, 30, null, life: 40);
        foreach (float side in (float[])[-.29f, .29f]) { var rail = World.Box(At(-.95f + side, up / 2 + .02f, -1.62f), new(.07f, up + .3f, .06f), Timber, null); rail.Name = "Rail"; rail.Rotation = turn; rail.SetParent(top); }
        for (int i = 0; i < 12; ++i) { var rung = World.Box(At(-.95f, .3f + i * .4f, -1.62f), new(.6f, .05f, .05f), Timber, null); rung.Name = "Rung"; rung.Rotation = turn; rung.SetParent(top); }
        var beam = World.Spawn("Searchlight", At(0, up + 2.05f, 1.35f), turn * Maths.Angles(18, 0)); beam.SetParent(top); beam.Add<MeshView>(v => { v.Mesh = Search.Value; }); beam.Add<Lit>(l => { l.Color = new(.86f, .92f, 1); l.Power = 900; l.Range = 95; l.Spot = 15; l.Beam = true; }); beam.Add<Sweep>(s => { s.Yaw = yaw; s.Turn = 38; });
        beam.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Ball(.26f)]; }); beam.Add<Health>(h => h.Max = 12); beam.Get<Sweep>()!.By = World.Spawn<Guard>(At(-.3f, up + .15f, 0), g => { g.Post = true; g.Yaw = yaw; g.Perch = true; });
    }
    static readonly Lazy<Mesh> Search = new(() => Mesh.Build(b => { b.Part(Olive); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); b.Lathe(default, [new(.23f, .16f), new(.24f, .12f), new(.22f, -.05f), new(.1f, -.16f), new(0, -.17f)], 26); b.Part(Lit.Bulb).Cylinder(new(0, .13f, 0), .215f, .215f, .01f, 26); b.Place = Matrix4x4.Identity; b.Part(Olive).Box(new(0, -.34f, 0), new(.06f, .3f, .06f)); }));
}

/// <summary>A lamp that can be shot out.</summary>
sealed class Lit : Component
{
    public static readonly Material Bulb = new(new Color(.9f, .85f, .7f), .3f) { Glow = Color.White, GlowPower = 30, Name = "Bulb" };
    public Color Color = Color.White; public float Power = 40, Range = 12, Spot; public bool Beam; Light light = null!;
    public override void Start()
    {
        var n = Node.Spawn("Glow", Spot > 0 ? new(0, 0, .2f) : new(0, -.08f, 0)); if (Spot <= 0) n.LocalRotation = Maths.Angles(90, 0); light = n.Add<Light>(l => { l.Kind = LightKind.Spot; l.Angle = Spot > 0 ? Spot : 150; l.Edge = Spot > 0 ? .4f : .9f; l.Color = Color; l.Power = Power; l.Range = Range; l.Radius = .05f; l.Shadows = Spot > 0; l.Beam = Beam ? .035f : 0; });
        if (Get<MeshView>() is { } v) v.Glow = Color; Get<Health>()!.Died += _ => Out();
    }
    void Out() { light.Node.Destroy(); if (Get<MeshView>() is { } v) v.Glow = Color.Black; Fx.Sparks(Position, Node.Forward, 30); Sound.Pick("engine/sounds/break_glass")?.Play(Position, .6f, 1.4f, 50); if (Get<Sweep>() is { } s) s.Enabled = false; }
}
/// <summary>Turns a searchlight to and fro, or onto someone who was seen.</summary>
sealed class Sweep : Component
{
    public float Yaw, Turn; Quaternion at; public Guard? By;
    public override void Start() => at = Node.Rotation;
    public override void Frame()
    {
        if (Node.Parent?.Get<Body>() is { Kind: BodyKind.Dynamic }) return;
        var seen = By is { Alive: true } g ? g.Spotted : null; var want = seen is { } p ? Maths.Look(p - Position) : Maths.Yaw(Yaw + MathF.Sin((float)Time.Now * .32f + Yaw) * Turn) * Maths.Angles(15 + MathF.Sin((float)Time.Now * .21f) * 5, 0); at = Maths.Damp(at, want, seen != null ? 2.5f : 1.5f, Time.Delta); Node.Rotation = at;
    }
}
/// <summary>Rounds, shells and charges, once.</summary>
sealed class Supplies : Component { public bool Empty; public void Take(Soldier s) { Empty = true; s.Refill(); Get<ModelView>()!.Tint = new(.55f, .55f, .55f); } }

/// <summary>What it is all about: 36 metres of steel on a concrete foot. Two charges, or enough shells at the foot, bring it down.</summary>
sealed class Mast : Component
{
    const float Section = 12; readonly List<Node> parts = []; Node foot = null!, wires = null!; public bool Down { get; private set; } public Health Foot = null!; public event Action? Fell;
    static Mesh Lattice(int k) => Mesh.Build(b =>
    {
        float low = 1.7f - k * .4f, high = 1.7f - (k + 1) * .4f; var paint = Surfaces.Paint(k % 2 == 0 ? new(.62f, .15f, .09f) : new(.78f, .76f, .72f), .5f, 0, .5f); b.Part(paint); const int n = 8;
        Vector3 At(int c, float u) { float w = Maths.Lerp(low, high, u) / 2; return new((c is 0 or 3 ? -1 : 1) * w, u * Section, (c < 2 ? -1 : 1) * w); }
        for (int c = 0; c < 4; ++c) { b.Tube([At(c, 0), At(c, 1)], _ => .055f, 8); for (int i = 0; i < n; ++i) { float u = i / (float)n, v = (i + 1) / (float)n; b.Tube([At(c, u), At((c + 1) % 4, v)], _ => .022f, 5, false); b.Tube([At((c + 1) % 4, u), At(c, v)], _ => .022f, 5, false); b.Tube([At(c, v), At((c + 1) % 4, v)], _ => .026f, 5, false); } }
        if (k != 2) return; b.Part(new(new Color(.8f, .8f, .78f), .5f)); foreach (var (y, a) in ((float, float)[])[(5, 20), (7, 150), (9.4f, 260)]) { b.Place = Matrix4x4.CreateFromQuaternion(Maths.Angles(90, a)) * Matrix4x4.CreateTranslation(Maths.Around(a) * .75f + new Vector3(0, y, 0)); b.Lathe(default, [new(0, .1f), new(.4f, .06f), new(.58f, -.12f), new(.55f, -.14f), new(0, 0)], 26); } b.Place = Matrix4x4.Identity; b.Tube([new(0, Section, 0), new(0, Section + 2.6f, 0)], _ => .03f, 8);
    });
    public override void Start()
    {
        foot = World.Show(Mesh.Build(b => { b.Part(Surfaces.Concrete(0, .8f, new(.58f, .54f, .48f))).Box(new(0, .3f, 0), new(3.4f, 1.2f, 3.4f)); b.Part(Surfaces.Paint(new(.36f, .40f, .36f), .5f, 0, .4f)).Box(new(-2.4f, 1, -.4f), new(1, 1.9f, 1.8f)).Box(new(-2.4f, 1, 1.4f), new(.9f, 1.5f, .9f)); b.Tube([new(-2, .7f, 0), new(-1.2f, 1, 0), new(-.4f, 1.6f, 0)], _ => .05f, 8); }), null, Position, null, BodyKind.Static); foot.Name = "Mast foot";
        Foot = foot.Add<Health>(h => { h.Max = 210; h.Armour = d => d.Whole ? d.Amount : 0; }); Foot.Died += d => Topple(d.Point);
        for (int k = 0; k < 3; ++k) { int i = k; var n = World.Show(Lattice(i), null, Position + new Vector3(0, .9f + i * Section, 0)); n.Name = "Mast"; float w = 1.7f - i * .4f; n.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Box(new(w * .9f, Section - .02f, w * .9f)).At(new(0, Section / 2, 0))]; b.Mass = 1500 - i * 400; }); parts.Add(n); }
        var beacon = parts[2].Spawn("Beacon", new(0, Section + 2.65f, 0)); beacon.Add<MeshView>(v => { v.Mesh = Mesh.Ball(.12f); v.Material = new(new Color(.5f, .04f, .03f), .3f) { Glow = new(1, .08f, .04f), GlowPower = 90 }; }); beacon.Add<Light>(l => { l.Color = new(1, .1f, .06f); l.Power = 120; l.Range = 26; }); beacon.Add<Blink>();
        wires = World.Show(Mesh.Build(b => { b.Part(Surfaces.Metal(color: "#55585a")); for (int i = 0; i < 3; ++i) { var a = Maths.Around(i * 120 + 40); foreach (float y in (float[])[12, 23.5f]) b.Tube([a * 13, Vector3.Lerp(a * 13, new(0, y, 0), .5f) - Vector3.UnitY * .3f, a * .5f + new Vector3(0, y, 0)], _ => .012f, 4); b.Part(Surfaces.Concrete()).Box(a * 13 + new Vector3(0, .1f, 0), new(.9f, .7f, .9f)); b.Part(Surfaces.Metal(color: "#55585a")); } }), null, Position); wires.Name = "Wires";
    }
    /// <summary>The foot gives way on the side of the blast, and the rest leans over it.</summary>
    void Topple(Vector3 from)
    {
        if (Down) return; Down = true; wires.Destroy(); var away = (Position - (Foot.Last.From?.Position ?? from)).Flat().Unit(Maths.Around(215)); // not onto whoever did it
        var axis = Vector3.Cross(Vector3.UnitY, away); Fx.Explosion(Position + Vector3.UnitY, 5); Sound.Pick("engine/sounds/hit_metal")?.Play(Position, 2.2f, .35f, 300, Bus.Effects, 20);
        for (int k = 0; k < 3; ++k)
        {
            var b = parts[k].Get<Body>()!; b.Kind = BodyKind.Dynamic; b.Fast = true; b.Drag = .01f; b.Friction = .9f; parts[k].Add<Crash>(); World.After(.02f, () => { b.Spin = axis * .16f; b.Velocity = Vector3.Cross(axis * .16f, b.Center - Position); }, parts[k]); if (k > 0) { int i = k; parts[k].Add<Joint>(j => { j.Kind = JointKind.Fixed; j.To = parts[i - 1].Get<Body>(); j.BreakForce = 420000; }); }
        }
        World.After(1.2f, () => Sound.Pick("engine/sounds/hit_metal")?.Play(Position + Vector3.UnitY * 10, 2, .28f, 300, Bus.Effects, 20)); Fell?.Invoke();
    }
}
sealed class Blink : Component { public override void Frame() { float k = MathF.Max(0, MathF.Sin((float)Time.Now * 2.4f)); k = k * k * k; if (Get<Light>() is { } l) l.Power = 120 * k; Get<MeshView>()!.Glow = Color.White.Fade(1) * k; } }
/// <summary>Something huge that falls on things.</summary>
sealed class Crash : Component
{
    double next; public override void Touch(Contact c)
    {
        if (c.Speed < 3 || Time.Now < next) return; next = Time.Now + .12; if (c.Other is { } o && Health.Of(o.Node) is { } h) h.Take(new(c.Speed * 14, c.Point, -c.Normal * 300) { Whole = true });
        Fx.Dust(c.Point, MathF.Min(6, c.Speed * .4f), null, 1); Fx.Sparks(c.Point, Vector3.UnitY, 40, null, 1.2f); Ara.Camera.Shake(.5f, c.Point, 60); Sound.Pick("engine/sounds/hit_metal")?.Play(c.Point, 1.8f, Rng.Game.Range(.4f, .6f), 260, Bus.Effects, 14); Sound.Pick("engine/sounds/break_stone")?.Play(c.Point, 1.2f, .6f, 200, Bus.Effects, 10);
    }
}
