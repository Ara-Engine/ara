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
}
