/// <summary>What the night relies on: it can be won with a hand on the keys, the armour keeps its rule, and it ends in the ways it should.</summary>
static class Tests
{
    static Guard Begin() { Game.Begin(); if (!Game.Playing) Game.Play(); App.Simulate(.4f); return Guard.Me!; }
    static void Face(Guard me, Vector3 at) { var d = at - me.View.Camera.Node.Position; me.View.Yaw = MathF.Atan2(d.X, d.Z) / Maths.Degrees; me.View.Pitch = -MathF.Atan2(d.Y, d.Flat().Length()) / Maths.Degrees; }

    /// <summary>Walks somewhere as a player would: along the way around things, and with a key press at every closed door.</summary>
    static bool Go(Guard me, Vector3 to, float within, float seconds = 40)
    {
        float used = 0; Input.Script($"W@0-{seconds}");
        for (int i = 0; i < seconds * 10 && Game.Playing; ++i, used += .1f)
        {
            if (Vector3.Distance(me.Position.Flat(), to.Flat()) < within) { Input.Script("W@0-0.01"); App.Simulate(.1f); return true; }
            var way = Nav.Path(me.Position, to); if (way == null) return false; var next = way.FirstOrDefault(p => Vector3.Distance(p.Flat(), me.Position.Flat()) > .5f, to); Face(me, next + Vector3.UnitY * 1.5f);
            if (World.All<Door>().FirstOrDefault(d => !d.Open && !d.Locked && Vector3.Distance(d.Position.Flat(), me.Position.Flat()) < 1.5f && Vector3.Dot((d.Position - me.Position).Flat(), (next - me.Position).Flat()) > 0) is { } door) { Face(me, door.Position + Vector3.UnitY * 1.1f); Input.Script($"E@0.05, W@0.7-{seconds}"); App.Simulate(.7f); continue; }
            App.Simulate(.1f);
        }
        return Game.Stage == Stage.Out;
    }
    static void Wind(Guard me, Clock clock) { Face(me, clock.Position + Vector3.UnitY * 1.1f); Input.Script("E@0.1-2.6"); App.Simulate(2.8f); }

    [Test] static void TheNightCanBeWonWithARealHand()
    {
        var me = Begin(); Suit.Walking.Walks = false; var left = World.All<Clock>().ToList(); Check.That(left.Count == Museum.Clocks.Length, $"a clock in every room that should have one ({left.Count})");
        while (left.Count > 0)
        {
            var next = left.MinBy(c => Vector3.Distance(c.Position, me.Position))!; left.Remove(next); int before = Game.Wound; var stand = next.Position + next.Node.Forward * 1.1f;
            Check.That(Go(me, stand, .6f), $"at the clock in {next.Room} (stopped at {me.Position:0.0})"); Wind(me, next); Check.That(next.Running && Game.Wound == before + 1, $"the clock in {next.Room} runs");
        }
        App.Simulate(2); Check.That(!Museum.Exit.Locked, "the staff door is unbolted"); Check.That(World.All<Fixture>().All(f => !f.On), "and the lights are out");
        Go(me, Museum.Exit.Position - Vector3.UnitX * 2.5f, .4f); Check.That(Game.Stage == Stage.Out, $"out of the museum ({Game.Stage}, {me.Position:0.0})"); Check.That(Game.Seconds < Game.Length * .4f, $"with time to be afraid in ({Game.Seconds:0} of {Game.Length} s)");
    }

    [Test] static void TheArmourWalksOnlyUnseen()
    {
        var me = Begin(); var suit = Suit.Walking; me.Node.Teleport(Museum.House.Place("armoury", 0, -.1f, .05f)); Face(me, suit.Position + Vector3.UnitY * 1.2f); App.Simulate(.3f); var stood = suit.Position;
        me.View.Yaw += 180; App.Simulate(3); Check.That(Vector3.Distance(suit.Position, stood) < .1f, "it only stands there until the first clock runs");
        suit.Awake = true; Face(me, suit.Position + Vector3.UnitY * 1.2f); App.Simulate(4); Check.That(suit.Seen && Vector3.Distance(suit.Position, stood) < .15f, $"not a step while it is looked at ({Vector3.Distance(suit.Position, stood):0.00} m)");
        me.View.Yaw += 180; App.Simulate(2.2f); float came = Vector3.Distance(suit.Position, stood); Check.That(!suit.Seen && came is > .6f and < 3, $"it comes from behind ({came:0.0} m)");
        Face(me, suit.Position + Vector3.UnitY * 1.2f); App.Simulate(.2f); var froze = suit.Position; App.Simulate(2); Check.That(Vector3.Distance(suit.Position, froze) < .1f && Game.Playing, "and stands still again");
        me.View.Yaw += 180; App.Simulate(12); Check.That(Game.Stage == Stage.Caught, $"whoever never turns around is caught ({Vector3.Distance(suit.Position, me.Position):0.0} m away)");
    }

    [Test] static void ItFindsItsWayThroughClosedDoors()
    {
        var me = Begin(); me.Node.Teleport(Museum.House.Place("clocks", .8f, -.6f, .05f)); me.View.Yaw = 90; Suit.Walking.Awake = true; float seconds = 0; while (Game.Playing && seconds < 60) { App.Simulate(.5f); seconds += .5f; }
        Check.That(Game.Stage == Stage.Caught, $"from the armoury to the clocks, at the other end of the house ({Museum.House.Where(Suit.Walking.Position)} after {seconds} s)"); Check.That(seconds > 9, $"but nobody has to run at once ({seconds} s)");
    }

    [Test] static void SixOClockEndsTheNight()
    {
        Begin(); Game.Seconds = Game.Length - 1; App.Simulate(1.5f); Check.That(Game.Stage == Stage.Late, "too late"); var old = Guard.Me; Game.Again(); App.Simulate(.5f); Check.That(Game.Playing && Game.Seconds < 1 && Guard.Me != old && World.All<Clock>().Count() == 5, "and the next night begins at midnight");
    }

    [Test] static void ThePortraitsChangeBehindOnesBack()
    {
        var me = Begin(); Suit.Walking.Walks = false; me.Node.Teleport(Museum.House.Place("paintings", 0, 0, .05f)); foreach (var c in World.All<Clock>().Take(3).ToArray()) c.Wind(); me.View.Yaw = 0; App.Simulate(1);
        var all = World.All<Portrait>().ToArray(); Check.That(all.Length >= 3 && all.Any(p => p.Other), "those behind"); Check.That(all.Any(p => !p.Other && Guard.Sees(p.Position)), "but none that is looked at");
    }
}
