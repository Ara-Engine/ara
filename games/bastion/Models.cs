/// <summary>The meshes of the towers and what they shoot, built once and shared.</summary>
static class Models
{
    static readonly Dictionary<(Kind, int), Mesh> bases = [], heads = [];
    static readonly Material stone = Surfaces.Scanned(Scan.StoneWall, size: 1.8f, tint: "#9b9285"), ashlar = Surfaces.Scanned(Scan.StoneWall, size: 1.3f, tint: "#b3a998"), cold = Surfaces.Scanned(Scan.StoneWall, size: 1.8f, tint: "#7d869b"), slate = Surfaces.Scanned(Scan.Slates, size: 1.3f, tint: "#8796ad"),
        timber = Surfaces.Wood(-1, -1, weather: .4f, color: "#8a6a4c"), beam = Surfaces.Wood(-1, -1, weather: .5f, color: "#604a36"), boards = Surfaces.Wood(.2f, 2.6f, weather: .4f, color: "#8f7355"), straw = Surfaces.Thatch(.26f),
        iron = Surfaces.Metal(rust: .12f, brushed: .2f, color: "#46484d"), bronze = Surfaces.Metal(polish: .4f, color: "#a9783c"), gilt = Surfaces.Metal(polish: .7f, color: "#e0b04a"), dark = new("#15110d", .9f),
        ice = new("#a9dcf5", .08f) { Glow = "#2f9be0", GlowPower = .55f }, rune = new("#bfe8ff", .3f) { Glow = "#4fc0ff", GlowPower = 5 };

    /// <summary>How high the part on top stands: the bowmen, the gun, the crystal.</summary>
    public static float Top(Kind kind, int level) => kind switch { Kind.Archer => 3.9f + level * .75f, Kind.Bombard => 2.1f + level * .35f, _ => 2.9f + level * .5f };

    public static Mesh Base(Kind kind, int level) => bases.TryGetValue((kind, level), out var m) ? m : bases[(kind, level)] = Mesh.Build(b => { float top = Top(kind, level); if (kind == Kind.Archer) Watch(b, level, top); else if (kind == Kind.Bombard) Battery(b, level, top); else Spire(b, level, top); b.Place = Matrix4x4.Identity; });
    public static Mesh Head(Kind kind, int level) => heads.TryGetValue((kind, level), out var m) ? m : heads[(kind, level)] = Mesh.Build(b => { if (kind == Kind.Bombard) Gun(b, 1 + level * .16f); else Crystal(b, 1 + level * .22f, level); b.Place = Matrix4x4.Identity; });

    /// <summary>Repeat something around the middle: a corner, a side, a merlon.</summary>
    static void Around(MeshBuilder b, int n, Action<int> make, float first = 0) { for (int i = 0; i < n; ++i) { b.Place = Matrix4x4.CreateFromQuaternion(Maths.Yaw(first + i * 360f / n)); make(i); } b.Place = Matrix4x4.Identity; }
    static void Leg(MeshBuilder b, Vector3 from, Vector3 to, float r) => b.Tube([from, to], _ => r, 8);

    // ---- a watchtower: all timber, then with a stone foot, then stone up to the platform
    static void Watch(MeshBuilder b, int level, float top)
    {
        float foot = level switch { 0 => .35f, 1 => 1.9f, _ => top - .55f };
        b.Part(stone).Lathe(default, [new(0, foot), new(level == 2 ? 1.28f : 1.45f, foot), new(1.62f, .35f), new(1.8f, .1f), new(1.85f, -1.2f)], 20); if (level > 0) b.Part(ashlar).Lathe(default, [new(level == 2 ? 1.27f : 1.44f, foot + .14f), new(level == 2 ? 1.42f : 1.56f, foot + .1f), new(level == 2 ? 1.42f : 1.56f, foot - .08f), new(1.4f, foot - .14f)], 20);
        if (level == 2) Around(b, 4, _ => b.Part(dark).Box(new(0, top * .5f, 1.42f), new(.16f, .95f, .12f)), 45);
        else Around(b, 4, i =>
        {
            b.Part(timber); Leg(b, new(1.05f, foot - .3f, 1.05f), new(.98f, top, .98f), .125f); b.Part(beam); float low = foot + .15f, high = top - .45f; Leg(b, new(-1.04f, low, 1.06f), new(1, high, 1), .055f); Leg(b, new(1.04f, low, 1.03f), new(-1, high, .97f), .055f); Leg(b, new(-1.05f, low + .05f, 1.05f), new(1.05f, low + .05f, 1.05f), .07f);
        });
        // The platform, its rail of boards, and a roof on four posts
        b.Part(boards).Box(new(0, top - .1f, 0), new(3, .16f, 3)); Around(b, 4, i =>
        {
            b.Part(beam).Box(new(0, top - .24f, 1.22f), new(3.1f, .2f, .18f)); Leg(b, new(.9f, top - 1.05f, .95f), new(1.38f, top - .2f, 1.38f), .06f);
            b.Part(level == 2 ? ashlar : boards).Box(new(0, top + .38f, 1.42f), new(2.95f, level == 2 ? .8f : .72f, level == 2 ? .26f : .08f)); b.Part(beam).Box(new(0, top + .82f, 1.42f), new(3.05f, .1f, .2f));
            b.Part(timber); Leg(b, new(1.36f, top - .1f, 1.36f), new(1.3f, top + 3.3f, 1.3f), .085f); Leg(b, new(1.31f, top + 2.7f, 1.3f), new(.75f, top + 3.25f, 1.28f), .045f); Leg(b, new(1.3f, top + 2.7f, 1.31f), new(1.28f, top + 3.25f, .75f), .045f); b.Part(beam).Box(new(0, top + 3.28f, 1.3f), new(2.9f, .14f, .14f));
        });
        Vector3[] Ring(float y, float r) => [new(-r, y, -r), new(r, y, -r), new(r, y, r), new(-r, y, r)];
        b.Part(level == 0 ? straw : slate).Loft(Ring(top + 3.12f, 1.9f), Ring(top + 3.24f, 1.95f), Ring(top + 4.2f, .95f), Ring(top + 5.5f, .06f));
        if (level == 2) b.Part(gilt).Lathe(new(0, top + 5.45f, 0), [new(0, .55f), new(.03f, .34f), new(.12f, .2f), new(.12f, .12f), new(.03f, 0)], 10);
        // The ladder up
        b.Part(timber); foreach (float x in (float[])[-.95f, -.5f]) Leg(b, new(x, 0, -2.15f), new(x, top + .3f, -1.55f), .045f); for (float y = .4f; y < top; y += .38f) { float z = Maths.Lerp(-2.15f, -1.55f, y / (top + .3f)); Leg(b, new(-.95f, y, z), new(-.5f, y, z), .03f); }
    }

    // ---- a round battery with battlements
    static void Battery(MeshBuilder b, int level, float top)
    {
        b.Part(stone).Lathe(default, [new(0, top), new(1.95f, top), new(1.98f, top - .5f), new(1.86f, top - .7f), new(2.05f, .3f), new(2.25f, 0), new(2.3f, -1.2f)], 26); b.Part(ashlar).Lathe(default, [new(1.97f, top + .02f), new(2.08f, top - .04f), new(2.08f, top - .24f), new(1.95f, top - .3f)], 26);
        Around(b, 9, i => { b.Part(stone).Box(new(0, top + .34f, 1.8f), new(.72f, .68f, .34f)); b.Part(ashlar).Box(new(0, top + .7f, 1.8f), new(.82f, .09f, .44f)); });
        if (level > 0) b.Part(iron).Torus(new(0, top - .95f, 0), 1.91f, .06f, 28).Torus(new(0, .75f, 0), 2.02f, .06f, 28);
        if (level > 1) Around(b, 6, i => b.Part(gilt).Ball(new(0, top - .95f, 1.96f), .1f, 10));
        b.Part(beam).Box(new(0, 1, 2.02f), new(.95f, 1.9f, .16f)); b.Part(iron).Box(new(0, .7f, 2.11f), new(.9f, .1f, .04f)).Box(new(0, 1.4f, 2.11f), new(.9f, .1f, .04f)); b.Part(iron); foreach (var (x, z) in new[] { (-1.15f, -.75f), (-.9f, -.98f), (-1.2f, -1.05f) }) b.Ball(new(x, top + .15f, z), .17f, 12); b.Ball(new(-1.07f, top + .4f, -.93f), .17f, 12);
    }
    /// <summary>A short bronze gun on a carriage, looking along +Z and up. The barrel is its own mesh so it can kick back.</summary>
    static void Gun(MeshBuilder b, float s)
    {
        foreach (int x in (int[])[-1, 1])
        {
            b.Part(timber); b.Place = Matrix4x4.CreateTranslation(x * .4f * s, 0, 0); b.Loft([new(-.07f, .16f, -.95f), new(.07f, .16f, -.95f), new(.07f, .42f, -.95f), new(-.07f, .42f, -.95f)], [new(-.07f, .28f, .1f), new(.07f, .28f, .1f), new(.07f, .82f * s, .1f), new(-.07f, .82f * s, .1f)], [new(-.07f, .3f, .55f), new(.07f, .3f, .55f), new(.07f, .7f * s, .55f), new(-.07f, .7f * s, .55f)]);
            b.Place = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(x * .62f * s, .42f, .2f); b.Part(iron).Lathe(default, [new(.36f, .055f), new(.42f, .05f), new(.42f, -.05f), new(.36f, -.055f)], 22); b.Part(beam).Cylinder(default, .1f, .1f, .24f, 12); for (int i = 0; i < 8; ++i) { float a = i * MathF.PI / 4; b.Tube([default, new(MathF.Cos(a) * .37f, 0, MathF.Sin(a) * .37f)], _ => .035f, 6); }
        }
        b.Place = Matrix4x4.Identity; b.Part(iron); Leg(b, new(-.66f * s, .42f, .2f), new(.66f * s, .42f, .2f), .06f);
    }
    public static Mesh Barrel => field ??= Mesh.Build(b => { b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2 - .42f); b.Part(bronze).Lathe(default, [new(.19f, .86f), new(.23f, 1.02f), new(.35f, 1.02f), new(.36f, .93f), new(.29f, .84f), new(.27f, .4f), new(.33f, .35f), new(.33f, .26f), new(.3f, .22f), new(.36f, -.3f), new(.4f, -.34f), new(.4f, -.46f), new(.34f, -.52f), new(.16f, -.62f), new(.09f, -.68f), new(.12f, -.76f), new(0, -.84f)], 24); b.Part(dark).Lathe(default, [new(0, .8f), new(.2f, .86f)], 16); b.Part(bronze); b.Tube([new(-.5f, .02f, 0), new(.5f, .02f, 0)], _ => .085f, 10); });

    // ---- a spire of cold stone that carries a crystal
    static void Spire(MeshBuilder b, int level, float top)
    {
        b.Part(cold).Lathe(default, [new(0, .5f), new(1.55f, .5f), new(1.75f, .3f), new(1.85f, -1.2f)], 8, false).Lathe(default, [new(0, .85f), new(1.15f, .85f), new(1.3f, .5f)], 8, false).Lathe(default, [new(0, top), new(.72f, top), new(.86f, top - .14f), new(.5f, top - .6f), new(.42f, 1.7f), new(.78f, .85f)], 8, false);
        b.Part(rune); foreach (float y in level == 0 ? [1.35f] : level == 1 ? (float[])[1.35f, 2.1f] : [1.35f, 2.1f, 2.85f]) b.Torus(new(0, y, 0), y < 1.5f ? .66f : .5f, .035f, 24);
        Around(b, 8, i => b.Box(new(0, .4f, 1.6f), new(.07f, .26f, .1f)), 22.5f);
        var rng = new Rng((ulong)level + 4); b.Part(ice); Around(b, 5 + level * 2, i => Shard(b, new(rng.Range(-.2f, .2f), .35f, rng.Range(1, 1.4f)), new(rng.Range(-.3f, .3f), 1, rng.Range(.15f, .6f)), rng.Range(.6f, 1.25f) * (1 + level * .15f), .16f), 14);
        Around(b, 4, i => { b.Part(cold).Tube([new(0, top - .2f, .6f), new(0, top + .25f, .92f), new(0, top + .85f, .86f), new(0, top + 1.25f, .62f)], j => .11f - j * .025f, 6); }, 45);
    }
    static void Crystal(MeshBuilder b, float s, int level)
    {
        b.Part(ice); Shard(b, new(0, .15f, 0), Vector3.UnitY, 2.1f * s, .42f * s); var rng = new Rng(9); for (int i = 0; i < 4 + level; ++i) { var d = Maths.Around(i * 360f / (4 + level)); Shard(b, d * .15f + new Vector3(0, .2f, 0), d * rng.Range(.5f, .9f) + Vector3.UnitY, rng.Range(.8f, 1.2f) * s, .19f * s); }
    }
    /// <summary>A six-sided crystal that grows from a point in a direction.</summary>
    static void Shard(MeshBuilder b, Vector3 at, Vector3 way, float length, float r) { var here = b.Place; b.Place = Matrix4x4.CreateFromQuaternion(Maths.Arc(Vector3.UnitY, way.Unit())) * Matrix4x4.CreateTranslation(at) * here; b.Lathe(default, [new(0, length), new(r, length * .68f), new(r * .82f, length * .12f), new(0, 0)], 6, false); b.Place = here; }

    public static Mesh Ball => field ??= Mesh.Build(b => b.Part(iron).Ball(default, .26f, 14));
    public static Mesh Splinter => field ??= Mesh.Build(b => { b.Part(ice); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); Shard(b, new(0, -.4f, 0), Vector3.UnitY, .9f, .16f); });
}
