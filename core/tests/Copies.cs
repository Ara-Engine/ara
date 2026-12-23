/// <summary>Placed scenes keep what was changed in them and follow their file in everything else.</summary>
static class CopyTests
{
    sealed class Latch : Component { public float Level = 2; public Node? Friend; }
    const string Crate = "test-crate.scene", Yard = "test-yard.scene";
    /// <summary>A crate with a lid that has two handles and a lamp, saved as a scene of its own.</summary>
    static void Make(float power = 50, string wood = "#885522")
    {
        World.Clear();
        var crate = World.Show(Mesh.Box(1, 1, 1), new Material(wood) { Name = "Wood" }, default, null, BodyKind.Dynamic); crate.Name = "Crate";
        var lid = crate.Spawn("Lid", new(0, .5f, 0)); lid.Add<Light>(l => l.Power = power); lid.Spawn("Handle", new(-.3f, 0, 0)); var second = lid.Spawn("Handle", new(.3f, 0, 0));
        crate.Add<Latch>(c => { c.Level = 1; c.Friend = second; });
        World.Save(Crate); World.ForgetPrefab(Crate); World.Clear();
    }
    static void Clean() { World.ForgetPrefab(Crate); foreach (var f in (string[])[Crate, Yard]) File.Delete(Assets.Full(f)); }
    static Node Changed()
    {
        var a = World.Place(Crate, new(2, 0, 0))!; a.Name = "Mine"; var lid = a.Find("Lid")!;
        lid.Get<Light>()!.Range = 33; lid.Get<Light>()!.Color = "#ff0000"; lid.Children[0].Destroy(); lid.Children[0].Name = "Grip"; lid.Children[0].LocalPosition = new(0, 1, 0);
        var post = World.Spawn("Post"); lid.Spawn("Bell").Spawn("Clapper").Add<Latch>(c => c.Friend = post); a.Add<Latch>(c => { c.Level = 9; c.Friend = lid.Find("Clapper"); }); a.Get<Body>()!.Remove();
        post.Add<Latch>(c => c.Friend = lid.Children[0]);
        World.Place(Crate, new(5, 0, 0)); return a;
    }
    static void Look(string when, float power = 50)
    {
        var a = World.Find("Mine")!; var lid = a.Find("Lid")!; var light = lid.Get<Light>()!; var post = World.Find("Post")!;
        Check.That(light.Range == 33 && light.Color == "#ff0000" && light.Power == power, $"{when}: the lamp has range {light.Range}, colour {light.Color}, power {light.Power}");
        Check.That(string.Join(" ", lid.Children.Select(c => c.Name)) == "Grip Bell" && lid.Children[0].LocalPosition == new Vector3(0, 1, 0), $"{when}: the lid holds {string.Join(" ", lid.Children.Select(c => c.Name))}");
        var counters = a.Components.OfType<Latch>().ToList();
        Check.That(a.Get<Body>() == null && counters.Count == 2 && counters[1].Level == 9, $"{when}: parts {string.Join(" ", a.Components.Select(c => c.GetType().Name))}");
        Check.That(counters[0].Friend == lid.Children[0] && counters[1].Friend == lid.Find("Clapper"), $"{when}: links inside point at {counters[0].Friend?.Path} and {counters[1].Friend?.Path}");
        Check.That(lid.Find("Clapper")!.Get<Latch>()!.Friend == post && post.Get<Latch>()!.Friend == lid.Children[0], $"{when}: links in and out are lost");
    }
    [Test] static void ACopyKeepsItsChanges()
    {
        try
        {
            Make(); Changed(); World.Save(Yard); var text = File.ReadAllText(Assets.Full(Yard));
            Check.That(text.Split("\"changes\"").Length == 2 && !text.Contains("\"Power\""), "Only what differs belongs in the file:\n" + text);
            World.Clear(); World.Load(Yard); Look("loaded"); var plain = World.Find("Crate")!;
            Check.That(plain.Find("Lid")!.Children.Count == 2 && plain.Get<Latch>()!.Friend == plain.Find("Lid")!.Children[1], "The untouched copy is not like its file");
            Check.That(World.Capture() == text, "Saving again gives something else:\n" + World.Capture());
            // The file changes. Copies follow, except in what was changed in them.
            Make(80, "#00ff00"); World.Load(Yard); Look("after the file changed", 80);
            Check.That(World.Find("Mine")!.Get<MeshView>()!.Material!.Color.ToString() == "#00ff00", "The new colour did not arrive");
            // Playing and undo take everything along, with the numbers of the nodes.
            int id = World.Find("Mine")!.Find("Bell")!.Id; var kept = World.Keep(); World.Clear(); World.Return(kept, true); Look("after play", 80);
            Check.That(World.Find("Mine")!.Find("Bell")!.Id == id && World.Capture() == text, "A snapshot loses that it is a copy:\n" + World.Capture());
        }
        finally { Clean(); }
    }
    [Test] static void ACopyGoesIntoItsFileAndBack()
    {
        try
        {
            Make(); var a = Changed(); int id = a.Find("Lid")!.Id; var lines = World.Changed(a);
            Check.That(lines.Contains("Lid › Light › Range") && lines.Contains("Lid › Handle is gone") && lines.Contains("Lid › Bell is new") && lines.Contains("Body is gone") && lines.Contains("Latch#2 › Level"), string.Join("\n", lines));
            Check.That(World.Usual(a.Find("Lid")!.Get<Light>()!) is Light { Power: 50, Range: not 33 } && World.Usual(a.Components.OfType<Latch>().Last()) == null, "The usual values are those of the file");
            World.IntoFile(a); a = World.Find("Mine")!; Look("in its file");
            Check.That(World.Changed(a).Count == 1 && a.Find("Lid")!.Id == id, "Left over: " + string.Join("\n", World.Changed(a))); // the way out to the post is no part of the file
            Check.That(World.Find("Crate")!.Find("Lid")!.Get<Light>()!.Range == 33 && World.Find("Crate")!.Position.X == 5, "The other copy did not follow");
            a.Find("Lid")!.Get<Light>()!.Range = 5; a = World.Renew(a)!; Check.That(a.Find("Lid")!.Get<Light>()!.Range == 33 && a.Find("Lid")!.Id == id && a.Name == "Mine" && World.Changed(a).Count == 0, "It is not like its file again");
            World.Relink(); Check.That(World.Find("Post")!.Get<Latch>()!.Friend == a.Find("Grip"), "What pointed at the old one does not find the new one");
        }
        finally { Clean(); }
    }
    [Test] static void CopiesFollowAFileThatAnotherProgramWrote()
    {
        try
        {
            Make(); Changed(); World.Save(Yard); int id = World.Find("Mine")!.Find("Lid")!.Id; Check.That(!World.Follow(Crate), "Nothing was written yet");
            var file = Assets.Full(Crate); File.WriteAllText(file, File.ReadAllText(file).Replace("\"Power\": 50", "\"Power\": 70")); Check.That(World.Follow(Crate), "It did not notice"); Look("written by another", 70);
            Check.That(World.Find("Mine")!.Find("Lid")!.Id == id && World.Find("Crate")!.Find("Lid")!.Get<Light>()!.Power == 70, "The numbers of nodes, or the untouched copy");
            File.WriteAllText(file, "{ \"nodes\": [ { \"na"); Check.That(!World.Follow(Crate) && World.Find("Crate")!.Find("Lid") != null, "Half a file must not take the copies away");
            // The editor: into the file and back with undo.
            Make(); var a = Changed(); var text = File.ReadAllText(file); Ara.Editor.Studio.IntoFile(a); Check.That(World.Find("Crate")!.Find("Lid")!.Get<Light>()!.Range == 33, "Not in the file");
            Ara.Editor.History.Undo(); Look("undone"); Check.That(File.ReadAllText(file) == text && World.Find("Crate")!.Find("Lid")!.Get<Light>()!.Range != 33, "Undo leaves it in the file");
            Ara.Editor.Studio.LikeFile(World.Find("Mine")!); Check.That(World.Changed(World.Find("Mine")!).Count == 0 && World.Find("Post")!.Get<Latch>()!.Friend == World.Find("Mine")!.Find("Lid")!.Children[1], "Changes are left, or a link is lost"); Ara.Editor.History.Undo(); Look("undone again");
        }
        finally { Clean(); Ara.Editor.History.Clear(); }
    }
    [Test] static void CopiesInCopies()
    {
        const string Stack = "test-stack.scene", Red = "test-red.scene";
        try
        {
            Make(); var stack = World.Spawn("Stack"); var low = World.Place(Crate, parent: stack)!; low.Name = "Low"; World.Place(Crate, new(0, 1, 0), parent: stack)!.Name = "High"; low.Find("Lid")!.Get<Light>()!.Range = 7;
            World.Save(Stack); World.Clear(); var red = World.Place(Crate)!; red.Find("Lid")!.Get<Light>()!.Color = "#ff0000"; World.Save(Red); World.Clear();
            var s = World.Place(Stack, new(9, 0, 0))!; s.Find("High")!.Find("Lid")!.Get<Light>()!.Power = 3; s.Find("Low")!.Find("Lid")!.Destroy(); var r = World.Place(Red)!; r.Name = "Red"; r.Get<Latch>()!.Level = 4;
            World.Save(Yard); World.Clear(); World.ForgetPrefab(Crate); World.Load(Yard); s = World.Find("Stack")!; r = World.Find("Red")!;
            Check.That(s.Position.X == 9 && s.Find("High")!.Find("Lid")!.Get<Light>()!.Power == 3 && s.Find("Low")!.Find("Lid") == null, "Changes in the inner copies");
            Check.That(r.Prefab == Red && r.Find("Lid")!.Get<Light>()!.Color == "#ff0000" && r.Get<Latch>()!.Level == 4 && r.Children.Count == 1, "A changed copy as a file of its own");
            File.WriteAllText(Assets.Full(Crate), File.ReadAllText(Assets.Full(Crate)).Replace("\"children\"", $"\"children\": [ {{ \"name\": \"Loop\", \"prefab\": \"{Crate}\" }} ], \"more\"")); World.ForgetPrefab(Crate); int errors = App.Failures;
            World.Place(Crate); // says that it never ends, instead of never ending
        }
        finally { Clean(); File.Delete(Assets.Full(Stack)); File.Delete(Assets.Full(Red)); }
    }
}
