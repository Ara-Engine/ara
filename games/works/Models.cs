// Every building and item, made from code.
using Ara;
using System;
using System.Collections.Generic;
using System.Numerics;

public static class Models
{
    public static readonly Material Hull = new("#d9d5cc", .45f, .1f), Dark = new("#33363d", .55f, .5f), Steel = new("#8c939c", .35f, .85f),
        Orange = new("#e8742a", .45f, .1f), Blue = new("#2f79c9", .4f, .2f), Teal = new("#27a49a", .45f, .2f), Yellow = new("#e8b92e", .45f, .1f),
        Copper = new("#d87a3c", .3f, .9f), Glass = new("#14315c", .12f, .6f), Rubber = new("#191a1d", .8f),
        FireGlow = new("#ff8a30", .5f) { Glow = "#ff7a20", GlowPower = 5 }, Lamp = new("#bfe8ff", .5f) { Glow = "#9fd8ff", GlowPower = 3 },
        GreenLamp = new("#8dffa0", .5f) { Glow = "#54ff74", GlowPower = 3 }, Concrete = new("#8a8079", .85f),
        BeltTop = new Material("#202024", .75f) { Surface = "Belt" },
        IronRock = new("#6c93e0", .3f, .45f), CopperRock = new("#c9723a", .4f, .75f), CopperGreen = new("#3fae8c", .6f, .2f), IceRock = new("#bfe9ff", .1f, .1f) { Glow = "#5cb8ff", GlowPower = .35f };

    static Vector3 V(float x, float y, float z) => new(x, y, z);

    // ---------------------------------------------------------------- belts: +Z is the way they go

    public static readonly Mesh Straight = Mesh.Build(b =>
    {
        b.Part(BeltTop); Ribbon(b, t => (V(0, 0, -1 + 2 * t), Vector3.UnitZ), 1, 2);
        b.Part(Steel); b.Box(V(-.72f, .2f, 0), V(.14f, .26f, 2)); b.Box(V(.72f, .2f, 0), V(.14f, .26f, 2));
        b.Part(Dark); b.Box(V(0, .09f, 0), V(1.34f, .14f, 2)); b.Box(V(0, .02f, 0), V(1.7f, .08f, .3f));
    });
    public static readonly Mesh CurveRight = Curve(1), CurveLeft = Curve(-1);
    static Mesh Curve(int side) => Mesh.Build(b =>
    {
        (Vector3, Vector3) Path(float t, float radius)
        {
            float a = t * MathF.PI / 2;
            return (V(side * (1 - radius * MathF.Cos(a)), 0, -1 + radius * MathF.Sin(a)), Vector3.Normalize(V(side * MathF.Sin(a), 0, MathF.Cos(a))));
        }
        b.Part(BeltTop); Ribbon(b, t => Path(t, 1), 10, MathF.PI / 2);
        b.Part(Steel);
        foreach (float r in new[] { .28f, 1.72f })
            for (int i = 0; i < 8; ++i)
            {
                var (p, _) = Path((i + .5f) / 8, r); var (p0, _) = Path(i / 8f, r); var (p1, _) = Path((i + 1) / 8f, r);
                var d = p1 - p0;
                b.Place = Matrix4x4.CreateRotationY(MathF.Atan2(d.X, d.Z)) * Matrix4x4.CreateTranslation(p + V(0, .2f, 0));
                b.Box(default, V(.14f, .26f, d.Length() + .03f));
                b.Place = Matrix4x4.Identity;
            }
        b.Part(Dark);
        for (int i = 0; i < 5; ++i)
        {
            var (p, d) = Path((i + .5f) / 5, 1);
            b.Place = Matrix4x4.CreateRotationY(MathF.Atan2(d.X, d.Z)) * Matrix4x4.CreateTranslation(p + V(0, .09f, 0));
            b.Box(default, V(1.34f, .14f, .42f));
        }
        b.Place = Matrix4x4.Identity;
    });
    static void Ribbon(MeshBuilder b, Func<float, (Vector3 At, Vector3 Way)> path, int steps, float length)
    {
        for (int i = 0; i <= steps; ++i)
        {
            var (p, d) = path(i / (float)steps); var right = V(d.Z, 0, -d.X);
            b.Vertex(p - right * .65f + V(0, .2f, 0), Vector3.UnitY, new(0, length * i / steps));
            b.Vertex(p + right * .65f + V(0, .2f, 0), Vector3.UnitY, new(1, length * i / steps));
        }
        int first = b.Positions.Count - (steps + 1) * 2;
        for (int i = 0; i < steps; ++i)
        {
            int a = first + i * 2;
            b.Triangle(a, a + 1, a + 2); b.Triangle(a + 1, a + 3, a + 2);
        }
    }
    public static readonly Mesh Splitter = Mesh.Build(b =>
    {
        b.Part(BeltTop); Ribbon(b, t => (V(0, 0, -1 + 2 * t), Vector3.UnitZ), 1, 2); Ribbon(b, t => (V(-1 + 2 * t, -.004f, 0), Vector3.UnitX), 1, 2);
        b.Part(Dark); b.Box(V(0, .09f, 0), V(1.36f, .14f, 2)); b.Box(V(0, .09f, 0), V(2, .13f, 1.36f));
        // A low hood over the middle, with an arrow on top for the way it was laid.
        foreach (var (x, z) in new[] { (-.72f, -.72f), (.72f, -.72f), (-.72f, .72f), (.72f, .72f) }) { b.Part(Dark); b.Box(V(x, .42f, z), V(.2f, .66f, .2f)); }
        b.Part(Yellow).RoundBox(V(0, .82f, 0), V(1.66f, .26f, 1.66f), .12f, 2);
        b.Part(Dark); b.Box(V(0, .97f, -.18f), V(.22f, .05f, .62f));
        b.Loft([V(-.44f, .95f, .1f), V(.44f, .95f, .1f), V(.44f, 1.0f, .1f), V(-.44f, 1.0f, .1f)], [V(-.02f, .95f, .62f), V(.02f, .95f, .62f), V(.02f, 1.0f, .62f), V(-.02f, 1.0f, .62f)]);
        b.Box(V(-.5f, .97f, -.1f), V(.34f, .05f, .14f)); b.Box(V(.5f, .97f, -.1f), V(.34f, .05f, .14f));
    });
    public static readonly Mesh Crossing = Mesh.Build(b =>
    {
        b.Part(BeltTop); Ribbon(b, t => (V(0, 0, -1 + 2 * t), Vector3.UnitZ), 1, 2); Ribbon(b, t => (V(-1 + 2 * t, -.004f, 0), Vector3.UnitX), 1, 2);
        b.Part(Dark); b.Box(V(0, .09f, 0), V(2, .14f, 1.34f)); b.Box(V(0, .09f, 0), V(1.34f, .13f, 2));
        b.Part(Blue);
        foreach (var (x, z) in new[] { (-.8f, -.8f), (.8f, -.8f), (-.8f, .8f), (.8f, .8f) }) b.RoundBox(V(x, .35f, z), V(.34f, .5f, .34f), .06f, 2);
    });

    // ---------------------------------------------------------------- buildings

    static void Legs(MeshBuilder b, float half, float top)
    {
        b.Part(Dark);
        foreach (var (x, z) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            b.Cylinder(V(x * half, .08f, z * half), .28f, .28f, .16f, 10);
            b.Tube([V(x * half, .1f, z * half), V(x * half * .72f, top, z * half * .72f)], _ => .11f, 8);
        }
    }

    static readonly Mesh MinerBody = Mesh.Build(b =>
    {
        Legs(b, 1.6f, 1.9f);
        b.Part(Orange).RoundBox(V(0, 2.2f, 0), V(2.6f, .8f, 2.6f), .18f, 3);
        b.Part(Hull).RoundBox(V(0, 2.8f, 0), V(1.5f, .55f, 1.5f), .12f, 3);
        b.Part(Dark); b.Cylinder(V(0, 3.3f, 0), .32f, .32f, .5f, 12); b.Torus(V(0, .2f, 0), .8f, .14f, 20);
        b.Part(Steel); foreach (float x in new[] { -.55f, .55f }) b.Cylinder(V(x, 1.4f, 0), .09f, .09f, 1.3f, 8);
        b.Part(Lamp); b.Box(V(0, 2.25f, 1.32f), V(.9f, .16f, .04f)); b.Box(V(0, 2.25f, -1.32f), V(.9f, .16f, .04f));
    });
    static readonly Mesh Drill = Mesh.Build(b =>
    {
        b.Part(Steel); b.Cylinder(V(0, 1.15f, 0), .26f, .26f, 1.7f, 10);
        b.Lathe(default, [new(.01f, .02f), new(.55f, .75f), new(.3f, .8f)], 8, false);
        b.Part(Dark); for (int i = 0; i < 3; ++i) { b.Place = Matrix4x4.CreateRotationY(i * 2.094f); b.Box(V(.3f, 1.1f + i * .25f, 0), V(.5f, .1f, .16f)); }
        b.Place = Matrix4x4.Identity;
    });
    static readonly Mesh SmelterBody = Mesh.Build(b =>
    {
        b.Part(Dark).RoundBox(V(0, .25f, 0), V(3.7f, .5f, 3.7f), .1f, 2);
        b.Part(Hull).RoundBox(V(0, 1.35f, 0), V(3, 1.8f, 3), .35f, 4);
        b.Part(Orange); b.Box(V(0, 2.3f, 0), V(3.05f, .18f, 1.2f));
        b.Part(Dark);
        foreach (float r in new[] { 0f, MathF.PI / 2, MathF.PI, MathF.PI * 1.5f })
        {
            b.Place = Matrix4x4.CreateRotationY(r); b.RoundBox(V(0, 1.1f, 1.5f), V(1.5f, .9f, .14f), .05f, 2);
        }
        b.Place = Matrix4x4.Identity;
        b.Cylinder(V(.8f, 3.1f, -.8f), .42f, .34f, 1.6f, 14); b.Torus(V(.8f, 3.9f, -.8f), .36f, .08f, 14);
        b.Part(Steel); b.Cylinder(V(-.7f, 2.55f, .7f), .55f, .45f, .5f, 14);
    });
    static readonly Mesh Embers = Mesh.Build(b =>
    {
        b.Part(FireGlow);
        foreach (float r in new[] { 0f, MathF.PI / 2, MathF.PI, MathF.PI * 1.5f })
        {
            b.Place = Matrix4x4.CreateRotationY(r); for (int i = 0; i < 3; ++i) b.Box(V(0, .88f + i * .22f, 1.585f), V(1.15f, .09f, .02f));
        }
        b.Place = Matrix4x4.Identity;
        b.Cylinder(V(-.7f, 2.82f, .7f), .36f, .36f, .03f, 14);
    });
    static readonly Mesh AssemblerBody = Mesh.Build(b =>
    {
        b.Part(Dark).RoundBox(V(0, .22f, 0), V(5.7f, .44f, 5.7f), .1f, 2);
        b.Part(Blue);
        foreach (var (x, z) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) b.RoundBox(V(x * 2.2f, 1.6f, z * 2.2f), V(.9f, 2.4f, .9f), .18f, 3);
        b.Part(Hull).RoundBox(V(0, 1.05f, 0), V(3.9f, 1.25f, 3.9f), .25f, 3);
        foreach (float z in new[] { -2.2f, 2.2f }) b.RoundBox(V(0, 2.75f, z), V(5.2f, .34f, .5f), .1f, 2);
        foreach (float x in new[] { -2.2f, 2.2f }) b.RoundBox(V(x, 2.75f, 0), V(.5f, .34f, 5.2f), .1f, 2);
        b.Part(Steel); b.Cylinder(V(0, 1.85f, 0), 1.25f, 1.25f, .35f, 24);
        b.Part(Lamp); foreach (var (x, z) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) }) b.Ball(V(x * 2.2f, 3.0f, z * 2.2f), .2f, 8);
    });
    static readonly Mesh Arm = Mesh.Build(b =>
    {
        b.Part(Yellow); b.RoundBox(V(.75f, 2.55f, 0), V(1.8f, .26f, .34f), .08f, 2); b.Cylinder(V(0, 2.3f, 0), .28f, .28f, .6f, 12);
        b.Part(Dark); b.Cylinder(V(1.55f, 2.25f, 0), .12f, .12f, .5f, 8); b.Box(V(1.55f, 1.98f, 0), V(.34f, .1f, .34f));
    });
    static readonly Mesh SolarBody = Mesh.Build(b =>
    {
        b.Part(Steel); b.Box(V(0, .08f, 0), V(1.6f, .16f, 1.6f)); b.Cylinder(V(0, .6f, 0), .16f, .16f, 1.1f, 10);
        var tilt = Matrix4x4.CreateRotationX(-.42f) * Matrix4x4.CreateTranslation(0, 1.3f, 0);
        b.Place = tilt;
        b.Part(Hull); b.Box(V(0, -.02f, 0), V(3.7f, .08f, 3.4f));
        b.Part(Glass); for (int i = 0; i < 3; ++i) for (int j = 0; j < 3; ++j) b.Box(V(-1.2f + i * 1.2f, .05f, -1.1f + j * 1.1f), V(1.08f, .05f, .98f));
        b.Place = Matrix4x4.Identity;
    });
    static readonly Mesh TurbineBody = Mesh.Build(b =>
    {
        b.Part(Dark); b.Cylinder(V(0, .2f, 0), 1.2f, 1, .4f, 16);
        b.Part(Hull); b.Cylinder(V(0, 3.2f, 0), .34f, .2f, 6, 14); b.RoundBox(V(0, 6.2f, .15f), V(.6f, .6f, 1.2f), .2f, 3);
        b.Part(Orange); b.Torus(V(0, 1.4f, 0), .34f, .08f, 14);
    });
    static readonly Mesh Rotor = Mesh.Build(b =>
    {
        b.Part(Orange); b.Ball(default, .3f, 10);
        for (int i = 0; i < 3; ++i)
        {
            b.Place = Matrix4x4.CreateRotationZ(i * 2.094f);
            b.Part(Hull); b.Loft([V(-.22f, .2f, 0), V(.22f, .2f, 0), V(.22f, .2f, .09f), V(-.22f, .2f, .09f)], [V(-.09f, 2.9f, 0), V(.09f, 2.9f, 0), V(.09f, 2.9f, .03f), V(-.09f, 2.9f, .03f)]);
        }
        b.Place = Matrix4x4.Identity;
    });
    static readonly Mesh BatteryBody = Mesh.Build(b =>
    {
        b.Part(Dark).RoundBox(V(0, .2f, 0), V(3.6f, .4f, 3.6f), .1f, 2);
        foreach (var (x, z) in new[] { (-.85f, -.85f), (.85f, -.85f), (-.85f, .85f), (.85f, .85f) })
        {
            b.Part(Hull); b.Cylinder(V(x, 1.35f, z), .72f, .72f, 1.9f, 18);
            b.Part(Teal); b.Cylinder(V(x, 2.38f, z), .72f, .55f, .2f, 18);
            b.Part(Dark); b.Torus(V(x, .9f, z), .72f, .06f, 18);
        }
    });
    static readonly Mesh Charge = Mesh.Build(b => { b.Part(GreenLamp); b.Box(V(0, .5f, 0), V(.22f, 1, .22f)); });
    static readonly Mesh LanderBody = Mesh.Build(b =>
    {
        Legs(b, 2.6f, 2);
        b.Part(Hull); b.Cylinder(V(0, 2.5f, 0), 2.3f, 2.3f, 1.8f, 8); b.Cylinder(V(0, 3.9f, 0), 2.3f, 1.2f, 1, 8);
        b.Part(Orange); b.Torus(V(0, 1.7f, 0), 2.3f, .14f, 8); b.Cylinder(V(0, 4.55f, 0), 1.2f, 1, .3f, 8);
        b.Part(Dark); b.Cylinder(V(0, 1.3f, 0), .7f, 1.1f, .7f, 14);
        b.Cylinder(V(.9f, 5.4f, .2f), .05f, .05f, 1.6f, 6);
        b.Part(Steel); b.Place = Matrix4x4.CreateRotationX(.7f) * Matrix4x4.CreateTranslation(.9f, 6.2f, .2f); b.Lathe(default, [new(.95f, .3f), new(.6f, .08f), new(.01f, 0)], 16); b.Place = Matrix4x4.Identity;
        b.Part(Lamp); for (int i = 0; i < 8; ++i) { b.Place = Matrix4x4.CreateRotationY(i * MathF.PI / 4 + MathF.PI / 8); b.RoundBox(V(0, 2.7f, 2.13f), V(.7f, .5f, .08f), .03f, 1); }
        b.Place = Matrix4x4.Identity;
    });
    static readonly Mesh PadBody = Mesh.Build(b =>
    {
        b.Part(Concrete); b.RoundBox(V(0, .2f, 0), V(9.8f, .4f, 9.8f), .15f, 2);
        b.Part(Dark); b.Torus(V(0, .42f, 0), 2.6f, .2f, 32); b.Cylinder(V(0, .41f, 0), 1.6f, 1.6f, .06f, 24);
        b.Part(Orange); for (int i = 0; i < 4; ++i) { b.Place = Matrix4x4.CreateRotationY(i * MathF.PI / 2 + MathF.PI / 4); b.Box(V(0, .43f, 4.6f), V(3, .05f, .5f)); }
        b.Place = Matrix4x4.Identity;
        b.Part(Steel);
        foreach (var (x, z) in new[] { (-.5f, -.5f), (.5f, -.5f), (-.5f, .5f), (.5f, .5f) }) b.Box(V(-3.4f + x, 7, z), V(.18f, 13.4f, .18f));
        for (int i = 1; i < 10; ++i) { b.Box(V(-3.4f, i * 1.35f, -.5f), V(1.1f, .1f, .1f)); b.Box(V(-3.4f, i * 1.35f, .5f), V(1.1f, .1f, .1f)); b.Box(V(-3.9f, i * 1.35f, 0), V(.1f, .1f, 1.1f)); b.Box(V(-2.9f, i * 1.35f, 0), V(.1f, .1f, 1.1f)); }
        b.Part(Yellow); b.Box(V(-2.1f, 11, 0), V(1.7f, .24f, .3f)); b.Box(V(-2.1f, 5, 0), V(1.7f, .24f, .3f));
        b.Part(FireGlow); b.Ball(V(-3.4f, 13.9f, 0), .22f, 8);
    });

    /// <summary>Lumps that lie on the ore fields, one look for each ore.</summary>
    public static Mesh Lumps(Item ore) => Mesh.Build(b =>
    {
        int k = (int)ore * 10;
        b.Part(ore == Item.IronOre ? IronRock : ore == Item.CopperOre ? CopperRock : IceRock);
        b.Rock(V(-.35f, .08f, -.2f), .6f, k + 1, .8f, 6); b.Rock(V(.45f, .05f, .3f), .38f, k + 2, .7f, 5); b.Rock(V(.2f, .04f, -.55f), .26f, k + 3, .8f, 4);
        if (ore == Item.CopperOre) { b.Part(CopperGreen); b.Rock(V(.1f, .06f, .55f), .34f, k + 4, .6f, 5); }
        if (ore == Item.Ice) b.Tube([V(-.1f, 0, .3f), V(-.22f, .7f, .42f)], i => i == 0 ? .16f : .02f, 6);
    });

    /// <summary>The rocket in three stages that appear as the pad is loaded.</summary>
    public static readonly Mesh RocketBase = Mesh.Build(b =>
    {
        b.Part(Dark); b.Cylinder(V(0, 1.15f, 0), 1.0f, .7f, 1.1f, 20);
        b.Part(Hull); b.Cylinder(V(0, 3.4f, 0), 1.25f, 1.25f, 3.4f, 28);
        b.Part(Orange);
        for (int i = 0; i < 4; ++i)
        {
            b.Place = Matrix4x4.CreateRotationY(i * MathF.PI / 2 + MathF.PI / 4);
            b.Loft([V(-.1f, .5f, 1.1f), V(.1f, .5f, 1.1f), V(.1f, .5f, 2.4f), V(-.1f, .5f, 2.4f)], [V(-.1f, 3.6f, 1.1f), V(.1f, 3.6f, 1.1f), V(.1f, 3.6f, 1.35f), V(-.1f, 3.6f, 1.35f)]);
        }
        b.Place = Matrix4x4.Identity;
    });
    public static readonly Mesh RocketMiddle = Mesh.Build(b =>
    {
        b.Part(Orange); b.Cylinder(V(0, 5.3f, 0), 1.27f, 1.27f, .45f, 28);
        b.Part(Hull); b.Cylinder(V(0, 7.1f, 0), 1.25f, 1.25f, 3.2f, 28);
        b.Part(Glass); foreach (float y in new[] { 6.6f, 7.8f }) b.Ball(V(0, y, 1.16f), .3f, 12);
    });
    public static readonly Mesh RocketNose = Mesh.Build(b =>
    {
        b.Part(Hull); b.Lathe(V(0, 8.7f, 0), [new(.01f, 3.6f), new(.35f, 3.0f), new(.8f, 2.0f), new(1.13f, 1), new(1.25f, 0)], 28);
        b.Part(Orange); b.Cylinder(V(0, 12.4f, 0), .12f, .02f, .7f, 8);
    });

    public static Mesh Body(Kind k) => k switch
    {
        Kind.Miner => MinerBody, Kind.Smelter => SmelterBody, Kind.Assembler => AssemblerBody, Kind.Solar => SolarBody, Kind.Turbine => TurbineBody,
        Kind.Battery => BatteryBody, Kind.Lander => LanderBody, Kind.Pad => PadBody, Kind.Splitter => Splitter, Kind.Crossing => Crossing, _ => Straight
    };
    /// <summary>The moving part of a building, or null.</summary>
    public static Mesh? Part(Kind k) => k switch { Kind.Miner => Drill, Kind.Smelter => Embers, Kind.Assembler => Arm, Kind.Turbine => Rotor, Kind.Battery => Charge, _ => null };

    // ---------------------------------------------------------------- items, about half a metre wide, standing on y = 0

    static readonly Mesh[] items = new Mesh[14];
    public static Mesh Of(Item i) => items[(int)i] ??= Make(i);
    static Mesh Make(Item i) => Mesh.Build(b =>
    {
        b.Place = Matrix4x4.CreateScale(1.28f);
        switch (i)
        {
            case Item.IronOre: b.Part(IronRock).Rock(V(0, .17f, 0), .48f, 3, .7f, 6); break;
            case Item.CopperOre: b.Part(CopperRock).Rock(V(0, .16f, 0), .46f, 8, .6f, 6); b.Part(CopperGreen).Rock(V(.12f, .28f, .05f), .2f, 4, .8f, 4); break;
            case Item.Ice: b.Part(IceRock).Rock(V(0, .17f, 0), .48f, 12, 1, 5); break;
            case Item.IronPlate: b.Part(Steel); b.Box(V(0, .05f, 0), V(.5f, .07f, .5f)); b.Box(V(0, .14f, 0), V(.44f, .07f, .44f)); break;
            case Item.CopperPlate: b.Part(Copper); b.Box(V(0, .05f, 0), V(.5f, .07f, .5f)); b.Box(V(0, .14f, 0), V(.44f, .07f, .44f)); break;
            case Item.Steel: b.Part(Dark); foreach (float x in new[] { -.16f, .16f }) b.Box(V(x, .1f, 0), V(.22f, .18f, .52f)); b.Part(Blue); b.Box(V(0, .22f, 0), V(.56f, .05f, .12f)); break;
            case Item.Gear:
                b.Part(Yellow); b.Cylinder(V(0, .08f, 0), .19f, .19f, .14f, 10);
                for (int k = 0; k < 7; ++k) { b.Place = Matrix4x4.CreateRotationY(k * MathF.Tau / 7) * Matrix4x4.CreateScale(1.28f); b.Box(V(.23f, .08f, 0), V(.12f, .14f, .1f)); }
                b.Place = Matrix4x4.CreateScale(1.28f); b.Part(Dark); b.Cylinder(V(0, .16f, 0), .07f, .07f, .04f, 8); break;
            case Item.Wire: b.Part(Copper); b.Torus(V(0, .07f, 0), .17f, .065f, 10); b.Torus(V(0, .17f, 0), .14f, .055f, 10); break;
            case Item.Circuit: b.Part(CopperGreen); b.Box(V(0, .05f, 0), V(.5f, .08f, .4f)); b.Part(Dark); b.Box(V(-.08f, .12f, 0), V(.18f, .08f, .18f)); b.Part(Yellow); b.Box(V(.15f, .11f, .08f), V(.1f, .05f, .08f)); break;
            case Item.Fuel: b.Part(Teal); b.Cylinder(V(0, .22f, 0), .18f, .18f, .4f, 10); b.Part(Hull); b.Cylinder(V(0, .46f, 0), .1f, .07f, .08f, 8); b.Cylinder(V(0, .22f, 0), .19f, .19f, .09f, 10); break;
            case Item.Hull: b.Part(Hull); b.RoundBox(V(0, .14f, 0), V(.55f, .26f, .46f), .1f, 2); b.Part(Orange); b.Box(V(0, .28f, 0), V(.56f, .03f, .14f)); break;
            case Item.Engine: b.Part(Dark); b.Lathe(default, [new(.1f, .4f), new(.14f, .28f), new(.27f, 0)], 10); b.Part(Orange); b.Cylinder(V(0, .46f, 0), .16f, .16f, .14f, 10); break;
            case Item.Computer: b.Part(Hull); b.RoundBox(V(0, .14f, 0), V(.46f, .28f, .46f), .06f, 2); b.Part(GreenLamp); b.Box(V(0, .3f, 0), V(.22f, .03f, .22f)); break;
        }
    });
}
