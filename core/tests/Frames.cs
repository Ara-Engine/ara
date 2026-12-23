using Ara;

/// <summary>The frame debugger.</summary>
static class FrameTests
{
    [Test] static void OnePictureCanBeTakenApart()
    {
        World.Camera(new(0, 1.5f, -6), new(0, 1.5f, 0)); World.Box(new(0, -.25f, 0), new(20, .5f, 20)); var red = World.Box(new(0, 1.5f, 0), new(2, 2, 2), new Material { Color = "#d02010" }); red.Name = "Crate";
        World.Box(new(2, 1.5f, -3), new(.2f, 3, 3)); World.Spawn<Light>(new(4, 2, -4), l => { l.Node.Name = "Lamp behind the wall"; l.Power = 40; l.Range = 20; l.Shadows = true; });
        foreach (var _ in Dissection.Taking()) App.Simulate(Time.Step, draw: true);
        var all = Dissection.Passes; var middle = new Vector2(.5f, .5f); float shape = App.Width / (float)App.Height;
        var light = all.Find(p => p.Name == "Light" && p.Outputs.Any(o => o is { Name: "Main", Kept: true })); Check.That(light != null && light.Dispatches > 0, "The pass that lights the surfaces is there with its picture");
        var drawn = all.Where(p => p.Name == "RenderMeshes" && p.Triangles >= 12 && p.Pixels > 1000).ToList(); Check.That(drawn.Count > 0, "Its triangles and pixels were counted"); Check.That(all.All(p => p.Parent < p.Id && p.Ms is >= 0 and < 500), "Passes come after what they belong to, with times that can be true");
        var o = light!.Outputs.First(o => o.Name == "Main"); var seen = Dissection.Look(o, 9, 9)[40]; Check.That((seen & 255) > (seen >> 8 & 255) + 60, $"The middle of the picture is the red crate, but {seen:x}");
        Check.That(Dissection.Story(all, middle, shape).Count > 8, "Many passes wrote there"); var who = string.Join('\n', Dissection.Who(middle * new Vector2(App.Width, App.Height), Dissection.Depth(all, middle)));
        Check.That(who.StartsWith("Crate (MeshView), 5 m away") && who.Contains("#d02010"), who); Check.That(who.Contains("lit by Lamp behind the wall") && who.Contains("is in the way"), who); Dissection.Drop();
    }
}
