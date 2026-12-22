/// <summary>What makes a village out of eight houses: a church, storehouses on stilts, gardens, hay, a well, yard trees and fences.</summary>
static class Homestead
{
    static readonly Material shingle = Surfaces.Shingles(weather: .35f, round: .8f, color: new(.62f, .52f, .45f)), silver = Surfaces.Shingles(weather: .8f), post = Surfaces.Wood(-1, -1, weather: .5f, color: new(.42f, .32f, .23f)), beam = Surfaces.Wood(-1, 1, 0, .35f, new(.33f, .22f, .15f)),
        upright = Surfaces.Wood(.24f, -6, 0, .35f, new(.33f, .22f, .15f)), dark = new(new Color(.03f, .025f, .02f), .9f), hay = Surfaces.Thatch(.001f), straw = new(new Color(.50f, .40f, .20f), .9f) { TwoSided = true, Name = "Straw" }, soil = Surfaces.Ground(Scan.Soil);
    static Matrix4x4 At(Vector3 p, float pitch = 0, float yaw = 0, float roll = 0) => Matrix4x4.CreateFromQuaternion(Maths.Angles(pitch, yaw, roll)) * Matrix4x4.CreateTranslation(p);

    /// <summary>Two slopes that meet over the middle, along Z, with boards at the gable ends.</summary>
    static void Roof(MeshBuilder b, Material m, Vector3 at, float half, float wide, float low, float high, float thick = .12f)
    {
        b.Place = At(at);
        foreach (int s in (int[])[-1, 1])
        {
            Vector3[] Cut(float z, float from, float to) => s > 0 ? [new(0, high + from, z), new(wide, low + from, z), new(wide, low + to, z), new(0, high + to, z)] : [new(0, high + to, z), new(-wide, low + to, z), new(-wide, low + from, z), new(0, high + from, z)];
            b.Part(m).Loft(Cut(-half, thick * .5f, thick), Cut(half, thick * .5f, thick)); b.Part(beam).Loft(Cut(-half + .02f, 0, thick * .5f), Cut(half - .02f, 0, thick * .5f));
            foreach (int e in (int[])[-1, 1]) b.Tube([new(0, high + thick * .4f, e * half), new(s * wide, low + thick * .4f, e * half)], _ => .11f, 4);
        }
        b.Part(beam).Tube([new(0, high + thick, -half - .1f), new(0, high + thick, half + .1f)], _ => .09f, 6);
        b.Place = Matrix4x4.Identity;
    }
    /// <summary>Walls with a gable at both ends, along Z.</summary>
    static void Walls(MeshBuilder b, Material m, Vector3 at, float half, float wide, float low, float eaves, float ridge)
    {
        b.Place = At(at); Vector3[] Cut(float z) => [new(-wide, low, z), new(wide, low, z), new(wide, eaves, z), new(0, ridge, z), new(-wide, eaves, z)];
        b.Part(m).Loft(Cut(-half), Cut(half)); b.Place = Matrix4x4.Identity;
    }

    /// <summary>A church of standing planks under three roofs, with dragons on the gables. The door looks along +Z.</summary>
    static Mesh Church => field ??= Mesh.Build(b =>
    {
        b.Part(Kit.Stone).Box(new(0, -.3f, 0), new(9, 1.3f, 12)).Box(new(0, .05f, 6.5f), new(2.6f, .5f, 1.4f));
        // The walk around it: low walls, posts, and a roof that leans on the nave
        b.Part(upright); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 4.2f, .95f, 0), new(.14f, 1.1f, 11.4f)).Box(new(s * 2.75f, .95f, 5.7f), new(2.9f, 1.1f, .14f)); b.Box(new(0, .95f, -5.7f), new(8.4f, 1.1f, .14f));
        b.Part(post); for (int i = 0; i <= 8; ++i) foreach (int s in (int[])[-1, 1]) { b.Box(new(s * 4.2f, 1.6f, -5.7f + i * 1.425f), new(.2f, 2.3f, .2f)); if (i is not (3 or 4 or 5)) b.Box(new(-4.2f + i * 1.05f, 1.6f, s * 5.7f), new(.2f, 2.3f, .2f)); }
        b.Box(new(0, 2.72f, 5.7f), new(8.6f, .2f, .24f)).Box(new(0, 2.72f, -5.7f), new(8.6f, .2f, .24f)); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 4.2f, 2.72f, 0), new(.24f, .2f, 11.6f));
        b.Part(shingle);
        for (int i = 0; i < 4; ++i)
        {
            float w = i % 2 == 0 ? 6.1f : 4.6f, inner = i % 2 == 0 ? 4.4f : 2.8f, far = i % 2 == 0 ? 4.6f : 6.1f, near = i % 2 == 0 ? 2.8f : 4.4f; b.Place = At(default, 0, 90 + i * 90);
            b.Loft([new(-w, 2.7f, far), new(w, 2.7f, far), new(w, 2.82f, far), new(-w, 2.82f, far)], [new(-inner, 4, near), new(inner, 4, near), new(inner, 4.12f, near), new(-inner, 4.12f, near)]);
        }
        b.Place = Matrix4x4.Identity;
        Walls(b, upright, default, 4.4f, 2.8f, .3f, 5.2f, 9.2f); Roof(b, shingle, default, 4.9f, 3.35f, 4.85f, 9.6f);
        Walls(b, upright, default, 2.9f, 1.5f, 6.5f, 9.7f, 12.1f); Roof(b, shingle, default, 3.3f, 1.95f, 9.3f, 12.5f);
        // The turret, its four-sided hat and the vane
        b.Part(upright).Box(new(0, 13, 0), new(1.5f, 2.6f, 1.5f)); b.Part(dark); foreach (int s in (int[])[-1, 1]) b.Box(new(0, 13.5f, s * .74f), new(.7f, .9f, .06f)).Box(new(s * .74f, 13.5f, 0), new(.06f, .9f, .7f));
        Vector3[] Hat(float y, float r) => [new(-r, y, r), new(r, y, r), new(r, y, -r), new(-r, y, -r)]; b.Part(shingle).Loft(Hat(14.2f, 1.15f), Hat(15.4f, .62f), Hat(18.4f, .06f)); b.Part(Kit.Iron).Cylinder(new(0, 19, 0), .04f, .03f, 1.6f, 8).Box(new(0, 19.3f, 0), new(.6f, .05f, .05f));
        // Dragons
        b.Part(beam); foreach (var (half, high) in new[] { (4.9f, 9.7f), (3.3f, 12.6f) }) foreach (int s in (int[])[-1, 1])
            b.Tube([new(0, high - .1f, s * (half - .5f)), new(0, high + .25f, s * half), new(0, high + .95f, s * (half + .35f)), new(0, high + 1.35f, s * (half + .85f)), new(0, high + 1.2f, s * (half + 1.3f))], i => .16f - i * .024f, 6);
        // Door, porch and windows
        Walls(b, upright, new(0, 0, 5.6f), .5f, 1.25f, 2.6f, 3, 4.6f); Roof(b, shingle, new(0, 0, 5.7f), .8f, 1.7f, 2.75f, 4.95f); b.Part(post); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 1.2f, 1.6f, 6.3f), new(.24f, 2.7f, .24f));
        b.Part(post).Box(new(0, 1.75f, 4.42f), new(1.9f, 2.9f, .14f)); b.Part(Kit.Tar).Box(new(0, 1.65f, 4.48f), new(1.3f, 2.5f, .12f)); b.Part(Kit.Iron); foreach (float y in (float[])[.9f, 1.7f, 2.5f]) b.Box(new(-.1f, y, 4.55f), new(1, .07f, .03f)); b.Torus(new(.42f, 1.55f, 4.58f), .08f, .014f, 14);
        b.Part(Kit.Pane); foreach (int s in (int[])[-1, 1]) for (int i = 0; i < 4; ++i) b.Box(new(s * 2.81f, 4.62f, -3 + i * 2), new(.05f, .42f, .42f)); b.Box(new(0, 6.6f, 4.41f), new(.6f, .8f, .05f)).Box(new(0, 10.5f, 2.91f), new(.4f, .5f, .05f));
    });

    /// <summary>Where the winter's food is: on posts, so that nothing small climbs in. The door looks along +Z.</summary>
    static Mesh Storehouse => field ??= Mesh.Build(b =>
    {
        b.Part(Kit.Stone); foreach (int x in (int[])[-1, 0, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * 1.5f, -.1f, z * 1.5f), new(.6f, .7f, .6f)).Box(new(x * 1.5f, .93f, z * 1.5f), new(.62f, .1f, .62f));
        b.Part(post); foreach (int x in (int[])[-1, 0, 1]) foreach (int z in (int[])[-1, 1]) b.Cylinder(new(x * 1.5f, .57f, z * 1.5f), .17f, .12f, .64f, 10);
        b.Part(Kit.Tar).Box(new(0, 1.1f, 0), new(3.9f, .24f, 3.7f)).Box(new(0, 2.15f, 0), new(3.5f, 1.9f, 3.3f)).Box(new(0, 3.15f, 0), new(4.6f, .2f, 4.4f)); Walls(b, upright, new(0, 0, 0), 2.1f, 2.2f, 3.2f, 4.7f, 6.1f);
        b.Part(Kit.Raw); foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * 2.2f, 3.9f, z * 2.1f), new(.2f, 1.6f, .2f)); b.Box(new(0, 2.05f, 1.67f), new(1, 1.7f, .08f)).Box(new(0, 4.1f, 2.12f), new(.9f, 1.1f, .08f)); b.Part(dark).Box(new(0, 4.1f, 2.15f), new(.6f, .8f, .06f));
        b.Part(Kit.Raw); for (int i = 0; i < 3; ++i) b.Box(new(0, .3f + i * .34f, 2.75f - i * .28f), new(1.1f, .07f, .3f)); foreach (int s in (int[])[-1, 1]) b.Tube([new(s * .5f, -.05f, 3.05f), new(s * .5f, 1.05f, 2)], _ => .06f, 6);
        Roof(b, silver, default, 2.75f, 2.85f, 4.35f, 6.4f, .16f);
    });

    static Mesh Well => field ??= Mesh.Build(b =>
    {
        b.Part(Kit.Stone).Lathe(default, [new(.72f, -.5f), new(.72f, .82f), new(1.05f, .82f), new(1.1f, -.3f)], 26, false); b.Part(dark).Cylinder(new(0, .3f, 0), .74f, .74f, .02f, 20);
        b.Part(post); foreach (int s in (int[])[-1, 1]) b.Box(new(s * 1, 1.35f, 0), new(.14f, 2.4f, .14f)); b.Place = At(new(0, 1.55f, 0), 0, 0, 90); b.Cylinder(default, .1f, .1f, 2.2f, 12); b.Place = Matrix4x4.Identity;
        b.Part(Kit.Rope).Tube([new(.1f, 1.5f, .1f), new(.1f, 1.02f, .1f)], _ => .012f, 5); for (int i = 0; i < 5; ++i) b.Place = At(new(-.12f + i * .06f, 1.55f, 0), 0, 0, 90) ; b.Place = Matrix4x4.Identity;
        b.Part(Kit.Raw).Lathe(new(.1f, .74f, .1f), [new(.13f, .28f), new(.15f, .28f), new(.12f, 0), new(0, 0)], 14); b.Part(Kit.Iron).Tube([new(1.14f, 1.55f, 0), new(1.25f, 1.55f, 0), new(1.25f, 1.25f, 0), new(1.42f, 1.25f, 0)], _ => .018f, 6);
        b.Place = At(default, 0, 90); var turn = b.Place; b.Place = Matrix4x4.Identity; Roof(b, silver, default, .75f, 1.45f, 2.3f, 3.1f, .07f);
    });

    static Mesh Cart => field ??= Mesh.Build(b =>
    {
        b.Part(Kit.Raw).Box(new(0, .82f, 0), new(1.3f, .08f, 2.4f)); foreach (int s in (int[])[-1, 1]) { b.Box(new(s * .68f, 1.08f, 0), new(.06f, .44f, 2.4f)); b.Part(post).Tube([new(s * .42f, .72f, 1.1f), new(s * .4f, .4f, 3)], _ => .045f, 6); b.Part(Kit.Raw); }
        b.Box(new(0, 1.08f, -1.2f), new(1.36f, .44f, .06f)); b.Part(post).Tube([new(-.9f, .62f, 0), new(.9f, .62f, 0)], _ => .05f, 8);
        foreach (int s in (int[])[-1, 1]) { b.Place = At(new(s * .86f, .62f, 0), 0, 0, 90); b.Part(post).Torus(default, .6f, .045f, 28).Cylinder(default, .1f, .1f, .16f, 10); for (int i = 0; i < 8; ++i) b.Tube([Maths.Around(i * 45) * .08f, Maths.Around(i * 45) * .6f], _ => .025f, 5); b.Part(Kit.Iron).Torus(default, .645f, .014f, 28); b.Place = Matrix4x4.Identity; }
        b.Part(hay).Grid(16, 16, (i, j) => { float u = i / 16f * 2 - 1, v = j / 16f * 2 - 1, r = MathF.Max(MathF.Abs(u), MathF.Abs(v)); return new(u * .74f, .9f + .95f * MathF.Sqrt(MathF.Max(0, 1 - r * r * .92f)) + Noise.At(u * 2.4f, v * 2.4f) * .1f, -v * 1.25f); });
        var rng = new Rng(8); for (int i = 0; i < 900; ++i) { float a = rng.Range(0, 360f), r = MathF.Sqrt(rng.Value); var d = Maths.Around(a) * r; Stalk(b, rng, new(d.X * .74f, .88f + .95f * MathF.Sqrt(MathF.Max(0, 1 - r * r * .92f)), d.Z * 1.25f), new(d.X * 1.3f, rng.Range(-.5f, .5f), d.Z * 1.3f + rng.Range(-.6f, .6f)), rng.Range(.15f, .4f)); }
    });

    /// <summary>One loose straw.</summary>
    static void Stalk(MeshBuilder b, Rng rng, Vector3 at, Vector3 way, float length) { way = way.Unit(); var side = Vector3.Cross(way, rng.Direction).Unit() * .009f; b.Part(straw).Triangle(at - side, at + side, at + way * length); }

    /// <summary>Hay hung up to dry on poles and lines, five metres of it.</summary>
    static Mesh Rack(int seed) => Mesh.Build(b =>
    {
        const float half = 2.7f; var rng = new Rng((ulong)seed + 40); b.Part(post); for (int i = 0; i <= 4; ++i) { float z = -half + i * half / 2; b.Tube([new(rng.Range(-.06f, .06f), -.3f, z), new(rng.Range(-.06f, .06f), 2.15f, z)], _ => .05f, 6); } foreach (int s in (int[])[-1, 1]) b.Tube([new(0, 1.7f, s * half), new(0, -.1f, s * (half + 1.1f))], _ => .045f, 6);
        // Hangs over the lines: full at the top, ragged at the hem
        b.Part(hay).Grid(30, 18, (i, j) =>
        {
            float z = (i / 30f * 2 - 1) * (half - .1f), a = 1 - j / 18f * 2, side = MathF.Sign(a), t = MathF.Abs(a), end = Maths.Smooth(0, .12f, 1 - MathF.Abs(i / 30f * 2 - 1)), hem = .42f + Noise.At(z * 2.1f, seed + side * 3) * .2f;
            float x = side * (.1f + .30f * MathF.Pow(MathF.Sin(MathF.Min(1, t * 1.02f) * MathF.PI * .62f), .8f)) * Maths.Lerp(.35f, 1, end) + Noise.At(z * 3 + seed, t * 5) * .07f; return new(t < .01f ? 0 : x, Maths.Lerp(2 + Noise.At(z * 1.4f, seed) * .08f, hem, MathF.Pow(t, 1.15f)), z);
        });
        for (int i = 0; i < 2200; ++i)
        {
            float side = i % 2 * 2 - 1, t = rng.Value, x = .11f + .31f * MathF.Pow(MathF.Sin(MathF.Min(1, t * 1.02f) * MathF.PI * .62f), .8f);
            Stalk(b, rng, new(side * x, Maths.Lerp(2.04f, .46f, MathF.Pow(t, 1.15f)), rng.Range(-half, half)), new(side * rng.Range(.05f, .6f), -1, rng.Range(-.5f, .5f)), rng.Range(.2f, .45f));
        }
    });

    /// <summary>Metres to the nearest path.</summary>
    static float Clear(Vector3 p)
    {
        float best = 99 * 99; p = p.Flat();
        foreach (var line in Village.Paths) for (int i = 1; i < line.Count; ++i) { var a = line[i - 1].Flat(); var d = line[i].Flat() - a; best = MathF.Min(best, (p - a - d * Maths.Clamp01(Vector3.Dot(p - a, d) / MathF.Max(.01f, d.LengthSquared()))).LengthSquared()); }
        return MathF.Sqrt(best);
    }
    /// <summary>How tall the grass may stand here, from 0 to 1: cropped where people walk, long where nobody does.</summary>
    public static float Long(Vector3 p)
    {
        float far = Vector3.Distance(p.Flat(), Land.Village.Flat()); if (far > 100) return 1;
        float walked = Maths.Smooth(1.2f, 5.5f, Clear(p)) * Maths.Smooth(9, 17, far), wild = Maths.Smooth(-.35f, .45f, Noise.At(p.X / 11, p.Z / 11)); return Maths.Lerp(.32f, Maths.Lerp(.5f, 1.05f, wild), walked);
    }

    public static void Tree(Mesh mesh, Vector3 at, float yaw) => World.Show(mesh, null, at - new Vector3(0, .12f, 0), Maths.Yaw(yaw), name: "Yard tree").Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Capsule(.26f, 4).At(new(0, 2, 0))]; });

    public static void Make(Func<float, float, float, Vector3> on)
    {
        var land = Land.Ground; var rng = new Rng(21);
        void Keep(Vector3 at, float r) { Land.Trees.Clearings.Add(new(at.X, at.Z, r + 2)); Land.Grass.Clearings.Add(new(at.X, at.Z, r)); }
        Node Put(Mesh mesh, Vector3 at, float yaw, string name) => World.Show(mesh, null, at, Maths.Yaw(yaw), BodyKind.Static, name);
        // The church stands at the head of the green, where the first look falls
        var church = on(352, 47, 0); land.Flatten(church, 13); church = on(352, 47, .1f); Put(Church, church, 172, "Church"); Keep(church, 7.5f);
        World.Lamp(church + Vector3.Transform(new(0, 2.6f, 5.6f), Maths.Yaw(172)), new(1, .62f, .3f), 0, 11).Node.Add<Nightlight>(l => l.Power = 18);
        foreach (var (angle, far, yaw) in new[] { (42f, 47f, 215f), (201f, 49f, 20f), (268f, 52f, 95f) }) { var at = on(angle, far, .06f); Put(Storehouse, at, yaw, "Storehouse"); Keep(at, 2.6f); }
        var well = on(232, 10.5f, 0); Put(Well, well, 40, "Well"); Keep(well, 1.3f); land.Paint(well, 2.2f, new Color(1, 0, 0), .7f);
        var cart = on(66, 15, 0); Put(Cart, cart, 250, "Cart"); Keep(cart, 1.2f);
        for (int i = 0; i < 7; ++i) { var at = on(150 + i * 5.5f, 53 + i % 2 * 6, 0); if (Clear(at) < 4) continue; World.Show(Rack(i % 3), null, at, Maths.Yaw(62 + rng.Range(-8f, 8f)), name: "Hay"); }
        foreach (var (angle, far, kind) in new[] { (13f, 44f, 0), (47f, 29f, 1), (80f, 45f, 0), (122f, 27f, 2), (160f, 43f, 0), (196f, 40f, 1), (236f, 44f, 0), (270f, 26f, 2), (304f, 44f, 1), (341f, 60f, 0), (326f, 55f, 1), (20f, 51f, 0) })
        {
            var at = on(angle, far, 0); if (Clear(at) < 2.4f) at = on(angle + 5, far + 2, 0); Tree(kind switch { 0 => Flora.Birch(1 + (int)far % 2, 10 + far % 4), 1 => Flora.Oak(2, 11), _ => Flora.Oak(1, 8) }, at, angle * 7);
            for (int k = 0; k < 3; ++k) World.Show(Flora.Fern(1 + k % 2, .5f + k * .1f), null, land.On(at.X + rng.Range(-1.4f, 1.4f), at.Z + rng.Range(-1.4f, 1.4f)), rng.Turn);
        }
    }

    /// <summary>A kitchen garden inside a fence: turned soil and rows of green.</summary>
    public static void Garden(Vector3 at, float yaw, int seed)
    {
        var land = Land.Ground; var turn = Maths.Yaw(yaw); var rng = new Rng((ulong)seed); Vector3 By(float x, float z) { var p = at + Vector3.Transform(new(x, 0, z), turn); return land.On(p.X, p.Z); }
        const float w = 3.4f, d = 2.6f; List<Vector3> ring = []; void Side(float x0, float z0, float x1, float z1) { for (int i = 0; i < 5; ++i) ring.Add(By(Maths.Lerp(x0, x1, i / 5f), Maths.Lerp(z0, z1, i / 5f)) - at); }
        Side(-.7f, d, -w, d); Side(-w, d, -w, -d); Side(-w, -d, w, -d); Side(w, -d, w, d); Side(w, d, .7f, d); ring.Add(By(.7f, d) - at); World.Show(Kit.Fence(ring), null, at, null, BodyKind.Static, "Garden fence");
        for (int row = 0; row < 4; ++row)
        {
            float z = -1.9f + row * 1.2f; World.Show(Mesh.Build(b => b.Part(soil).Grid(12, 6, (i, j) => { float u = i / 12f * 2 - 1, v = j / 6f * 2 - 1; var p = By(u * 2.7f, z - v * .42f); return p - at + Vector3.UnitY * (.16f * MathF.Cos(v * 1.5f) * Maths.Smooth(1, .9f, MathF.Abs(u)) - .02f + Noise.At(u * 9, v * 2 + row) * .02f); })), null, at, name: "Bed");
            for (float x = -2.4f; x <= 2.5f; x += .55f) World.Show(row % 2 == 0 ? Flora.Bush(1 + row, .34f) : Flora.Fern(1, .36f), null, By(x + rng.Range(-.06f, .06f), z) + Vector3.UnitY * .1f, rng.Turn, name: "Plant");
        }
        Land.Grass.Clearings.Add(new(at.X, at.Z, 3.2f)); Land.Trees.Clearings.Add(new(at.X, at.Z, 5));
    }
}
