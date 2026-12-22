// Space battle: hold off the raiders around a carrier, then take their dreadnought apart
return App.Run(args, "Void", () =>
{
    // For pictures: "dock" shows the ships side by side, "wave=2" or "wave=3" starts later, "demo" lets a pilot made of code fly
    if (App.Arguments.Contains("dock")) { Belt.Make(); World.Show(Yard.Kestrel); World.Show(Yard.Viper, null, new(16, 0, 0)); World.Show(Yard.Maul, null, new(-22, 0, 0)); World.Show(Yard.Turret(true), null, new(30, -2, 0)); World.Show(Yard.Halcyon, null, new(0, 0, 700)); foreach (var m in Yard.Scourge) World.Show(m, null, new(0, 0, -900)); World.Camera(new(9, 5, 17), default, 50).Far = 60000; return; }
    _ = (Craft.Shards, Yard.Maul, Yard.Scourge, Yard.Turret(true), Yard.Turret(false), Dreadnought.Foot, Mesh.Ball(1, 32), Mesh.Ball(1, 64), Mesh.Ball(15, 32)); // made behind the loading screen, not in the middle of the battle
    Belt.Make(); World.Spawn<Bolts>(); World.Ready(World.Spawn("Halcyon").Add<Carrier>());
    World.Spawn<Mission>(default, m => { m.Demo = App.Arguments.Contains("demo"); m.From = App.Arguments.FirstOrDefault(a => a.StartsWith("wave=")) is { } w ? int.Parse(w[5..]) : 1; });
});
