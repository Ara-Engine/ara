/// <summary>The shapes of everything that flies here. Hulls are skins over a few outlines, so a ship is a dozen lines.</summary>
static class Yard
{
    public static readonly Color Blue = "#4fb4ff", Red = "#ff4a26", Gold = "#ffb648";
    static Material Hull(Color color, float plate, float windows = 0, float soot = .5f, float seed = 0, Color? paint = null, float share = 0, Color? light = null, float power = 0) => new Material(color, .5f, .25f) { Surface = "Hull" }
        .With(0, new Vector4(plate, windows + .0001f, soot, seed)).With(1, (paint ?? Color.White).Linear with { W = share }).With(2, light is { } l ? l.Linear with { W = power } : new Vector4(0, 0, 0, power));
    static Material Glow(Color color, float power) => new(Color.Black, 1) { Glow = color, GlowPower = power };
    static readonly Material iron = new("#2b2d31", .45f, .85f), dark = new("#0c0d0f", .8f, .3f), canopy = new("#4a3416", .07f, 1), smoke = new("#170807", .06f, 1);

    /// <summary>A cross section with cut corners: half width, half height, and how much of the width the roof keeps.</summary>
    static Vector3[] Ring(float z, float w, float h, float y = 0, float x = 0, float roof = .5f, float floor = .6f, float side = .35f)
        => [new(x + w * roof, y + h, z), new(x + w, y + h * side, z), new(x + w, y - h * side, z), new(x + w * floor, y - h, z), new(x - w * floor, y - h, z), new(x - w, y - h * side, z), new(x - w, y + h * side, z), new(x - w * roof, y + h, z)];
    /// <summary>A section through a wing: where it is, which way it is thick, its front and back edge.</summary>
    static Vector3[] Wing(Vector3 at, Vector3 up, float front, float back, float thick)
    {
        float c = front - back; Vector3 P(float z, float t) => at + new Vector3(0, 0, z) + up * t;
        return [P(front, 0), P(front - c * .22f, thick), P(back + c * .16f, thick), P(back, 0), P(back + c * .16f, -thick), P(front - c * .22f, -thick)];
    }
    static void Barrel(MeshBuilder b, Vector3 from, float length, float radius, float tip, int sides = 10) { b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(from + new Vector3(0, 0, length / 2)); b.Cylinder(default, radius, tip, length, sides); b.Place = Matrix4x4.Identity; }
    static void Nozzle(MeshBuilder b, Vector3 at, float radius, Color fire, Material metal)
    {
        b.Part(metal); b.Place = Matrix4x4.CreateRotationX(-MathF.PI / 2) * Matrix4x4.CreateTranslation(at); // the profile's height runs backwards
        b.Lathe(default, [new(radius * .8f, radius * .75f), new(radius, radius * .8f), new(radius * 1.12f, radius * .1f), new(radius * 1.05f, -radius * .7f), new(radius * .7f, -radius * .8f)], 20);
        b.Part(dark); b.Lathe(default, [new(radius * .45f, -radius * .3f), new(radius * .8f, radius * .75f)], 20);
        b.Part(Glow(fire, 26)); b.Lathe(default, [new(0, -radius * .25f), new(radius * .5f, -radius * .3f)], 16); b.Place = Matrix4x4.Identity;
    }

    // ---- small ships, about 13 metres long. Engines and guns are where the crew expects them
    public static readonly Vector3[] KestrelGuns = [new(5.1f, -.5f, 1.6f), new(-5.1f, -.5f, 1.6f)], KestrelJets = [new(1.8f, .02f, -5.9f), new(-1.8f, .02f, -5.9f)];
    public static Mesh Kestrel => field ??= Mesh.Build(b =>
    {
        b.Detail = false; var hull = Hull("#c9cdd2", 1.5f, soot: .55f, seed: 2, paint: "#8f969f", share: .22f); var blue = Hull("#1f5f9e", 1.1f, soot: .5f, seed: 5); var under = Hull("#4d535b", 1.1f, soot: .5f, seed: 9);
        b.Part(hull); b.Loft(Ring(7.4f, .1f, .07f, -.32f), Ring(6.2f, .36f, .2f, -.28f), Ring(3.4f, .78f, .5f, -.12f), Ring(.4f, 1.02f, .78f, .04f), Ring(-2.4f, 1.1f, .92f, .14f), Ring(-4.6f, .92f, .74f, .16f), Ring(-5.5f, .6f, .42f, .16f));
        b.Loft(Ring(-1.1f, .3f, .26f, .95f), Ring(-1.9f, .46f, .38f, .98f), Ring(-4.2f, .36f, .3f, .92f), Ring(-5.6f, .12f, .1f, .8f));                                  // spine behind the seat
        b.Part(canopy); b.Loft(Ring(3.9f, .1f, .04f, .33f), Ring(2.9f, .42f, .26f, .46f, roof: .4f), Ring(1.2f, .56f, .52f, .66f, roof: .45f), Ring(-.4f, .5f, .48f, .82f, roof: .5f), Ring(-1.3f, .3f, .26f, .96f));
        foreach (float s in (float[])[1, -1])
        {
            b.Part(hull); b.Loft(Ring(2.3f, .5f, .5f, .02f, s * 1.72f, .8f, .8f, .7f), Ring(1.7f, .62f, .62f, .02f, s * 1.76f, .7f, .7f, .6f), Ring(-2.6f, .72f, .7f, .02f, s * 1.8f), Ring(-5, .58f, .58f, .02f, s * 1.8f, .6f, .6f, .5f));
            b.Part(dark); b.Loft(Ring(2.31f, .42f, .42f, .02f, s * 1.72f, .8f, .8f, .7f), Ring(2.2f, .42f, .42f, .02f, s * 1.72f, .8f, .8f, .7f));                       // air is useless here, but it looks right
            b.Part(under); b.Loft(Wing(new(s * 2.2f, -.06f, 0), Vector3.UnitY, .9f, -4.5f, .19f), Wing(new(s * 4.1f, -.34f, 0), Vector3.UnitY, -.9f, -4.9f, .13f));
            b.Part(blue); b.Loft(Wing(new(s * 4.1f, -.34f, 0), Vector3.UnitY, -.9f, -4.9f, .13f), Wing(new(s * 4.9f, -.46f, 0), Vector3.UnitY, -1.6f, -5.1f, .11f));
            b.Part(hull); b.Loft(Wing(new(s * 4.9f, -.46f, 0), Vector3.UnitY, -1.6f, -5.1f, .11f), Wing(new(s * 6.3f, -.68f, 0), Vector3.UnitY, -3.3f, -5.6f, .05f));
            var lean = Vector3.Normalize(new Vector3(1, -s * .38f, 0)); b.Loft(Wing(new(s * 1.7f, .55f, 0), lean, -2.7f, -5.2f, .1f), Wing(new(s * 2.35f, 1.9f, 0), lean, -4.1f, -5.9f, .06f)); b.Part(blue); b.Loft(Wing(new(s * 2.35f, 1.9f, 0), lean, -4.1f, -5.9f, .06f), Wing(new(s * 2.55f, 2.3f, 0), lean, -4.5f, -6.1f, .03f));
            b.Part(iron); Barrel(b, new(s * 5.1f, -.5f, -3.4f), 2.6f, .17f, .15f); Barrel(b, new(s * 5.1f, -.5f, -.8f), 2.4f, .07f, .05f, 8); b.Box(new(s * .7f, -.62f, .6f), new(.26f, .24f, 2.6f));
            Nozzle(b, new(s * 1.8f, .02f, -5.2f), .56f, "#7fc4ff", iron);
            b.Part(Glow(s > 0 ? "#30ff70" : "#ff3030", 30)); b.Ball(new(s * 6.3f, -.68f, -3.6f), .07f, 8);
        }
    });

    public static readonly Vector3[] ViperGuns = [new(.55f, -.35f, 4.4f), new(-.55f, -.35f, 4.4f)], ViperJets = [new(0, 0, -4.4f)];
    public static Mesh Viper => field ??= Mesh.Build(b =>
    {
        b.Detail = false; var hull = Hull("#3a3532", 1.3f, soot: .7f, seed: 21, paint: "#54301f", share: .2f); var red = Hull("#8e2413", .9f, soot: .6f, seed: 24);
        b.Part(hull); b.Loft(Ring(6, .08f, .08f, -.1f), Ring(4.2f, .5f, .4f, -.05f, roof: .3f), Ring(1.6f, .95f, .8f, roof: .4f), Ring(-1.4f, 1.15f, 1, roof: .5f), Ring(-3.8f, .8f, .8f, roof: .6f)); b.Part(smoke); b.Loft(Ring(4, .16f, .05f, .38f), Ring(2.6f, .34f, .2f, .66f, roof: .3f), Ring(.8f, .3f, .24f, .86f, roof: .3f), Ring(-.4f, .1f, .08f, .95f));
        for (int i = 0; i < 3; ++i)
        {
            float a = MathF.Tau * i / 3 + MathF.PI / 2; var way = new Vector3(MathF.Cos(a), MathF.Sin(a), 0); var up = new Vector3(-way.Y, way.X, 0);
            b.Part(hull); b.Loft(Wing(way * .8f, up, 1.4f, -3.6f, .22f), Wing(way * 2.7f, up, .9f, -2.6f, .15f)); b.Loft(Wing(way * 3.3f, up, 1.1f, -1.8f, .12f), Wing(way * 5.4f, up, 3.9f, 1.6f, .04f));
            b.Part(red); b.Loft(Wing(way * 2.7f, up, .9f, -2.6f, .15f), Wing(way * 3.3f, up, 1.1f, -1.8f, .12f)); b.Part(Glow(Red, 5)); b.Loft(Wing(way * 1.3f + new Vector3(0, 0, -2.9f), up, .4f, -.3f, .24f), Wing(way * 2.3f + new Vector3(0, 0, -2.4f), up, .3f, -.2f, .19f));
        }
        b.Part(iron); foreach (var g in ViperGuns) Barrel(b, g - new Vector3(0, 0, 3), 3, .1f, .07f, 8); Nozzle(b, new(0, 0, -3.7f), .78f, "#ff7a3c", iron);
    });

    public static readonly Vector3[] MaulJets = [new(3.4f, 0, -11.2f), new(-3.4f, 0, -11.2f), new(0, .9f, -9.6f)];
    public static Mesh Maul => field ??= Mesh.Build(b =>
    {
        b.Detail = false; var hull = Hull("#46403b", 2.2f, soot: .7f, seed: 31, paint: "#6a3a22", share: .25f); var red = Hull("#8e2413", 1.6f, soot: .6f, seed: 34);
        b.Part(hull); b.Loft(Ring(9, .7f, .5f, .6f), Ring(6.5f, 1.7f, 1.3f, .6f), Ring(-2, 2.1f, 1.8f, .7f), Ring(-9, 1.5f, 1.3f, .9f)); b.Part(smoke); b.Loft(Ring(8.4f, .5f, .1f, 1.15f), Ring(6.6f, .9f, .4f, 1.75f, roof: .4f), Ring(4.6f, .6f, .2f, 2.2f));
        foreach (float s in (float[])[1, -1])
        {
            b.Part(hull); b.Loft(Ring(7, .8f, .9f, 0, s * 3.4f), Ring(5.6f, 1.4f, 1.5f, 0, s * 3.4f), Ring(-8, 1.5f, 1.6f, 0, s * 3.4f), Ring(-10.4f, 1.1f, 1.2f, 0, s * 3.4f)); b.Part(red); b.Loft(Ring(1.4f, 1.62f, 1.72f, 0, s * 3.4f), Ring(-1.4f, 1.62f, 1.72f, 0, s * 3.4f));
            b.Part(hull); b.Loft(Wing(new(s * 4.6f, .2f, 0), Vector3.UnitY, 1, -7.5f, .4f), Wing(new(s * 9.5f, 1.4f, 0), Vector3.UnitY, -4, -8.6f, .12f)); b.Part(iron); Barrel(b, new(s * 1.3f, -1.5f, -3), 7.5f, .62f, .5f, 14); Nozzle(b, new(s * 3.4f, 0, -10.2f), 1.15f, "#ff7a3c", iron);
        }
        Nozzle(b, new(0, .9f, -8.8f), 1.1f, "#ff7a3c", iron);
    });

    /// <summary>What a gun turret turns: a housing with two barrels. Its foot is part of the hull.</summary>
    public static Mesh Turret(bool ours) => ours ? turrets ??= Gunhouse(true) : raiderTurrets ??= Gunhouse(false);
    static Mesh Gunhouse(bool ours) => Mesh.Build(b =>
    {
        b.Detail = false; b.Part(Hull(ours ? "#a9afb6" : "#3f3935", 1.6f, soot: .6f, seed: 41)); b.Loft(Ring(3, 1.6f, .6f, 1.5f), Ring(1.4f, 2.4f, 1.3f, 1.6f), Ring(-2, 2.5f, 1.5f, 1.7f), Ring(-3.4f, 1.7f, 1, 1.6f));
        b.Part(iron); b.Cylinder(new(0, .2f, 0), 2.6f, 2.2f, .9f, 20); foreach (float s in (float[])[.95f, -.95f]) { Barrel(b, new(s, 1.7f, 2), 2.4f, .42f, .4f); Barrel(b, new(s, 1.7f, 4.4f), 4.6f, .24f, .2f); }
    });
    static Mesh? turrets, raiderTurrets;

    // ---- the big ones. Boxes in many sizes tell the eye how large they are
    static void Clutter(MeshBuilder b, Rng dice, int count, Vector3 low, Vector3 high, float size)
    {
        for (int i = 0; i < count; ++i) { var s = new Vector3(dice.Range(.4f, 1.6f), dice.Range(.25f, 1.1f), dice.Range(.6f, 3.2f)) * size; b.Box(new Vector3(dice.Range(low.X, high.X), dice.Range(low.Y, high.Y), dice.Range(low.Z, high.Z)), s); }
    }
    public static readonly Vector3[] HalcyonGuns = [new(0, 27.5f, 128), new(0, 30.2f, 40), new(52, 13.2f, 70), new(-52, 13.2f, 70), new(52, 13.2f, -60), new(-52, 13.2f, -60)], HalcyonJets = [new(18, 10, -232), new(-18, 10, -232), new(18, -13, -232), new(-18, -13, -232)];
    public static Mesh Halcyon => field ??= Mesh.Build(b =>
    {
        var dice = new Rng(4); var hull = Hull("#a8adb3", 9, .42f, .6f, 51, "#6e757e", .25f); var plain = Hull("#8d939b", 5, .12f, .6f, 55, "#5b626b", .3f); var blue = Hull("#1f5688", 7, .1f, .55f, 57);
        b.Part(hull); b.Loft(Ring(232, 9, 5, -2), Ring(214, 20, 12, -1), Ring(130, 27, 20, 2), Ring(20, 32, 25, 2), Ring(-120, 38, 27, 1), Ring(-188, 36, 25, 0), Ring(-212, 29, 20, 0));
        b.Loft(Ring(150, 9, 4, 22), Ring(136, 13, 6, 22), Ring(-60, 16, 7, 27), Ring(-80, 13, 5, 27));                                  // upper deck
        b.Loft(Ring(110, 11, 5, -19), Ring(90, 16, 8, -22), Ring(-130, 18, 9, -26), Ring(-160, 12, 5, -24));                         // keel
        b.Part(blue); b.Loft(Ring(176, 24.6f, 17.4f, .7f), Ring(168, 25.4f, 18.2f, .9f)); b.Loft(Ring(-134, 39, 27.4f, 1), Ring(-150, 38.6f, 26.9f, 1));
        // The tower, with the bridge at its front
        b.Part(plain); b.Loft(Ring(-84, 12, 8, 36), Ring(-92, 15, 10, 38), Ring(-140, 14, 10, 38), Ring(-154, 9, 7, 36)); b.Loft(Ring(-94, 8, 7, 53), Ring(-100, 11, 9, 54), Ring(-126, 10, 9, 54), Ring(-134, 6, 6, 52)); b.Part(hull); b.Loft(Ring(-91, 13, 2.6f, 64), Ring(-95, 17, 3.6f, 64), Ring(-112, 16, 3.6f, 64), Ring(-118, 10, 2.4f, 64));
        b.Part(Glow("#ffd9a0", 5)); b.Loft(Ring(-90.9f, 11.6f, .8f, 64.2f, roof: .9f, floor: .9f), Ring(-93, 14.6f, .8f, 64.2f, roof: .95f, floor: .95f)); b.Part(iron); foreach (var (x, h) in ((float, float)[])[(-6, 22), (-2.5f, 34), (5, 17)]) b.Cylinder(new(x, 67 + h / 2, -108), .5f, .15f, h, 8);
        foreach (float s in (float[])[1, -1])
        {
            // Hangar pods on struts, lit from within
            b.Part(hull); b.Loft(Ring(118, 13, 11, 0, s * 52), Ring(104, 14.5f, 12.5f, 0, s * 52), Ring(-86, 14.5f, 12.5f, 0, s * 52), Ring(-104, 10, 8, 0, s * 52)); b.Part(blue); b.Loft(Ring(92, 14.9f, 12.9f, 0, s * 52), Ring(84, 14.9f, 12.9f, 0, s * 52));
            b.Part(plain); foreach (float z in (float[])[60, 0, -60]) b.Box(new(s * 36, 0, z), new(18, 7, 17)); b.Part(dark); b.Loft(Ring(118.3f, 10.6f, 8, 0, s * 52, .85f, .85f, .75f), Ring(118.1f, 10.6f, 8, 0, s * 52, .85f, .85f, .75f));
            // The mouth of the hangar: a collar twelve metres deep with lights along its ceiling and floor, and the inner doors at its end
            b.Part(hull); foreach (float y in (float[])[-9.4f, 9.4f]) b.Box(new(s * 52, y, 124), new(26, 2.6f, 13)); foreach (float x in (float[])[-11.7f, 11.7f]) b.Box(new(s * 52 + x, 0, 124), new(2.6f, 16.4f, 13));
            b.Part(plain); for (int i = 0; i < 5; ++i) b.Box(new(s * 52 - 8.4f + i * 4.2f, 0, 118.7f), new(3.9f, 16, .5f)); b.Part(iron); foreach (float y in (float[])[-3.4f, 3.4f]) b.Box(new(s * 52, y, 119.1f), new(20.6f, .7f, .4f)); foreach (float x in (float[])[-9.2f, 9.2f]) b.Box(new(s * 52 + x, -6.6f, 124), new(1.4f, 1.8f, 11));
            b.Part(Glow("#cfe8ff", 12)); foreach (float x in (float[])[-6.5f, 0, 6.5f]) b.Box(new(s * 52 + x, 7.95f, 124), new(.5f, .3f, 9)); b.Part(Glow("#5fb2ff", 14)); for (int i = 0; i < 7; ++i) foreach (float x in (float[])[-3.2f, 3.2f]) b.Box(new(s * 52 + x, -8, 119.5f + i * 1.7f), new(.35f, .2f, .8f)); foreach (float x in (float[])[-13.1f, 13.1f]) b.Box(new(s * 52 + x, 0, 130.6f), new(.4f, 19, .4f));
            b.Part(plain); Clutter(b, dice, 46, new(s * 40, 11, -84), new(s * 63, 13, 98), 3.4f); Clutter(b, dice, 30, new(s * 34, -14, -170), new(s * 40, 16, 0), 4);
        }
        Clutter(b, dice, 90, new(-13, 27, -58), new(13, 34, 130), 3.6f); Clutter(b, dice, 70, new(-22, 20, -200), new(22, 27, -150), 5); Clutter(b, dice, 70, new(-15, -36, -140), new(15, -28, 90), 4.4f);
        b.Part(iron); foreach (var g in HalcyonGuns) b.Cylinder(g - new Vector3(0, .8f, 0), 4, 3.2f, 2.4f, 24); foreach (var j in HalcyonJets) Nozzle(b, j + new Vector3(0, 0, 14), 9.5f, "#8fccff", iron);
    });

    /// <summary>The dreadnought comes in three pieces, because that is how it ends.</summary>
    public static readonly Vector3[] ScourgeGuns = [new(34, 23.2f, 190), new(-34, 23.2f, 190), new(46, 42.2f, 30), new(-46, 42.2f, 30), new(46, -40, 30), new(-46, -40, 30), new(0, 47.2f, -170), new(0, -45, -170)], ScourgeShields = [new(96, 26, 10), new(-96, 26, 10), new(74, -34, -150), new(-74, -34, -150)], ScourgeJets = [new(0, 0, -322), new(42, 0, -312), new(-42, 0, -312)];
    public static readonly Vector3 Reactor = new(0, 50, -48);
    static Material Raider(float seed) => Hull("#3b3531", 11, .3f, .75f, seed, "#4d2a1c", .28f, "#ff7a3a", 2.5f);
    public static Mesh[] Scourge => field ??=
    [
        Mesh.Build(b => // two prongs
        {
            var dice = new Rng(8); var hull = Raider(61); var plain = Hull("#2f2b28", 6, .08f, .7f, 63, "#54301f", .3f, "#ff7a3a", 2.5f);
            foreach (float s in (float[])[1, -1])
            {
                b.Part(hull); b.Loft(Ring(330, 2, 5, 0, s * 25), Ring(296, 9, 13, 0, s * 29), Ring(200, 17, 20, 0, s * 34), Ring(72, 27, 27, 0, s * 38)); b.Part(plain); b.Loft(Ring(270, 5, 4, 16, s * 31), Ring(250, 9, 7, 18, s * 32), Ring(110, 13, 8, 25, s * 36), Ring(74, 9, 5, 26, s * 37)); Clutter(b, dice, 50, new(s * 24, 18, 90), new(s * 44, 26, 240), 4);
                b.Part(Glow(Red, 4)); b.Box(new(s * 13.5f, 0, 190), new(1.2f, 3, 190)); b.Part(iron); b.Cylinder(new(s * 34, 21.6f, 190), 4.4f, 3.4f, 3.4f, 24); for (int i = 0; i < 6; ++i) b.Box(new(s * 17, 0, 100 + i * 32), new(9, 14, 5));
            }
        }),
        Mesh.Build(b => // the middle, with the reactor in a well on its back
        {
            var dice = new Rng(9); var hull = Raider(71); var plain = Hull("#2f2b28", 6, .08f, .7f, 73, "#54301f", .3f, "#ff7a3a", 2.5f); var red = Hull("#7d2212", 9, .05f, .6f, 75);
            b.Part(hull); b.Loft(Ring(96, 52, 24), Ring(64, 74, 34), Ring(-70, 82, 38), Ring(-112, 70, 34)); b.Part(red); b.Loft(Ring(40, 77.5f, 35.8f), Ring(26, 78.6f, 36.4f)); b.Loft(Ring(-78, 82, 38), Ring(-90, 78, 37));
            b.Part(plain); foreach (float s in (float[])[1, -1]) { b.Loft(Ring(74, 16, 5, 36, s * 46), Ring(52, 21, 8, 36, s * 48), Ring(-64, 22, 8, 38, s * 50), Ring(-92, 15, 5, 36, s * 47)); b.Loft(Ring(74, 16, 5, -34, s * 46), Ring(52, 21, 8, -34, s * 48), Ring(-64, 22, 8, -36, s * 50), Ring(-92, 15, 5, -34, s * 47)); b.Loft(Wing(new(s * 70, 4, 10), Vector3.UnitY, 60, -60, 9), Wing(new(s * 96, 18, 10), Vector3.UnitY, 18, -18, 5)); Clutter(b, dice, 60, new(s * 30, 40, -86), new(s * 66, 46, 66), 5); Clutter(b, dice, 50, new(s * 20, -46, -86), new(s * 66, -38, 66), 5); }
            // Ribs around the reactor
            b.Part(plain); b.Loft(Ring(8, 20, 5, 40), Ring(-2, 24, 9, 41), Ring(-94, 24, 9, 41), Ring(-104, 20, 5, 40)); b.Part(iron); b.Cylinder(Reactor + new Vector3(0, 1.5f, 0), 21, 18, 7, 32); for (int i = 0; i < 8; ++i) { float a = i * MathF.Tau / 8; b.Place = Matrix4x4.CreateRotationY(a) * Matrix4x4.CreateTranslation(Reactor); b.Box(new(17.5f, 7, 0), new(5, 14, 3.4f)); } b.Place = Matrix4x4.Identity;
            foreach (var g in ScourgeGuns[2..6]) b.Cylinder(g - new Vector3(0, MathF.Sign(g.Y) * 1.6f, 0), g.Y > 0 ? 4.4f : 3.4f, g.Y > 0 ? 3.4f : 4.4f, 3.4f, 24);
        }),
        Mesh.Build(b => // engines
        {
            var dice = new Rng(10); var hull = Raider(81); var plain = Hull("#2f2b28", 6, .08f, .7f, 83, "#54301f", .3f, "#ff7a3a", 2.5f);
            b.Part(hull); b.Loft(Ring(-96, 58, 30), Ring(-124, 62, 34), Ring(-240, 68, 36), Ring(-290, 60, 30)); b.Part(plain); b.Loft(Ring(-128, 18, 6, 36), Ring(-146, 24, 10, 36), Ring(-226, 22, 9, 37), Ring(-250, 14, 5, 36)); b.Loft(Ring(-128, 18, 6, -34), Ring(-146, 24, 10, -34), Ring(-226, 22, 9, -35), Ring(-250, 14, 5, -34));
            foreach (float s in (float[])[1, -1]) { b.Loft(Ring(-136, 12, 16, 0, s * 66), Ring(-150, 16, 22, 0, s * 68), Ring(-262, 15, 20, 0, s * 66), Ring(-282, 9, 13, 0, s * 62)); b.Loft(Wing(new(s * 58, -20, -150), Vector3.UnitY, 26, -26, 8), Wing(new(s * 74, -30, -150), Vector3.UnitY, 14, -14, 5)); Clutter(b, dice, 40, new(s * 26, 34, -236), new(s * 50, 39, -136), 4.5f); }
            b.Part(iron); b.Cylinder(new(0, 45.6f, -170), 4.4f, 3.4f, 3.4f, 24); b.Cylinder(new(0, -43.4f, -170), 3.4f, 4.4f, 3.4f, 24); foreach (var j in ScourgeJets) Nozzle(b, j + new Vector3(0, 0, 22), 17, "#ff7a3c", iron);
        })
    ];
}
