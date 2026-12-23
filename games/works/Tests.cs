// What matters: the game can be won, the same actions give the same factory, saving keeps it, and the hand builds.
using Ara;
using System.Collections.Generic;

static class Tests
{
    /// <summary>Lets the builder play with what it earns, until the rocket is ready or the season ends.</summary>
    static Factory Play(List<string> failed, out int done)
    {
        var f = MapGen.New();
        var steps = Blueprint.Steps();
        done = 0;
        while (f.Outcome == Outcome.Playing && !f.Ready)
        {
            if (f.Time % 30 == 0) done = Blueprint.Advance(f, steps, done, failed);
            f.Tick();
            if (f.Time % (60 * 60) == 0)
                Log.Info($"min {f.Time / 3600}: step {done}/{steps.Count} goal {f.GoalIndex} items {f.ItemCount} power {f.Demand}/{f.Supply} ip {f.Stock[(int)Item.IronPlate]} cp {f.Stock[(int)Item.CopperPlate]} steel {f.Stock[(int)Item.Steel]} gear {f.Stock[(int)Item.Gear]} circ {f.Stock[(int)Item.Circuit]} loaded {f.Loaded[(int)Item.Hull]}/{f.Loaded[(int)Item.Engine]}/{f.Loaded[(int)Item.Computer]}/{f.Loaded[(int)Item.Fuel]}");
        }
        return f;
    }

    [Test] static void TheRocketCanBeLaunchedInTime()
    {
        var failed = new List<string>();
        var f = Play(failed, out int done);
        foreach (var line in failed) Log.Warn(line);
        Log.Info($"ready at {f.Time / 3600}:{f.Time / 60 % 60:00}, {done} steps, {f.Machines.Count} machines, goal {f.GoalIndex}");
        Check.That(f.Ready, "the pad is loaded");
        Check.That(f.Launch() && f.Outcome == Outcome.Launched, "it launches");
        Check.That(failed.Count == 0, $"every step of the builder fits ({failed.Count} did not)");
    }

    [Test] static void TheSameActionsGiveTheSameFactory()
    {
        ulong Run()
        {
            var f = MapGen.New(calm: true); Blueprint.Build(f, finished: true);
            for (int i = 0; i < 60 * 90; ++i) f.Tick();
            return f.Hash();
        }
        ulong a = Run(), b = Run();
        Check.That(a == b, $"equal runs ({a} and {b})");
    }

    [Test] static void SavingAndLoadingGoesOnAsBefore()
    {
        var f = MapGen.New(calm: true); Blueprint.Build(f, finished: true);
        for (int i = 0; i < 60 * 60; ++i) f.Tick();
        Save.Write("test", f.Store());
        var g = new Factory(); MapGen.Make(g); g.Restore(Save.Read<SaveData>("test"));
        Check.That(g.Hash() == f.Hash(), "loaded as saved");
        for (int i = 0; i < 600; ++i) { f.Tick(); g.Tick(); }
        Check.That(g.Hash() == f.Hash(), "and runs on the same");
    }

    [Test] static void TakingAwayPaysBackAndUndoRestores()
    {
        var f = MapGen.New();
        int plates = f.Stock[(int)Item.IronPlate];
        f.Begin(); Check.That(f.Place(Kind.Miner, 50, 60, 0), "a miner on ore"); f.End();
        Check.That(!f.Place(Kind.Miner, 100, 20, 0), "no miner on bare ground");
        f.Begin(); foreach (var (x, z, d, k) in f.PlanBelt(Factory.Cells((51, 60), (60, 60)), 1)) f.Place(k, x, z, d); f.End();
        Check.That(f.At[Factory.Index(60, 60)] == Kind.Belt && f.At[Factory.Index(51, 60)] == Kind.Miner, "the line starts beside the miner");
        f.Undo();
        Check.That(f.At[Factory.Index(60, 60)] == Kind.None, "undo takes the line");
        f.Undo();
        Check.That(f.Machines.Count == 1 && f.Stock[(int)Item.IronPlate] == plates, $"and the miner, fully paid back ({f.Stock[(int)Item.IronPlate]} of {plates})");
    }

    [Test] static void TheHandDragsABeltAndUndoes()
    {
        World.Clear(); var works = Works.Make(); App.Simulate(.1f);
        works.NewGame(calm: true); App.Simulate(1);
        var a = Camera.ToScreen(FactoryView.Center(56, 58)); var b = Camera.ToScreen(FactoryView.Center(62, 58));
        Input.Script($"D1@0.1, At={a.X:0}:{a.Y:0}@0.2-0.4, Mouse1@0.5-1.5, At={b.X:0}:{b.Y:0}@0.8-1.4"); App.Simulate(2);
        int belts = works.F.CountOf(Kind.Belt);
        Check.That(belts >= 6, $"a dragged line of belts ({belts})");
        Input.Script("Z@0.1"); App.Simulate(.5f);
        Check.That(works.F.CountOf(Kind.Belt) == 0, "Z takes it back");
    }
}

static class LoadTests
{
    [Test] static void FiveThousandItemsAndThreeHundredMachinesStayQuick()
    {
        var f = Staging.Stressed();
        Check.That(f.ItemCount >= 5000 && f.Machines.Count >= 300, $"the load is there ({f.ItemCount} items, {f.Machines.Count} machines)");
        for (int i = 0; i < 60; ++i) f.Tick();
        int items = f.ItemCount;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 600; ++i) f.Tick();
        double ms = clock.Elapsed.TotalMilliseconds / 600;
        int moving = 0; for (int c = 0; c < Factory.Cell; ++c) for (int i = 0; i < f.Count[c]; ++i) if (f.Moved[c * Factory.Slots + i] > 0) ++moving;
        Check.That(moving > 4000, $"the items move ({moving})");
        Log.Info($"one factory tick: {ms:0.00} ms with {f.ItemCount} items and {f.Machines.Count} machines");
        Check.That(ms < 4, $"a tick takes {ms:0.00} ms");
        Check.That(f.ItemCount >= items - 400, $"the goods keep going round ({f.ItemCount})");
    }
}

/// <summary>Plays the start of the game with nothing but the mouse and keys, as a player would.</summary>
static class HandTests
{
    static Works works = null!;
    static Player Hand => works.Hand;
    static (int X, int Y) On(int x, int z)
    {
        var p = Camera.ToScreen(FactoryView.Center(x, z));
        return ((int)p.X, (int)p.Y);
    }
    static void Look(int x, int z, float distance = 46)
    {
        Hand.Map.Focus = FactoryView.Center(x, z); Hand.Map.Distance = distance; App.Simulate(1.2f, draw: false);
    }
    static void Drag((int X, int Y) a, (int X, int Y) b)
    {
        Input.Script($"At={a.X}:{a.Y}@0-0.2, Mouse1@0.3-1.0, At={b.X}:{b.Y}@0.5-0.9"); App.Simulate(1.3f);
    }
    static void Click((int X, int Y) a) { Input.Script($"At={a.X}:{a.Y}@0-0.2, Mouse1@0.3"); App.Simulate(.6f); }
    static void Press(string keys) { Input.Script(keys); App.Simulate(.4f); }

    [Test] static void TitleToThirdGoalByHand()
    {
        Save.Delete(Works.Slot);                              // tests in one run share their saves
        World.Clear(); works = Works.Make(); App.Simulate(.5f);
        Press("Click=New game@0.1");
        Check.That(works.Mode == Mode.Playing, "New game starts");
        Look(56, 60);
        Press("D2@0"); Click(On(55, 60));
        Check.That(works.F.CountOf(Kind.Miner) == 1, $"a miner by one click ({works.F.CountOf(Kind.Miner)})");
        Check.That(works.F.GoalIndex == 1, $"first goal done ({works.F.GoalIndex})");
        Press("D3@0"); Click(On(60, 60));
        Check.That(works.F.CountOf(Kind.Smelter) == 1, "a smelter");
        Press("D1@0"); Drag(On(55, 60), On(60, 60));
        App.Simulate(8);
        Check.That(works.F.Made[(int)Item.IronPlate] > 0, $"ore arrives and plates come out (ore mined {works.F.Made[(int)Item.IronOre]})");
        Check.That(works.F.GoalIndex == 2, $"second goal done ({works.F.GoalIndex})");
        Drag(On(61, 61), On(63, 63));
        App.Simulate(50);
        Check.That(works.F.Delivered[(int)Item.IronPlate] >= 25 && works.F.GoalIndex >= 3, $"plates reach the Lander ({works.F.Delivered[(int)Item.IronPlate]})");
    }

    [Test] static void TheGamepadBuildsAndPauses()
    {
        Save.Delete(Works.Slot);                              // tests in one run share their saves
        World.Clear(); works = Works.Make(); App.Simulate(.5f);
        Press("PadA@0.1");
        Check.That(works.Mode == Mode.Playing, "A on the title starts a game");
        Look(55, 60);
        Press("PadRightShoulder@0"); Press("PadRightShoulder@0");
        Check.That(Hand.Tool == Kind.Miner, $"the bumpers choose ({Hand.Tool})");
        Press("PadA@0.1-0.2");
        Check.That(works.F.CountOf(Kind.Miner) == 1, "A places at the middle of the screen");
        Press("PadBack@0");
        Check.That(works.F.CountOf(Kind.Miner) == 0, "Back undoes");
        var before = Hand.Map.Focus;
        Press("LX=1@0-0.3");
        Check.That(Hand.Map.Focus.X > before.X + 1, "the left stick moves the view");
        Press("PadB@0"); Press("PadStart@0");
        Check.That(PauseMenu.Showing, "Start pauses");
    }

    [Test] static void ASavedGameCanBeContinuedFromTheTitle()
    {
        Save.Delete(Works.Slot);                              // tests in one run share their saves
        World.Clear(); works = Works.Make(); App.Simulate(.5f);
        works.NewGame(false);
        works.F.Begin(); works.F.Place(Kind.Miner, 55, 60, 0); works.F.End();
        App.Simulate(1);
        works.ToTitle(); App.Simulate(.5f);
        Press("Click=Continue@0.1");
        Check.That(works.Mode == Mode.Playing && works.F.CountOf(Kind.Miner) == 1, "Continue brings the factory back");
    }

    [Test] static void LaunchEndsTheGameAndPlaysAgain()
    {
        Save.Delete(Works.Slot);                              // tests in one run share their saves
        World.Clear(); works = Works.Make(); App.Simulate(.5f);
        var f = MapGen.New(calm: true);
        var steps = Blueprint.Steps(); int done = 0;
        f = MapGen.New(calm: true);
        for (int i = 0; i < 60 * 60 * 30 && !f.Ready; ++i) { if (i % 30 == 0) done = Blueprint.Advance(f, steps, done); f.Tick(); }
        Check.That(f.Ready, $"the pad is full ({f.PadTotal}/{f.PadNeed})");
        works.Adopt(f); App.Simulate(.5f);
        Press("L@0");
        App.Simulate(10);
        Check.That(works.Mode == Mode.Over && f.Outcome == Outcome.Launched, "the rocket leaves and the end screen comes");
        Press("Click=Play again@0.1");
        Check.That(works.Mode == Mode.Playing && works.F.Time < 120, "and another game starts");
    }
}
