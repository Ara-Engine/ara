// First-person assault on a desert radio station where everything breaks: rifles, charges, guards that take cover, falling towers
return App.Run(args, "Breach", () =>
{
    World.Day(Numbers("hour") is [var hour, ..] ? hour : 17); Base.Make(); Base.Broken = 0;
    // The watch: at the gate, on rounds through the yard, and inside the station
    World.Spawn<Guard>(Base.On(-4.8f, -35), g => { g.Post = true; g.Yaw = 175; }); World.Spawn<Guard>(Base.On(5, -40.5f), g => { g.Post = true; g.Yaw = 200; });
    foreach (var round in (Vector3[][])[[Base.On(-20, -30), Base.On(-28, -26.5f), Base.On(-24, -8), Base.On(-8, -20)], [Base.On(20, -30), Base.On(38, -28), Base.On(38, -2), Base.On(20, 2), Base.On(12, -16)], [Base.On(10, 10), Base.On(26, 14), Base.On(26, 33), Base.On(8, 31)], [Base.On(-12, 10), Base.On(-20, 26), Base.On(-32, 30), Base.On(-20, 2)]])
        World.Spawn<Guard>(round[0], g => g.Route = round);
    World.Spawn<Guard>(Base.On(-5, 21, .2f), g => { g.Post = true; g.Yaw = 200; }); World.Spawn<Guard>(Base.On(-4, 18.6f, 3.3f), g => { g.Post = true; g.Yaw = 180; });

    var at = Numbers("at"); var start = at.Length > 1 ? Base.On(at[0], at[1], at.Length > 3 ? at[3] : .05f) : Base.On(Base.Start.X, Base.Start.Z, .05f); float yaw = at.Length > 2 ? at[2] : 14;
    // For pictures: "look" is a camera without a player, "at=x,z,yaw,height,pitch" where it or the player stands, "blast=x,z,height,count" charges that go off after two seconds
    if (Numbers("blast") is { Length: > 1 } b) for (int i = 0; i < (b.Length > 3 ? b[3] : 1); ++i) World.After(2 + i, () => Explosive.Blast(Base.On(b[0], b[1], b.Length > 2 ? b[2] : 1), 6.5f, 420, 27));
    if (App.Arguments.Contains("look")) { World.Camera(start, default, 70).Node.Rotation = Maths.Angles(at.Length > 4 ? at[4] : 0, yaw); return; }
    void Begin(bool fade) { World.Spawn<Soldier>(start, s => s.Node.Rotation = Maths.Yaw(yaw)); World.Spawn<Mission>(default, m => m.Fade = fade); }
    if (at.Length > 0 || Intro.Seen) Begin(true); else Intro.Play(() => Begin(false));
});
static float[] Numbers(string name) => App.Arguments.FirstOrDefault(a => a.StartsWith(name + "=")) is { } a ? [.. a[(name.Length + 1)..].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture))] : [];
