/// <summary>What the five days rely on: it can be done in time, the cold and the gnawer do what the hints say, and nothing dug is forgotten.</summary>
static class Tests
{
    static Digger Begin(Journey? from = null) { Game.Fresh(from ?? new()); App.Simulate(.5f); return Digger.Me!; }
    /// <summary>Digs its way somewhere as a hand would: high and low in turns, never steeper than one can climb.</summary>
    static bool Go(Digger me, Vector3 to, float within, float seconds = 200)
    {
        Input.Script($"W@0-{seconds}, Mouse1@0-{seconds}"); float turn = 0;
        for (int i = 0; i < seconds * 10; ++i)
        {
            if (Game.Won || Game.Lost) return false; var d = to - me.Position; float flat = d.Flat().Length(), slope = MathF.Atan2(d.Y, flat) / Maths.Degrees; if (d.Length() < within) { Input.Script("W@0-0.01"); return true; }
            // Too steep for a straight line: around in a spiral until it is not
            turn = Maths.Toward(turn, MathF.Abs(slope) > 40 ? 85 : 0, 12); slope = Math.Clamp(slope, -34, 34);
            me.View.Yaw = MathF.Atan2(d.X, d.Z) / Maths.Degrees + turn; me.View.Pitch = d.Y < -1 && flat < 3 ? 72 : -slope + (i / 4 % 2 == 0 ? -12 : 34); if (d.Y < -1 && flat < 3) me.View.Yaw -= turn; if (Gnawer.One!.Now == Gnawer.Way.Hunt && !Lamp.Near(me.Position)) { me.View.Pitch = 20; Input.Script($"F@0, W@0.3-{seconds}, Mouse1@0.3-{seconds}"); }
            App.Simulate(.1f);
        }
        return false;
    }

    [Test] static void AllFiveCanBeBroughtDownInTime()
    {
        var me = Begin(); Check.That(Go(me, Home.Door + new Vector3(0, 0, -5), 1.5f, 20), "out of the door");
        while (Hud.Nearest(me.Position) is { } next)
        {
            Check.That(Go(me, next, 1.9f), $"at the ember {Game.Now.Carried.Count + 1}, day {Game.Now.Day}, {Vector3.Distance(me.Position, next):0} m away, warm {me.Warmth:0}"); me.View.Yaw = MathF.Atan2(next.X - me.Position.X, next.Z - me.Position.Z) / Maths.Degrees; Input.Script("E@0"); App.Simulate(.5f);
        }
        Check.That(Game.Now.Carried.Count == 5, "five in the sack"); Check.That(Go(me, Land.Furnace, 5), "at the furnace"); Input.Script("E@0"); App.Simulate(6);
        Check.That(Game.Won, "it burns"); Check.That(Game.Now.Hours < 6 + 4 * 24, $"with a day to spare for those who take their time ({Game.Now.Day} days)");
    }

    [Test] static void TheColdTakesAndTheHearthGives()
    {
        var me = Begin(new() { Hours = 19, Coal = 10, Copper = 6 }); me.Node.Teleport(Land.Ground.On(0, -10, .1f)); App.Simulate(10); float after = me.Warmth; Check.That(after is < 70 and > 40, $"ten seconds of a winter night ({after:0} left)");
        me.Node.Teleport(Home.Room + Vector3.UnitY * .1f); App.Simulate(3); Check.That(me.Warmth > after + 25, $"warm again by the fire ({me.Warmth:0})");
        me.Node.Teleport(Land.Ground.On(0, -10, .1f)); App.Simulate(40); Check.That(Vector3.Distance(me.Position, Home.Room) < 4 && !Game.Busy, "whoever freezes wakes up at home"); Check.That(Game.Now.Coal == 5 && Game.Now.Copper == 3, "with half of what was in the sack");
    }

    [Test] static void TheGnawerComesInTheDarkAndTurnsBackFromALamp()
    {
        var me = Begin(new() { Coal = 5 }); Vector3 Hole() { var at = Land.Embers[^1] + new Vector3(14, 2, 6); Land.Ground.Dig(at, 2.2f); App.Simulate(.2f); return at - Vector3.UnitY * 1.9f; } bool Until(Func<bool> done, float seconds) { for (int i = 0; i < seconds * 10; ++i) { if (done()) return true; App.Simulate(.1f); } return done(); }
        me.Node.Teleport(Hole()); App.Simulate(1); var worm = Gnawer.One!; Check.That(Until(() => worm.Now == Gnawer.Way.Hunt, 60), "it comes to who stays in the dark"); me.View.Pitch = 60; Input.Script("F@0"); App.Simulate(.5f); Check.That(Lamp.All.Count == 1, "a lamp is set");
        Check.That(Until(() => worm.Now == Gnawer.Way.Asleep, 20) && me.Warmth > 60, $"and it turns back ({me.Warmth:0})"); Check.That(!Until(() => worm.Now != Gnawer.Way.Asleep, 45), "for as long as the lamp burns");
        foreach (var l in Lamp.All.ToArray()) l.Node.Destroy(); float warm = me.Warmth; Check.That(Until(() => me.Warmth < warm - 25, 60), "in the dark it bites");
    }

    [Test] static void NothingDugIsForgotten()
    {
        var me = Begin(new() { Coal = 9 }); var at = Land.Ground.On(12, -18); Land.Ground.Dig(at, 2); var filled = Land.Ground.On(-9, -16, .6f); Land.Ground.Fill(filled, 1.5f); App.Simulate(.2f); me.Node.Teleport(at - Vector3.UnitY * 1.8f); App.Simulate(.5f); me.View.Pitch = 70; Input.Script("F@0"); App.Simulate(.5f); Check.That(Lamp.All.Count == 1, "a lamp stands");
        var saved = System.Text.Json.JsonSerializer.Serialize(Game.State(), new System.Text.Json.JsonSerializerOptions { IncludeFields = true }); var again = System.Text.Json.JsonSerializer.Deserialize<Journey>(saved, new System.Text.Json.JsonSerializerOptions { IncludeFields = true })!; me = Begin(again); App.Simulate(.5f);
        Check.That(!Land.Ground.Solid(at - Vector3.UnitY) && Land.Ground.Solid(filled), "the hole and the heap are there"); Check.That(Lamp.All.Count == 1 && Vector3.Distance(me.Position, at) < 3, "so are the lamp and you"); Check.That(Ember.All.Count == 5, "and five embers sleep");
    }

    [Test] static void ANightInBedIsGoneAtOnce()
    {
        var me = Begin(new() { Hours = 20, Warmth = 40 }); me.Node.Teleport(Home.Bed + new Vector3(0, .1f, -1.2f)); App.Simulate(.5f); Input.Script("E@0"); App.Simulate(4); Check.That(Game.Now.Day == 2 && me.Warmth > 95 && !Game.Busy, $"day {Game.Now.Day}, warm {me.Warmth:0}");
    }
}
