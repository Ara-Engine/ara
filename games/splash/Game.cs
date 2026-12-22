// Robots push each other off a platform that sinks into the sea. Alone against robots, or with friends over the network: everything here works the same way.
return App.Run(args, "Splash", () =>
{
    Stage.Make(); World.Spawn("Menu").Add<Menu>(m => m.Begin = App.Arguments.FirstOrDefault(a => a is "play" or "host" || a.StartsWith("join")) ?? "");
});

/// <summary>The sea, the platform and the rules, and how to make what appears later.</summary>
static class Stage
{
    public static void Make()
    {
        var sky = Weather.Clear; (sky.Clouds, sky.CloudHeight, sky.Haze, sky.Ocean, sky.WaveHeight, sky.WaveLength, sky.WaterColor, sky.WaterLoss) = (.42f, .7f, 1.6f, true, .35f, 60, "#0c5a62", new(.34f, .06f, .045f)); World.Weather = sky;
        World.Sun(heading: 232, height: 33);

        // What can appear while the game runs. Every machine makes it like this, and Net.Spawn tells them all when.
        Net.Kind("Robot", n =>
        {
            n.Add<Character>(c => { c.Speed = 5.2f; c.JumpHeight = 1.5f; c.Grip = 60; }); n.Add<Robot>(); n.Add<Brain>();
            n.Add<ThirdPerson>(t => { t.Moves = false; t.Distance = 7.5f; t.Pitch = 24; t.Fov = 62; t.Enabled = false; }); n.Add<Pilot>(p => p.Enabled = false);
        });
        Net.Kind("Bomb", n => { n.Add<Bomb>(); n.Add<Explosive>(e => { e.Fuse = 4; e.Radius = 3.6f; e.Damage = 0; e.Force = 11; }); });
        World.Spawn<Arena>(); World.Spawn("Match").Add<Shared>(s => s.Moves = false).Node.Add<Match>();
    }
}
