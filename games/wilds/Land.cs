/// <summary>The valley: 4 km of mountains around a river that runs into the sea. Everything is made here from a few functions and never changes between starts.</summary>
static class Land
{
    public const float Size = 4096, TreeLine = 300, SnowLine = 370;
    public static Terrain Ground = null!;
    public static River River = null!;
    public static Lake Tarn = null!;
    public static Scatter Trees = null!, Grass = null!;
    /// <summary>Everywhere worth a name. The map shows them and the explorer hears about them.</summary>
    public static readonly List<(string name, Vector3 at, float size)> Places = [];
    public static readonly List<Vector3> Hills = [];
    public static Vector3 Village, Pier, Meadow;
    public static readonly List<List<Vector3>> Trails = [];

    /// <summary>The middle of the valley at a distance from south to north.</summary>
    public static float Axis(float z) => 300 * MathF.Sin(z / 780) + 130 * MathF.Sin(z / 340 + 1);

    static float Height(float x, float z)
    {
        float d = MathF.Abs(x - Axis(z)), side = x > Axis(z) ? 1 : -1;
        // The floor climbs from below the sea in the south to the foot of the mountains in the north.
        float floor = z < -1150 ? Maths.Lerp(3, -34, Maths.Smooth(-1150, -1700, z)) : 3 + MathF.Pow((z + 1150) / 3200, 1.25f) * 105;
        float wide = 210 + 90 * Noise.At(z / 420, side * 7) + 130 * Maths.Smooth(-700, -1150, z), away = MathF.Max(0, d - wide);
        float slope = Maths.Smooth(0, 1250, away), rough = Maths.Smooth(0, 480, away);
        // Bent coordinates keep ridges and gullies from running side by side.
        float bx = x + Noise.Fbm(x / 340, z / 340 + 40, 3) * 150, bz = z + Noise.Fbm(x / 340 + 70, z / 340, 3) * 150;
        float hills = Noise.Fbm(x / 230 + 5, z / 230, 5) * (7 + 55 * rough) * Maths.Smooth(-1500, -1050, z) + Noise.Ridged(bx / 260, bz / 260 + 5, 5) * 85 * rough * (1 - slope * .5f);
        float peaks = Noise.Ridged(bx / 900 + 2.3f, bz / 900 + 1.7f, 7) * 480 * MathF.Pow(slope, 1.25f), bulk = MathF.Pow(slope, 1.3f) * (70 + 190 * (Noise.At(x / 700 + 30, z / 700) + 1));
        // The mountains close the north, and the sea keeps the south open.
        float north = Maths.Smooth(1250, 2048, z + Noise.Fbm(x / 300, 3, 3) * 260), open = Maths.Lerp(.42f, 1, Maths.Smooth(-1900, -700, z));
        float h = floor + hills + (peaks + bulk) * open + north * (60 + Noise.Ridged(bx / 760, bz / 760 + 9, 6) * 520);
        // Two islands in the fjord
        foreach (var (ix, iz, r, top) in (ReadOnlySpan<(float, float, float, float)>)[(120, -1700, 95, 34), (-330, -1590, 60, 15)])
        {
            float e = new Vector2(x - ix, z - iz).Length() / r; e *= 1 + Noise.Fbm(x / 40, z / 40, 3) * .35f;
            h = MathF.Max(h, Maths.Lerp(-30, top + Noise.Fbm(x / 22, z / 22, 4) * 5, Maths.Smooth(1.35f, .25f, e)));
        }
        return h;
    }

    /// <summary>The highest point near a place.</summary>
    static Vector3 Top(float x, float z, float reach)
    {
        var best = Ground.On(x, z);
        for (float a = -reach; a <= reach; a += 6) for (float b = -reach; b <= reach; b += 6) if (a * a + b * b < reach * reach && Ground.Height(x + a, z + b) is var h && h > best.Y) best = new(x + a, h, z + b);
        return best;
    }
    /// <summary>The gentlest ground between two heights.</summary>
    static Vector3 Shelf(float x, float z, float reach, float low, float high)
    {
        var best = Ground.On(x, z); float cost = float.MaxValue;
        for (float a = -reach; a <= reach; a += 12) for (float b = -reach; b <= reach; b += 12)
        {
            var p = Ground.On(x + a, z + b); if (p.Y < low || p.Y > high) continue; float rough = 0; for (int i = 0; i < 8; ++i) { var q = p + Maths.Around(i * 45) * 16; rough += MathF.Abs(Ground.Height(q.X, q.Z) - p.Y); }
            if (rough < cost) { cost = rough; best = p; }
        }
        return best;
    }
    static Vector3 Level(Vector3 at, float radius) { Ground.Flatten(at, radius * 1.9f); return Ground.On(at.X, at.Z); }

    public static void Make()
    {
        Places.Clear(); Hills.Clear(); Trails.Clear();
        Ground = World.Terrain(Size, 2048, Height, Surfaces.Terrain(rock: .27f, sand: 1.6f, snow: SnowLine, soil: new(.44f, .38f, .30f), stone: new(.50f, .49f, .475f), pathScan: Scan.Dirt), erode: .55f);
        World.Weather.Ocean = true; World.Weather.SeaLevel = 0; World.Weather.WaveHeight = .2f; World.Weather.WaveLength = 60;

        // ---- places
        Village = Level(Ground.On(Axis(-820) + 135, -820).WithY(14), 74);
        Meadow = Ground.On(Axis(260) - 90, 260);
        Hills.Add(Level(Top(Axis(-820) + 330, -640, 110), 13));      // above the village
        Hills.Add(Level(Top(120, -1700, 40), 11));                    // on the island
        Hills.Add(Level(Top(Axis(-60) - 420, -60, 130), 13));        // over the forest
        Hills.Add(Level(Top(Axis(760) + 380, 760, 140), 13));        // beside the falls
        Hills.Add(Level(Shelf(Axis(1290) - 560, 1290, 330, SnowLine + 60, SnowLine + 130), 14)); // in the snow

        // ---- water
        River = World.Spawn("River").Add<Spline>(s => { for (float z = 1720; z >= -1290; z -= 70) s.Points.Add(new(Axis(z) + 26 * MathF.Sin(z / 74) + 12 * MathF.Sin(z / 31), 0, z)); })
            .Node.Add<River>(r => { r.Width = 15; r.Depth = 1.9f; r.Speed = 1.5f; r.Bank = 13; r.Waves = .45f; r.Clarity = .7f; r.Stones = .6f; }).Ready();
        Tarn = World.Spawn("Tarn", Shelf(Axis(560) - 430, 560, 230, 45, 160) - Vector3.UnitY * .5f).Add<Lake>(l => { l.Size = new(130, 96); l.Depth = 9; l.Waves = .22f; l.Clarity = .8f; l.Bank = 24; l.Stones = .8f; }).Ready();
        Pier = Ground.On(Village.X + 6, -1120); while (Pier.Y > .7f) Pier = Ground.On(Pier.X, Pier.Z - 2);

        // ---- trails from the village to every hill
        Trail(Village, Pier);
        Trail(Village, new(Axis(-420) + 60, 0, -420), new(Axis(-60) + 48, 0, -60), new(Axis(260) + 50, 0, 260), new(Axis(620) + 60, 0, 620), new(Axis(1000) + 52, 0, 1000));
        Trail(Village, Hills[0]); Trail(new(Axis(-60) + 48, 0, -60), new(Axis(-60) - 52, 0, -90), Hills[2]);
        Trail(new(Axis(620) + 60, 0, 620), Hills[3]); Trail(new(Axis(1000) + 52, 0, 1000), new(Axis(1080) - 56, 0, 1080), Hills[4]);
        foreach (var h in Hills) Ground.Paint(h, 6, new(1, 0, 0), .8f);

        Places.AddRange([("Hallvik", Village, 90), ("The Long Meadow", Meadow, 120), ("Holm", Hills[1], 110), ("Watch Hill", Hills[0], 60), ("Ravenwood", Hills[2], 90), ("Fallstone", Hills[3], 80), ("The White Crown", Hills[4], 130), ("Raven Tarn", Tarn.Position, 90)]);
        Plants();
    }

    /// <summary>A path that a foot or a horse would take: straight where it is flat, across the slope where it is steep.</summary>
    static void Trail(params Vector3[] by)
    {
        var way = new List<Vector3>();
        for (int i = 0; i + 1 < by.Length; ++i)
        {
            float length = Vector3.Distance(by[i].Flat(), by[i + 1].Flat()); int n = Math.Max(2, (int)(length / 34)); var ahead = (by[i + 1] - by[i]).Flat().Unit(); var across = new Vector3(ahead.Z, 0, -ahead.X); float drift = 0;
            for (int k = 0; k < n; ++k)
            {
                var p = by[i] + (by[i + 1] - by[i]).Flat() * (k / (float)n);
                // Step aside to where the climb is gentler, and come back in time.
                if (k > 0) { float best = float.MaxValue, pick = 0; for (float s = -3; s <= 3; ++s) { float a = drift + s * 11; var q = p + across * a; float cost = MathF.Abs(Ground.Height(q.X, q.Z) - way[^1].Y) + MathF.Abs(a) * .05f + MathF.Pow(MathF.Abs(a) / (12 + 30 * MathF.Min(k, n - k)), 4) * 20; if (cost < best) { best = cost; pick = a; } } drift = pick; p += across * drift; }
                way.Add(Ground.On(p.X, p.Z));
            }
        }
        way.Add(Ground.On(by[^1].X, by[^1].Z));
        var line = Spline.Smooth(way, false, 3); for (int i = 0; i < line.Count; ++i) line[i] = Ground.On(line[i].X, line[i].Z);
        var dry = line.Where(p => River.Distance(p.X, p.Z, 30) > River.Width * .7f).ToList();
        for (int from = 0; from < dry.Count;) // in pieces, where the river cuts it
        {
            int to = from + 1; while (to < dry.Count && Vector3.Distance(dry[to].Flat(), dry[to - 1].Flat()) < 12) ++to;
            if (to - from > 3) { Ground.Level(dry.GetRange(from, to - from), 1.8f, 2.6f, -.06f); Ground.PaintPath(dry.GetRange(from, to - from), 2.6f, new(1, 0, 0), .85f); }
            from = to;
        }
        Trails.Add(line);
    }

    static void Plants()
    {
        float Free(Vector3 p) => River.Distance(p.X, p.Z, 24) < River.Width * .85f ? 0 : 1;
        float High(Vector3 p) => Maths.Smooth(120, 260, p.Y);
        Grass = World.Meadow(.36f, 75, .5f); foreach (var c in Grass.Crops) { c.Heights = new(2.2f, SnowLine - 40); c.Where = Free; c.Tall = Homestead.Long; }
        Trees = World.Spawn("Forest").Add<Scatter>(s =>
        {
            Crop Kind(float every, float groves, int seed, Func<Vector3, float> where, Vector2 size, params Mesh[] trees) => new() { Meshes = trees, Every = every, Groves = groves, GroveSize = 90, Size = size, PictureFrom = 110, MaxSlope = 33, Sink = .12f, Heights = new(3.5f, TreeLine), Solid = Shape.Capsule(.26f, 4).At(new(0, 2, 0)), Where = where, Seed = seed };
            s.Add(Kind(8.4f, .84f, 11, p => Free(p) * (1 - High(p)), new(.62f, 1.6f), Flora.Oak(1), Flora.Oak(2, 11), Flora.Birch(1), Flora.Birch(2, 9)));
            s.Add(Kind(7.5f, .8f, 12, p => Free(p) * Maths.Lerp(.35f, 1, High(p)) * Maths.Smooth(TreeLine, TreeLine - 70, p.Y), new(.6f, 1.6f), Flora.Pine(1), Flora.Pine(2, 17), Flora.Pine(3, 11)));
            s.Add(new() { Meshes = [Flora.Bush(1), Flora.Bush(2, 1.5f)], Every = 9, Groves = .7f, GroveSize = 40, Distance = 150, MaxSlope = 34, Heights = new(2.5f, 260), Sink = .08f, Where = Free, Seed = 13 });
            s.Add(new() { Meshes = [Flora.Fern(1), Flora.Fern(2, .8f)], Every = 3.4f, Groves = .85f, GroveSize = 30, Distance = 60, MaxSlope = 36, Heights = new(4, 240), Shadows = false, Tilt = true, Where = p => Free(p) * .7f, Seed = 14 });
            var stone = Surfaces.Rock(Scan.MossRock, 2);
            s.Add(new() { Meshes = [.. Enumerable.Range(0, 4).Select(i => Mesh.Rock(2.4f, 30 + i, .5f))], Material = stone, Every = 26, Size = new(.3f, 1.8f), Groves = .6f, Distance = 420, MaxSlope = 55, Heights = new(1, 900), Tilt = true, Sink = .5f, KeepOffPaths = false, Solid = Shape.Ball(1), Where = p => Free(p) * Maths.Lerp(.35f, 1, Maths.Smooth(60, 300, p.Y)), Seed = 15 });
        });
        Trees.Node.Add<Wildlife>();
        // Under the trees below Ravenwood it is cooler, and light falls through a thin mist.
        World.Spawn<LookZone>(Ground.On(-230, 60, 8), z => { z.Size = new(260, 50, 360); z.Blend = 70; z.Fog = .0035f; z.FogColor = "#8fa8a0"; z.Warmth = -.22f; z.DarkTint = "#5f8a86"; z.Contrast = 1.06f; z.ShaftStrength = .4f; });
        foreach (var s in new[] { Trees, Grass })
        {
            s.Clearings.Add(new(Village.X, Village.Z, s == Trees ? 58 : 7)); s.Clearings.Add(new(Pier.X, Pier.Z, 12));
            foreach (var h in Hills) s.Clearings.Add(new(h.X, h.Z, s == Trees ? 19 : 5));
            if (s == Trees) for (int i = 0; i < 7; ++i) { var m = Meadow + Maths.Around(i * 51) * 42; s.Clearings.Add(new(m.X, m.Z, 44 + 9 * MathF.Sin(i * 2.4f))); }
        }
        foreach (var t in Trails) for (int i = 0; i < t.Count; i += 2) Trees.Clearings.Add(new(t[i].X, t[i].Z, 3.4f));
    }
}
