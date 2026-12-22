/// <summary>Everything held in hands. Built from code, barrels along +Z, the origin at the pistol grip.</summary>
static class Arms
{
    /// <summary>A carbine in both hands of a figure, held low.</summary>
    public static Node Carry(Node who)
    {
        var arm = who.Spawn("Carbine", Guard.Low); arm.LocalRotation = Guard.Slung; arm.Add<MeshView>(v => v.Mesh = Carbine.Value); arm.Spawn("Magazine").Add<MeshView>(v => v.Mesh = Magazine.Value);
        who.Add<Grip>(g => { g.Item = arm; g.Right = PistolGrip; g.Left = CarbineHand; }); return arm;
    }
    /// <summary>A finish from Shaders/Weapon.hlsl: how much metal is under it, how worn and how dusty it is.</summary>
    static Material Finish(string name, Color color, float roughness, float metal, float wear, float dust) => new Material(color, roughness) { Surface = "Weapon", Name = name }.With(0, new Vector4(metal, wear, dust, 0));
    static readonly Material Black = Finish("Black metal", new(.205f, .21f, .22f), .5f, 1, .8f, .5f), Rubber = Finish("Grip", new(.17f, .17f, .175f), .8f, 0, .3f, .9f), Steel = Finish("Steel", new(.52f, .52f, .53f), .4f, 1, .9f, .2f),
        Tan = Finish("Tan plastic", new(.60f, .49f, .355f), .62f, 0, .55f, .6f), Green = Finish("Green paint", new(.33f, .36f, .25f), .6f, 1, .8f, .7f), Glass = new(new Color(.10f, .16f, .17f, .22f), .04f) { Blend = Blend.Alpha, Name = "Glass" },
        Red = new(Color.Black, 1) { Glow = new(1, .04f, .02f), GlowPower = 12 }, Brass = new(new Color(.72f, .53f, .25f), .3f, 1);
    static Matrix4x4 At(Vector3 p, float pitch = 0, float yaw = 0, float roll = 0) => Matrix4x4.CreateFromQuaternion(Maths.Angles(pitch, yaw, roll)) * Matrix4x4.CreateTranslation(p);
    static MeshBuilder Slab(this MeshBuilder b, Vector3 at, Vector3 size, float round = .004f) => b.RoundBox(at, size, round, 2);
    /// <summary>A round rod along +Z that starts at a point.</summary>
    static MeshBuilder Rod(this MeshBuilder b, Vector3 from, float length, float radius, float end = -1, int sides = 20) { var keep = b.Place; b.Place = At(from + Vector3.UnitZ * length / 2, 90) * keep; b.Cylinder(default, radius, end < 0 ? radius : end, length, sides); b.Place = keep; return b; }
    /// <summary>A side view in the YZ plane, cut from a plate as thick as it is wide.</summary>
    static MeshBuilder Side(this MeshBuilder b, float wide, params (float z, float y)[] outline)
    {
        var keep = b.Place; b.Place = Matrix4x4.CreateRotationY(-MathF.PI / 2) * Matrix4x4.CreateTranslation(wide / 2, 0, 0) * keep; // local x runs along +Z
        var p = outline.Select(o => new Vector2(o.z, o.y)).ToList(); float area = 0; for (int i = 0; i < p.Count; ++i) { var (a, c) = (p[i], p[(i + 1) % p.Count]); area += a.X * c.Y - c.X * a.Y; } if (area < 0) p.Reverse();
        b.Extrude(p, wide); b.Place = keep; return b;
    }

    /// <summary>Height of the line through the sight above the grip.</summary>
    public const float SightLine = .1335f;
    public static readonly Vector3 CarbineEnd = new(0, .064f, .585f), LauncherEnd = new(0, .052f, .47f);
    /// <summary>Where hands go: the pistol grip that both have, the handguard or the handle in front, and a magazine.</summary>
    public static readonly Hold PistolGrip = new(new(0, -.044f, -.012f), new(0, .97f, .24f), new(1, 0, -.35f), .0185f) { Finger = new(.003f, -.012f, .047f) }, CarbineHand = new(new(0, .064f, .27f), new(-.68f, 0, .73f), new(-.6f, -.8f, 0), .029f),
        LauncherHand = new(new(0, .008f, .285f), new(0, 1, .1f), new(-.9f, 0, -.45f), .016f), MagazineHand = new(new(0, -.095f, .115f), new(0, 1, .1f), new(-1, 0, -.2f), .022f);
    public static readonly Lazy<Mesh> Carbine = new(() => Mesh.Build(b =>
    {
        b.Part(Black).Slab(new(0, .064f, .045f), new(.042f, .05f, .23f), .006f); // upper
        b.Side(.036f, (-.075f, .046f), (.155f, .046f), (.155f, .012f), (.135f, -.022f), (.075f, -.022f), (.07f, .004f), (-.02f, .006f), (-.045f, .012f), (-.075f, .02f)); // lower
        b.Side(.013f, (.074f, .004f), (.066f, -.024f), (.058f, -.032f), (.02f, -.031f), (.013f, -.024f), (.016f, -.02f), (.022f, -.026f), (.056f, -.027f), (.061f, -.021f), (.067f, .004f)); // guard
        b.Side(.006f, (.046f, .004f), (.043f, -.014f), (.034f, -.022f), (.036f, -.012f), (.038f, .004f));
        b.Slab(new(.0225f, .07f, .035f), new(.003f, .018f, .062f), .001f).Rod(new(.021f, .058f, -.035f), .028f, .006f); // port, assist
        b.Slab(new(0, .088f, -.082f), new(.05f, .008f, .018f), .002f).Slab(new(-.024f, .03f, .11f), new(.006f, .01f, .016f), .002f).Slab(new(.021f, .02f, .006f), new(.004f, .006f, .02f), .001f);
        b.Slab(new(0, .0925f, .165f), new(.0212f, .007f, .47f), .001f); for (int i = 0; i < 44; ++i) b.Box(new(0, .098f, -.062f + i * .0104f), new(.0212f, .0055f, .0052f));
        // Handguard: eight flats with cuts, rails at the sides
        b.Part(Tan); var ring = Enumerable.Range(0, 8).Select(i => { float a = (i + .5f) / 8 * MathF.Tau; return new Vector2(MathF.Cos(a) * .0265f, MathF.Sin(a) * .0265f); }).ToList(); b.Place = At(new(0, .064f, .162f)); b.Extrude(ring, .235f); b.Place = Matrix4x4.Identity;
        b.Part(Rubber); for (int s = -1; s <= 1; s += 2) for (int i = 0; i < 5; ++i) b.Slab(new(s * .0246f, .064f, .19f + i * .044f), new(.003f, .011f, .03f), .0012f); for (int i = 0; i < 5; ++i) b.Slab(new(0, .0392f, .19f + i * .044f), new(.011f, .003f, .03f), .0012f);
        b.Part(Black).Rod(new(0, .064f, .397f), .095f, .0095f).Rod(new(0, .064f, .49f), .02f, .0125f).Rod(new(0, .064f, .51f), .066f, .0138f, .0128f); // barrel and brake
        b.Part(Rubber); for (int i = 0; i < 3; ++i) b.Slab(new(0, .064f, .525f + i * .017f), new(.029f, .0085f, .0085f), .001f);
        b.Part(Black).Slab(new(0, .103f, .375f), new(.016f, .02f, .014f), .003f).Slab(new(0, .1f, -.045f), new(.024f, .016f, .02f), .003f); // folded irons
        // Grip, magazine, stock
        b.Part(Tan); b.Side(.031f, (-.012f, .012f), (.026f, .01f), (.018f, -.02f), (.008f, -.052f), (-.004f, -.092f), (-.042f, -.09f), (-.045f, -.082f), (-.032f, -.04f), (-.028f, -.012f), (-.034f, .008f));
        b.Part(Rubber); for (int i = 0; i < 6; ++i) { b.Place = At(new(0, -.022f - i * .0115f, -.012f - i * .0032f), -15); b.Slab(default, new(.0335f, .004f, .034f), .0014f); } b.Place = Matrix4x4.Identity;
        b.Part(Black).Rod(new(0, .058f, -.25f), .18f, .0145f);
        b.Part(Tan).Side(.034f, (-.135f, .078f), (-.27f, .082f), (-.292f, .08f), (-.295f, -.038f), (-.288f, -.046f), (-.272f, -.044f), (-.205f, .018f), (-.14f, .036f));
        b.Slab(new(0, .078f, -.205f), new(.042f, .02f, .125f), .008f); b.Part(Rubber).Slab(new(0, .018f, -.297f), new(.034f, .118f, .014f), .005f);
        b.Part(Black).Slab(new(0, .034f, .345f), new(.02f, .014f, .026f), .004f); // hand stop
        // Sight: a hood with a pane and a dot in it
        b.Part(Black).Slab(new(0, .1055f, .062f), new(.03f, .012f, .062f), .003f).Slab(new(0, .1575f, .062f), new(.046f, .005f, .048f), .002f); for (int s = -1; s <= 1; s += 2) b.Slab(new(s * .0215f, .133f, .062f), new(.0045f, .049f, .048f), .0018f);
        b.Slab(new(.03f, .118f, .062f), new(.014f, .016f, .02f), .004f); b.Part(Glass).Box(new(0, .1335f, .074f), new(.039f, .044f, .0012f)); b.Part(Red).Ball(new(0, SightLine, .0735f), .0009f, 8);
        // Lamp and laser at the side
        b.Part(Black).Rod(new(.034f, .07f, .30f), .075f, .0115f).Rod(new(.034f, .07f, .372f), .02f, .0145f); b.Part(Steel).Rod(new(.034f, .07f, .391f), .002f, .012f);
    }));
    /// <summary>Sits in the carbine at the same origin, and comes out to reload.</summary>
    public static readonly Lazy<Mesh> Magazine = new(() => Mesh.Build(b =>
    {
        b.Part(Tan); for (int i = 0; i < 7; ++i) { float a = i * 2.6f; b.Place = At(new(0, -.012f - i * .0235f, .105f + i * i * .0011f), -a - 4); b.Slab(default, new(.0245f, .0252f, .061f), .003f); if (i > 1) b.Slab(new(0, 0, 0), new(.0268f, .005f, .056f), .0012f); } b.Place = Matrix4x4.Identity;
    }));
    public static readonly Lazy<Mesh> Launcher = new(() => Mesh.Build(b =>
    {
        b.Part(Black).Slab(new(0, .05f, -.02f), new(.044f, .075f, .06f), .01f).Slab(new(0, .1f, .06f), new(.026f, .016f, .25f), .004f).Slab(new(0, .05f, .148f), new(.06f, .09f, .02f), .012f);
        b.Part(Green).Rod(new(0, .052f, .015f), .118f, .062f, -1, 36); b.Part(Black); for (int i = 0; i < 6; ++i) { float a = i / 6f * MathF.Tau; var o = new Vector3(MathF.Cos(a) * .0385f, .052f + MathF.Sin(a) * .0385f, 0); b.Rod(o + new Vector3(0, 0, .012f), .124f, .0185f); }
        b.Part(Rubber); for (int i = 0; i < 6; ++i) { float a = (i + .5f) / 6f * MathF.Tau; b.Rod(new(MathF.Cos(a) * .064f, .052f + MathF.Sin(a) * .064f, .02f), .108f, .009f, -1, 10); }
        b.Part(Black).Rod(new(0, .0905f, .155f), .29f, .0255f, -1, 28).Rod(new(0, .0905f, .43f), .02f, .029f, -1, 28); b.Part(Rubber).Rod(new(0, .0905f, .4465f), .004f, .0205f);
        b.Part(Green).Rod(new(0, .0905f, .2f), .16f, .031f, .030f, 24); for (int i = 0; i < 26; ++i) b.Part(Black).Box(new(0, .1125f, -.05f + i * .0095f), new(.021f, .006f, .0048f));
        b.Part(Rubber).Side(.033f, (-.012f, .02f), (.026f, .012f), (.018f, -.02f), (.006f, -.056f), (-.004f, -.092f), (-.042f, -.09f), (-.032f, -.04f), (-.034f, .02f)); b.Side(.012f, (.074f, .012f), (.066f, -.024f), (.058f, -.032f), (.02f, -.031f), (.013f, -.024f), (.056f, -.026f), (.066f, .012f));
        b.Part(Black).Slab(new(0, .078f, -.15f), new(.03f, .018f, .22f), .005f); b.Part(Green).Side(.036f, (-.2f, .088f), (-.292f, .09f), (-.296f, -.04f), (-.268f, -.042f), (-.235f, .03f), (-.2f, .05f)); b.Part(Rubber).Slab(new(0, .024f, -.3f), new(.036f, .128f, .016f), .006f);
        b.Place = At(new(0, .012f, .285f), -6); b.Capsule(default, .016f, .1f, 14); b.Place = Matrix4x4.Identity;
        b.Part(Black).Slab(new(0, .124f, .06f), new(.028f, .012f, .05f), .003f); foreach (int s in (int[])[-1, 1]) b.Slab(new(s * .015f, .145f, .06f), new(.004f, .04f, .03f), .0015f); b.Slab(new(0, .1655f, .06f), new(.034f, .004f, .03f), .0015f); b.Part(Red).Ball(new(0, .146f, .066f), .0007f, 8); b.Part(Glass).Box(new(0, .145f, .068f), new(.027f, .038f, .001f));
    }));
    /// <summary>The line through the sight of the launcher.</summary>
    public const float LauncherSight = .146f;
    public static readonly Lazy<Mesh> Shell = new(() => Mesh.Build(b => { b.Detail = false; b.Part(Brass).Rod(new(0, 0, -.045f), .05f, .02f, -1, 16); b.Part(Green).Rod(new(0, 0, .005f), .03f, .019f, .012f, 16).Ball(new(0, 0, .035f), .012f, 10); }));
    /// <summary>A block of something that wants to be glued to a wall.</summary>
    public static readonly Lazy<Mesh> Charge = new(() => Mesh.Build(b =>
    {
        b.Part(Green).Slab(new(0, 0, .035f), new(.2f, .28f, .07f), .012f); b.Part(Rubber); foreach (int s in (int[])[-1, 1]) b.Slab(new(0, s * .075f, .037f), new(.208f, .026f, .078f), .004f);
        b.Part(Black).Slab(new(0, .0f, .076f), new(.1f, .075f, .022f), .005f).Rod(new(.034f, .024f, .08f), .012f, .006f); b.Tube([new(-.035f, .03f, .08f), new(-.036f, .1f, .085f), new(-.04f, .17f, .083f)], _ => .0022f, 6);
        b.Part(new(new Color(.7f, .14f, .1f), .5f)).Tube([new(.02f, -.03f, .085f), new(.05f, -.08f, .092f), new(.075f, -.12f, .06f)], _ => .003f, 6); b.Part(new(new Color(.85f, .75f, .2f), .5f)).Tube([new(.01f, -.03f, .085f), new(.02f, -.09f, .1f), new(.055f, -.12f, .06f)], _ => .003f, 6);
    }));
    public static readonly Material Led = new(Color.Black, 1) { Glow = new(1, .05f, .03f), GlowPower = 60 };
    public static readonly Lazy<Mesh> Grenade = new(() => Mesh.Build(b => { b.Part(Green).Lathe(default, [new(0, .045f), new(.018f, .043f), new(.03f, .028f), new(.033f, 0), new(.03f, -.028f), new(.018f, -.043f), new(0, -.045f)], 18); b.Part(Steel).Cylinder(new(0, .052f, 0), .012f, .011f, .02f, 12).Box(new(.014f, .03f, 0), new(.005f, .062f, .013f)); b.Place = At(new(-.018f, .055f, 0), 90); b.Torus(default, .012f, .0014f, 14); }));
}
