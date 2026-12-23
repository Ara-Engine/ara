/// <summary>"ara check" finds what is wrong with a place, and leaves alone what is right.</summary>
static class InspectionTests
{
    sealed class Sign : Component { public override void Draw() { Ui.Text("Ammunition", 40, 40, 30); Ui.Text("Health", 60, 44, 30); Ui.Text("Fine", 40, 200, 30); } }

    [Test] static void ItFindsWhatIsWrong()
    {
        Room(); var red = new Material("#d03020"); var blue = new Material("#2040c0");
        World.Box(new(-6, .5f, 0), Vector3.One, red).Name = "Right";
        for (int i = 0; i < 2; ++i) World.Box(new(-3, .5f, 0), Vector3.One, red).Name = $"Double {i}";
        World.Box(new(0, .5f, 0), Vector3.One, red).Name = "Left half"; World.Box(new(.6f, .5f, 0), new(1, 1, 1.4f), blue).Name = "Right half"; // their tops lie in one plane
        World.Box(new(4, 1.5f, 0), Vector3.One, red).Name = "Hovering"; World.Box(new(7, .5f, 0), Vector3.One, red).Name = "Below"; World.Box(new(7, 1.5f, 0), Vector3.One, blue).Name = "On top";
        World.Ball(new(9, 3, 0), .4f, blue).Name = "Falls"; World.Spawn("Signs").Add<Sign>();
        App.Simulate(.1f); var before = Inspection.Now(); App.Simulate(.2f); Inspection.Look(before); var all = Found.ToList(); string text = string.Join("\n", all.Select(f => (f.fault ? "fault: " : "") + f.text));
        void Has(params string[] words) => Check.That(all.Exists(f => words.All(f.text.Contains)), $"Nothing about {string.Join(", ", words)} in\n{text}"); void No(string word) => Check.That(!text.Contains(word), $"{word} is right, but\n{text}");
        Has("Double 0", "Double 1", "2 times in one place"); Has("Left half", "Right half", "in one plane"); Has("Hovering", "hangs 1.0 m above"); Has("Ammunition", "Health", "written over each other"); No("Right ("); No("Below"); No("On top"); No("Falls"); No("Fine");
    }
    [Test] static void ItIsSilentWhereAllIsWell() { Room(); World.Box(new(0, .5f, 0), Vector3.One, new Material("#d03020")); App.Simulate(.1f); Inspection.Look(Inspection.Now()); Check.That(!Found.Any(), string.Join("\n", Found)); }
    [Test] static void WhatStandsInACaveIsNotUnderTheGround()
    {
        var land = World.Terrain(128, 64, (_, _) => 0); World.Sun(); World.Camera(new(0, 5, -14), default); Log.Clear(); land.Dig(Form.Tunnel([new(-20, -6, 0), new(20, -6, 0)], 2, 1));
        var stone = new Material("#777777"); World.Box(new(0, -6.5f, 0), Vector3.One, stone).Name = "Kept"; World.Box(new(0, -12, 30), Vector3.One, stone).Name = "Lost"; App.Simulate(.1f); Inspection.Look(Inspection.Now());
        var under = Found.Where(f => f.text.Contains("under the ground")).ToList(); Check.That(under.Count == 1 && under[0].text.Contains("Lost"), string.Join("\n", under));
    }
    static IEnumerable<(bool fault, string text)> Found => Inspection.Findings.Where(f => !f.text.Contains("not in Assets")); // other tests name files that are missing on purpose
    static void Room() { World.Ground(60); World.Sun(); World.Camera(new(0, 5, -14), new(0, 1, 0)); Log.Clear(); }
}
