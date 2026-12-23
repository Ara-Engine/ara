/// <summary>The mountain and what is left of the abbey on it: a road up to the gate, the lower court, the cloister, a bridge, and the church at the end of the rock. North is +Z and the way up.</summary>
static class Abbey
{
    public const float Court = 8, Garth = 12, Nave = 15;
    public static readonly Vector3 Start = new(-5, 0, -122), Gate = new(0, Court, -57), Altar = new(0, Nave + 1, 106);
    static readonly Vector3[] road = [new(-3, -1, -138), Start, new(-12, 1.6f, -104), new(-9, 3.8f, -87), new(-1, 6.2f, -72), new(0, 8, -60), new(0, 8, -50)];
    static Terrain land = null!;
    public static Vector3 On(float x, float z) => land.On(x, z);

    public static void Make()
    {
        Sky(); land = World.Terrain(2048, 2048, Height, Ground());
        land.PaintPath(road, 3.2f, new Color(1, 0, 0), .5f); Cliffs(); Gatehouse(); LowerCourt(); Cloister(); Bridge(); Forecourt(); Church(); Drifts(); Things(); Trees();
    }
    static Material Ground() { var m = Surfaces.Terrain(rock: .3f, stone: "#77706b", stoneScan: Scan.Cliff, snowScan: Scan.Snow); m.Surface = "Mountain"; return m; }
    static void Sky()
    {
        var w = Weather.Winter; w.Clouds = .3f; w.Snow = .46f; w.Snowfall = .12f; w.Fog = .05f; w.FogBase = -120; w.FogTop = -30; w.FogStart = 60; w.Haze = 1.1f; w.Wind = new(2.5f, 0, -1.5f); w.Sounds = .5f; w.Ambient = "#1c3050"; w.Grade = Dusk(); World.Weather = w; World.Sun(347, 5.6f, 11, new(1, .95f, .89f)); World.Picture.Contrast = 1.14f; World.Picture.Exposure = .62f; World.Picture.Saturation = 1.06f;
    }

    /// <summary>The colours of the last light, as a film would show them: what lies in shade turns cold, light stays warm, and fire is left alone.</summary>
    static Texture Dusk()
    {
        var strip = new uint[256 * 16]; for (int g = 0; g < 16; ++g) for (int b = 0; b < 16; ++b) for (int r = 0; r < 16; ++r)
        {
            var c = new Vector3(r, g, b) / 15; float light = Vector3.Dot(c, new(.3f, .59f, .11f)), most = MathF.Max(c.X, MathF.Max(c.Y, c.Z)), vivid = most > 0 ? 1 - MathF.Min(c.X, MathF.Min(c.Y, c.Z)) / most : 0, cold = (1 - Maths.Smooth(.3f, .82f, light)) * (1 - Maths.Smooth(.25f, .7f, vivid));
            c *= Vector3.Lerp(new(1.02f, 1, .97f), new(.85f, .96f, 1.18f), cold); strip[g * 256 + b * 16 + r] = new Color(Math.Min(c.X, 1), Math.Min(c.Y, 1), Math.Min(c.Z, 1)).Bytes;
        }
        return Texture.Create(256, 16, strip, color: false, mips: false);
    }

    // ---- the land
    static float Along(float z, ReadOnlySpan<(float z, float y)> line) { for (int i = 1; i < line.Length; ++i) if (z < line[i].z) return Maths.Lerp(line[i - 1].y, line[i].y, Maths.Smooth(line[i - 1].z, line[i].z, z)); return line[^1].y; }
    /// <summary>The edge of the shelf is round, not a fold.</summary>
    static float Ease(float o) => o < 0 ? 0 : o < 7 ? o * o / 14 : o - 3.5f;
    static float Height(float x, float z)
    {
        // The shelf the abbey stands on: how high it is, where its middle runs and how wide it is
        float high = Along(z, [(-240, -40), (-138, -1), (-122, 0), (-104, 1.6f), (-87, 3.8f), (-72, 6.2f), (-59, Court), (-15, Court), (-11, Garth), (34, Garth), (62, Nave - 1), (124, Nave - 1), (170, -60)]);
        if (z is > -16.5f and < -8.6f) high = Maths.Lerp(z > -9.3f ? Garth : Court, high, Maths.Smooth(3.1f, 4, MathF.Abs(x))); // room for the stair
        float middle = Along(z, [(-240, 10), (-138, -3), (-122, -5), (-104, -12), (-87, -9), (-72, -1), (-60, 0), (200, 0)]), wide = Along(z, [(-240, 2), (-122, 4.5f), (-72, 5), (-60, 23), (-14, 23), (-10, 22), (30, 22), (36, 9), (62, 10), (70, 20), (122, 17), (130, 5)]);
        float d = x - middle, out_ = Ease(MathF.Abs(d) - wide), rough = Noise.Fbm(x * .021f, z * .021f, 5, seed: 3), crag = Noise.Ridged(x * .013f + 5, z * .013f, 5, seed: 9);
        float side = 0; if (out_ > 0) side = d < 0 ? -(out_ * 1.25f + MathF.Min(out_, 24) * .5f) + rough * MathF.Min(out_, 40) * .55f : (z < 66 ? out_ * Maths.Lerp(1.05f, -1.3f, Maths.Smooth(24, 72, z)) : -out_ * 1.3f) + (crag - .4f) * MathF.Min(out_, 60) * 1.1f;
        float y = high + side; float gap = MathF.Exp(-MathF.Pow((z - 48) / 8.5f, 4)); y -= gap * (34 + rough * 8); y += rough * .25f; if (z < -64) y += (.5f + Noise.Fbm(x * .16f, z * .16f, 3, seed: 13)) * .9f * Maths.Smooth(1.5f, 5, MathF.Abs(d));
        // Beyond: a valley full of fog in the west and north, and peaks all around it
        float far = new Vector2(x, z).Length(), peaks = Noise.Ridged(x * .0016f + 3, z * .0016f + 1, 6, seed: 21), floor = -190 + 420 * MathF.Pow(peaks, 1.7f) * Maths.Smooth(260, 620, far) + 40 * rough;
        float massif = 170 * Maths.Smooth(70, 330, x - z * .25f) * (.55f + .8f * crag); if (x > 0) y = MathF.Min(y, 60 + massif + crag * 40); return Maths.Lerp(MathF.Max(y, floor + massif), floor + massif, Maths.Smooth(150, 420, far));
    }
    static ModelView Rock(string name, Vector3 at, float yaw, float scale, float pitch = 0, bool solid = true) { var v = World.Model($"Models/{name}/{name}.gltf", at, scale, Maths.Angles(pitch, yaw, 0)); v.Tint = new(.62f, .64f, .68f); v.Node.Name = "Rock"; v.Shadows = solid; if (solid) v.Node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Fit = Fit.Exact; }); return v; }
    static void Cliffs()
    {
        const string cliff = "namaqualand_cliff_02", side = "mountainside", stone = "namaqualand_boulder_05";
        // Along the road: rock on the right, a few stones at the drop on the left
        Rock(cliff, new(6, -3, -131), 285, .9f); Rock(side, new(4.5f, -2.5f, -118), 262, 1.1f); Rock(cliff, new(-1, -1.5f, -104), 250, .8f); Rock(side, new(-1.5f, 0, -91), 245, .9f); Rock(cliff, new(6.5f, 2.5f, -77), 240, .85f); Rock(cliff, new(15, 5, -66), 200, .8f);
        foreach (var (x, z, s, yaw) in ((float, float, float, float)[])[(-10.5f, -124, 2.4f, 20), (-17.5f, -106, 2.8f, 130), (-16.5f, -99, 1.6f, 200), (-15, -90, 2.2f, 75), (-8, -76, 2.6f, 300), (-6.5f, -68, 1.7f, 10)]) Rock(stone, On(x, z) - Vector3.UnitY * .15f * s, yaw, s);
        // Under the walls and in the chasm
        for (int i = 0; i < 5; ++i) Rock(cliff, new(-26.5f + i % 2, -4.5f, -52 + i * 13), 88 + i * 7, 1.5f, solid: false);
        Rock(cliff, new(-13, -2, 36), 175, 1.6f, solid: false); Rock(cliff, new(12, -4, 35), 190, 1.7f, solid: false); Rock(side, new(-12, -1, 62), 10, 1.8f, solid: false); Rock(side, new(12, 0, 62), -15, 1.7f, solid: false); Rock(cliff, new(-21, 1, 88), 85, 1.7f, solid: false); Rock(cliff, new(-19, 1, 112), 100, 1.6f, solid: false); Rock(cliff, new(4, 0, 125), 176, 1.7f, solid: false);
    }
    static void Trees()
    {
        var pines = new Scatter { Clearings = { new(0, -36, 34), new(0, 9, 34), new(0, 48, 24), new(0, 94, 36), new(-9, -100, 8), new(-5, -122, 7.5f), new(-4, -80, 7.5f), new(0, -68, 9), new(-11, -108, 7), new(-8, -90, 7) } }; var node = World.Spawn("Trees"); node.Add(pines);
        pines.Add(new Crop { Meshes = [Flora.Pine(1, 15), Flora.Pine(2, 11), Flora.Pine(4, 18)], Every = 5.5f, Size = new(.5f, 1.15f), PictureFrom = 90, MaxSlope = 50, Heights = new(-70, 70), Groves = .7f, KeepOffPaths = true, Seed = 5 });
        pines.Add(new Crop { Meshes = [Mesh.Rock(.9f, 1, .5f), Mesh.Rock(1.3f, 2, .6f), Mesh.Rock(.6f, 3, .4f)], Material = Surfaces.Rock(Scan.Cliff, 1, color: "#4a4644"), Every = 6, Size = new(.4f, 1.6f), Distance = 160, MaxSlope = 60, Tilt = true, Sink = .15f, Seed = 8 });
        World.Show(Flora.Dead(3, 8.5f), null, new(-6, Garth, 9), body: null).Name = "Tree"; World.Show(Flora.Dead(7, 7), null, new(12, Court, -29)).Name = "Tree"; World.Show(Flora.Dead(9, 6), null, On(-15, -112)).Name = "Tree";
    }

    // ---- the parts of the abbey
    /// <summary>A wall from one place to another. Doors and windows count metres from its beginning.</summary>
    static Mason Side(uint seed, Vector3 from, Vector3 to, float thick, float[] heights, (float x, float width, float spring, float rise, float sill)[]? holes = null, float course = .36f, float stone = .72f, float low = 0)
    {
        var way = to - from; float length = way.Flat().Length(); var m = new Mason(seed).Move(from, MathF.Atan2(-way.Z, way.X) / Maths.Degrees); var open = holes?.Select(h => (h.sill, so: Mason.Opening(h.x, h.width, h.spring, h.rise, .16f))).ToArray();
        m.Wall(length, thick, m.Ruin(length, heights), open == null ? null : (x, y) => { foreach (var (sill, so) in open) if (y > sill && so(x, y)) return true; return false; }, course, stone, low);
        foreach (var h in holes ?? []) { var at = m.At; m.Arch(h.x, h.width, h.spring, h.rise, thick, legs: h.sill <= 0); m.At = at; if (h.sill > 0) { for (int s = -1; s <= 1; s += 2) m.Post(h.x + s * (h.width / 2 + .19f), h.sill, h.spring, .39f, thick + .1f); m.Block(new(h.x, h.sill - .05f, 0), new(h.width + .8f, .22f, thick + .24f)); } }
        return m;
    }
    static void Tower(uint seed, Vector3 at, float size, float height, float broken, bool belfry = false)
    {
        float h = size / 2; for (int i = 0; i < 4; ++i)
        {
            var a = Maths.Yaw(i * 90); var from = at + Vector3.Transform(new(-h, 0, -h + .5f), a); var to = at + Vector3.Transform(new(h, 0, -h + .5f), a); float t0 = i is 0 or 3 ? height : height - broken, t1 = i is 0 or 1 ? height - broken : height; if (i == 0) (t0, t1) = (height, height - broken * .4f);
            Side(seed + (uint)i, from, to, 1, [t0, (t0 + t1) / 2 + .6f, t1], belfry ? [(size / 2 - 1.1f, 1.3f, height - 5, 1.1f, height - 9), (size / 2 + 1.1f, 1.3f, height - 5, 1.1f, height - 9), (size / 2, .6f, height * .45f, .5f, height * .45f - 2)] : [(size / 2, .5f, height * .55f, .4f, height * .55f - 1.6f)], .46f, .9f).Make("Tower");
        }
    }
    static void Gatehouse()
    {
        Side(10, new(-22, Court, -57), new(22, Court, -57), 1.7f, [6, 7.5f, 8.2f, 8, 6.4f, 4, 5], [(22, 4.4f, 3, 2.9f, 0)]).Make("Gate");
        Tower(20, new(-7.6f, Court - 1, -58), 6, 15, 3); Tower(30, new(8, Court - 1, -58), 6, 8.5f, 5); var m = new Mason(40).Move(default); m.Rubble(new(9, Court, -62.5f), 5, 90, p => MathF.Max(land.Height(p.X, p.Z), Court - 1)); m.Rubble(new(12, Court, -53), 4.5f, 80, _ => Court); m.Make("Rubble");
        var f = new Mason(41); f.Floor(new(-2.6f, -64), new(2.6f, -50), Court + .06f, gone: .12f); f.Make("Paving");
    }
    static void LowerCourt()
    {
        Side(50, new(-21.5f, Court - 9, -57), new(-21.5f, Court - 9, -17), 1.4f, [10.2f, 10.2f, 9.6f, 10.3f, 9.1f, 10.4f], null, .46f, .95f).Make("Parapet");
        Side(51, new(21.5f, Court, -17), new(21.5f, Court, -57), 1.2f, [8.5f, 9.5f, 7, 8.6f, 4.5f, 3], [(7, 1.6f, 5.6f, 1.6f, 3.4f), (14, 1.6f, 5.6f, 1.6f, 3.4f), (21, 1.6f, 5.6f, 1.6f, 3.4f)]).Make("Wall");
        // The terrace above it, and the stair
        Side(52, new(-22, Court, -16.6f), new(-3.6f, Court, -16.6f), 1.4f, [5.2f, 5.3f, 4.9f, 5.4f], null, .42f, .9f).Make("Terrace"); Side(53, new(3.6f, Court, -16.6f), new(22, Court, -16.6f), 1.4f, [5.4f, 5.2f, 4.7f, 5.2f], null, .42f, .9f).Make("Terrace");
        var stair = new Mason(54); stair.Move(new(0, Court, -17.6f)); float far = stair.Steps(default, 6.6f, Garth - Court); stair.Make("Stair"); Side(55, new(-3.7f, Court, -9), new(-3.7f, Court, -17.5f), .9f, [5.2f, 4.6f, 3], null, .42f).Make("Rail"); Side(56, new(3.7f, Court, -17.5f), new(3.7f, Court, -9), .9f, [2.6f, 4.4f, 5.2f], null, .42f).Make("Rail");
        // What was the refectory
        Side(57, new(-18, Court, -42), new(-7, Court, -42), .8f, [4.6f, 5.4f, 3, 1.2f], [(4, 1.3f, 2, .9f, 0)]).Make("Wall"); Side(58, new(-7, Court, -42), new(-7, Court, -26), .8f, [1.6f, .8f, 2.4f, 3.6f, 1.4f], [(11, 1.5f, 2.1f, 1, 0)]).Make("Wall"); Side(59, new(-7, Court, -26), new(-18, Court, -26), .8f, [1.4f, 3.4f, 4.4f, 3], null).Make("Wall");
        // A walk along the wall, for whoever keeps watch
        var walk = new Mason(60); walk.Move(new(18.9f, Court, -20.6f), 180); walk.Steps(default, 2.4f, 3.2f); walk.Move(default); walk.Floor(new(17.4f, -44), new(20.8f, -27.4f), Court + 3.2f, gone: 0); walk.Solid(new(19.1f, Court + 1.55f, -35.7f), new(3.4f, 3.3f, 16.6f)); walk.Make("Walk"); Side(61, new(17.5f, Court, -44), new(17.5f, Court, -27.4f), .5f, [3, 3, 3]).Make("Walk");
        var m = new Mason(62); m.Floor(new(-20.6f, -56), new(20.6f, -17.4f), Court + .05f, (x, z) => Noise.Fbm(x * .09f, z * .09f, 3, seed: 5) > .1f || x < -7 && z is > -42 and < -26 || x > 17.4f && z is > -44 and < -20, gone: .06f); m.Make("Paving");
        var r = new Mason(63); r.Rubble(new(-3, Court, -40), 4, 70, _ => Court); r.Rubble(new(19, Court, -51), 5, 90, _ => Court); r.Rubble(new(-15, Court, -29), 4, 60, _ => Court); r.Make("Rubble"); Well(new(4, Court, -36));
    }
    /// <summary>Snow blown against the walls. From one end to the other with the open ground on the left.</summary>
    static void Drifts()
    {
        var m = new Mason(180); void Against(float x0, float z0, float x1, float z1, float y, float high = .5f, float reach = 1.6f) => m.Drift(new(x0, y, z0), new(x1, y, z1), high, reach); const float c = Court, g = Garth, n = Nave;
        Against(-20.8f, -56.1f, -3, -56.1f, c, .8f, 2.2f); Against(3, -56.1f, 17, -56.1f, c, .6f); Against(-20.8f, -18, -20.8f, -56, c, .45f); Against(20.9f, -56, 20.9f, -45, c, .9f, 2.4f); Against(21, -17.3f, 4.2f, -17.3f, c, .6f); Against(-4.2f, -17.3f, -20.8f, -17.3f, c, .9f, 2.4f); Against(17.2f, -44, 17.2f, -27.6f, c, .55f);
        Against(21, -57.9f, 11.2f, -57.9f, c - .1f, 1, 2.8f); Against(-10.8f, -57.9f, -21, -57.9f, c - .1f, .7f, 2); Against(-7.4f, -42.4f, -12.6f, -42.4f, c, .7f); Against(-15.2f, -42.4f, -18, -42.4f, c, .5f); Against(-7.4f, -26.5f, -7.4f, -29, c, .5f, 1.2f); Against(-17.8f, -41.5f, -15.3f, -41.5f, c, .4f, 1); Against(-6.5f, -41.6f, -6.5f, -32.4f, c, .5f, 1.3f); Against(-17.8f, -25.5f, -7, -25.5f, c, .7f, 1.8f);
        Against(-3.2f, 27.2f, -19, 27.2f, g, .35f, 1.1f); Against(19, 27.2f, 3.2f, 27.2f, g, .6f, 1.7f); Against(18.8f, -8, 18.8f, 27, g, .8f, 2.3f); Against(3.2f, -8.3f, 18.6f, -8.3f, g, .6f); Against(-18.6f, -8.3f, -3.2f, -8.3f, g, .45f); Against(-11.3f, 20.6f, -11.3f, 10.8f, g, .4f, 1.3f); Against(-11.3f, 7.8f, -11.3f, -1.6f, g, .35f, 1.2f); Against(11, 20.8f, 1.8f, 20.8f, g, .4f, 1.3f); Against(-1.8f, 20.8f, -11, 20.8f, g, .35f, 1.2f);
        Against(10.4f, 72, 10.4f, 115, n, .7f, 2); Against(-10.4f, 115, -10.4f, 72, n, .5f, 1.6f); Against(10.4f, 115.2f, -10.4f, 115.2f, n, .4f, 1.2f); Against(10.6f, 69.9f, 3, 69.9f, n - 1, .6f, 1.6f); m.Make("Drifts");
    }
    /// <summary>What somebody left behind: saints by the way, a fallen trunk, crates by the stair to the wall.</summary>
    static Material? Saint;
    static void Things()
    {
        const string saint = "gothic_statue", trunk = "dead_tree_trunk_02", crate = "wooden_crate_01";
        void Plinth(Vector3 at, float yaw) { var m = new Mason((uint)(200 + at.X)) { Casts = true }.Move(at, yaw); m.Block(new(0, .15f, 0), new(1.1f, .4f, 1.1f)); m.Block(new(0, .62f, 0), new(.8f, .56f, .8f)); m.Block(new(0, .95f, 0), new(.98f, .14f, .98f)); m.Solid(new(0, .5f, 0), new(1, 1, 1), false); m.Make("Plinth"); var v = Rock(saint, at + Vector3.UnitY * 1.01f, yaw, 1.2f); v.Tint = Color.White; if (Saint == null) { Saint = v.Model!.Materials[0].Copy(); Saint.Map = Saint.SurfaceMap = null; Saint.Color = "#b8b1a6"; Saint.Roughness = .9f; } v.Dress(v.Model!.Materials[0].Name, Saint); }
        Plinth(On(-9.4f, -117), 60); Plinth(new(-18.2f, Court, -19.2f), 135); Plinth(new(-17.6f, Garth, 26), 150); Plinth(new(17.6f, Garth, 26), 210); Plinth(new(-8.8f, Nave, 112), 150); Plinth(new(8.8f, Nave, 112), 210);
        Rock(trunk, On(-1.2f, -114.5f), 20, 1); Rock(trunk, On(-13.5f, -82), 130, 1);
        foreach (var (x, y, z, yaw) in ((float, float, float, float)[])[(16.2f, Court, -20, 12), (16.4f, Court, -21.3f, 40), (16.25f, Court + .62f, -20.6f, 70), (-5, Court, -40.4f, 20), (18, Garth, -6.6f, 65)]) Rock(crate, new(x, y + .02f, z), yaw, 1);
    }
    static void Well(Vector3 at)
    {
        var m = new Mason(70) { Casts = true }.Move(at); for (int row = 0; row < 3; ++row) for (int i = 0; i < 12; ++i) { float a = (i + row * .5f) * 30; m.Block(Vector3.Transform(new(0, .17f + row * .32f, 1.15f), Maths.Yaw(a)), new(.6f, .31f, .36f), 1, 0, Maths.Yaw(a)); } m.Solid(new(0, .5f, 0), new(2.1f, 1, 2.1f), false); m.Make("Well");
        World.Show(Mesh.Cylinder(.98f, .1f), new Material("#06080b", .1f), at + Vector3.UnitY * .5f);
    }
    static void Cloister()
    {
        const float y = Garth; Side(80, new(-19.5f, y - 4, -9), new(-19.5f, y - 4, 28), 1.2f, [9, 10.6f, 10, 8, 6.4f, 9], [(12, 1.3f, 7.2f, 1.2f, 5.6f), (18, 1.3f, 7.2f, 1.2f, 5.6f), (24, 1.3f, 7.2f, 1.2f, 5.6f)], .42f).Make("Wall"); Side(81, new(19.5f, y - 1, 28), new(19.5f, y - 1, -9), 1.2f, [7.5f, 8, 7, 8.4f, 7.6f]).Make("Wall");
        Side(82, new(-19.5f, y, 28), new(19.5f, y, 28), 1.4f, [6.5f, 7, 8, 7, 5, 6], [(19.5f, 3.4f, 2.6f, 2.4f, 0)]).Make("Wall"); Side(83, new(19.5f, y, -9), new(-19.5f, y, -9), 1.2f, [6, 5, 3.4f, 5.4f, 6.4f], [(19.5f, 5, 2.6f, 2.8f, 0)]).Make("Wall");
        // The arcades around the garth, each on its columns
        (Vector3 a, Vector3 b, float[] top, int from, int to)[] sides = [(new(-11.6f, y, -2.1f), new(-11.6f, y, 21.1f), [5, 5.2f, 5, 5.2f], 0, 99), (new(-11.6f, y, 21.1f), new(11.6f, y, 21.1f), [5.2f, 5, 4.6f, 5.2f], 0, 99), (new(11.6f, y, 21.1f), new(11.6f, y, -2.1f), [5, 4.6f, .4f, .2f], 0, 5), (new(11.6f, y, -2.1f), new(-11.6f, y, -2.1f), [.2f, 3.6f, 5, 5.2f], 1, 99)];
        const int bays = 8; const float bay = 23.2f / bays; uint seed = 84;
        foreach (var (a, b, top, from, to) in sides)
        {
            var way = (b - a).Unit(); var m = new Mason(seed++).Move(a, MathF.Atan2(-way.Z, way.X) / Maths.Degrees); var holes = Enumerable.Range(0, bays).Where(i => i != 3 && i != 4 || true).Select(i => Mason.Opening((i + .5f) * bay, bay - .62f, 2.7f, 1.35f, .1f)).ToArray(); var ruin = m.Ruin(23.2f, top);
            m.Wall(23.2f, .52f, x => ruin(x), (x, h) => { foreach (var o in holes) if (o(x, h)) return true; return false; }, .3f, .6f, 2.72f);
            for (int i = 0; i < bays; ++i) if (ruin((i + .5f) * bay) > 4.3f) m.Arch((i + .5f) * bay, bay - .62f, 2.7f, 1.35f, .52f, .26f, false);
            for (int i = 0; i <= bays; ++i) { bool gone = ruin(i * bay) < 2.6f; if (i is 0 or bays) { if (a.X != b.X) continue; m.Block(new(i * bay, 1.35f, 0), new(.8f, 2.7f, .8f)); m.Solid(new(i * bay, 1.35f, 0), new(.8f, 2.7f, .8f)); } else m.Column(new(i * bay, 0, 0), .19f, gone ? m.Dice.Range(.8f, 2f) : 2.72f, gone); }
            // A low wall under the arches with a way through in the middle
            for (int i = 0; i < bays; ++i) if (i is not (3 or 4)) { m.Block(new((i + .5f) * bay, .24f, 0), new(bay - .1f, .48f, .42f), 1, 1 << 2); m.Solid(new((i + .5f) * bay, .24f, 0), new(bay, .48f, .42f)); }
            m.Make("Arcade");
        }
        Roof(new(-19, y, 21), 23, 90, 7.2f); Roof(new(11, y, 27.4f), 22, 180, 6.2f);
        var floor = new Mason(90); floor.Floor(new(-19, -8.4f), new(19, 27.4f), y + .05f, (x, z) => MathF.Abs(x) < 11.4f && z is > -1.9f and < 20.9f && !(MathF.Abs(x) < 1.6f), gone: .03f, slab: .8f); floor.Make("Paving"); var r = new Mason(91); r.Rubble(new(11, y, 3), 5, 130, _ => y); r.Rubble(new(15, y, 14), 4, 60, _ => y); r.Rubble(new(0, y, -7), 3, 30, _ => y); r.Make("Rubble"); Well(new(4.5f, y, 9.5f));
    }
    /// <summary>What is left of a lean-to: rafters, and shingles under snow on some of them. x runs along the wall, the roof falls towards z.</summary>
    static void Roof(Vector3 at, float length, float yaw, float deep)
    {
        var dice = new Rng(12); var mesh = Mesh.Build(b =>
        {
            b.Detail = true; var tilt = MathF.Atan2(1.9f, deep); float slope = MathF.Sqrt(deep * deep + 1.9f * 1.9f); void Beam(Vector3 p, Vector3 size, float pitch = 0, float turn = 0) { b.Place = Matrix4x4.CreateFromQuaternion(Maths.Angles(pitch, turn, 0)) * Matrix4x4.CreateTranslation(p); b.RoundBox(default, size, .02f, 1); b.Place = Matrix4x4.Identity; }
            b.Part(Timber); Beam(new(length / 2, 5.25f, deep), new(length, .22f, .2f)); Beam(new(length / 2, 7.1f, .15f), new(length, .2f, .2f));
            for (float x = .4f; x < length; x += .82f) { bool fell = dice.Chance(.22f); if (fell && dice.Chance(.5f)) continue; Beam(new(x, 6.25f, deep / 2 + .15f), new(.14f, .18f, slope + .5f), tilt / Maths.Degrees + (fell ? dice.Range(6f, 13f) : 0), fell ? dice.Range(-9f, 9f) : dice.Range(-1f, 1f)); }
            b.Part(Shingle); for (float x = 0; x < length - .5f; x += 1.64f) for (int k = 0; k < 5; ++k) if (Noise.Fbm(x * .13f + at.X, k * .4f, 2) < .16f) { float t = (k + .5f) / 5; var p = new Vector3(x + .82f, Maths.Lerp(7.25f, 5.42f, t), deep * t + .15f); Beam(p, new(1.66f, .07f, slope / 5 + .12f), tilt / Maths.Degrees + 1.5f, 0); }
        });
        var n = World.Show(mesh, null, at, Maths.Yaw(yaw), name: "Roof");
    }
    public static readonly Material Timber = Surfaces.Wood(-.1f, weather: .8f, color: "#4a3c30"), Shingle = Surfaces.Shingles(.16f, .22f, .9f, color: "#4b443d"), Iron = Surfaces.Metal(rust: .55f, color: "#3a3634");
    static void Bridge()
    {
        // Two tall faces with three arches, the way between them and what keeps one from falling
        const float from = 30, to = 65, deep = 34; float length = to - from; float Deck(float x) => deep + Maths.Lerp(0, Nave - 1 - Garth, Maths.Smooth(0, length, x)) + MathF.Sin(x / length * MathF.PI) * .9f; (float x, float width, float spring, float rise)[] arches = [(5.6f, 7.4f, deep - 7, 4.4f), (17.5f, 11, deep - 9, 7), (29.4f, 7.4f, deep - 6, 4.4f)];
        foreach (int s in (int[])[-1, 1])
        {
            var m = new Mason((uint)(100 + s)).Move(new(s * 2.5f, Garth - deep, from), -90); var holes = arches.Select(a => Mason.Opening(a.x, a.width, a.spring, a.rise, .2f)).ToArray();
            m.Wall(length, .9f, x => Deck(x) + (s < 0 && x is > 19 and < 23.5f ? .1f : 1.05f + .1f * Noise.At(x * 1.3f, s)), (x, y) => { foreach (var o in holes) if (o(x, y)) return true; return false; }, .5f, 1.05f); foreach (var a in arches) m.Arch(a.x, a.width, a.spring, a.rise, .9f, .6f, false); m.Make("Bridge");
        }
        var way = new Mason(103); way.Move(new(0, Garth - deep, from), -90); for (float x = 0; x < length;) { float w = MathF.Min(length - x, way.Dice.Range(.7f, 1.1f)); for (float z = -2.1f; z < 2.05f;) { float d = MathF.Min(2.1f - z, way.Dice.Range(.8f, 1.5f)); if (2.1f - z - d < .35f) d = 2.1f - z; way.Block(new(x + w / 2, Deck(x + w / 2) - .1f + way.Dice.Range(-.01f, .012f), z + d / 2), new(w - .02f, .22f, d - .02f), .8f, 0, Maths.Angles(0, 0, MathF.Atan2(Deck(x + w) - Deck(x), w) / Maths.Degrees)); z += d; } way.Solid(new(x + w / 2, Deck(x + w / 2) - .5f, 0), new(w + .02f, 1.02f, 4.4f)); x += w; }
        // Under the way, seen through the arches
        way.Make("Way"); var floor = new Mason(104); floor.Floor(new(-6, 28.8f), new(6, 31), Garth + .04f); floor.Floor(new(-9, 64), new(9, 70), Nave - 1 + .05f, gone: .1f); floor.Make("Paving");
    }
    static void Church()
    {
        const float y = Nave, front = 71, end = 116, side = 11;
        Side(110, new(-side, y - 1, front), new(side, y - 1, front), 1.8f, [14, 17, 19, 15, 11], [(11, 4.6f, 4.4f, 3.7f, 0), (6, 1.1f, 11.6f, 1.2f, 8.6f), (11, 1.3f, 13.4f, 1.4f, 9.6f), (16, 1.1f, 11.6f, 1.2f, 8.6f)], .44f, .9f).Make("Front"); Tower(120, new(-15.4f, y - 1.5f, 75), 8, 31, 8, true);
        for (int s = -1; s <= 1; s += 2)
        {
            var windows = Enumerable.Range(0, 6).Select(i => (4.4f + i * 7.2f, 2.1f, 6.4f, 2.4f, 3f)).ToArray(); var (a, b) = (new Vector3(s * side, y - 1, front), new Vector3(s * side, y - 1, end)); if (s > 0) { (a, b) = (b, a); windows = [.. windows.Select(w => w with { Item1 = end - front - w.Item1 })]; }
            var m = Side((uint)(130 + s), a, b, 1.1f, s < 0 ? [12, 11.6f, 12, 9, 6.5f, 10, 13] : [13, 12, 7, 3.4f, 5, 9.5f, 12], windows, .42f, .85f); foreach (var w in windows) { m.Post(w.Item1, 3, 7.4f, .16f, .3f); } m.Make("Aisle");
            // Buttresses outside
            var p = new Mason((uint)(140 + s)); for (int i = 0; i <= 6; ++i) { float z = front + .8f + i * 7.2f; for (float h = 0; h < 8.5f; h += .45f) p.Block(new(s * (side + 1.1f - h * .06f), y - 1 + h + .22f, z), new(1.5f - h * .12f, .44f, 1.05f)); p.Solid(new(s * (side + 1.1f), y + 3, z), new(1.4f, 8, 1)); } p.Make("Buttress");
            Nave_(s);
        }
        Rose(new(0, y, end)); var floor = new Mason(150); floor.Floor(new(-side + .5f, front - .9f), new(side - .5f, end - .5f), y + .02f, (x, z) => Noise.Fbm(x * .12f, z * .12f, 3, seed: 8) > .28f, gone: .04f); floor.Solid(new(0, y - .55f, (front + end) / 2), new(side * 2, 1.1f, end - front)); floor.Move(new(0, y - 1, front - 2.6f)).Steps(default, 7, 1, .42f); floor.Make("Paving");
        // Steps to the altar, and the great bowl that has gone cold
        var altar = new Mason(151) { Casts = true }.Move(Altar with { Y = y } - Vector3.UnitZ * 0); for (int ring = 0; ring < 3; ++ring) { float r = 4.4f - ring * .7f; int n = (int)(r * 6.28f / 1.1f); for (int i = 0; i < n; ++i) { float a = i * 360f / n; altar.Block(Vector3.Transform(new(0, .17f + ring * .33f, r - .6f), Maths.Yaw(a)), new(r * 6.28f / n + .02f, .34f, 1.25f), .7f, 1 << 2, Maths.Yaw(a)); } altar.Solid(new(0, .17f + ring * .33f, 0), new(r * 1.8f, .34f, r * 1.8f), false); } altar.Make("Altar");
        var fallen = new Mason(152); fallen.Rubble(new(7, y, 92), 5, 150, _ => y); fallen.Rubble(new(-8, y, 98), 3.5f, 70, _ => y); fallen.Rubble(new(3, y, 113), 3, 60, _ => y); fallen.Rubble(new(9.5f, y - 1, 67), 4, 60, _ => y - 1); fallen.Make("Rubble");
    }
    /// <summary>What closes the place before the church: walls from the bridge around to its front.</summary>
    static void Forecourt()
    {
        uint seed = 190; foreach (int s in (int[])[-1, 1]) { Vector3[] way = [new(s * 3.3f, Nave - 2.6f, 60.4f), new(s * 9.4f, Nave - 2.6f, 61.6f), new(s * 15.6f, Nave - 2.6f, 65.4f), new(s < 0 ? -19 : 18.5f, Nave - 2.6f, 71.2f)]; float[][] tops = s < 0 ? [[2.9f, 3.4f, 5], [5.2f, 4, 3.2f], [3.4f, 5, 6.4f]] : [[2.9f, 3.2f, 3.4f], [3.2f, 3.4f, 5.6f], [5.4f, 6.4f, 4.6f]]; for (int i = 0; i < 3; ++i) Side(seed++, way[i], way[i + 1], 1, tops[i], null, .42f, .85f).Make("Wall"); }
        Side(seed, new(11.4f, Nave - 2, 71), new(18.8f, Nave - 2, 71), 1, [7, 5, 4.6f], null, .42f, .85f).Make("Wall");
    }
    /// <summary>The piers and arches between nave and aisle, some of the wall above them, and the first stones of the vault.</summary>
    static void Nave_(int s)
    {
        const float y = Nave, bay = 7.2f, first = 74.6f; const int bays = 5; var m = new Mason((uint)(160 + s)).Move(new(s * 6.2f, y, first), -90); var holes = Enumerable.Range(0, bays).Select(i => Mason.Opening((i + .5f) * bay, bay - 1.3f, 5.2f, 3.6f, .16f)).ToArray(); var ruin = m.Ruin(bays * bay, s < 0 ? [13.4f, 14, 13, 11.5f, 7.6f, 3] : [9.6f, 6, 2, 1, 6, 10.6f]);
        m.Wall(bays * bay, .9f, ruin, (x, h) => { foreach (var o in holes) if (o(x, h)) return true; return false; }, .4f, .8f, 5.2f);
        for (int i = 0; i < bays; ++i) { float mid = ruin((i + .5f) * bay), a = ruin(i * bay + .6f), b = ruin((i + 1) * bay - .6f); m.Arch((i + .5f) * bay, bay - 1.3f, 5.2f, 3.6f, .9f, .42f, false, a > 5.6f ? 0 : .5f, mid > 8.6f ? 1 : a > 5.6f ? .34f : b > 5.6f ? 1 : 0); }
        for (int i = 0; i <= bays; ++i)
        {
            float top = ruin(Math.Clamp(i * bay, .4f, bays * bay - .4f)); bool broken = top < 5; float h = broken ? MathF.Max(1.2f, top) : 5.2f; m.Column(new(i * bay, 0, 0), .5f, h, broken); foreach (var (dx, dz) in ((float, float)[])[(.48f, 0), (-.48f, 0), (0, .48f), (0, -.48f)]) m.Column(new(i * bay + dx, 0, dz), .15f, h * (broken ? m.Dice.Range(.5f, 1f) : 1), broken);
            if (top > 9) foreach (float along in (float[])[-3.6f, 3.6f, 0]) { m.Column(new(i * bay, 5.2f, s * .5f), .13f, 3.6f); m.Rib(new(i * bay, 8.7f, s * .55f), new(i * bay + along * .25f, 12.8f, s * 1.6f), new(i * bay + along, 14.6f, s * 5.6f), .3f, 0, m.Dice.Range(.35f, .8f)); }
        }
        m.Make("Nave");
    }
    static void Rose(Vector3 at)
    {
        const float r = 3.9f, high = 11.2f; var m = Side(170, at + new Vector3(11, -1, 0), at + new Vector3(-11, -1, 0), 1.5f, [11, 15, 20, 19, 13, 10], null, .44f, .9f, 99); m = new Mason(170).Move(at + new Vector3(-11, -1, 0)); var top = m.Ruin(22, 10, 14, 19.5f, 20, 14, 11); bool Hole(float x, float y) => new Vector2(x - 11, y - 1 - high).Length() < r + .2f;
        var lancets = new[] { Mason.Opening(4.5f, 1.4f, 6.2f, 1.5f, .16f), Mason.Opening(17.5f, 1.4f, 6.2f, 1.5f, .16f) }; m.Wall(22, 1.5f, top, (x, y) => Hole(x, y) || y > 3 && (lancets[0](x, y) || lancets[1](x, y)), .44f, .9f); m.Arch(4.5f, 1.4f, 6.2f, 1.5f, 1.5f, legs: false); m.Arch(17.5f, 1.4f, 6.2f, 1.5f, 1.5f, legs: false);
        m.Move(at + Vector3.UnitY * high); m.Ring(r, .5f, 1.7f, 44); m.Ring(r - .42f, .2f, .8f, 40); m.Ring(.62f, .22f, .5f, 12); var dice = new Rng(4);
        for (int i = 0; i < 12; ++i) { if (i is 2 or 3) continue; float a = i * 30 * Maths.Degrees, b = a + 15 * Maths.Degrees; var way = new Vector3(MathF.Cos(a), MathF.Sin(a), 0); m.Spoke(way * .84f, way * 2.5f, .14f, .34f); if (i is 1 or 4) continue; var c = new Vector3(MathF.Cos(b), MathF.Sin(b), 0) * 2.82f; m.Ring(.6f, .13f, .34f, 14, c); }
        m.Make("Rose");
        // Some of the glass is still there and catches the sun behind it
        var glass = Mesh.Build(g =>
        {
            Color[] tones = ["#d8431c", "#e08a1e", "#8a1f2c", "#c9a23c", "#2b4f8a", "#a83a18"]; for (int i = 0; i < 12; ++i) { float a = i * 30 * Maths.Degrees; if (dice.Chance(.8f) && i is not (2 or 3)) { g.Tint = dice.Pick(tones); Pane(g, a + .06f, a + .46f, .9f, 2.2f); } if (dice.Chance(.75f) && i is not (1 or 2 or 3 or 4)) { g.Tint = dice.Pick(tones); float b = a + 15 * Maths.Degrees; Disc(g, new Vector3(MathF.Cos(b), MathF.Sin(b), 0) * 2.82f, .52f); } }
        });
        World.Show(glass, new Material(Color.White, .25f) { Surface = "Glass", VertexColors = true }, at + Vector3.UnitY * high, name: "Glass");
        static void Pane(MeshBuilder g, float a, float b, float r0, float r1) { const int n = 6; for (int side = 0; side < 2; ++side) for (int i = 0; i < n; ++i) { float u = Maths.Lerp(a, b, i / (float)n), v = Maths.Lerp(a, b, (i + 1f) / n), z = side * .02f; Vector3 P(float t, float r) => new(MathF.Cos(t) * r, MathF.Sin(t) * r, z); Two(g, P(u, r0), P(v, r0), P(v, r1), P(u, r1), side == 0); } }
        static void Disc(MeshBuilder g, Vector3 c, float r) { const int n = 18; for (int side = 0; side < 2; ++side) for (int i = 0; i < n; ++i) { Vector3 P(int k) => c + new Vector3(MathF.Cos(k * 6.2832f / n) * r, MathF.Sin(k * 6.2832f / n) * r, side * .02f); Two(g, c + Vector3.UnitZ * side * .02f, P(i), P(i + 1), c + Vector3.UnitZ * side * .02f, side == 0); } }
        static void Two(MeshBuilder g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool back) { var n = back ? -Vector3.UnitZ : Vector3.UnitZ; int A = g.Vertex(a, n, new(a.X, a.Y)), B = g.Vertex(b, n, new(b.X, b.Y)), C = g.Vertex(c, n, new(c.X, c.Y)), D = g.Vertex(d, n, new(d.X, d.Y)); if (back) g.Triangle(A, C, B).Triangle(A, D, C); else g.Triangle(A, B, C).Triangle(A, C, D); }
    }
}
