/// <summary>Run with `ara test`.</summary>
static class SplashTests
{
    [Test] static void RobotsFinishRoundsByThemselves()
    {
        Stage.Make(); App.Simulate(2); Check.That(World.All<Robot>().Count() == Match.Places, "Six robots are in the game"); int rounds = 0; var before = Match.Now.Phase;
        for (int i = 0; i < 1200 && rounds < 2; ++i)
        {
            App.Simulate(.1f); var now = Match.Now.Phase; if (now == Phase.Over && before != Phase.Over) { ++rounds; Check.That(World.All<Robot>().Count(r => !r.Out) <= 1, "A round ends with one robot or none on the stones"); }
            if (now == Phase.Ready && before == Phase.Over) Check.That(!Match.Now.Down.Contains(true), "All stones are back for the next round"); before = now;
        }
        Check.That(rounds == 2, "Two rounds end within two minutes");
    }
    [Test] static void AHardShoveSendsSomebodyIntoTheSea()
    {
        Stage.Make(); App.Simulate(5); var one = World.All<Robot>().First(r => !r.Out); foreach (var b in World.All<Brain>()) b.Enabled = false;
        one.Hits = 12; var at = Robot.Spot(0); one.Node.Teleport(at + at.Flat().Unit() * .8f); App.Simulate(.1f); var way = one.Position.Flat().Unit(); Net.Send(new Shove(null, one.Position + Vector3.UnitY * .8f - way, way)); App.Simulate(3);
        Check.That(one.Out, "It lies in the water");
    }
}
