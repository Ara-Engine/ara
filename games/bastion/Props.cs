/// <summary>What people left on the land: farms, a mill, fences, a camp. Nothing here stands where one may build.</summary>
static class Props
{
    static readonly Material timber = Surfaces.Wood(-1, -1, weather: .6f, color: "#7a6248"), beam = Surfaces.Wood(-1, -1, weather: .5f, color: "#5d4937"), boards = Surfaces.Wood(.22f, 3, weather: .5f, color: "#8a745c"), plaster = Surfaces.Scanned(Scan.Plaster, tint: "#d0c3a8"),
        stone = Surfaces.Scanned(Scan.StoneWall, size: 1.8f, tint: "#b3a999"), thatch = Surfaces.Thatch(), hay = Surfaces.Thatch(.16f), dark = new("#17120d", .9f), pane = new("#2a1d10", .3f) { Glow = "#ffb052", GlowPower = .9f },
        hide = Surfaces.Fabric("#8d7350"), rag = Surfaces.Fabric("#7d2a1f"), sail = Surfaces.Fabric("#e6dcc4");
    static readonly (float x, float z, float yaw, int kind)[] farms = [(-5.5f, 37.5f, 158, 0), (5.5f, 41, 184, 1), (15.5f, 37.5f, 214, 0)];
    static readonly Vector2 mill = new(-17, 41);
    /// <summary>Circles without trees: x, z and radius.</summary>
    public static IEnumerable<Vector3> Clear => [new(5, 38, 16), new(mill.X, mill.Y, 7), .. Camp.Select(c => new Vector3(c.x, c.z, 4.5f))];
    static readonly (float x, float z)[] Camp = [(-62, 6), (-68, 2.5f), (-60, -17), (-67, -19), (-73, -14)];

    public static void Make()
    {
        var land = Level.Land; var rng = new Rng(5);
        foreach (var (x, z, yaw, kind) in farms)
        {
            land.Flatten(land.On(x, z), 7); var at = land.On(x, z); World.Show(kind == 0 ? Cottage : Barn, null, at, Maths.Yaw(yaw), BodyKind.Static, "Farm");
            if (kind == 0) Fx.SmokeColumn(at + Vector3.Transform(new(1.5f, 5.4f, 0), Maths.Yaw(yaw)), .3f, new(.62f, .62f, .64f, .3f));
        }
        var sails = World.Show(Tower, null, land.On(mill.X, mill.Y), Maths.Yaw(205), BodyKind.Static, "Mill").Spawn("Sails", new(0, 8.1f, 2.75f)); sails.Add<MeshView>(v => v.Mesh = Sails); sails.Add<Turning>();
        foreach (var (x, z) in new[] { (0.5f, 34.2f), (2.2f, 35f), (9.5f, 35.2f), (10.8f, 34) }) World.Show(Stack, null, land.On(x, z), rng.Turn, name: "Hay");
        // Fences follow the outside of some bends
        for (float m = Route.Entry + 14; m < Route.Length - 30; m += 34) Fence(m, m + rng.Range(13f, 19f), (int)(m / 34) % 2 == 0 ? 3.5f : -3.5f);
        // The attackers' camp in the west, and what they left along the road
        foreach (var (x, z) in Camp) { land.Flatten(land.On(x, z), 4.5f); World.Show(Tent, null, land.On(x, z), rng.Turn, name: "Tent"); }
        foreach (var (x, z) in new[] { (-64f, -1f), (-64f, -23f) }) Fx.Fire(land.On(x, z), 1.3f);
        foreach (var (x, z) in new[] { (-55.5f, -1.4f), (-55.5f, -11f) }) World.Show(Totem, null, land.On(x, z), Maths.Yaw(90), name: "Totem");
        // Birds, and a flag of ours along the last stretch
        foreach (float back in (float[])[9, 16]) foreach (int s in (int[])[-1, 1])
        {
            var (at, way) = Route.Pose(Route.Length - back); var side = new Vector3(way.Z, 0, -way.X) * s * 3.6f;
            World.Show(Standard, null, land.On(at.X + side.X, at.Z + side.Z), Maths.Look(-way), name: "Standard");
        }
    }

    /// <summary>One fence as a single mesh, post by post over the land.</summary>
    static void Fence(float from, float to, float right)
    {
        var posts = new List<Vector3>();
        for (float m = from; m < to; m += 2.1f) { var (at, way) = Route.Pose(m); var p = at + new Vector3(way.Z, 0, -way.X) * right; if (Route.Distance(p.X, p.Z) > MathF.Abs(right) - .3f) posts.Add(Level.Land.On(p.X, p.Z)); }
        if (posts.Count < 3) return;
        var o = posts[0]; var rng = new Rng((ulong)(from * 10));
        World.Show(Mesh.Build(b =>
        {
            b.Part(timber); foreach (var p in posts) { b.Place = Matrix4x4.CreateFromQuaternion(Maths.Angles(rng.Range(-4f, 4), rng.Range(0, 90f), rng.Range(-4f, 4))) * Matrix4x4.CreateTranslation(p - o); b.Cylinder(new(0, .35f, 0), .085f, .07f, 1.6f, 8); }
            b.Place = Matrix4x4.Identity; foreach (float h in (float[])[.45f, .85f]) for (int i = 0; i + 1 < posts.Count; ++i) { Vector3 up = new(0, h, 0), l = posts[i] - o + up, r = posts[i + 1] - o + up, d = (r - l).Unit() * .15f; b.Tube([l - d, (l + r) / 2 + new Vector3(0, rng.Range(-.05f, .02f), 0), r + d], _ => .042f, 6); }
        }), null, o, name: "Fence");
    }

    static Mesh Cottage => field ??= Mesh.Build(b =>
    {
        const float w = 2.6f, l = 3.6f, eaves = 2.6f, rise = 2.7f;
        b.Part(stone).Box(new(0, -.2f, 0), new(l * 2 + .2f, 1.4f, w * 2 + .2f)); b.Part(plaster).Box(new(0, 1.6f, 0), new(l * 2, 2.1f, w * 2)); b.Loft([new(-l, eaves, -w), new(-l, eaves, w), new(-l, eaves + rise, 0)], [new(l, eaves, -w), new(l, eaves, w), new(l, eaves + rise, 0)]);
        b.Part(beam); foreach (int s in (int[])[-1, 1]) { for (int i = 0; i <= 4; ++i) b.Box(new(-l + i * l / 2, 1.6f, s * w), new(.18f, 2.1f, .12f)); b.Box(new(0, 2.6f, s * w), new(l * 2 + .1f, .18f, .14f)).Box(new(0, .58f, s * w), new(l * 2 + .1f, .16f, .14f)); foreach (float z in (float[])[-w, 0, w]) b.Box(new(s * l, 1.6f, z), new(.12f, 2.1f, .18f)); b.Box(new(s * l, 2.6f, 0), new(.14f, .18f, w * 2)).Box(new(s * l, 3.9f, 0), new(.1f, 2.4f, .16f)); }
        b.Part(dark).Box(new(-.9f, 1.2f, w + .02f), new(1, 1.9f, .12f)); b.Part(pane); foreach (float x in (float[])[.9f, 2.7f]) b.Box(new(x, 1.8f, w + .01f), new(.8f, .75f, .12f)); b.Box(new(l + .01f, 1.8f, 1.2f), new(.12f, .75f, .8f));
        Roof(b, thatch, l + .55f, w + .5f, eaves - .42f, eaves + rise + .22f, .34f); b.Part(stone).Box(new(1.5f, 4.4f, 0), new(.9f, 3.2f, .9f));
    });
    static Mesh Barn => field ??= Mesh.Build(b =>
    {
        const float w = 3.1f, l = 4.6f, eaves = 3, rise = 3;
        b.Part(stone).Box(new(0, -.3f, 0), new(l * 2 + .2f, 1.4f, w * 2 + .2f)); b.Part(boards).Box(new(0, 1.7f, 0), new(l * 2, 2.6f, w * 2)); b.Loft([new(-l, eaves, -w), new(-l, eaves, w), new(-l, eaves + rise, 0)], [new(l, eaves, -w), new(l, eaves, w), new(l, eaves + rise, 0)]);
        b.Part(beam); foreach (int s in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(s * l, 1.7f, z * w), new(.24f, 2.7f, .24f)); b.Part(dark).Box(new(0, 1.55f, w + .01f), new(2.6f, 2.5f, .1f)); b.Part(beam); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 2, 1.55f, w + .12f), new(1.4f, 2.5f, .1f)); b.Box(new(0, 2.95f, w + .08f), new(5.4f, .2f, .2f));
        Roof(b, thatch, l + .5f, w + .5f, eaves - .42f, eaves + rise + .2f, .34f);
    });
    /// <summary>Two thick slopes that meet over the middle, along X.</summary>
    static void Roof(MeshBuilder b, Material m, float l, float w, float low, float high, float thick)
    {
        b.Part(m); foreach (int s in (int[])[-1, 1]) { Vector3[] Cut(float x) => [new(x, low, s * w), new(x, high, 0), new(x, high + thick, 0), new(x, low + thick * .8f, s * (w + .06f))]; b.Loft(Cut(-l), Cut(l)); }
        b.Tube([new(-l - .03f, high + thick * .8f, 0), new(l + .03f, high + thick * .8f, 0)], _ => thick * .62f, 10);
    }
    static Mesh Tower => field ??= Mesh.Build(b =>
    {
        b.Part(stone).Lathe(default, [new(2.35f, 2.2f), new(2.6f, 0), new(2.7f, -1.5f)], 24); b.Part(plaster).Lathe(default, [new(1.75f, 7.2f), new(2.36f, 2.2f)], 24); b.Part(beam).Lathe(default, [new(1.9f, 7.3f), new(1.95f, 7.1f), new(1.75f, 7)], 24);
        b.Part(thatch).Lathe(default, [new(.05f, 9.9f), new(.9f, 9.1f), new(1.7f, 7.9f), new(2.05f, 7.15f), new(1.7f, 7.1f)], 24); b.Part(dark).Box(new(0, 1, 2.45f), new(1.1f, 2, .3f)); b.Part(pane).Box(new(0, 4.6f, 2.06f), new(.6f, .8f, .12f)); b.Part(beam).Tube([new(0, 8.1f, 1), new(0, 8.1f, 2.85f)], _ => .16f, 10);
    });
    static Mesh Sails => field ??= Mesh.Build(b =>
    {
        b.Part(beam).Ball(default, .3f, 12); sail.TwoSided = true;
        for (int i = 0; i < 4; ++i) { b.Place = Matrix4x4.CreateRotationZ(i * MathF.PI / 2); b.Part(beam).Box(new(0, 2.6f, 0), new(.14f, 5.2f, .12f)); for (int k = 0; k < 6; ++k) b.Box(new(.5f, 1.2f + k * .75f, .02f), new(1.05f, .06f, .05f)); b.Box(new(1, 3.1f, .02f), new(.06f, 4, .05f)); b.Part(sail).Grid(4, 8, (x, y) => new(.06f + x / 4f * .92f, 1.15f + y / 8f * 3.9f, .06f + .07f * MathF.Sin(x / 4f * MathF.PI))); }
        b.Place = Matrix4x4.Identity;
    });
    static Mesh Stack => field ??= Mesh.Build(b => { b.Part(hay).Lathe(default, [.. Enumerable.Range(0, 15).Select(i => { float t = i / 14f; return new Vector2(1.32f * MathF.Pow(t, .62f) * (1 - .2f * t * t * t), 2.5f - 2.8f * t); })], 28); b.Part(timber).Cylinder(new(0, 2.5f, 0), .05f, .04f, .9f, 6); });
    static Mesh Tent => field ??= Mesh.Build(b =>
    {
        hide.TwoSided = rag.TwoSided = true; const int n = 9;
        for (int i = 0; i < n; ++i) { if (i == 0) continue; b.Part(i % 4 == 1 ? rag : hide); float a0 = i * MathF.Tau / n, a1 = (i + 1) * MathF.Tau / n; b.Grid(3, 6, (x, y) => { float t = y / 6f, a = Maths.Lerp(a1, a0, x / 3f), r = Maths.Lerp(2.2f, .16f, MathF.Pow(t, .8f)) * (1 - .07f * MathF.Sin(x / 3f * MathF.PI)); return new(MathF.Sin(a) * r, -.1f + t * 3.1f, MathF.Cos(a) * r); }); }
        b.Part(timber); for (int i = 0; i < 6; ++i) { var d = Maths.Around(i * 60 + 12); b.Tube([d * 2.1f, d * .1f + new Vector3(0, 2.95f, 0), d * -.35f + new Vector3(0, 3.65f, 0)], _ => .045f, 6); }
    });
    static Mesh Totem => field ??= Mesh.Build(b =>
    {
        b.Part(timber).Cylinder(new(0, 1.6f, 0), .13f, .09f, 4, 8); b.Box(new(0, 2.9f, 0), new(1.5f, .11f, .11f)); b.Part(rag).Grid(6, 8, (x, y) => { float u = x / 6f, v = y / 8f; return new((u - .5f) * 1.25f, 2.86f - (1 - v) * (1.5f + .35f * MathF.Sin(u * 14)), .09f + .05f * MathF.Sin(u * 9 + v * 3)); }); rag.TwoSided = true;
        b.Part(new Material("#d8cdb2", .7f)).Ball(new(0, 3.75f, 0), .26f, 14); foreach (int s in (int[])[-1, 1]) b.Tube([new(s * .2f, 3.8f, 0), new(s * .55f, 3.95f, 0), new(s * .62f, 4.35f, 0)], i => .075f - i * .03f, 8);
    });
    static Mesh Standard => field ??= Mesh.Build(b =>
    {
        var blue = Surfaces.Fabric("#2b4f94"); var gold = Surfaces.Fabric("#d9a93c"); blue.TwoSided = gold.TwoSided = true; b.Part(timber).Cylinder(new(0, 1.9f, 0), .07f, .055f, 4.4f, 8); b.Box(new(0, 3.85f, .06f), new(1.15f, .08f, .08f)); b.Part(gold).Ball(new(0, 4.15f, 0), .1f, 10);
        foreach (var (m, w, z) in new[] { (blue, 1f, .1f), (gold, .26f, .115f) }) b.Part(m).Grid(6, 8, (x, y) => { float u = x / 6f - .5f, v = y / 8f; return new(u * w, 3.82f - (1 - v) * (1.9f - MathF.Abs(u) * .7f), z + (w < 1 ? .012f : 0) + .04f * MathF.Sin(u * w * 8 + v * 4)); });
    });
}

/// <summary>The sails of the mill.</summary>
sealed class Turning : Component { public override void Tick() => Node.LocalRotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -.55f * Time.Delta); }
