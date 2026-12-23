/// <summary>Liquids that move by themselves.</summary>
static class LiquidTests
{
    /// <summary>A basin of concrete of 6 by 4 metres with walls of 2 metres, and a liquid in it.</summary>
    static Liquid Basin(float cell = .12f, float level = 0, Action<Liquid>? set = null)
    {
        World.Box(new(0, -.25f, 0), new(7, .5f, 5)); foreach (int s in new[] { -1, 1 }) { World.Box(new(s * 3.25f, 1, 0), new(.5f, 2, 5)); World.Box(new(0, 1, s * 2.25f), new(6, 2, .5f)); }
        return World.Spawn("Basin", default).Add<Liquid>(l => { l.Size = new(6.4f, 3, 4.4f); l.Cell = cell; l.Level = level; set?.Invoke(l); });
    }
    static readonly Vector2[] places = [new(-2.4f, -1.4f), new(-2.4f, 1.4f), new(0, 0), new(2.4f, -1.4f), new(2.4f, 1.4f)];

    [Test] static void ADamBreakSettlesLevelAndLosesNothing()
    {
        var water = Basin(); App.Simulate(.05f); water.Fill(new(new(-3, 0, -2), new(-1, 1.5f, 2))); App.Simulate(.6f);
        Check.That(water.At(-2.8f, 0) is { height: < 1.4f } && water.At(0, 0) is { flow.X: > 1 }, "It must run off to the other side");
        App.Simulate(14); foreach (var p in places) Check.Near(Water.Height(p.X, p.Y), .5f, .07f, $"The level at {p}"); Check.Near(water.Litres, 12_000, 1_300, "Litres");
    }
    [Test] static void WoodFloatsStoneSinksAndSomeoneSwims()
    {
        Basin(level: 1.7f); Body Drop(float x, float mass) { var b = World.Box(new(x, 2.1f, 0), new(.5f, .5f, .5f), null, BodyKind.Dynamic).Get<Body>()!; b.Mass = mass; return b; }
        var wood = Drop(-1.5f, 65); var stone = Drop(1.5f, 330); var swimmer = World.Spawn("Swimmer", new(0, 1.9f, 1)).Add<Character>(); App.Simulate(6);
        Check.That(wood.Position.Y is > 1.3f and < 1.95f, $"Wood floats, but it is at {wood.Position.Y:0.00}"); Check.That(stone.Position.Y < .4f, $"Stone lies on the ground, but it is at {stone.Position.Y:0.00}"); Check.That(swimmer.Swimming, "Who cannot stand in it swims");
    }
    [Test] static void ItRunsWhereAWallWasAndDownADrain()
    {
        var wall = World.Box(new(0, 1, 0), new(.4f, 2, 4)); var water = Basin(); App.Simulate(.05f); water.Fill(new(new(-3, 0, -2), new(-.2f, 1, 2))); App.Simulate(4);
        Check.That(water.At(2, 0) == null, "The wall holds it back"); Check.Near(Water.Height(-2, 0), 1, .12f, "Behind the wall"); wall.Destroy(); App.Simulate(12); Check.Near(Water.Height(2, 0), .47f, .09f, "Without the wall it stands on both sides");
        for (int i = 0; i < 60 * 16; ++i) { water.Drain(new(0, .1f, 0), .4f); App.Simulate(Time.Step); } Check.That(water.Litres < 2_500, $"The drain must swallow it, but {water.Litres:0} litres are left");
    }
    [Test] static void TheSameWaterRunsTheSameWayTwice()
    {
        float[] Run() { var water = Basin(.15f); App.Simulate(.05f); water.Fill(new(new(-3, 0, -2), new(-1, 1.5f, 2))); App.Simulate(2); float[] heights = [.. places.Select(p => Water.Height(p.X, p.Y))]; World.Clear(); return heights; }
        Check.That(Run().SequenceEqual(Run()), "Twice the same");
    }
}
