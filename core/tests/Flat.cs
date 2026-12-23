/// <summary>The 2D side: movement, maps, sheets and light.</summary>
static class FlatTests
{
    static Tileset Plain() => new()
    {
        Kinds = [new() { Name = "rock", Key = "#", Solid = Solid.Full }, new() { Name = "ledge", Key = "=", Solid = Solid.Ledge }, new() { Name = "up", Key = "/", Solid = Solid.Up }, new() { Name = "down", Key = "\\", Solid = Solid.Down },
            new() { Name = "a", Key = "a", Solid = Solid.UpLow }, new() { Name = "b", Key = "b", Solid = Solid.UpHigh }, new() { Name = "c", Key = "c", Solid = Solid.DownHigh }, new() { Name = "d", Key = "d", Solid = Solid.DownLow }]
    };
    static Tilemap Map(string text) => World.Spawn("Map").Add<Tilemap>(m => m.Tiles = Plain()).Write(text);
    static Platformer Hero(float x, float y, Action<Platformer>? setup = null) => World.Spawn("Hero", new(x, y, 0)).Add<Platformer>(p => { p.Size = new(.6f, 1.2f); p.Player = false; setup?.Invoke(p); });
    static void Ticks(int n, Action? each = null) { for (int i = 0; i < n; ++i) { App.Simulate(Time.Step); each?.Invoke(); } }

    [Test] static void JumpsFeelRight()
    {
        Map("##############################"); var p = Hero(5, 1.05f); Ticks(10); Check.That(p.Grounded && MathF.Abs(p.Position.Y - 1) < .03f, $"It stands on the ground, at {p.Position.Y}");
        float Rise(int held) { float top = 0; p.Holding = true; p.Jump(); int n = 0; Ticks(90, () => { if (++n == held) { p.Holding = false; if (p.Velocity.Y > 0) p.Velocity *= new Vector2(1, .45f); } top = MathF.Max(top, p.Position.Y - 1); }); return top; }
        Check.Near(Rise(60), p.JumpHeight, .35f, "A full jump goes as high as it says"); Check.That(p.Grounded, "It is back on the ground");
        Input.Script("Space@.1-.16"); p.Player = true; float low = 0; Ticks(80, () => low = MathF.Max(low, p.Position.Y - 1)); Check.That(low > .5f && low < p.JumpHeight * .6f, $"A tap jumps only {low} m high");
        Input.Script("Space@0-.5,Space@.72-1.2"); low = 0; int jumps = 0; p.Jumped += () => ++jumps; Ticks(100); Check.That(jumps == 2, $"A jump pressed just before landing still counts, {jumps} jumps");
    }

    [Test] static void RunsOverTilesWithoutAHitch()
    {
        Map("""
        ..........................................................#
        ...............................######.....................#
        ............../##\...........ab######cd............/......#
        ############################################################
        """);
        var p = Hero(2, 1.05f, h => h.Wish = new(1, 0)); Ticks(20); float slowest = 99; bool left = false; int n = 0;
        Ticks(520, () => { if (p.Position.X > 28.5f && p.Position.X < 31.6f) { p.Holding = true; if (n++ == 0) p.Jump(); } if (p.Position.X < 27) { slowest = MathF.Min(slowest, p.Velocity.X); left |= !p.Grounded; } });
        Check.That(slowest > p.Speed * .98f && !left, $"It keeps its speed over seams and slopes, {slowest} at least, off the ground: {left}"); Check.That(p.Position.X > 57, $"It got to the wall at the end, {p.Position}");
        // The same for a crate that slides, which physics moves
        var crate = World.Spawn("Crate", new(2, 1.5f, 0)).Add<Body>(b => { b.Flat = true; b.Shapes = [Shape.Box(new(.9f))]; b.Friction = 0; b.Velocity = new(6, 0, 0); }); Ticks(90); Check.That(crate.Velocity.X > 5.8f && MathF.Abs(crate.Position.Y - 1.45f) < .05f, $"A crate slides over the tiles, {crate.Velocity} {crate.Position}");
    }

    [Test] static void LedgesHoldFromAboveOnly()
    {
        Map("""
        ....................
        ......=====.........
        ....................
        ....................
        ####################
        """); var p = Hero(8, 1.05f); Ticks(10); p.Holding = true; p.Jump(); Ticks(60); Check.That(p.Grounded && MathF.Abs(p.Position.Y - 4) < .03f, $"It jumped up through the ledge onto it, {p.Position.Y}");
        p.Wish = new(0, -1); p.Jump(); Ticks(60); Check.That(p.Grounded && MathF.Abs(p.Position.Y - 1) < .03f, $"Down and jump drops through, {p.Position.Y}"); p.Wish = default;
        var ball = World.Spawn("Ball", new(7, 6, 0)).Add<Body>(b => { b.Flat = true; b.Shapes = [Shape.Ball(.3f)]; }); Ticks(90); Check.Near(ball.Position.Y, 4.3f, .08f, "A ball lies on it"); ball.Node.Teleport(new(7, 2, 0)); ball.Velocity = new(0, 10, 0); float top = 0; Ticks(60, () => top = MathF.Max(top, ball.Position.Y)); Check.That(top > 4.6f, $"and flies up through it, {top}");
    }

    [Test] static void PlatformsCarryAndWallsAreClimbed()
    {
        Map("""
        #.....#............
        #.....#............
        #.....#............
        #.....#............
        #.....#............
        ####################
        """);
        var lift = World.Spawn("Lift", new(10, 2, 0)); lift.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Box(new(3, .5f, 2))]; }); lift.Add<Shuttle>(s => { s.Stops = [new(4, 2, 0)]; s.Speed = 4; });
        var p = Hero(10, 2.4f); Ticks(5); float off = p.Position.X - lift.Position.X, worst = 0; Ticks(240, () => worst = MathF.Max(worst, (new Vector2(p.Position.X - lift.Position.X - off, p.Position.Y - lift.Position.Y - .25f)).Length())); Check.That(p.Ground == lift && worst < .01f, $"It rides the platform, {worst} m off at most");
        p.Node.Destroy(); p = Hero(1.4f, 1.05f, h => { h.Walls = true; h.Wish = new(1, 0); }); Ticks(5); p.Holding = true; int jumps = 0; p.Jumped += () => ++jumps; float high = 0;
        Ticks(240, () => { if (p.Grounded) { p.Jump(); } else if (p.Wall != 0) { p.Jump(); p.Wish = new(-p.Wall, 0); } high = MathF.Max(high, p.Position.Y); }); Check.That(high > 5.5f, $"It climbs between two walls up to {high} with {jumps} jumps");
    }

    [Test] static void SheetsAreReadAndPlay()
    {
        // walker.aseprite: 4 frames of 16 x 16, the move walk from 0 to 2, the move hit that happens once, the event step on frame 1, a pivot at the feet and a hand that moves.
        var s = Flat.Sprite("walker.aseprite", new(3, 2)); s.PixelsPerMetre = 16; Check.That(s.Sheet!.Frames.Count == 4 && s.Sheet.Moves["walk"].Loop && !s.Sheet.Moves["hit"].Loop, "The frames and the tags are there"); int steps = 0, own = 0; s.On("step", () => ++steps); s.On("walk", 2, () => ++own);
        s.Play("walk"); App.Simulate(.15f); Check.That(s.Spot("hand") is var hand && (hand - new Vector2(3.40625f, 2.59375f)).Length() < .01f, $"The hand is where frame 1 has it, {s.Spot("hand")}"); App.Simulate(1.05f); Check.That(steps == 3 && own == 3, $"Three rounds of .4 s with a step each, {steps} and {own}");
        s.Flip = true; s.Play("hit"); App.Simulate(.5f); Check.That(s.Done && s.Move == "hit", "A move that happens once stays at its end"); Check.That((s.Spot("hand") - new Vector2(3.34375f, 2.84375f)).Length() < .01f, $"The hand is on the other side when it looks back, {s.Spot("hand")}");
    }

    [Test] static void MapsFitTheirEdgesAndAreSavedInScenes()
    {
        var set = new Tileset { Image = "set.png", Kinds = [new() { Name = "earth", Key = "#", Weave = Weave.Sides, Tiles = [0, 1, 2, 3, 4, 5, 6, 7], Solid = Solid.Full }, new() { Name = "water", Key = "~", Tiles = [2, 3], Fps = 3, Rules = [new() { Around = "?.??????", Tiles = [6] }] }] };
        var map = World.Spawn("Map", new(-3, 0, 0)).Add<Tilemap>(m => m.Tiles = set).Write("""
        ..H...
        .#..~~
        ##..~~
        """, (c, at) => { Check.That(c == 'H' && at == new Vector2(-.5f, 2), $"The hero starts at {at}"); });
        map.Layer("Front", Depth.Front).Tint = "#ff0000"; map.Set(40, 3, "water", map.Layer("Front")); var file = Path.Combine(Path.GetTempPath(), "ara-flat-test.scene");
        World.Save(file); World.Clear(); World.Load(file); File.Delete(file); map = World.Find<Tilemap>()!; App.Simulate(.1f);
        Check.That(map.Get(0, 0)?.Name == "earth" && map.Get(2, 2) == null && map.Get(4, 1)?.Name == "water" && map.Get(40, 3, map.Layer("Front"))?.Name == "water" && map.Layer("Front").Tint == (Color)"#ff0000", "Every tile is back"); Check.That(map.IsSolid(new(-1.5f, 1.5f)) && !map.IsSolid(new(-2.5f, 1.5f)), "and is as solid as before");
        Check.That(Physics.Ray(new(-1.5f, 5, 0), new(0, -1, 0), out var hit) && MathF.Abs(hit.Point.Y - 2) < .01f, "The ground holds");
    }

    [Test] static void TiledMapsAreRead()
    {
        MapThing? hero = null; var map = Flat.Map("map.tmj", t => hero = t); App.Simulate(.1f);
        Check.That(hero is { Name: "hero", Kind: "spawn" } h && h.At == new Vector2(1.5f, 3) && h.Number("lives") == 3, $"Things have a place and values, {hero?.At}"); Check.That(map.Area is var (low, high) && low == Vector2.Zero && high == new Vector2(12, 7), $"It lies at {map.Area}");
        Check.That(map.Get(0, 0)!.Solid == Solid.Full && map.Get(5, 4)!.Solid == Solid.Ledge && map.Get(9, 1) is { Solid: Solid.None, Fps: > 3 and < 4, Tiles.Length: 2 }, "Solid tiles, ledges and moving tiles");
        FixedCamera(new(6, 4)); App.Simulate(.1f, true); Check.That(Bright(1.1f, 6.9f) > .8f && Bright(1.9f, 6.9f) < .6f && Bright(2.9f, 6.9f) > .8f && Bright(2.1f, 6.9f) < .6f, $"The second red tile is mirrored {Bright(1.1f, 6.9f)} {Bright(1.9f, 6.9f)}");
    }

    static FlatCamera FixedCamera(Vector2 at, Action<FlatCamera>? more = null) => Flat.Camera(null, 11.25f, c => { c.Node.Position = new(at, -10); c.Top = c.Bottom = Color.Black; c.Vignette = 0; c.Ambient = Color.White; more?.Invoke(c); });
    /// <summary>A pixel of the last picture at a place in the world, from 0 to 255.</summary>
    static Vector3 Pixel(float x, float y) { var all = App.Pixels(out int w, out int h); var at = (new Vector2(x, y) - Flat.Corner) / Flat.Size * new Vector2(w, -h); uint p = all[Math.Clamp((int)at.Y, 0, h - 1) * w + Math.Clamp((int)at.X, 0, w - 1)]; return new(p & 255, p >> 8 & 255, p >> 16 & 255); }
    sealed class Backing : FlatPart { protected internal override void Show() => Flat.Box(new(4.5f, 1.5f), new(30, 20), "#808080", Depth.Back); }
    static float Bright(float x, float y) { var p = Pixel(x, y); return (p.X + p.Y + p.Z) / 765; }

    [Test] static void WhatStandsLowerIsInFront()
    {
        var set = new Tileset { Image = "set.png", Kinds = [new() { Name = "grass", Key = "g", Tiles = [1] }, new() { Name = "wall", Key = "#", Tiles = [4], Solid = Solid.Full }] };
        var slanted = new Tileset { Image = "diamonds.png", Width = 32, Height = 20, Kinds = [new() { Name = "grass", Key = "g", Tiles = [0] }, new() { Name = "wall", Key = "#", Tiles = [1], Solid = Solid.Full }] };
        foreach (var shape in (TileShape[])[TileShape.Square, TileShape.Isometric, TileShape.Hexagonal, TileShape.HexagonalColumns])
        {
            World.Clear(); var map = World.Spawn("Map").Add<Tilemap>(m => { m.Tiles = shape == TileShape.Isometric ? slanted : set; m.Shape = shape; m.ByHeight = true; }); for (int y = 30; y < 36; ++y) map.Set(28, y, 8, 1, "grass"); map.Set(32, 32, "wall"); var wall = map.Middle(32, 32);
            var man = Flat.Sprite("walker.aseprite", wall, Depth.Main, s => { s.ByHeight = true; s.PixelsPerMetre = 16; s.Lit = 0; }); FixedCamera(wall); bool Red(float x, float y) { var p = Pixel(x, y); return p.X > p.Y * 1.6f && p.X > p.Z * 1.6f; }
            foreach (var (way, over) in ((Vector2, bool)[])[(new(0, -.12f), true), (new(0, .12f), false)])
            {
                man.Node.Position = new(wall + way, 0); App.Simulate(.05f, true); var feet = man.Position;
                Check.That(Red(feet.X, feet.Y + .05f) == over, $"{shape}: {(over ? "in front of" : "behind")} the wall"); Check.That(Red(feet.X, feet.Y + .72f), $"{shape}: the head is always seen");
            }
            // Never below the ground it walks on
            for (int i = 0; i < 9; ++i) { man.Node.Position = new(map.Middle(30, 33) + new Vector2(i % 3 - 1, i / 3 - 1) * .2f, 0); App.Simulate(.05f, true); Check.That(Red(man.Position.X, man.Position.Y + .08f), $"{shape}: on the ground at {i}"); }
        }
    }

    [Test] static void LampsLightAndWallsShade()
    {
        Map("""
        ....#....
        ....#....
        ....#....
        """); World.Find<Tilemap>()!.Tiles!.Image = "set.png"; World.Find<Tilemap>()!.Tiles!.Kinds[0].Tiles = [4]; World.Spawn("Back").Add<Backing>();
        FixedCamera(new(4.5f, 1.5f), c => { c.Ambient = "#202020"; c.Bounce = 0; }); var lamp = Flat.Lamp(new(1.5f, 1.5f), "#ffffff", 9, 2); App.Simulate(.1f, true); float near = Bright(2.5f, 1.5f), shade = Bright(6.5f, 1.5f), over = Bright(6.5f, 6);
        Check.That(near > shade * 2.5f, $"The lamp lights this side of the wall, {near:0.00}, and not the other, {shade:0.00}"); Check.That(over > shade * 1.1f, $"Light goes past the end of the wall, {over:0.00}"); lamp.Kind = Shine.Cone; lamp.Aim = 180; lamp.Angle = 60; App.Simulate(.1f, true); Check.That(Bright(2.8f, 1.5f) < near * .6f && Bright(.2f, 1.5f) > near * .5f, "A cone lights only where it aims");
    }

    [Test] static void PixelsStayWholeWhileTheViewMoves()
    {
        // At every step of a slow move the pixels of the art are plain squares of the same size.
        var s = Flat.Sprite("walker.aseprite", new(0, 0), Depth.Main, s => { s.PixelsPerMetre = 16; s.Lit = 0; }); var cam = FixedCamera(default);
        for (int i = 0; i < 12; ++i)
        {
            cam.Node.Position = new(i * .0137f, .3f + i * .0071f, -10); App.Simulate(.05f, true); var all = App.Pixels(out int w, out int h); int red = 0, other = 0, left = w, right = 0;
            for (int y = 0; y < h; ++y) for (int x = 0; x < w; ++x) { uint p = all[y * w + x]; float r = p & 255, g = p >> 8 & 255; if (r < 40) continue; if (MathF.Abs(r - 192) < 5 && MathF.Abs(g - 64) < 5) { ++red; left = Math.Min(left, x); right = Math.Max(right, x); } else ++other; }
            int size = (int)MathF.Round(h / 180f); Check.That(red == 8 * 12 * size * size && right - left + 1 == 8 * size, $"Step {i}: {red} pixels of its colour, {right - left + 1} wide"); Check.That(other == 0, $"Step {i}: {other} pixels are mixed");
        }
    }

    [Test] static void CamerasFollowSoftlyAndStayInRooms()
    {
        Map(new string('#', 200)); var p = Hero(20, 1.05f); var cam = Flat.Camera(p.Node, 11.25f, c => c.Inside = false); Ticks(30); float x = cam.Position.X, y = cam.Position.Y; p.Holding = true; p.Jump(); float worst = 0; Ticks(50, () => worst = MathF.Max(worst, MathF.Abs(cam.Position.Y - y))); Check.That(worst < 1.6f, $"A jump on the spot moves the view only {worst} m");
        p.Wish = new(1, 0); float jump = 0, last = cam.Position.X, speed = 0; Ticks(180, () => { float now = cam.Position.X - last; jump = MathF.Max(jump, MathF.Abs(now - speed)); speed = now; last = cam.Position.X; }); Check.That(cam.Position.X > p.Position.X + .8f, "It looks ahead"); Check.That(jump < .02f, $"It never jerks, {jump}");
        var room = World.Spawn("Room", new(60, 6, 0)).Add<Room>(r => r.Size = new(30, 12)); cam.Inside = true; bool entered = false; room.Entered += () => entered = true; p.Node.Teleport(new(47, 1.05f, 0)); p.Wish = default; Ticks(60); Check.That(entered && cam.Position.X >= 45 + Flat.Size.X / 2 - .02f, $"The view stays in the room, {cam.Position}");
    }

    [Test] static void FromAboveOneSlidesAlongWalls()
    {
        Map("""
        ###########
        #.........#
        #.........#
        #...##....#
        #.........#
        ###########
        """); var p = World.Spawn("Hero", new(1.5f, 1.2f, 0)).Add<TopDown>(t => t.Player = false); p.Wish = new(1, -1); Ticks(150); Check.That(p.Position.X > 9.6f && p.Position.X < 9.7f && MathF.Abs(p.Position.Y - 1) < .05f, $"It slides along the lower wall into the corner, {p.Position}");
        p.Wish = new(-1, 1); Ticks(240); Check.That(p.Position.X < 1.4f && p.Position.Y > 4.4f, $"and around the block back into the other one, {p.Position}"); p.Wish = new(1, 1); Ticks(5); float speed = p.Velocity.Length(); Check.That(speed < p.Speed * 1.01f, $"Aslant is not faster, {speed}");
    }
}
