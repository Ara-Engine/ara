/// <summary>The land: hills, a lake, the road, woods, meadows and what people built on them.</summary>
static class Level
{
    /// <summary>Half the size of the ground towers may stand on.</summary>
    public static readonly Vector2 Field = new(48, 32);
    public static readonly Vector3 KeepAt = new(32, 0, 19);
    static readonly Vector2 Pond = new(-33, 15);
    const float Shore = -.55f;
    public static Terrain Land { get; private set; } = null!;
    public static Lake Water { get; private set; } = null!;

    static float Height(float x, float z)
    {
        float outside = MathF.Max(MathF.Abs(x) - 54, MathF.Abs(z) - 40), h = Noise.Fbm(x * .035f, z * .035f, 4) * .9f + .3f;
        h += Maths.Smooth(0, 60, outside) * (7 + Noise.Ridged(x * .013f, z * .013f, 5, 3) * 30);                       // hills all around
        h = Maths.Lerp(h, 1.9f, 1 - Maths.Smooth(12, 22, Vector2.Distance(new(x, z), new(KeepAt.X, KeepAt.Z))));           // a level mound for the castle
        return Maths.Lerp(h, .1f, 1 - Maths.Smooth(10, 18, Vector2.Distance(new(x, z), Pond)));
    }

    public static void Make()
    {
        var sky = Weather.Clear.Copy(); sky.Clouds = .42f; sky.Haze = 1.6f; sky.Wind = new(2.6f, 0, 1.2f); World.Weather = sky;
        World.Sun(heading: 236, height: 31);
        Land = World.Terrain(320, 512, Height, Surfaces.Terrain(rock: .42f, pathScan: Scan.Dirt, soil: "#8d7152"));
        Route.Make();
        Land.Level(Route.Line, 6, blend: 7); Land.PaintPath(Route.Line, 5, new(1, 0, 0)); Land.Paint(Land.On(KeepAt.X, KeepAt.Z), 13, new Color(1, 0, 0));
        Water = World.Spawn("Lake", new(Pond.X, Shore, Pond.Y)).Add<Lake>(l => { l.Size = new(23, 16); l.Depth = 2.2f; l.Bank = 5; l.Reeds = .4f; l.Waves = .2f; });
        Castle.Make(Land.On(KeepAt.X, KeepAt.Z)); Props.Make(); Grow();
    }

    /// <summary>Level distance to the middle of the castle.</summary>
    public static float FromKeep(float x, float z) => Vector2.Distance(new(x, z), new(KeepAt.X, KeepAt.Z));

    static void Grow()
    {
        bool Wild(Vector3 p) => (MathF.Abs(p.X) > Field.X + 1 || p.Z > Field.Y + 1 || p.Z < -Field.Y - 5) && Route.Distance(p.X, p.Z) > 7 && FromKeep(p.X, p.Z) > 19;
        var woods = World.Spawn<Scatter>(); woods.Clearings.AddRange(Props.Clear);
        foreach (var (tree, every) in new[] { (Flora.Oak(3, 9), 9f), (Flora.Pine(5, 13), 7.5f), (Flora.Birch(2, 10), 12f) })
            woods.Add(new() { Meshes = [tree], Every = every, Size = new(.75f, 1.25f), PictureFrom = 80, Where = p => Wild(p) ? 1 : 0, Groves = .45f, MaxSlope = 38 });
        woods.Add(new() { Meshes = [Flora.Bush(4, 1.2f), Flora.Bush(6, .8f)], Every = 9, Size = new(.7f, 1.4f), Distance = 160, Groves = .6f, Where = p => Route.Distance(p.X, p.Z) > 4.2f && FromKeep(p.X, p.Z) > 14 ? Wild(p) ? 1 : .3f : 0 });
        woods.Add(new() { Meshes = [Mesh.Rock(1.5f, 3, .45f), Mesh.Rock(.9f, 8, .6f), Mesh.Rock(2.4f, 5, .5f)], Material = Surfaces.Rock(Scan.Boulder, moss: .3f), Every = 13, Size = new(.5f, 1.3f), Distance = 200, Sink = .2f, Tilt = true, Groves = .7f, Where = p => Route.Distance(p.X, p.Z) > 4.5f && FromKeep(p.X, p.Z) > 15 ? Wild(p) ? 1 : .22f : 0 });
        World.Meadow(height: .3f, distance: 95, flowers: 1.2f).Clearings.AddRange(Props.Clear);
    }
}

/// <summary>The road from the western hills to the gate, measured in metres.</summary>
static class Route
{
    static Spline road = null!;
    public static void Make() => road = World.Spawn("Road").Add<Spline>(s => s.Points =
    [
        new(-104, 0, 2), new(-84, 0, -5), new(-62, 0, -6), new(-42, 0, -15), new(-27, 0, -12), new(-20, 0, 4), new(-10, 0, 16),
        new(4, 0, 15), new(9, 0, 3), new(6, 0, -12), new(14, 0, -21), new(28, 0, -19), new(36, 0, -9), new(33, 0, 0), new(32, 0, 12),
    ]);
    public static Spline Way => road;
    public static IReadOnlyList<Vector3> Line => road.Line;
    public static float Length => road.Length;
    /// <summary>Where the attackers appear: just out of sight at the start.</summary>
    public const float Entry = 46;
    /// <summary>The point on the land this many metres along, and the way it goes there.</summary>
    public static (Vector3 at, Vector3 way) Pose(float metres) { var p = road.At(metres); return (Level.Land.On(p.X, p.Z), road.Direction(metres)); }
    /// <summary>Level distance from a point to the middle of the road.</summary>
    public static float Distance(float x, float z)
    {
        var p = new Vector2(x, z); float best = float.MaxValue; var line = road.Line;
        for (int i = 0; i < line.Count; ++i) best = MathF.Min(best, Vector2.DistanceSquared(p, new(line[i].X, line[i].Z)));
        return MathF.Sqrt(best);
    }
}
