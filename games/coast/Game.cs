// A wet coast road at 300 km/h: eight supercars, a storm, a full race with rivals, menu and results.
return App.Run(args, "Storm Coast", () =>
{
    World.Sun(34, 16, 9, new(1, .84f, .64f)); World.Picture.AutoKey = .23f; World.Picture.Contrast = 1.08f; World.Picture.MotionBlur = .45f;
    var track = World.Spawn<Track>().Ready();
    var race = World.Spawn<Race>(default, r => { r.Track = track; r.Demo = args.Contains("demo"); if (Array.FindIndex(Race.Weathers, w => args.Contains(w.ToLower())) is >= 0 and var k) r.Settings.Weather = k; if (args.FirstOrDefault(a => a.StartsWith("here=")) is { } here && int.TryParse(here[5..], out int n)) r.Settings.People = Math.Clamp(n, 1, Seats.Most); });
    race.Node.Add<Hud>(h => h.Race = race);
    // For pictures: "bent" is a car after a hard race
    if (args.Contains("bent")) World.After(.5f, () => { var d = World.All<Car>().First(c => c.Player).Get<Dents>()!; foreach (var (x, y, z, dx, dz, deep) in ((float, float, float, float, float, float)[])[(.7f, .7f, -2.3f, 0, 1, .28f), (-1f, .7f, -.6f, 1, 0, .2f), (-.9f, .8f, -1.7f, .8f, .5f, .22f), (.9f, .6f, 1.9f, -1, -.4f, .25f)]) d.Bend(d.Node.ToWorld(new(x, y, z)), Vector3.TransformNormal(new(dx, 0, dz), d.Node.Matrix), deep); });
});
