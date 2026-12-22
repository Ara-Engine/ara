/// <summary>Everything built for this valley: houses, bridges, beacons, a boat, a glider. All of it is made from boxes and curves with the engine's materials.</summary>
static class Kit
{
    static Material Boards(Color c, float worn = .35f) => Surfaces.Wood(.2f, 3.4f, 0, worn, c);
    public static readonly Material Tar = Boards(new(.27f, .19f, .13f), .5f), Red = Boards(new(.60f, .19f, .13f)), Ochre = Boards(new(.66f, .46f, .18f)), White = Surfaces.Paint(new(.86f, .84f, .78f), .3f, .15f, .3f), Raw = Boards(new(.50f, .39f, .27f), .6f);
    public static readonly Material Turf = Surfaces.Ground(Scan.Grass), Stone = Surfaces.Scanned(Scan.StoneWall, 1.6f), Iron = Surfaces.Metal(rust: .5f, color: "#4a4744"), Rope = Surfaces.Fabric(new(.55f, .47f, .34f));
    /// <summary>Lit from inside once it gets dark.</summary>
    public static readonly Material Pane = new(new Color(.05f, .06f, .07f), .06f) { Glow = new(1, .62f, .28f), GlowPower = 0 };
    static Matrix4x4 At(Vector3 p, float pitch = 0, float yaw = 0, float roll = 0) => Matrix4x4.CreateFromQuaternion(Maths.Angles(pitch, yaw, roll)) * Matrix4x4.CreateTranslation(p);

    // ---- houses. The door looks along +Z.
    const float Eaves = 2.55f;
    static Mesh House(int seed, float w, float d, Material wall) => Mesh.Build(b =>
    {
        var rng = new Rng((ulong)seed); float rise = d * .36f, pitch = MathF.Atan2(rise, d / 2) / Maths.Degrees, slope = new Vector2(rise, d / 2).Length() + .55f;
        b.Part(Stone).Box(new(0, -.5f, 0), new(w + .24f, 1.5f, d + .24f));
        b.Part(wall);
        b.Box(new(0, (Eaves + .2f) / 2, d / 2 - .1f), new(w, Eaves - .2f, .2f)).Box(new(0, (Eaves + .2f) / 2, -d / 2 + .1f), new(w, Eaves - .2f, .2f));
        b.Box(new(w / 2 - .1f, (Eaves + .2f) / 2, 0), new(.2f, Eaves - .2f, d - .4f)).Box(new(-w / 2 + .1f, (Eaves + .2f) / 2, 0), new(.2f, Eaves - .2f, d - .4f));
        foreach (int s in (int[])[-1, 1]) { b.Place = At(new(s * (w / 2 - .1f) - .1f, Eaves, 0), 0, 90); b.Extrude([new(-d / 2, 0), new(d / 2, 0), new(0, rise)], .2f); }
        b.Place = Matrix4x4.Identity;
        // Corners, sills and frames in white
        b.Part(White);
        foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * w / 2, (Eaves + .2f) / 2, z * d / 2), new(.24f, Eaves - .2f, .24f));
        void Window(Vector3 at, float yaw) { b.Place = At(at, 0, yaw); b.Part(White).Box(new(0, 0, .02f), new(1, 1.1f, .08f)); b.Part(Pane).Box(new(0, 0, .035f), new(.82f, .92f, .08f)); b.Part(White).Box(new(0, 0, .06f), new(.05f, .92f, .06f)).Box(new(0, .1f, .06f), new(.82f, .05f, .06f)).Box(new(0, -.6f, .08f), new(1.14f, .07f, .2f)); b.Place = Matrix4x4.Identity; }
        float door = rng.Range(-.12f, .12f) * w; Window(new(door + w * .3f, 1.5f, d / 2), 0); Window(new(door - w * .3f, 1.5f, d / 2), 0); Window(new(-w * .22f, 1.5f, -d / 2), 180); Window(new(w * .22f, 1.5f, -d / 2), 180); Window(new(w / 2, 1.5f, 0), 90); Window(new(-w / 2, 1.5f, 0), -90);
        b.Part(White).Box(new(door, 1.27f, d / 2 + .02f), new(1.14f, 2.14f, .1f)); b.Part(Tar).Box(new(door, 1.24f, d / 2 + .05f), new(.94f, 2, .08f)); b.Part(Iron).Ball(new(door + .36f, 1.2f, d / 2 + .11f), .035f, 10);
        b.Part(Stone).Box(new(door, .06f, d / 2 + .55f), new(1.7f, .3f, .7f)).Box(new(door, -.12f, d / 2 + 1.05f), new(2.1f, .3f, .6f));
        // Boards, birch bark and living turf
        foreach (int s in (int[])[-1, 1])
        {
            b.Place = At(new(0, Eaves + rise / 2, s * d / 4), s * pitch) * Matrix4x4.CreateTranslation(0, -.12f, s * .14f);
            b.Part(Raw).Box(new(0, .02f, 0), new(w + 1, .08f, slope)); b.Part(Turf).Box(new(0, .17f, 0), new(w + .86f, .24f, slope - .1f)); b.Part(Tar).Box(new(0, .13f, s * slope / 2), new(w + 1.04f, .2f, .09f));
            foreach (int e in (int[])[-1, 1]) b.Box(new(e * (w / 2 + .5f), .1f, 0), new(.07f, .26f, slope + .06f));
        }
        b.Place = Matrix4x4.Identity;
        float cx = w * rng.Pick([-.27f, .27f]); b.Part(Stone).Box(new(cx, Eaves + rise * .75f, -d * .14f), new(.75f, rise * 1.5f + .7f, .75f)).Box(new(cx, Eaves + rise * 1.5f + .32f, -d * .14f), new(.95f, .14f, .95f));
    });
    /// <summary>A log house with a turf roof, and smoke when someone is home.</summary>
    public static Node Cabin(Vector3 at, float yaw, int seed, float w, float d, Material wall, bool smoke)
    {
        var n = World.Show(House(seed, w, d, wall), null, at, Maths.Yaw(yaw), BodyKind.Static); n.Name = "Cabin";
        float rise = d * .36f, pitch = MathF.Atan2(rise, d / 2) / Maths.Degrees; int k = 0;
        for (int s = -1; s <= 1; s += 2) for (float x = -w / 2; x <= w / 2 + .4f; x += 1.75f) for (float z = .8f; z < d / 2 + .3f; z += 1.6f)
        {
            var tuft = n.Spawn("Turf", new(x, Eaves + rise * (1 - z / (d / 2)) + .36f, s * (z + .1f)), Maths.Angles(s * pitch, 0)); tuft.Add<MeshView>(v => { v.Mesh = Flora.Grass(1 + k++ % 3, .26f, 90); v.DrawDistance = 60; v.Shadows = false; });
        }
        if (smoke) { float cx = w * new Rng((ulong)seed).Pick([-.27f, .27f]); Fx.SmokeColumn(default, .34f, new(.62f, .62f, .64f, .35f), n).LocalPosition = new(w * .27f, Eaves + rise * 1.5f + .5f, -d * .14f); }
        return n;
    }

    /// <summary>A bridge from bank to bank, in planks on two bent beams.</summary>
    public static void Bridge(Vector3 a, Vector3 b2)
    {
        var mid = (a + b2) / 2; var way = (b2 - a).Flat().Unit(); float length = Vector3.Distance(a.Flat(), b2.Flat()), yaw = MathF.Atan2(way.X, way.Z) / Maths.Degrees, tilt = b2.Y - a.Y; const float wide = 2.7f;
        Vector3 Deck(float u) => new(0, (u - .5f) * tilt + MathF.Sin(u * MathF.PI) * length * .06f + .1f, (u - .5f) * length);
        var mesh = Mesh.Build(b =>
        {
            int n = (int)(length / .3f); b.Part(Raw);
            for (int i = 0; i < n; ++i) { var p = Deck((i + .5f) / n); var q = Deck((i + 1) / (float)n); var r = Deck(i / (float)n); b.Place = At(p, -MathF.Atan2(q.Y - r.Y, q.Z - r.Z) / Maths.Degrees, 0, Noise.At(i * .7f, 3) * .8f); b.Box(default, new(wide + Noise.At(i * 1.3f, 9) * .12f, .09f, .275f)); }
            b.Place = Matrix4x4.Identity; b.Part(Tar);
            foreach (int s in (int[])[-1, 1])
            {
                var beam = Enumerable.Range(0, 17).Select(i => Deck(i / 16f) + new Vector3(s * (wide / 2 - .2f), -.2f, 0)).ToList(); b.Tube(beam, _ => .15f, 8);
                b.Tube([.. beam.Select(p => p + new Vector3(s * .22f, 1.15f, 0))], _ => .055f, 8); b.Tube([.. beam.Select(p => p + new Vector3(s * .22f, .72f, 0))], _ => .04f, 6);
                for (int i = 0; i <= 8; ++i) { var p = Deck(i / 8f) + new Vector3(s * (wide / 2 + .02f), .35f, 0); b.Box(p, new(.12f, 1.35f, .12f)); }
            }
            b.Part(Stone).Box(Deck(0) + new Vector3(0, -.75f, -.1f), new(wide + .5f, 1.4f, 1.2f)).Box(Deck(1) + new Vector3(0, -.75f, .1f), new(wide + .5f, 1.4f, 1.2f));
        });
        World.Show(mesh, null, mid, Maths.Yaw(yaw), BodyKind.Static).Name = "Bridge";
    }

    /// <summary>A landing stage from the shore out over the water, along -Z.</summary>
    public static Node Stage(Vector3 at, float length) => World.Show(Mesh.Build(b =>
    {
        b.Part(Raw); int n = (int)(length / .26f); for (int i = 0; i < n; ++i) { b.Place = At(new(0, 0, -i * .26f + 3), 0, Noise.At(i * .9f, 1) * 1.5f); b.Box(default, new(2.3f + Noise.At(i * 1.7f, 5) * .15f, .08f, .24f)); }
        b.Place = Matrix4x4.Identity; b.Part(Tar); foreach (int s in (int[])[-1, 1]) { b.Box(new(s * .85f, -.13f, 3 - length / 2), new(.16f, .18f, length)); for (float z = 1; z > 3 - length; z -= 2.8f) b.Cylinder(new(s * 1.12f, -1.1f, z), .13f, .11f, 4.2f, 10); }
        b.Part(Rope); foreach (int s in (int[])[-1, 1]) for (float z = 1; z - 2.8f > 3 - length; z -= 2.8f) b.Tube([.. Enumerable.Range(0, 7).Select(i => new Vector3(s * 1.12f, .85f - MathF.Sin(i / 6f * MathF.PI) * .3f, z - i / 6f * 2.8f))], _ => .022f, 6);
    }), null, at, null, BodyKind.Static);

    // ---- beacons
    /// <summary>A cairn with an iron basket. The logs in it wait for a flame.</summary>
    static Mesh Cairn => field ??= Mesh.Build(b =>
    {
        b.Part(Stone); b.Lathe(default, [new(.62f, 2.3f), new(.95f, 2.25f), new(1.05f, 1.6f), new(1.25f, .9f), new(1.55f, .3f), new(2.3f, .22f), new(2.5f, -.8f)], 26, false);
        for (int i = 0; i < 16; ++i) { var r = new Rng((ulong)i + 9); float a = i / 16f * MathF.Tau; b.Rock(new(MathF.Cos(a) * r.Range(1.5f, 2.3f), .2f, MathF.Sin(a) * r.Range(1.5f, 2.3f)), r.Range(.3f, .75f), i, .6f, 8); }
        b.Part(Iron); b.Torus(new(0, 2.5f, 0), .62f, .05f, 28); b.Torus(new(0, 3.05f, 0), .86f, .055f, 32);
        for (int i = 0; i < 10; ++i) { var d = Maths.Around(i * 36); b.Tube([d * .5f + new Vector3(0, 2.25f, 0), d * .64f + new Vector3(0, 2.6f, 0), d * .86f + new Vector3(0, 3.05f, 0), d * .92f + new Vector3(0, 3.2f, 0)], _ => .03f, 6); }
        b.Part(Raw); for (int i = 0; i < 9; ++i) { b.Place = At(new(0, 2.75f, 0), 58, i * 40) * Matrix4x4.CreateTranslation(Maths.Around(i * 40) * .16f); b.Cylinder(default, .085f, .075f, 1.35f, 8); }
        b.Place = Matrix4x4.Identity;
    });
    public static Node Beacon(Vector3 at) { var n = World.Show(Cairn, null, at, null, BodyKind.Static); n.Name = "Beacon"; return n; }

    // ---- things to travel with
    /// <summary>A small sailing boat, bow along +Z.</summary>
    public static readonly Lazy<Mesh> Hull = new(() => Mesh.Build(b =>
    {
        const float L = 5.2f, W = .95f; var skin = Boards(new(.62f, .60f, .55f), .3f); skin.TwoSided = true;
        Vector3 Side(float u, float v, float inner)
        {
            float beam = MathF.Pow(MathF.Sin(MathF.Min(1, u * .82f + .18f) * MathF.PI), .62f) * (W - inner), a = v * MathF.PI; float keel = -.42f + .5f * MathF.Pow(MathF.Max(0, u - .55f) / .45f, 2.2f), top = .36f + .34f * MathF.Pow(MathF.Abs(u - .4f) / .6f, 2);
            return new(-MathF.Cos(a) * beam, Maths.Lerp(top, keel + inner, MathF.Pow(MathF.Sin(a), .75f)), (u - .5f) * L);
        }
        b.Part(skin); b.Grid(14, 28, (i, j) => Side(j / 28f, i / 14f, 0), (i, j) => new(i / 14f * 2.4f, j / 28f * L)); b.Part(Raw); b.Grid(14, 28, (i, j) => Side(j / 28f, i / 14f, .05f) + new Vector3(0, .015f, 0), (i, j) => new(i / 14f * 2.4f, j / 28f * L));
        b.Part(Red); for (int s = 0; s <= 1; ++s) b.Tube([.. Enumerable.Range(0, 29).Select(j => Side(j / 28f, s, .02f))], _ => .045f, 6);
        b.Part(Raw).Box(new(0, .12f, -.9f), new(1.62f, .05f, .34f)).Box(new(0, .12f, .5f), new(1.66f, .05f, .3f)).Box(new(0, -.22f, -.2f), new(.9f, .05f, 3));
        b.Part(Tar); b.Tube([new(0, -.2f, .75f), new(0, 4.3f, .7f)], i => .06f - i * .02f, 8); b.Tube([new(0, .95f, .75f), new(0, .85f, -1.9f)], _ => .035f, 6); b.Box(new(0, .1f, -2.62f), new(.05f, 1, .3f));
        var cloth = Surfaces.Fabric(new(.72f, .30f, .20f), second: new(.80f, .74f, .62f)); cloth.TwoSided = true; cloth.Scatter = new(.8f, .5f, .3f); cloth.ScatterAmount = .5f;
        b.Part(cloth); b.Grid(10, 12, (i, j) => { float u = i / 10f, v = j / 12f, w = (1 - v) * 2.5f; return new(MathF.Sin(u * MathF.PI) * MathF.Sin(MathF.Min(1, v * 1.2f + .12f) * MathF.PI) * .34f, .98f + v * 3.2f, .68f - u * w); }, (i, j) => new(i * .25f, j * .3f));
        b.Grid(8, 10, (i, j) => { float u = i / 8f, v = j / 10f, w = (1 - v) * 1.55f; return new(MathF.Sin(u * MathF.PI) * (1 - v) * .2f, .72f + v * 2.9f, Maths.Lerp(2.35f, .82f, v) - u * w); }, (i, j) => new(i * .2f, j * .3f));
    }));
    /// <summary>A canvas wing with its grip at the origin.</summary>
    public static readonly Lazy<Mesh> Wing = new(() => Mesh.Build(b =>
    {
        var cream = Surfaces.Fabric(new(.86f, .80f, .66f)); var red = Surfaces.Fabric(new(.74f, .22f, .13f)); foreach (var m in new[] { cream, red }) { m.TwoSided = true; m.Scatter = new(.9f, .6f, .35f); m.ScatterAmount = .7f; }
        Vector3 Skin(float u, float v) { float s = u * 2 - 1, tip = 1 - .32f * s * s, sag = MathF.Sin(v * MathF.PI) * .11f + MathF.Abs(MathF.Sin(u * MathF.PI * 6)) * .035f; return new(s * 2.35f, .92f - s * s * .42f + sag - v * .16f, (.62f - MathF.Abs(s) * .42f) - v * 1.45f * tip); }
        for (int k = 0; k < 6; ++k) { b.Part(k % 2 == 0 ? red : cream); int part = k; b.Grid(4, 10, (i, j) => Skin((part + i / 4f) / 6, 1 - j / 10f), (i, j) => new(i * .2f, j * .15f)); }
        b.Part(Tar); b.Tube([.. Enumerable.Range(0, 13).Select(i => Skin(i / 12f, 0))], _ => .022f, 6); b.Tube([Skin(.5f, 0), Skin(.5f, 1)], _ => .02f, 6); b.Tube([new(-.42f, 0, 0), new(.42f, 0, 0)], _ => .018f, 8);
        foreach (int s in (int[])[-1, 1]) { b.Tube([new(s * .36f, 0, 0), Skin(.5f + s * .2f, .1f)], _ => .013f, 6); b.Tube([new(s * .36f, 0, 0), Skin(.5f + s * .2f, .75f)], _ => .013f, 6); }
    }));
    /// <summary>A paper lantern that a candle carries up.</summary>
    public static readonly Lazy<Mesh> Lantern = new(() => Mesh.Build(b =>
    {
        // Paper, brightest just above the flame
        Material Paper(float power) => new(new Color(1, .72f, .42f), .9f) { Glow = new(1, .40f, .10f), GlowPower = power, TwoSided = true };
        b.Part(Paper(1)).Lathe(default, [new(.02f, .62f), new(.22f, .6f), new(.26f, .46f)], 12); b.Part(Paper(1.9f)).Lathe(default, [new(.26f, .46f), new(.27f, .38f), new(.24f, .2f)], 12); b.Part(Paper(3.4f)).Lathe(default, [new(.24f, .2f), new(.2f, 0)], 12);
    }));
    /// <summary>The little lamp on the explorer's belt. It hangs from its ring.</summary>
    public static readonly Material Wick = new(new Color(1, .8f, .55f), .3f) { Glow = new(1, .5f, .16f), GlowPower = 0 };
    public static readonly Lazy<Mesh> BeltLamp = new(() => Mesh.Build(b =>
    {
        b.Part(Iron).Torus(new(0, -.012f, 0), .013f, .0025f, 14).Lathe(default, [new(0, -.024f), new(.012f, -.026f), new(.034f, -.042f), new(.036f, -.048f), new(0, -.048f)], 14).Lathe(default, [new(0, -.128f), new(.034f, -.128f), new(.038f, -.134f), new(.036f, -.152f), new(0, -.152f)], 14);
        for (int i = 0; i < 4; ++i) { var side = Maths.Around(45 + i * 90) * .033f; b.Tube([side with { Y = -.046f }, side with { Y = -.13f }], _ => .0022f, 5); }
        b.Part(Wick).Lathe(default, [new(.024f, -.048f), new(.027f, -.07f), new(.027f, -.108f), new(.022f, -.128f)], 14);
    }));
    public static Mesh Gull(int i) { var m = new Material(Color.White, .8f) { Surface = "Bird", TwoSided = true }; return Mesh.Build(b => { b.Detail = false; b.Part(m); foreach (int s in (int[])[-1, 1]) b.Grid(6, 1, (x, z) => new(s * x / 6f * .72f, 0, (z - .5f) * (s) * Maths.Lerp(.2f, .06f, x / 6f) - x / 6f * .1f), (x, z) => new(x / 6f * .72f, i * .137f)); b.Tube([new(0, -.02f, .24f), new(0, 0, .1f), new(0, 0, -.1f), new(0, .01f, -.3f)], k => k is 0 ? .02f : k is 3 ? .03f : .055f, 6); }); }

    // ---- small things
    public static readonly Lazy<Mesh> Barrel = new(() => Mesh.Build(b => { b.Part(Raw).Lathe(default, [new(0, .84f), new(.27f, .84f), new(.29f, .86f), new(.36f, .45f), new(.29f, 0), new(0, 0)], 18); b.Part(Iron); foreach (float y in (float[])[.16f, .7f]) b.Torus(new(0, y, 0), .325f, .018f, 24); }));
    public static readonly Lazy<Mesh> Logs = new(() => Mesh.Build(b => { b.Part(Flora.OakBark); for (int r = 0; r < 4; ++r) for (int i = 0; i < 6 - r; ++i) { b.Place = At(new(0, .13f + r * .2f, (i - (5 - r) / 2f) * .24f), 0, 90) * Matrix4x4.CreateTranslation(Noise.At(i * 3.1f, r) * .12f, 0, 0); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2) * b.Place; b.Cylinder(default, .118f, .118f, 1.6f, 9); } b.Place = Matrix4x4.Identity; }));
    public static readonly Lazy<Mesh> Bench = new(() => Mesh.Build(b => b.Part(Raw).Box(new(0, .42f, 0), new(1.7f, .07f, .36f)).Part(Tar).Box(new(-.65f, .2f, 0), new(.1f, .4f, .3f)).Box(new(.65f, .2f, 0), new(.1f, .4f, .3f))));
    public static Mesh Fence(IReadOnlyList<Vector3> p) => Mesh.Build(b => { b.Part(Raw); for (int i = 0; i < p.Count; ++i) { b.Box(p[i] + new Vector3(0, .45f, 0), new(.11f, 1.3f, .11f)); if (i + 1 < p.Count) foreach (float y in (float[])[.4f, .75f, 1]) b.Tube([p[i] + Vector3.UnitY * y, p[i + 1] + Vector3.UnitY * (y + .03f)], _ => .042f, 6); } });
}
