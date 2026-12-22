/// <summary>Run with `ara test`. Pilots made of code fly the whole battle.</summary>
static class Tests
{
    static void Begin(int wave = 1, int seed = 1) { for (int i = 0; i < seed; ++i) Rng.Game.Range(0, 2); Belt.Make(); World.Spawn<Bolts>(); World.Ready(World.Spawn("Halcyon").Add<Carrier>()); World.Spawn<Mission>(default, m => { m.Demo = true; m.From = wave; }); }

    [Test] static void PilotsFightAndStayInTheField()
    {
        Begin(); float worst = 0; int most = 0; for (int i = 0; i < 90; ++i) { App.Simulate(1); worst = MathF.Max(worst, Craft.All.Max(c => c.Position.Length())); most = Math.Max(most, Craft.All.Count(c => c.Team == 2)); }
        Log.Info($"farthest {worst:0} m, raiders at once {most}, shot down by the wing {Mission.Kills}, carrier {Carrier.Now?.Life.Share:P0}"); Check.That(most >= 7, "seven Vipers come"); Check.That(worst < 7000, $"a ship flew {worst:0} m away"); Check.That(Craft.All.All(c => float.IsFinite(c.Position.Length())), "positions are numbers"); Check.That(Carrier.Now != null, "the carrier outlives the first wave");
    }
    [Test] static void TheScourgeCanBeBroken()
    {
        int won = 0; for (int seed = 1; seed <= 4; ++seed) { World.Clear(); Begin(3, seed); for (int i = 0; i < 420 && !Mission.Over; ++i) App.Simulate(1); Log.Info($"{Mission.Verdict} after {Mission.Took:0} s, carrier {Carrier.Now?.Life.Share:P0}"); Check.That(Mission.Over, "the battle ends"); if (Mission.Won) ++won; } Check.That(won > 0, "code pilots win some battles");
    }
    [Test] static void ShieldsTakeTheFirstHits()
    {
        Belt.Make(false); World.Spawn<Bolts>(); var c = World.Spawn("Ship").Add<Craft>(); World.Ready(c); App.Simulate(.1f); c.Life.Take(new(60)); Check.That(c.Life.Share == 1 && c.Shield < 45, $"shield {c.Shield}, hull {c.Life.Share}"); c.Life.Take(new(60)); Check.That(c.Life.Share is < 1 and > .5f, $"hull {c.Life.Share}"); float before = c.Shield; App.Simulate(9); Check.That(c.Shield > before + 20, "the shield comes back");
    }
}
