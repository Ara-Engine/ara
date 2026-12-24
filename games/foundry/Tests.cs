/// <summary>The rules of the casting line, played by the liquid itself.</summary>
static class FoundryTests
{
    static Works Line(bool alone) { Hall.Make(); var w = World.Spawn("Works").Add<Works>(w => w.Alone = alone); App.Simulate(.1f); return w; }

    [Test] static void TheLineFillsTheOrderByItself()
    {
        var works = Line(true); float time = 0; while (!works.Won && !works.Lost && time < 240) { App.Simulate(1); ++time; }
        Console.WriteLine($"{works.Done} in {time:0} s, {works.Iron:0} l left, {works.Heat:0%} hot, {works.Spilled:0} l spilled"); Check.That(works.Won, $"{works.Done} of {Works.Order} castings after {time:0} s"); Check.That(works.Heat > .1f, "There must be time to spare");
    }
    [Test] static void NothingGetsThroughAClosedGateAndTooMuchEndsOnTheFloor()
    {
        var works = Line(false); works.Pouring = true; App.Simulate(6); Check.That(works.All.All(m => m.Held < .02f) && works.Spilled < 5, "The gates hold it back"); Check.That(works.Melt.Litres > 150, "It stands in the channel");
        App.Simulate(20); Check.That(works.Lost && works.Spilled > 150, $"Who never opens one floods the hall, but only {works.Spilled:0} litres are on the floor");
    }
}
