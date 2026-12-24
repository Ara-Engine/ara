using System.Numerics;
using Ara;

static class LookTests
{
    static Vector3 Seen() { App.Simulate(.7f, true); var p = App.Pixels(out int w, out int h); double r = 0, g = 0, b = 0; foreach (var c in p) { r += c & 255; g += c >> 8 & 255; b += c >> 16 & 255; } return new Vector3((float)r, (float)g, (float)b) / p.Length; }
    [Test] static void AZoneBlendsInAndTheHigherOneWins()
    {
        World.Picture.AutoExposure = false; World.Sun(150, 40); World.Ground(100, Surfaces.Concrete()); var eye = World.Camera(new(0, 2, 0), new(0, 1, 5)).Node; void Go(float x) { eye.Position = new(x, 2, 0); }
        Seen(); var plain = Seen(); var red = World.Spawn<LookZone>(new(30, 0, 0), z => { z.Size = new(10, 10, 10); z.Blend = 10; z.Tint = new(1, .2f, .2f); z.Exposure = .5f; });
        var outside = Seen(); Go(20); var edge = Seen(); float half = red.Share; Go(30); var inside = Seen();
        World.Spawn<LookZone>(new(30, 0, 0), z => { z.Size = new(4, 10, 4); z.Round = true; z.Priority = 1; z.Exposure = 1; z.Tint = Color.White; }); var over = Seen();
        Check.That((plain - outside).Length() < 1.5f, $"Far from the zone nothing may change: {plain} and {outside}"); Check.That(half is > .4f and < .6f && red.Share == 1, $"Half way in it is {half:0.00}");
        Check.That(inside.Y < plain.Y * .45f && inside.X > inside.Y * 1.4f, $"Inside it is dark and red, but went from {plain} to {inside}"); Check.That(edge.Y < plain.Y - 8 && edge.Y > inside.Y + 8, $"On the way in it lies between: {edge}"); Check.That((over - plain).Length() < 6, $"The higher zone covers the lower one: {over}");
        World.Picture = new();
    }
    [Test] static void ARoofKeepsTheRainOut()
    {
        World.Picture = new() { AutoExposure = false, Bounce = Bounce.Sky }; World.Weather = Weather.Clear; World.Sun(150, 40); var dark = new Material("#101214", .9f); World.Ground(60, dark); World.Camera(new(0, 1.6f, -3), new(0, 1.2f, 3));
        // All around, so that nothing outside is seen
        World.Box(new(0, 3.2f, 0), new(9, .2f, 9), dark); foreach (var (x, z) in new[] { (-4.4f, 0f), (4.4f, 0f), (0f, 4.4f), (0f, -4.4f) }) World.Box(new(x, 1.6f, z), new(z == 0 ? .2f : 9, 3.2f, x == 0 ? .2f : 9), dark);
        World.Lamp(new(0, 2.6f, 0), Color.White, 60); Seen(); float Changes() { World.Weather.Rain = 0; Seen(); var dry = App.Pixels(out _, out _).ToArray(); World.Weather.Rain = 1; Seen(); int n = 0; var wet = App.Pixels(out _, out _); for (int i = 0; i < dry.Length; ++i) if (Math.Abs((int)(dry[i] >> 8 & 255) - (int)(wet[i] >> 8 & 255)) > 8) ++n; return 100f * n / dry.Length; }
        float inside = Changes(); Camera.Main!.Node.Position = new(0, 1.6f, -12); float outside = Changes(); World.Picture = new(); World.Weather = new();
        Check.That(inside < .1f && outside > .2f && outside > inside * 5, $"Rain changes {inside:0.000} % of the picture under a roof, which should be none, and {outside:0.000} % in the open");
    }
    /// <summary>The path tracer of --truth guesses nothing, so what the game draws has to come close to it: a room lit by the sun through its open side, where most light has bounced.</summary>
    [Test] static void TheLightIsWhatItShouldBe()
    {
        if (!Picture.RayTracing) return;
        World.Picture = Picture.For(Quality.High); World.Picture.AutoExposure = false; World.Weather = Weather.Clear; World.Sun(200, 35); World.Ground(60, new Material("#808080", .9f)); World.Camera(new(1.5f, 1.6f, -4.5f), new(-1, 1.2f, 2));
        Material Plain(string color) => new(color, .9f); World.Box(new(0, 3.1f, 1), new(6.2f, .2f, 6), Plain("#c0c0c0")); World.Box(new(-3, 1.5f, 1), new(.2f, 3, 6), Plain("#c03020")); World.Box(new(3, 1.5f, 1), new(.2f, 3, 6), Plain("#3060c0")); World.Box(new(0, 1.5f, 4), new(6, 3, .2f), Plain("#c0c0c0")); World.Box(new(.8f, .5f, 2), new(1, 1, 1), Plain("#c0c0c0"));
        App.Simulate(2, true); var score = Truth.Compare(Path.Combine(Path.GetTempPath(), $"ara-truth-{Environment.ProcessId}.png"), 64); foreach (var file in Directory.GetFiles(Path.GetTempPath(), $"ara-truth-{Environment.ProcessId}*")) File.Delete(file);
        World.Picture = new(); World.Weather = new();
        Check.That(score is { Flip: < .13f, Dark: > .88f and < 1.12f, Middle: > .88f and < 1.12f, Bright: > .93f and < 1.07f }, $"{score}"); // a picture as small as in the tests has many edges, a larger one gets .07
    }
    /// <summary>The last step mixes in half a brightness step of dots, so that a sky has no bands. Sharpening must not turn them into a grid.</summary>
    [Test] static void AnEvenSkyHasNoGrid()
    {
        World.Picture = Picture.For(Quality.High); World.Picture.AutoExposure = false; World.Weather = Weather.Clear; World.Sun(200, 35); World.Camera(new(0, 2, 0), new(0, 6, 5)); App.Simulate(1, true); var p = App.Pixels(out int w, out int h);
        // Each place of a square of 4 x 4 pixels against the mean of its square, over a part without the edges
        var sum = new double[16]; int n = 0;
        for (int y = h / 4; y < h * 3 / 4 - 4; y += 4) for (int x = w / 4; x < w * 3 / 4 - 4; x += 4, ++n) { double mean = 0; for (int i = 0; i < 16; ++i) mean += (p[(y + i / 4) * w + x + i % 4] >> 8 & 255) / 16.0; for (int i = 0; i < 16; ++i) sum[i] += (p[(y + i / 4) * w + x + i % 4] >> 8 & 255) - mean; }
        double grid = Math.Sqrt(sum.Average(v => v / n * (v / n))); World.Picture = new(); World.Weather = new(); Check.That(grid < .45, $"The grid is {grid:0.00} brightness steps strong");
    }
    static int Count(Func<int, int, int, bool> like) { App.Simulate(.4f, true); int n = 0; foreach (var c in App.Pixels(out _, out _)) if (like((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255))) ++n; return n; }
    [Test] static void WhoeverIsHiddenShowsInTheirColour()
    {
        World.Picture.AutoExposure = false; World.Sun(150, 40); World.Ground(60, Surfaces.Concrete()); World.Camera(new(0, 2, -8), new(0, 1, 0)); World.Box(new(0, 1.5f, -2), new(4, 3, .2f), Surfaces.Concrete());
        static bool Pink(int r, int g, int b) => r > g * 1.6f && b > g * 1.6f; var hidden = World.Model("engine/models/knight.glb", new(0, 0, 2)); int none = Count(Pink); hidden.Behind = "#ff10ff"; int some = Count(Pink);
        hidden.Node.Position = new(0, 0, -4); int before = Count(Pink); hidden.Node.Position = new(0, 0, 2); hidden.Behind = Color.Clear; int off = Count(Pink); World.Picture = new();
        Check.That(none == 0 && off == 0, $"Without a colour the wall hides them: {none} and {off} points"); Check.That(some > 150, $"With one they show through it: {some} points"); Check.That(before < 12, $"In front of the wall nothing is painted over: {before} points");
    }
    [Test] static void TeamsWearTheirColour()
    {
        World.Picture.AutoExposure = false; World.Sun(150, 40); World.Ground(60, Surfaces.Concrete()); World.Camera(new(0, 1.3f, -3), new(0, 1, 0)); static bool Red(int r, int g, int b) => r > 90 && r > g * 3 && r > b * 3;
        foreach (var who in new[] { "knight", "man", "ogre" })
        {
            var one = World.Model($"engine/models/{who}.glb", default); int plain = Count(Red); one.Dye("#d01010"); int dyed = Count(Red); one.Dye("#1010d0"); int other = Count(Red); one.Node.Destroy();
            Check.That(dyed > plain * 3 + 400 && other < plain + 100, $"{who}: {plain} red points, {dyed} dyed red, {other} dyed blue");
        }
        World.Picture = new();
    }
    [Test] static void TheMapShowsTheLandAndWhereThingsAre()
    {
        World.Picture.AutoExposure = false; World.Weather.Rain = 1; World.Sun(20, -30); World.Ground(100, new Material("#209030", 1)); World.Box(new(25, 1, 25), new(20, 2, 20), new Material("#c02020", 1)); var hero = World.Spawn("Hero", new(-10, 0, 5)); World.Camera(new(-10, 2, 5), new(0, 1, 5));
        var map = World.Spawn("Map").Add<WorldMap>(m => { m.Detail = 256; m.Shown = 0; m.Target = hero; m.Corner = Corner.TopLeft; }); App.Simulate(.1f, true);
        Check.That(map.Image is { Width: 256, Height: 256 }, $"The photograph is {map.Image?.Width} by {map.Image?.Height}"); var pixels = App.Pixels(out int w, out int h).ToArray(); float unit = h / 1080f;
        (int r, int g, int b) Seen(Vector3 at) { var p = map.At(at) * unit; uint c = pixels[(int)p.Y * w + (int)p.X]; return ((int)(c & 255), (int)(c >> 8 & 255), (int)(c >> 16 & 255)); }
        var house = Seen(new(25, 0, 25)); var field = Seen(new(25, 0, -25)); Check.That(house.r > house.g * 1.8f && field.g > field.r * 1.4f && field.g > 50, $"The red house in the north east is {house}, the field in the south east {field}, though it rains at night");
        Check.That(map.Under(map.At(new(30, 0, -12)), out var back) && Vector3.Distance(back, new(30, 0, -12)) < .1f, $"A point of the map leads back to its place: {back}"); Check.That(!map.Under(new(900, 900), out _), "Beside the map there is none");
        map.Turns = true; App.Simulate(.1f, true); var ahead = map.At(new(20, 0, 5)) - map.At(new(-10, 0, 5)); Check.That(ahead.Y < -20 && MathF.Abs(ahead.X) < 1, $"When it turns, ahead is up: {ahead}"); World.Weather = new(); World.Picture = new();
    }
    [Test] static void FogOfWarHidesWhoNobodySees()
    {
        World.Ground(100, Surfaces.Concrete()); World.Camera(new(0, 40, -20), default); var fog = World.Spawn("Fog").Add<Shroud>(s => { s.Size = new(100); s.Team = 1; });
        var scout = World.Spawn("Scout", new(-20, 0, 0)).Add<Sight>(s => { s.Team = 1; s.Range = 10; }); Sight Foe(float x, bool stays) { var n = World.Ball(new(x, .5f, 0), .5f, null, BodyKind.Static); return n.Add<Sight>(s => { s.Team = 2; s.Stays = stays; }); }
        var camp = Foe(20, true); var foe = Foe(22, false); App.Simulate(.5f); Check.That(foe.Hidden && camp.Hidden && !scout.Hidden, "Far away they are hidden"); Check.That(fog.Sees(new(-14, 0, 0)) && !fog.Sees(new(-5, 0, 0)) && !fog.Knows(new(20, 0, 0)), "It sees as far as its range");
        scout.Node.Position = new(20, 0, 5); App.Simulate(.6f); Check.That(!foe.Hidden && !camp.Hidden, "Close by they are seen"); var kept = fog.Memory;
        scout.Node.Position = new(-20, 0, 0); App.Simulate(.6f); Check.That(foe.Hidden && !camp.Hidden, "Afterwards the camp stays on view and the foe does not"); Check.That(fog.Knows(new(20, 0, 0)) && !fog.Sees(new(20, 0, 0)), "The place is known, but out of sight");
        fog.Lifted = true; App.Simulate(.6f); Check.That(!foe.Hidden, "Without the fog everybody is seen"); fog.Lifted = false; fog.Memory = new byte[kept.Length]; Check.That(!fog.Knows(new(20, 0, 0)), "Forgotten"); fog.Memory = kept; Check.That(fog.Knows(new(20, 0, 0)), "And known again from a saved game");
    }
    [Test] static void DenseThingsLookTheSameHoweverTheyAreDrawn()
    {
        // From ten thousand triangles on a mesh is drawn as clusters, unless it is Dynamic
        uint[] Picture(bool plain, int seats)
        {
            World.Clear(); World.Picture = new() { AutoExposure = false }; World.Sun(150, 40); World.Ground(60, Surfaces.Concrete()); var paint = new Material("#b0503a", .5f);
            Mesh Stone(int parts) { var b = new MeshBuilder { Dynamic = plain }; for (int i = 0; i < parts; ++i) b.Part(i == 0 ? paint : new Material("#3a70b0", .3f)).Rock(new(0, 1 + i, 0), 1 - i * .4f, 3 + i, .5f, 128); return b.Create(); }
            void Put(Vector3 at, Vector3 scale, float fade = 0, int parts = 1) { var n = World.Spawn("Stone", at); n.LocalScale = scale; n.Add<MeshView>(s => { s.Mesh = Stone(parts); s.Fade = fade; }); }
            Put(new(-3.2f, 0, 0), new(1)); Put(new(-1, 0, 0), new(-1, 1, 1)); Put(new(1.2f, 0, 0), new(1), .5f); Put(new(3.4f, 0, 0), new(1, .6f, 1), 0, 2); Put(new(6, 0, 40), new(1)); World.Spawn<Mirror>(new(0, 2.6f, 3), m => { m.Size = new(7, 2); m.Node.LookAt(new(0, 2.2f, -5)); });
            Seats.Count = seats; for (int i = 0; i < seats; ++i) { var n = World.Spawn("Eye", new(i * 1.5f, 2, -6)); n.Seat = seats > 1 ? i + 1 : 0; n.LookAt(new(0, 1.2f, 0)); n.Add<Camera>(); }
            App.Simulate(1, true); var p = App.Pixels(out int w, out int h); var small = new uint[w / 4 * (h / 4)]; Seats.Count = 1; World.Picture = new();
            for (int y = 0; y < h / 4 * 4; ++y) for (int x = 0; x < w / 4 * 4; ++x) small[y / 4 * (w / 4) + x / 4] += p[y * w + x] >> 8 & 255; return small; // squares of 4 x 4: edges with fewer triangles may differ, a missing piece may not
        }
        foreach (int seats in new[] { 1, 2 })
        {
            var a = Picture(true, seats); var b = Picture(false, seats); int off = 0; for (int i = 0; i < a.Length; ++i) if (Math.Abs((int)a[i] - (int)b[i]) > 16 * 20) ++off;
            Check.That(off < 4, $"For {seats} people {off} places of {a.Length} differ");
        }
    }
    [Test] static void ShadowsGoWhereThingsGo()
    {
        // What stands still stays in the shadow maps, see shadowmaps.inl. So nothing may stay behind in them, and each half of a split screen needs its own
        uint[] Picture(bool moves, int seats, out int w, out int h)
        {
            World.Clear(); World.Picture = new() { AutoExposure = false }; World.Weather = new() { Clouds = 0, HighClouds = 0 }; World.Sun(150, 35); World.Ground(600, new Material("#606060", 1)); Seats.Count = seats;
            World.Box(new(-3, 1, 2), new(1, 2, 1), null, BodyKind.Static); var box = World.Box(new(moves ? -1 : 2, 1.5f, 0), new(1, 3, 1), null, BodyKind.Static); World.Spawn("Lamp", new(0, 4, -2)).Add<Light>(l => { l.Power = 60; l.Range = 12; l.Shadows = true; });
            for (int i = 0; i < seats; ++i) { var at = new Vector3(i * 45, 0, 0); var n = World.Spawn("Eye", at + new Vector3(0, 3, -7)); n.Seat = seats > 1 ? i + 1 : 0; n.LookAt(at + new Vector3(0, .5f, 0)); n.Add<Camera>(); }
            App.Simulate(1.5f, true); if (moves) box.Position += new Vector3(3, 0, 0); App.Simulate(1.5f, true); var p = App.Pixels(out w, out h).ToArray(); Seats.Count = 1; World.Picture = new(); World.Weather = new(); return p;
        }
        static int Green(uint c) => (int)(c >> 8 & 255);
        var now = Picture(true, 1, out int w, out int h); var there = Picture(false, 1, out _, out _); int off = now.Zip(there).Count(p => Math.Abs(Green(p.First) - Green(p.Second)) > 24);
        Check.That(off < now.Length / 200, $"{100f * off / now.Length:0.00} % looks as if the box still stood where it was");
        var both = Picture(true, 2, out w, out h); int Darkest(int from, int to) { int least = 255; for (int y = h / 2; y < h; ++y) for (int x = from; x < to; ++x) least = Math.Min(least, Green(both[y * w + x])); return least; }
        int first = Darkest(0, w / 2 - 6), second = Darkest(w / 2 + 6, w); Check.That(first < second - 30, $"Only the first player sees shadows, {first}, the second bare ground, {second}");
    }
    /// <summary>What --noise measures: a sunlit room in which things move, twice with other random numbers. Whatever differs is grain, spots and flicker.</summary>
    [Test] static void ShadowsReachFarAway()
    {
        World.Fresh(); World.Picture = new() { AutoExposure = false }; World.Sun(90, 30); World.Ground(3000, new Material("#808080", .9f)); World.Camera(new(0, 40, 0), new(0, 0, 400), 30);
        float Middle() { App.Simulate(1, true); var p = App.Pixels(out int w, out int h); return p[h / 2 * w + w / 2] >> 8 & 255; }
        float open = Middle(); World.Box(new(45, 30, 400), new(20, 60, 60), new Material("#808080", .9f)); float behind = Middle(); World.Picture = new(); World.Fresh();
        Check.That(behind < open * .8f, $"The ground is {open:0} bright and {behind:0} in the shadow of a tower 400 metres away");
    }
    [Test] static void LightStaysCleanWhileThingsMove()
    {
        List<uint[]> Play(Quality quality, int seed, out int w, out int h)
        {
            World.Fresh(); Native.ara_seed(seed); World.Picture = Picture.For(quality); World.Weather = Weather.Clear; World.Sun(200, 35); World.Ground(60, new Material("#808080", .9f)); World.Camera(new(1.5f, 1.6f, -4.5f), new(-1, 1.2f, 2));
            Material Plain(string color) => new(color, .9f); World.Box(new(0, 3.1f, 1), new(6.2f, .2f, 6), Plain("#c0c0c0")); World.Box(new(-3, 1.5f, 1), new(.2f, 3, 6), Plain("#c0c0c0")); World.Box(new(3, 1.5f, 1), new(.2f, 3, 6), Plain("#c0c0c0")); World.Box(new(0, 1.5f, 4), new(6, 3, .2f), Plain("#c0c0c0")); World.Box(new(0, .02f, 1), new(6, .04f, 6), new Material("#303038", .15f));
            var red = World.Box(default, new(.8f, 1.6f, .1f), Plain("#c03020")); var ball = World.Ball(default, .4f, new Material("#e0e0e0", .1f, 1)); var shots = new List<uint[]>(); w = h = 0;
            for (int i = 0; i < 150 + Grain.Frames; ++i) { float t = i / 60f; red.Position = new(MathF.Sin(t * 2) * 1.5f, .9f, 2.5f); ball.Position = new(MathF.Cos(t * 3) * 1.5f, .5f, .5f); App.Simulate(1 / 60f, true); if (i >= 150) shots.Add(App.Pixels(out w, out h).ToArray()); }
            return shots;
        }
        foreach (var (quality, still, crawl) in new[] { (Quality.High, Native.ara_ray_tracing() != 0 ? 2f : 3.4f, 1.2f), (Quality.Medium, 3.4f, 1f) })
        {
            var a = Play(quality, 0, out _, out _); var score = Grain.Rate(a, Play(quality, 5, out int w, out int h), w, h); Native.ara_seed(0); World.Picture = new(); World.Weather = new(); World.Fresh();
            Check.That(score.Still < still && score.Crawl < crawl, $"{quality}: {score}");
        }
    }
    [Test] static void ACutIsCleanAtOnce()
    {
        // The smaller qualities put the picture together from several, and must not take the ones before the cut for a measure
        World.Fresh(); World.Picture = Picture.For(Quality.Medium); World.Picture.AutoExposure = false; World.Weather = Weather.Clear; World.Sun(200, 35); World.Ground(60, new Material("#a0b080", .9f)); World.Box(new(0, 1, -20), new(9, 6, .2f), new Material("#080808", 1));
        for (int i = 0; i < 120; ++i) World.Box(new(-3 + i * .05f, 1.4f, 3 + i % 7 * .3f), new(.012f, 2.2f, .012f), new Material(i % 2 == 0 ? "#e0e0e0" : "#304020", .9f)).Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Sin(i * 1.7f) * .4f);
        World.Camera(new(0, 1.5f, -17), new(0, 1.4f, -20)); App.Simulate(2, true); World.Camera(new(0, 1.5f, -2), new(0, 1.4f, 3)); App.Simulate(.4f, true); var soon = App.Pixels(out _, out _).ToArray(); App.Simulate(2.5f, true); var later = App.Pixels(out _, out _);
        int off = 0; for (int i = 0; i < soon.Length; ++i) if (Math.Abs((int)(soon[i] >> 8 & 255) - (int)(later[i] >> 8 & 255)) > 40) ++off;
        World.Picture = new(); World.Weather = new(); World.Fresh(); Check.That(off < soon.Length / 500, $"{off} of {soon.Length} pixels were still wrong .4 s after the cut");
    }
    [Test] static void AThingWithTwoSidesDoesNotMirrorItsInside()
    {
        // Rays meet a version with fewer triangles, whose flat faces stand out where a surface curves inwards
        uint[] Vase(bool two)
        {
            World.Fresh(); World.Picture = new() { AutoExposure = false }; World.Sun(150, 40); World.Ground(60, new Material("#a0a0a0", .9f)); World.Camera(new(0, 1.2f, -5), new(0, 1, 0), 9);
            var chrome = new Material("#e8e8e8", .1f, 1) { TwoSided = two }; Vector2[] Curve(int steps) => [new(0, 3), .. Enumerable.Range(0, steps + 1).Select(i => new Vector2(1.3f - .9f * MathF.Sin(i * MathF.PI / steps), 3 - i * 3f / steps)), default]; // closed, so it is dark inside
            var vase = new MeshBuilder().Part(chrome).Lathe(default, Curve(200), 256).Lighter().Part(chrome).Lathe(default, Curve(8), 96).Create();
            World.Spawn("Vase", default).Add<MeshView>(v => v.Mesh = vase); App.Simulate(1, true); return App.Pixels(out _, out _).ToArray();
        }
        var a = Vase(false); var b = Vase(true); World.Picture = new(); World.Fresh(); int off = 0; for (int i = 0; i < a.Length; ++i) if (Math.Abs((int)(a[i] >> 8 & 255) - (int)(b[i] >> 8 & 255)) > 30) ++off;
        Check.That(off < a.Length / 100, $"{off} of {a.Length} pixels differ");
    }
    [Test] static void FarTreesStaySharpWhenTheViewMoves()
    {
        World.Picture = new() { AutoExposure = false }; World.Sun(140, 40); World.Ground(400, new Material("#404040", 1)); var oak = Flora.Oak(3, 9).Impostor(20); for (int i = 0; i < 7; ++i) World.Spawn("Oak", new(i * 9 - 27, 0, 60)).Add<MeshView>(v => v.Mesh = oak);
        var eye = World.Camera(new(0, 4, 0), new(0, 4.5f, 60), 40).Node;
        static int Green(uint c) => (int)(c >> 8 & 255); static bool Leaf(uint c) => Green(c) > (int)(c >> 16 & 255) + 40;
        float Detail(float speed) // how much neighbouring leaves differ
        {
            for (int i = 0; i < 40; ++i) { eye.Position = new((i - 39) * speed / 60, 4, 0); App.Simulate(1 / 60f, true); }
            var p = App.Pixels(out _, out _); float sum = 0; int many = 0; for (int i = 1; i < p.Length; ++i) if (Leaf(p[i - 1]) && Leaf(p[i])) { sum += Math.Abs(Green(p[i]) - Green(p[i - 1])); ++many; } return sum / Math.Max(1, many);
        }
        Detail(0); float still = Detail(0), moving = Detail(16); World.Picture = new(); Check.That(moving > still * .75f, $"Of {still:0.0} between neighbouring leaves only {moving:0.0} is left");
    }
    [Test] static void CloudsFillAsMuchOfTheSkyAsAsked()
    {
        World.Picture.AutoExposure = false; World.Sun(130, 45); World.Weather = new() { HighClouds = 0 }; var eye = World.Camera(new(0, 2, 0), new(0, 12, 4), 70).Node;
        float Grey(float clouds) // what is not blue, in four places far apart
        {
            float sum = 0; World.Weather.Clouds = clouds;
            for (int i = 0; i < 4; ++i) { eye.Position = new(i * 11000, 2, i * i * 3000); int n = Count((r, g, b) => b - r < 60); App.Pixels(out int w, out int h); sum += n / (4f * w * h); }
            return sum;
        }
        float none = Grey(.001f), few = Grey(.15f), half = Grey(.5f), most = Grey(.75f); World.Weather = new(); World.Picture = new();
        Check.That(none < .02f && few is > .05f and < .3f && half is > .35f and < .65f && most is > .6f and < .9f, $"Asked for 0, .15, .5 and .75 of the sky, got {none:0.00}, {few:0.00}, {half:0.00} and {most:0.00}");
    }
}
