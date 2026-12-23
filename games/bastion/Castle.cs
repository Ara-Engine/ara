/// <summary>The castle at the end of the road, built from stone, slate, plaster and timber. The gate looks south, down the road.</summary>
static class Castle
{
    const float Wall = 5.4f, Half = 8.6f;
    static readonly Material stone = Surfaces.Scanned(Scan.StoneWall, size: 2.6f, tint: "#9b9285"), ashlar = Surfaces.Scanned(Scan.StoneWall, size: 1.7f, tint: "#b3a998"), slate = Surfaces.Scanned(Scan.Slates, size: 1.8f, tint: "#8796ad"),
        timber = Surfaces.Wood(-1, -1, weather: .5f, color: "#6d5846"), plaster = Surfaces.Scanned(Scan.Plaster, tint: "#bfb298"), dark = new("#15110d", .9f), iron = Surfaces.Metal(rust: .3f, color: "#3d3e41"), gilt = Surfaces.Metal(polish: .7f, color: "#e0b04a"),
        lit = new("#30200f", .3f) { Glow = "#ff9c3a", GlowPower = 1.1f }, blue = Cloth("#2b4f94"), gold = Cloth("#d9a93c");
    static Material Cloth(Color c) { var m = Surfaces.Fabric(c); m.TwoSided = true; return m; }
    static readonly List<Animator> guards = [];

    public static void Make(Vector3 at)
    {
        var keep = World.Show(mesh ??= Mesh.Build(Build), null, at, body: BodyKind.Static, name: "Castle");
        foreach (var (x, y, z) in new[] { (-Half, 14.4f, -Half), (Half, 14.4f, -Half), (0f, 22.8f, 2.5f) })
        {
            World.Show(Mesh.Cylinder(.06f, 3, 8), timber, at + new Vector3(x, y, z)).SetParent(keep);
            World.Spawn("Flag", at + new Vector3(x + 1.05f, y + .85f, z)).Add<Cloth>(c => { c.Size = new(2, 1.2f); c.Pinned = Pin.Left; c.Material = blue; c.Detail = .3f; });
        }
        foreach (float x in (float[])[-1.95f, 1.95f]) Fx.Fire(at + new Vector3(x, 2.75f, -11.35f), .7f, smoke: false);
        Fx.SmokeColumn(at + new Vector3(-6.2f, 9.2f, 3.4f), .4f, new(.65f, .65f, .67f, .3f));
        // The garrison on the wall. They cheer when the day is won.
        guards.Clear();
        foreach (var (x, z, yaw) in new[] { (-5.6f, -Half - .1f, 180f), (5.6f, -Half - .1f, 180f), (0f, -Half - .4f, 180f), (-Half - .1f, -2.5f, 270f), (-Half - .1f, 3.5f, 270f) })
        {
            var man = World.Model("engine/models/knight.glb", at + new Vector3(x, x == 0 ? 7.05f : Wall, z), 1.5f, Maths.Yaw(yaw)); Liveries.Defender(man);
            man.Hold(Arms.Spear()).Get<Held>()!.Tilt = 62; man.Strap(Arms.Shield("#2b4f94", cross: "#d9a93c"));
            guards.Add(man.Node.Add<Animator>(a => { a.Clip = "idle"; a.Speed = Rng.Game.Range(.85f, 1.1f); })); man.Node.Add<Springs>();
        }
    }
    public static void Cheer(bool on) { foreach (var g in guards) if (g.Alive) g.Play(on ? "cheer" : "idle", .4f); }

    static Mesh? mesh;
    static Matrix4x4 At(float x, float y, float z, float yaw = 0) => Matrix4x4.CreateFromQuaternion(Maths.Yaw(yaw)) * Matrix4x4.CreateTranslation(x, y, z);

    static void Build(MeshBuilder b)
    {
        // Curtain walls between the corners, thicker at the foot, with a walk behind the battlements
        Curtain(b, new(-Half, 0, -Half), new(-3.4f, 0, -Half), 180); Curtain(b, new(3.4f, 0, -Half), new(Half, 0, -Half), 180);
        Curtain(b, new(-Half, 0, Half), new(Half, 0, Half), 0); Curtain(b, new(-Half, 0, -Half), new(-Half, 0, Half), 270); Curtain(b, new(Half, 0, -Half), new(Half, 0, Half), 90);
        foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) Tower(b, x * Half, z * Half, 2.15f, 8.6f, 4.4f);
        Gate(b); Keep(b); Hall(b);
    }

    /// <summary>A stretch of wall. Yaw is where its outside looks.</summary>
    static void Curtain(MeshBuilder b, Vector3 from, Vector3 to, float yaw)
    {
        var mid = (from + to) / 2; float length = Vector3.Distance(from, to);
        b.Place = At(mid.X, 0, mid.Z, yaw); b.Part(stone);
        b.Loft(Ring(length, -2, .95f), Ring(length, .3f, .95f), Ring(length, 1.5f, .68f), Ring(length, Wall, .62f));
        b.Part(ashlar).Box(new(0, Wall - .1f, .06f), new(length, .24f, 1.5f)); b.Part(stone).Box(new(0, Wall + .3f, .62f), new(length, .65f, .34f));
        int n = Math.Max(2, (int)(length / 1.55f)); float step = length / n;
        for (int i = 0; i < n; ++i) { float x = -length / 2 + (i + .5f) * step; b.Part(stone).Box(new(x, Wall + .95f, .62f), new(step * .56f, .75f, .34f)); b.Part(ashlar).Box(new(x, Wall + 1.36f, .62f), new(step * .56f + .1f, .1f, .44f)); }
        for (int i = 0; i + 1 < n; i += 2) b.Part(dark).Box(new(-length / 2 + (i + 1) * step, 3, .655f), new(.13f, .95f, .06f));
        b.Place = Matrix4x4.Identity;
        static Vector3[] Ring(float l, float y, float t) => [new(-l / 2, y, -.6f), new(l / 2, y, -.6f), new(l / 2, y, t), new(-l / 2, y, t)];
    }

    /// <summary>A round tower with a battered foot, corbels under its parapet and a steep slate roof.</summary>
    static void Tower(MeshBuilder b, float x, float z, float r, float h, float roof)
    {
        var o = new Vector3(x, 0, z);
        b.Part(stone).Lathe(o, [new(r + .12f, h - .75f), new(r, h - .95f), new(r, 1.7f), new(r + .42f, 0), new(r + .5f, -2)], 28);
        b.Part(ashlar).Lathe(o, [new(0, h + .02f), new(r + .3f, h), new(r + .34f, h - .22f), new(r + .1f, h - .32f)], 28).Lathe(o, [new(r + .06f, 3.62f), new(r + .1f, 3.55f), new(r + .1f, 3.4f), new(r, 3.33f)], 28);
        int n = (int)(r * 6);
        for (int i = 0; i < n; ++i)
        {
            float yaw = i * 360f / n; b.Place = At(x, 0, z, yaw);
            b.Part(ashlar).Box(new(0, h - .48f, r + .12f), new(.2f, .42f, .36f));
            if (i % 2 == 0) { b.Part(stone).Box(new(0, h + .5f, r + .14f), new(MathF.Tau * r / n * 1.25f, .98f, .3f)); b.Part(ashlar).Box(new(0, h + 1.03f, r + .14f), new(MathF.Tau * r / n * 1.25f + .08f, .1f, .4f)); }
            else b.Part(stone).Box(new(0, h + .16f, r + .14f), new(MathF.Tau * r / n * 1.02f, .32f, .3f));
        }
        for (int i = 0; i < 4; ++i) { b.Place = At(x, 0, z, i * 90 + 45); b.Part(dark).Box(new(0, 5.6f, r - .01f), new(.15f, 1.1f, .1f)); }
        b.Place = Matrix4x4.Identity;
        if (roof <= 0) return;
        float e = r * .98f; b.Part(stone).Lathe(o, [new(r * .78f, h + 1.9f), new(r * .78f, h)], 24);
        for (int i = 0; i < 6; ++i) { b.Place = At(x, 0, z, i * 60 + 30); b.Part(dark).Box(new(0, h + 1.35f, r * .78f), new(.34f, .5f, .06f)); }
        b.Place = Matrix4x4.Identity;
        b.Part(slate).Lathe(o + new Vector3(0, h + 1.75f, 0), [new(.03f, roof), new(e * .3f, roof * .6f), new(e * .66f, roof * .23f), new(e, 0), new(e * .97f, -.1f), new(r * .7f, -.02f)], 28);
        b.Part(gilt).Lathe(o + new Vector3(0, h + 1.75f + roof, 0), [new(0, .62f), new(.03f, .4f), new(.13f, .24f), new(.13f, .16f), new(.04f, .02f), new(.09f, -.1f)], 12);
    }

    static void Gate(MeshBuilder b)
    {
        const float z = -9.4f, wide = 1.6f; foreach (int s in (int[])[-1, 1]) Tower(b, s * 3.35f, z, 1.55f, 7.4f, 0);
        // An arch between them, a grate drawn up in it, and leaves standing open
        var arch = new List<Vector2> { new(-2.3f, -1), new(-wide, -1), new(-wide, 2.5f) }; for (int i = 1; i < 14; ++i) { float a = MathF.PI * (1 - i / 14f); arch.Add(new(MathF.Cos(a) * wide, 2.5f + MathF.Sin(a) * wide * 1.12f)); }
        arch.AddRange([new(wide, 2.5f), new(wide, -1), new(2.3f, -1), new(2.3f, 7), new(-2.3f, 7)]);
        b.Part(stone); b.Place = At(0, 0, z - .8f); b.Extrude(arch, 2.6f);
        var trim = new List<Vector3>(); for (int i = 0; i <= 14; ++i) { float a = MathF.PI * (1 - i / 14f); trim.Add(new(MathF.Cos(a) * (wide + .1f), 2.5f + MathF.Sin(a) * (wide * 1.12f + .1f), -.02f)); } b.Part(ashlar).Tube([new(-wide - .1f, -.5f, -.02f), .. trim, new(wide + .1f, -.5f, -.02f)], _ => .15f, 8);
        b.Part(ashlar).Box(new(0, 7, .5f), new(4.4f, .22f, 2.2f)); for (int i = 0; i < 4; ++i) { float x = (i - 1.5f) * 1.12f; b.Part(stone).Box(new(x, 7.6f, -.62f), new(.66f, 1, .32f)); b.Part(ashlar).Box(new(x, 8.14f, -.62f), new(.76f, .1f, .42f)); b.Box(new(x, 6.62f, -.7f), new(.22f, .5f, .4f)); } b.Part(stone).Box(new(0, 7.25f, -.62f), new(4.4f, .3f, .32f));
        b.Part(iron); for (int i = -3; i <= 3; ++i) { b.Box(new(i * .45f, 3.65f, .5f), new(.08f, 1.9f, .08f)); b.Lathe(new(i * .45f, 2.66f, .5f), [new(.055f, .08f), new(0, -.22f)], 6); } for (int i = 0; i < 3; ++i) b.Box(new(0, 2.95f + i * .5f, .5f), new(3.1f, .07f, .07f));
        foreach (int s in (int[])[-1, 1])
        {
            b.Place = At(s * 1.55f, 0, z + 1.85f, s * 8) * Matrix4x4.Identity; b.Part(timber); for (int i = 0; i < 5; ++i) b.Box(new(s * .02f, 1.6f, .17f + i * .32f), new(.12f, 3.2f, .3f)); b.Part(iron); foreach (float y in (float[])[.6f, 1.6f, 2.6f]) b.Box(new(0, y, .8f), new(.17f, .13f, 1.64f));
            // Torches, and banners on the gate towers
            b.Place = At(s * 1.95f, 0, z - 1.95f); b.Part(iron).Tube([new(0, 2.1f, .9f), new(0, 2.25f, .3f), new(0, 2.7f, 0)], _ => .035f, 6).Lathe(new(0, 2.72f, 0), [new(.17f, .1f), new(.2f, .08f), new(.07f, -.12f)], 10);
            b.Place = At(s * 3.35f, 0, z, 180); b.Part(blue); Banner(b, 1.63f, 1.05f, 6.2f, 3.1f, 1); b.Part(gold); Banner(b, 1.655f, .3f, 6.15f, 3.3f, .3f); b.Part(timber).Tube([new(-.65f, 6.2f, 1.55f), new(0, 6.24f, 1.68f), new(.65f, 6.2f, 1.55f)], _ => .045f, 8);
        }
        b.Place = Matrix4x4.Identity;
    }
    /// <summary>Cloth that hangs on a round wall, with a swallowtail.</summary>
    static void Banner(MeshBuilder b, float r, float wide, float top, float low, float tail) => b.Grid(8, 10, (i, j) => { float u = i / 8f - .5f, a = u * wide / r, t = j / 10f; float end = low - tail * .55f * MathF.Abs(u) * 2, y = Maths.Lerp(end, top, t); return new(-MathF.Sin(a) * r, y, MathF.Cos(a) * r + .03f + MathF.Sin(u * wide * 10 + t * 2) * .03f * (1 - t)); });

    static void Keep(MeshBuilder b)
    {
        const float h = 14.5f, w = 3.5f, z = 2.5f; var o = At(0, 0, z); b.Place = o;
        Vector3[] Ring(float y, float r) => [new(-r, y, -r), new(r, y, -r), new(r, y, r), new(-r, y, r)];
        b.Part(stone).Loft(Ring(-1, w + .7f), Ring(.4f, w + .7f), Ring(2.2f, w), Ring(h, w));
        b.Part(ashlar).Box(new(0, 5.2f, 0), new(w * 2 + .24f, .22f, w * 2 + .24f)).Box(new(0, 10, 0), new(w * 2 + .24f, .22f, w * 2 + .24f)).Box(new(0, h + .1f, 0), new(w * 2 + .9f, .3f, w * 2 + .9f));
        for (int side = 0; side < 4; ++side)
        {
            b.Place = Matrix4x4.CreateFromQuaternion(Maths.Yaw(side * 90)) * o;
            for (int i = 0; i < 5; ++i) { float x = (i - 2) * 1.42f; b.Part(ashlar).Box(new(x, h - .3f, w + .2f), new(.24f, .6f, .44f)); b.Part(stone).Box(new(x, h + .85f, w + .28f), new(.8f, 1.2f, .32f)); b.Part(ashlar).Box(new(x, h + 1.5f, w + .28f), new(.9f, .1f, .42f)); }
            b.Part(stone).Box(new(0, h + .5f, w + .28f), new(w * 2 + .6f, .55f, .32f));
            // Tall windows in pairs, some with light behind them
            foreach (float y in (float[])[6.4f, 11]) foreach (float x in (float[])[-1.5f, 1.5f])
            {
                List<Vector2> hole = [new(-.36f, 0), new(.36f, 0), new(.36f, 1.35f)]; for (int i = 1; i < 8; ++i) { float a = MathF.PI * i / 8; hole.Add(new(MathF.Cos(a) * .36f, 1.35f + MathF.Sin(a) * .5f)); } hole.Add(new(-.36f, 1.35f));
                var here = b.Place; b.Place = Matrix4x4.CreateTranslation(x, y, w - .1f) * here; b.Part((side + (int)y + (x > 0 ? 1 : 0)) % 3 == 0 ? dark : lit).Extrude(hole, .115f);
                b.Part(ashlar).Box(new(0, -.08f, .16f), new(1.05f, .16f, .34f)).Box(new(0, .85f, .125f), new(.09f, 1.8f, .07f)); b.Tube([.. hole.Skip(1).Select(p => new Vector3(p * 1.14f, .13f))], _ => .075f, 6); b.Place = here;
            }
        }
        b.Place = o; float e = w + .02f; b.Part(slate).Loft(Ring(h + 1.1f, e), Ring(h + 3.1f, e * .62f), Ring(h + 6.6f, .05f)); b.Part(gilt).Ball(new(0, h + 6.7f, 0), .17f, 12);
        b.Place = Matrix4x4.Identity; foreach (int x in (int[])[-1, 1]) foreach (int s in (int[])[-1, 1]) Turret(b, x * w, z + s * w, .85f, 9.4f, h + 2.4f);
    }
    /// <summary>A little round tower that hangs on a corner.</summary>
    static void Turret(MeshBuilder b, float x, float z, float r, float low, float top)
    {
        var o = new Vector3(x, 0, z); b.Part(stone).Lathe(o, [new(r, top), new(r, low), new(r * .55f, low - .9f), new(.05f, low - 1.5f)], 18); b.Part(ashlar).Lathe(o, [new(r + .1f, top + .1f), new(r + .14f, top - .1f), new(r, top - .2f)], 18).Lathe(o, [new(r + .02f, low + .1f), new(r + .09f, low), new(r, low - .12f)], 18);
        for (int i = 0; i < 4; ++i) { b.Place = At(x, 0, z, i * 90 + 45); b.Part(dark).Box(new(0, top - 1.3f, r - .01f), new(.14f, .7f, .06f)); } b.Place = Matrix4x4.Identity;
        b.Part(slate).Lathe(o + new Vector3(0, top + .1f, 0), [new(.02f, 2.7f), new(r * .45f, 1.35f), new(r * 1.22f, 0), new(r * 1.18f, -.07f), new(r * .8f, 0)], 18); b.Part(gilt).Ball(o + new Vector3(0, top + 2.85f, 0), .1f, 10);
    }

    /// <summary>The hall along the western wall: plaster between timbers under a steep roof.</summary>
    static void Hall(MeshBuilder b)
    {
        const float w = 2.1f, l = 4.6f, eaves = 4.2f, rise = 2.9f; b.Place = At(-5.7f, 0, 1.2f);
        b.Part(stone).Box(new(0, .3f, 0), new(w * 2 + .2f, 2.4f, l * 2 + .2f)); b.Part(plaster).Box(new(0, 2.8f, 0), new(w * 2, 2.8f, l * 2)); b.Loft([new(-w, eaves, -l), new(w, eaves, -l), new(0, eaves + rise, -l)], [new(-w, eaves, l), new(w, eaves, l), new(0, eaves + rise, l)]);
        b.Part(timber); for (int i = 0; i <= 6; ++i) { float z = -l + i * l / 3; b.Box(new(w, 2.8f, z), new(.16f, 2.8f, .2f)); } b.Box(new(w, eaves, 0), new(.18f, .22f, l * 2)).Box(new(w, 1.5f, 0), new(.18f, .2f, l * 2)).Box(new(w, 2.9f, 0), new(.15f, .16f, l * 2));
        b.Part(lit); for (int i = 0; i < 6; i += 2) b.Box(new(w + .01f, 3.5f, -l + (i + .5f) * l / 3), new(.05f, .8f, .75f)); b.Part(dark).Box(new(w + .02f, 1.2f, -l / 2), new(.08f, 2.2f, 1.1f));
        foreach (int s in (int[])[-1, 1]) { Vector3 low = new(s * (w + .45f), eaves - .55f, 0), top = new(0, eaves + rise + .12f, 0); Vector3 up = new(0, .16f, 0); b.Part(slate).Loft([low with { Z = -l - .35f }, top with { Z = -l - .35f }, top with { Z = -l - .35f } + up, low with { Z = -l - .35f } + up], [low with { Z = l + .35f }, top with { Z = l + .35f }, top with { Z = l + .35f } + up, low with { Z = l + .35f } + up]); }
        b.Part(stone).Box(new(-.5f, 6.6f, 2.2f), new(.9f, 4.4f, .9f)); b.Part(ashlar).Box(new(-.5f, 8.8f, 2.2f), new(1.1f, .2f, 1.1f)); b.Place = Matrix4x4.Identity;
    }
}
