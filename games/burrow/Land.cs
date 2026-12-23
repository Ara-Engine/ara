/// <summary>The valley, what lies under it, and what is hidden there. Everything follows from one seed.</summary>
static class Land
{
    public static readonly Earth Coal = new() { Name = "Coal", Color = "#141417", Share = .10f, From = 1.2f, Size = 5 };
    public static readonly Earth Copper = new() { Name = "Copper", Color = "#c8703c", Share = .07f, From = 4, Size = 6, Metal = .8f, Stuff = Stuff.Metal };
    public static readonly Earth Iron = new() { Name = "Iron", Color = "#b9aea3", Share = .075f, From = 11, Size = 6, Metal = .85f, Stuff = Stuff.Metal };
    public const float Size = 320;
    public static Terrain Ground = null!; public static Scatter Trees = null!; public static Scatter? Grass;
    /// <summary>Where the old furnace stands, on the floor of the deepest hall.</summary>
    public static Vector3 Furnace; public static float Facing;
    /// <summary>The five embers, from the shallowest to the deepest.</summary>
    public static readonly List<Vector3> Embers = [];

    /// <summary>A bowl between mountains, with a mound in the north of it that has a home inside. The yard in front of the door is flat.</summary>
    static float Height(float x, float z)
    {
        float r = new Vector2(x * .92f, z).Length() * (1 + Noise.Fbm(x / 90, z / 90, 3) * .22f), rim = Maths.Smooth(82, 158, r);
        float h = Noise.Fbm(x / 46, z / 46, 4) * 3.4f + rim * (34 + Noise.Ridged(x / 88 + 3, z / 88, 5) * 46);
        float mound = 10.5f * MathF.Exp(-MathF.Pow(new Vector2(x * .82f, z - 27).Length() / 17, 4)), yard = Maths.Smooth(17, 8, new Vector2(x * .8f, z - 6).Length());
        return Maths.Lerp(h, 0, MathF.Max(yard, Maths.Smooth(15.5f, 12.5f, z) * Maths.Smooth(9, 4, MathF.Abs(x)) * Maths.Smooth(-8, 0, z))) + mound * Maths.Smooth(12.2f, 16.6f, z + MathF.Abs(x) * .12f);
    }

    public static void Make()
    {
        Ground = World.Terrain(Size, 320, Height, Surfaces.Terrain(rock: .3f, sand: -100, snow: 120, soil: new(.40f, .32f, .24f), stone: new(.50f, .48f, .46f)));
        Ground.Grain = .5f; Ground.SoilDepth = 2.4f; Ground.Ores = [Coal, Copper, Iron];
        // The path from the door out into the valley
        for (float z = 13; z > -26; z -= 1.2f) Ground.Paint(Ground.On(MathF.Sin(z / 9) * 2.2f, z), 1.5f, new(1, 0, 0), .8f);
        Ground.Caves = new() { Seed = 12, Count = 7, Depth = new(13, 38), Rooms = new(6, 10), Width = 4, Entrances = 1, Middle = new(0, -30), Radius = 88 };
        var halls = Ground.Caves.Halls.OrderBy(h => -h.At.Y).ToArray(); var deepest = halls[^1]; Furnace = deepest.At;
        // Two lie open in halls, three in the solid ground, each deeper than the one before
        var rng = new Rng(77); Embers.Clear(); float[] deep = [6, 0, 15, 0, 25]; float turn = rng.Range(0, 360);
        for (int i = 0; i < 5; ++i)
        {
            if (deep[i] == 0) { var h = halls[i == 1 ? 0 : 3]; Embers.Add(h.At + Maths.Around(rng.Range(0, 360)) * h.Radius * .55f + Vector3.UnitY * .1f); continue; }
            for (int t = 0; ; ++t)
            {
                var p = Maths.Around(turn + i * 72 + t * 31) * (34 + i * 9); p.Z -= 26; var at = Ground.On(p.X, p.Z) - Vector3.UnitY * deep[i];
                if (t < 60 && (Vector3.Distance(at, Furnace) < 26 || !Enumerable.Range(0, 12).All(k => Ground.Solid(at + Maths.Around(k * 30) * 3)))) continue; Embers.Add(at); break;
            }
            Ground.Dig(Form.Ball(Embers[i] + Vector3.UnitY * .7f, 1.15f).Rough(.25f));
        }
        Embers.Sort((a, b) => b.Y.CompareTo(a.Y));
        Trees = World.Forest(6.5f, .72f, Flora.Pine(1), Flora.Pine(2, 15), Flora.Pine(3, 12)); foreach (var c in Trees.Crops) c.Where = p => new Vector2(p.X, p.Z - 6).Length() < 24 ? 0 : 1; Trees.Regrow();
    }
    /// <summary>What was waiting under the snow comes up.</summary>
    public static void Thaw() => Grass ??= World.Meadow(.34f, 70, 1);
    /// <summary>Is there ground or a roof overhead? Then the wind cannot reach you.</summary>
    public static bool Sheltered(Vector3 at) => Physics.Ray(at, Vector3.UnitY, out _, 70, Layers.Only(Layers.World));
    /// <summary>Metres below the snow.</summary>
    public static float Below(Vector3 at) => MathF.Max(0, Ground.Depth(at));
}
