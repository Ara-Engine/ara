/// <summary>The burrow behind the round door, and the furnace under the valley. Both are made from boxes, tubes and turned shapes.</summary>
static class Home
{
    public static readonly Vector3 Door = new(0, 0, 12.6f), Room = new(0, 0, 19.4f), Hearth = new(-3.15f, 0, 19.6f), Bench = new(2.85f, 0, 20.6f), Bed = new(.4f, 0, 22.1f);
    static readonly Material Oak = Surfaces.Wood(.2f, 3, 0, .3f, new(.36f, .24f, .15f)), Pale = Surfaces.Wood(.24f, 3, 0, .4f, new(.55f, .41f, .27f)), Green = Surfaces.Paint(new(.16f, .34f, .25f), .35f, .25f, .4f), Stone = Surfaces.Scanned(Scan.StoneWall, 1.7f),
        Iron = Surfaces.Metal(rust: .45f, color: "#46413d"), Brass = new(new Color(.78f, .57f, .28f), .3f, 1), Wool = Surfaces.Fabric(new(.36f, .10f, .08f)), Linen = Surfaces.Fabric(new(.74f, .68f, .56f)), Clay = new("#a5674a", .8f);
    static readonly Material Pane = new(new Color(.05f, .05f, .05f), .08f) { Glow = new(1, .62f, .28f), GlowPower = 5 };
    /// <summary>The five sockets of the furnace and its window: dark until there is fire in them.</summary>
    public static readonly Material Fire = new(new Color(.05f, .03f, .02f), .3f) { Glow = new(1, .36f, .07f), GlowPower = 0 };
    static Matrix4x4 At(Vector3 p, float pitch = 0, float yaw = 0, float roll = 0) => Matrix4x4.CreateFromQuaternion(Maths.Angles(pitch, yaw, roll)) * Matrix4x4.CreateTranslation(p);
    static Vector3[] Ring(float r, float y, float z, int n = 48) => [.. Enumerable.Range(0, n).Select(i => { float a = i * MathF.Tau / n; return new Vector3(MathF.Cos(a) * r, y + MathF.Sin(a) * r, z); })];
    /// <summary>A profile to turn, written from the foot up.</summary>
    public static Vector2[] Up(params Vector2[] profile) { Array.Reverse(profile); return profile; }
    /// <summary>A flat arch as wide as the front of the house, with as many corners as a ring.</summary>
    static Vector3[] Front(float w, float h, float y, float z, int n = 48) => [.. Enumerable.Range(0, n).Select(i => { float a = i * MathF.Tau / n, c = MathF.Cos(a), s = MathF.Sin(a), k = 1 / MathF.Pow(MathF.Pow(MathF.Abs(c), 4) + MathF.Pow(MathF.Abs(s), 4), .25f); return new Vector3(c * k * w, MathF.Max(-.6f, y + s * k * h), z); })];

    /// <summary>From one ring to the next, open at both ends and with an edge at each of them.</summary>
    static MeshBuilder Bands(MeshBuilder b, params Vector3[][] rings) { for (int k = 0; k + 1 < rings.Length; ++k) { var (from, to) = (rings[k], rings[k + 1]); b.Grid(from.Length, 1, (i, j) => (j == 0 ? from : to)[(from.Length - i) % from.Length]); } return b; }

    public static void Make()
    {
        var land = Land.Ground;
        // The room is dug like anything else here
        land.Dig(Form.Box(Room + new Vector3(0, 1.42f, 0), new(7.8f, 3.05f, 7), null, 1.1f)); land.Dig(Form.Tunnel([Door with { Y = 1.2f, Z = 11 }, Door with { Y = 1.2f, Z = 17 }], 1.28f)); land.Paint(Form.Box(Room + new Vector3(0, 1.4f, -.5f), new(10, 6, 11), null, 1), Earth.Soil);
        var front = Mesh.Build(b =>
        {
            const float mid = 1.22f; Bands(b.Part(Stone), Ring(1.24f, mid, .55f), Ring(1.24f, mid, -.12f), Front(3.7f, 2.5f, 1.5f, -.12f), Front(3.9f, 2.7f, 1.5f, 1.2f));
            Bands(b.Part(Pale), Ring(1.16f, mid, .5f), Ring(1.16f, mid, -.24f), Ring(1.36f, mid, -.24f), Ring(1.36f, mid, -.1f));
            foreach (int s in (int[])[-1, 1]) { var w = new Vector3(s * 2.35f, 1.55f, 0); Vector3[] R(float r, float z) => [.. Ring(r, 0, z, 32).Select(p => p + w)]; Bands(b.Part(Pale), R(.42f, -.1f), R(.42f, -.22f), R(.54f, -.22f), R(.54f, -.08f)); Bands(b.Part(Pane), R(.01f, -.15f), R(.43f, -.15f)); b.Part(Pale).Box(w + new Vector3(0, 0, -.18f), new(.05f, .86f, .05f)).Box(w + new Vector3(0, 0, -.18f), new(.86f, .05f, .05f)); }
            // The door stands open, its hinge on the left
            b.Place = At(new(-1.2f, mid, -.2f), 0, -112); Vector3[] D(float r, float z) => [.. Ring(r, 0, z).Select(p => p + new Vector3(1.14f, 0, 0))];
            b.Part(Green).Loft(D(.01f, -.05f), D(1.1f, -.05f), D(1.14f, -.02f), D(1.14f, .05f), D(1.1f, .07f), D(.01f, .07f)); for (int i = -3; i <= 3; ++i) { float half = MathF.Sqrt(1.1f * 1.1f - i * i * .3f * .3f * .98f); b.Box(new(1.14f + i * .3f, 0, -.055f), new(.02f, half * 1.9f, .02f)); }
            b.Part(Brass).Ball(new(1.14f, 0, -.11f), .07f, 16); b.Part(Iron).Box(new(.5f, .55f, -.06f), new(1.0f, .07f, .03f)).Box(new(.5f, -.55f, -.06f), new(1.0f, .07f, .03f)); b.Place = Matrix4x4.Identity;
            b.Part(Stone).Box(new(0, -.12f, -.7f), new(2.4f, .3f, 1.1f)); b.Part(Oak).Box(new(-2.5f, .42f, -.75f), new(1.5f, .07f, .42f)).Box(new(-3, .2f, -.75f), new(.09f, .42f, .36f)).Box(new(-2, .2f, -.75f), new(.09f, .42f, .36f));
        });
        World.Show(front, null, Door, body: BodyKind.Static).Name = "Front";
        var inside = Mesh.Build(b =>
        {
            // Floor boards, bent ribs under the earth, a rug
            for (int i = 0; i < 26; ++i) { float x = -3.75f + i * .3f, half = 3.35f - MathF.Max(0, MathF.Abs(x) - 2.9f) * .9f; b.Part(i % 3 == 0 ? Pale : Oak).Box(new(x, -.05f + Noise.At(i * 3.1f, 1) * .006f, 0), new(.29f, .16f, half * 2)); }
            b.Part(Oak); for (int k = -1; k <= 1; ++k) { var path = Enumerable.Range(0, 25).Select(i => { float a = i / 24f * MathF.PI, c = MathF.Cos(a), s = MathF.Sin(a), q = 1 / MathF.Pow(MathF.Pow(MathF.Abs(c), 5) + MathF.Pow(s, 5), .2f); return new Vector3(c * q * 3.72f, s * q * 2.78f, k * 2.5f); }).ToArray(); b.Tube(path, _ => .13f, 8); }
            b.Tube([new(0, 2.76f, -3.2f), new(0, 2.76f, 3.2f)], _ => .11f, 8); b.Part(Wool).Cylinder(new(-.3f, .035f, -.2f), 1.35f, 1.3f, .03f, 40); b.Part(Linen).Torus(new(-.3f, .05f, -.2f), 1.15f, .03f, 40);
            // The hearth
            b.Place = At(Hearth - Room, 0, 90); b.Part(Stone).Box(new(-.8f, .7f, -.35f), new(.42f, 1.5f, .8f)).Box(new(.8f, .7f, -.35f), new(.42f, 1.5f, .8f)).Box(new(0, 1.6f, -.35f), new(2.1f, .4f, .9f)).Box(new(0, 2.35f, -.45f), new(1.25f, 1.3f, .62f)).Box(new(0, .06f, -.2f), new(2.1f, .16f, 1.15f)).Box(new(0, .7f, -.72f), new(1.3f, 1.5f, .1f));
            b.Part(Oak).Box(new(0, 1.84f, -.28f), new(2.3f, .09f, 1)); b.Part(Clay).Lathe(new(-.75f, 1.89f, -.2f), Up(new(.05f, 0), new(.12f, .05f), new(.13f, .14f), new(.06f, .22f), new(.07f, .25f)), 18); b.Part(Brass).Lathe(new(.7f, 1.89f, -.2f), Up(new(.08f, 0), new(.08f, .02f), new(.02f, .05f), new(.02f, .2f), new(.05f, .23f)), 16);
            b.Part(Iron); for (int i = -2; i <= 2; ++i) b.Box(new(i * .16f, .2f, -.35f), new(.025f, .12f, .5f)); b.Part(Oak); for (int i = 0; i < 4; ++i) { b.Place = At(new(-.1f + i * .06f, .28f + i % 2 * .09f, -.35f), 0, 60 + i * 25) * At(Hearth - Room, 0, 90); b.Tube([new(-.3f, 0, 0), new(.3f, 0, 0)], _ => .055f, 9); } b.Place = Matrix4x4.Identity;
            // The bench with its anvil and what one needs to mend a pick
            b.Place = At(Bench - Room, 0, -90); b.Part(Pale).Box(new(0, .86f, 0), new(2.1f, .1f, .8f)); b.Part(Oak); foreach (int x in (int[])[-1, 1]) foreach (int z in (int[])[-1, 1]) b.Box(new(x * .9f, .4f, z * .3f), new(.12f, .84f, .12f)); b.Box(new(0, .22f, 0), new(1.8f, .06f, .6f));
            b.Part(Iron).Box(new(-.45f, .96f, 0), new(.34f, .1f, .24f)).Box(new(-.45f, 1.05f, 0), new(.16f, .12f, .16f)).Box(new(-.45f, 1.15f, 0), new(.52f, .1f, .2f)); b.Lathe(new(.35f, .91f, -.12f), Up(new(.1f, 0), new(.12f, .16f), new(.09f, .2f)), 16); b.Box(new(.62f, .95f, .12f), new(.09f, .07f, .2f)); b.Part(Oak).Tube([new(.62f, .95f, .12f), new(.3f, .93f, .22f)], _ => .017f, 8);
            b.Part(Pale).Box(new(0, 1.62f, -.34f), new(1.9f, .05f, .26f)); for (int i = 0; i < 6; ++i) b.Part(i % 2 == 0 ? Clay : Brass).Lathe(new(-.8f + i * .31f, 1.645f, -.34f), Up(new(.06f, 0), new(.085f, .05f + i % 3 * .03f), new(.05f, .17f + i % 3 * .05f), new(.055f, .19f + i % 3 * .05f)), 14); b.Place = Matrix4x4.Identity;
            // The bed
            b.Place = At(Bed - Room); b.Part(Oak).RoundBox(new(0, .28f, 0), new(2.2f, .22f, 1.05f), .05f, 3).RoundBox(new(-1.1f, .5f, 0), new(.12f, .95f, 1.1f), .05f, 3).RoundBox(new(1.1f, .4f, 0), new(.12f, .7f, 1.1f), .05f, 3); b.Part(Linen).RoundBox(new(0, .47f, 0), new(2, .2f, .95f), .09f, 5).RoundBox(new(-.78f, .62f, 0), new(.42f, .16f, .7f), .08f, 5); b.Part(Wool).RoundBox(new(.3f, .53f, 0), new(1.45f, .17f, 1.03f), .08f, 5); b.Place = Matrix4x4.Identity;
        });
        World.Show(inside, null, Room + new Vector3(0, .02f, 0), body: BodyKind.Static).Name = "Inside";
        Fx.Fire(Hearth + new Vector3(.35f, .3f, 0), .7f, false); Fx.SmokeColumn(Land.Ground.On(-3.2f, 20.4f, .7f), .3f, new(.6f, .6f, .63f, .4f)); World.Show(Pipe.Value, null, Land.Ground.On(-3.2f, 20.4f, -.6f)).Name = "Chimney";
        World.Lamp(Room + new Vector3(1.2f, 2.2f, -.4f), new(1, .78f, .52f), 9, 9, true); Hang(Room + new Vector3(1.2f, 2.2f, -.4f)); World.Lamp(Door + new Vector3(1.75f, 2.35f, -.55f), new(1, .76f, .5f), 14, 11, true); Hang(Door + new Vector3(1.75f, 2.35f, -.55f));
    }
    static readonly Material Glass = new(new Color(.2f, .12f, .05f), .2f) { Glow = new(1, .60f, .25f), GlowPower = 26 };
    static readonly Lazy<Mesh> Pipe = new(() => Mesh.Build(b => b.Part(Stone).Cylinder(new(0, .6f, 0), .42f, .34f, 1.7f, 14).Cylinder(new(0, 1.5f, 0), .42f, .42f, .14f, 14)));
    // The lamp is inside, so the lantern itself must not stand in its light
    static void Hang(Vector3 at) { var n = World.Show(Lantern.Value, null, at); n.Name = "Lantern"; n.Get<MeshView>()!.Shadows = false; }
    /// <summary>A lantern that hangs from a ring. Its flame is at the origin.</summary>
    public static readonly Lazy<Mesh> Lantern = new(() => Mesh.Build(b =>
    {
        b.Part(Glass).Cylinder(default, .062f, .062f, .13f, 12); b.Part(Iron).Cylinder(new(0, -.08f, 0), .085f, .085f, .03f, 14).Cylinder(new(0, .085f, 0), .085f, .05f, .04f, 14).Cylinder(new(0, .12f, 0), .03f, .03f, .04f, 8); for (int i = 0; i < 4; ++i) { var p = Maths.Around(45 + i * 90) * .074f; b.Box(p, new(.009f, .16f, .009f)); }
        b.Tube([.. Enumerable.Range(0, 13).Select(i => { float a = i / 12f * MathF.PI; return new Vector3(MathF.Cos(a) * .045f, .13f + MathF.Sin(a) * .07f, 0); })], _ => .005f, 6);
    }));

    /// <summary>The furnace: a riveted drum between stone ribs, with a round window and a socket for every ember.</summary>
    public static Node Furnace(Vector3 at)
    {
        var n = World.Show(Mesh.Build(b =>
        {
            b.Part(Stone).Cylinder(new(0, .1f, 0), 3.1f, 2.9f, .7f, 28).Cylinder(new(0, .55f, 0), 2.6f, 2.5f, .3f, 28);
            b.Part(Iron).Lathe(new(0, .6f, 0), Up(new(1.75f, 0), new(1.95f, .15f), new(2.0f, 1), new(2.0f, 2.6f), new(1.8f, 3.3f), new(1.2f, 3.9f), new(.62f, 4.15f), new(.55f, 7.5f)), 40);
            foreach (float y in (float[])[1.1f, 2.3f, 3.2f]) b.Torus(new(0, y, 0), 2.02f, .07f, 40); b.Part(Brass); for (int i = 0; i < 40; ++i) foreach (float y in (float[])[1.1f, 3.2f]) b.Ball(Maths.Around(i * 9) * 2.09f + new Vector3(0, y, 0), .035f, 6);
            b.Part(Stone); for (int i = 0; i < 6; ++i) { b.Place = At(default, 0, 30 + i * 60); b.Box(new(0, 1.7f, 2.15f), new(.55f, 3, .62f)).Box(new(0, 3.35f, 2), new(.7f, .3f, .9f)); } b.Place = Matrix4x4.Identity;
            Vector3[] R(float r, float z) => Ring(r, 2.25f, z); Bands(b.Part(Brass), R(1, 1.8f), R(.98f, 2.2f), R(.78f, 2.2f), R(.78f, 1.9f)); b.Part(Iron); for (int i = -2; i <= 2; ++i) b.Box(new(i * .28f, 2.25f, 2.1f), new(.05f, MathF.Sqrt(.62f - i * i * .078f) * 2, .05f));
            Bands(b.Part(Fire), R(.8f, 2.02f), R(.01f, 2.02f));
            b.Part(Iron).Box(new(0, .95f, 2.6f), new(2.3f, .12f, .55f)).Box(new(0, .7f, 2.55f), new(2.1f, .5f, .4f)); b.Part(Brass); for (int i = 0; i < 5; ++i) b.Torus(new(-.88f + i * .44f, 1.02f, 2.62f), .14f, .03f, 20);
        }), null, at, default, BodyKind.Static); n.Name = "Furnace"; return n;
    }
    /// <summary>Where an ember sits in the furnace.</summary>
    public static Vector3 Socket(Node furnace, int i) => furnace.ToWorld(new(-.88f + i * .44f, 1.09f, 2.62f));
}
