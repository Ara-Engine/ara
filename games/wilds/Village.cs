/// <summary>Something you can walk up to and use. The nearest one shows its verb.</summary>
public sealed class Spot : Component
{
    public static readonly List<Spot> All = [];
    public string Verb = "Use"; public float Up = 1.2f, Reach = 2.4f;
    [Hide] public Func<bool>? Ready; [Hide] public Action? Use;
    public Vector3 Place => Position + Vector3.UnitY * Up;
    public override void Start() => All.Add(this);
    public override void Stop() => All.Remove(this);
    public static Spot? Near(Vector3 from) => All.Where(s => (s.Ready?.Invoke() ?? true) && Vector3.Distance(s.Position.Flat(), from.Flat()) < s.Reach && MathF.Abs(s.Position.Y - from.Y) < 3).MinBy(s => Vector3.DistanceSquared(s.Position, from));
}

/// <summary>Someone who lives here: stands, works or walks a round, looks at you when you come near and has something to say.</summary>
public sealed class Person : Component
{
    public string Who = "man", Name = "", Clip = "idle", Script = ""; public float Pitch = 1; public string[] Words = []; public Vector3[] Round = [];
    Animator figure = null!; Gait? gait; float yaw; double wait; int stop, said; Speaker voice = null!; Walker? walker; bool cheering;
    public override void Start()
    {
        yaw = Node.Angles.Y; var v = World.Model($"engine/models/{Who}.glb"); v.Node.SetParent(Node, false); figure = v.Node.Add<Animator>(); v.DrawDistance = 300;
        if (Round.Length > 0) { Node.Add<Character>(c => c.Speed = 1.25f); walker = Node.Add<Walker>(w => w.Turn = 300); gait = v.Node.Add<Gait>(); }
        else { figure.Play(Clip); Node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Shapes = [Shape.Capsule(.3f, 1.7f).At(new(0, .85f, 0))]; }); }
        voice = Node.Add<Speaker>(s => { s.Called = Name.Split(' ')[^1]; s.Title = Name; s.Script = Script; s.Pitch = Pitch; });
        Node.Add<Spot>(s => { s.Verb = T("Talk to {0}", T(Name)); s.Up = 1.95f; s.Reach = 2.8f; s.Ready = () => !voice.Busy; s.Use = Talk; });
    }
    void Talk()
    {
        walker?.Halt(); if (voice.Talk() == null) voice.Say(Words[said++ % Words.Length]);
    }
    /// <summary>Everybody looks up and is glad.</summary>
    public void Cheer() { cheering = true; voice.Mood = "happy"; walker?.Halt(); if (gait != null) gait.Control = false; figure.Play(Rng.Game.Pick(["cheer", "clap", "wave"]), .4f); }
    public override void Tick()
    {
        if (Explorer.Me is not { } me) return;
        var d = me.Position - Position; bool near = d.Length() < 5, talks = voice.Busy;
        if (talks && Clip != "sit") { float want = MathF.Atan2(d.X, d.Z) / Maths.Degrees; yaw += Maths.AngleDelta(Node.Angles.Y * Maths.Degrees, want * Maths.Degrees) / Maths.Degrees * .1f; Node.Rotation = Maths.Damp(Node.Rotation, Maths.Yaw(want), 5, Time.Step); }
        else if (walker == null) Node.Rotation = Maths.Damp(Node.Rotation, Maths.Yaw(yaw), 3, Time.Step);
        if (walker is { Arrived: true } && !talks && !cheering && Time.Now > wait) { wait = Time.Now + Rng.Game.Range(4f, 14f); if (Rng.Game.Value < .8f) walker.Go(Round[stop = (stop + 1) % Round.Length]); }
        figure.LookAt("Bip01 Head", me.Position + Vector3.UnitY * 1.62f, near ? Maths.Smooth(5, 3, d.Length()) * .8f : 0, 65);
    }
}

/// <summary>A small boat with a sail. Get in, and the wind does the rest.</summary>
public sealed class Skiff : Component
{
    public static readonly Vector3 Seat = new(0, .02f, -.98f);
    [Hide] public bool Player { get => engine.Player; set { engine.Player = value; if (!value) engine.Throttle = engine.Steer = 0; } }
    Boat engine = null!; Vector3 home; float turn; Voice? wash;
    public override void Start()
    {
        home = Position; turn = Node.Angles.Y; Node.Add<MeshView>(v => v.Mesh = Kit.Hull.Value);
        Node.Add<Body>(b => { b.Kind = BodyKind.Dynamic; b.Mass = 260; b.Shapes = [Shape.Box(new(1.5f, .7f, 4.6f)).At(new(0, 0, 0))]; b.CenterOffset = new(0, -.45f, 0); });
        Node.Add<Dry>(d => { d.Size = new(1.74f, 1.5f, 5); d.Offset = new(0, .1f, 0); d.Bow = 1; d.Stern = .36f; });
        Node.Add<Floats>(f => { f.Size = new(1.7f, .75f, 4.8f); f.Depth = .42f; }); engine = Node.Add<Boat>(b => { b.TopSpeed = 38; b.Thrust = 2.6f; b.Turn = 42; b.Stern = new(0, -.1f, -2.2f); });
        Node.Add<Spot>(s => { s.Verb = T("Set sail"); s.Up = .9f; s.Reach = 4.2f; s.Ready = () => !Player; s.Use = () => Explorer.Me!.Sail(this); });
    }
    public override void Tick()
    {
        // Moored until someone takes it
        if (!Player && Vector3.Distance(Position, home) < 12) { var b = Need<Body>(); b.Force((home - Position).Flat() * 160 - b.Velocity.Flat() * 220); b.Torque(new(0, Maths.AngleDelta(Node.Angles.Y * Maths.Degrees, turn * Maths.Degrees) * 700 - b.Spin.Y * 500, 0)); }
    }
    public override void Frame()
    {
        float v = MathF.Abs(engine.Speed); if (v > .6f && wash is not { Playing: true }) wash = Sound.Load("engine/sounds/spray.ogg")?.Play(Position, .01f, .7f, 60); // the wake
        if (wash != null) { wash.Position = Position; wash.Gain = Maths.Clamp01(v / 11) * .5f; }
    }
    public override void Stop() => wash?.Stop();
}

static class Village
{
    public static readonly List<Person> People = [];
    public static Node Hearth = null!;
    /// <summary>Where people walk between the houses.</summary>
    public static readonly List<List<Vector3>> Paths = [];
    static Vector3 On(float angle, float radius, float up = 0) { var p = Land.Village + Maths.Around(angle) * radius; return Land.Ground.On(p.X, p.Z, up); }

    public static void Make()
    {
        People.Clear(); Paths.Clear(); var c = Land.Village; Paths.AddRange(Land.Trails.Select(t => t.Where(p => Vector3.Distance(p.Flat(), c.Flat()) < 120).ToList()).Where(t => t.Count > 1)); var land = Land.Ground; var rng = new Rng(3);
        // ---- houses around a green, open to the trails
        (float angle, float far, float w, float d, Material wall)[] houses = [(24, 32, 8.2f, 6, Kit.Red), (62, 39, 6.6f, 5.2f, Kit.Tar), (98, 29, 7.4f, 5.6f, Kit.Ochre), (136, 38, 7, 5.4f, Kit.Tar), (218, 31, 8, 6, Kit.Red), (249, 41, 6.4f, 5, Kit.Tar), (290, 29, 7.6f, 5.6f, Kit.Red), (320, 40, 6.8f, 5.2f, Kit.Ochre)];
        for (int i = 0; i < houses.Length; ++i)
        {
            var h = houses[i]; var at = On(h.angle, h.far); float yaw = h.angle + 180 + rng.Range(-14f, 14f); Kit.Cabin(at.WithY(at.Y - .05f), yaw, i + 1, h.w, h.d, h.wall, i % 3 != 1);
            var turn = Maths.Yaw(yaw); Vector3 By(float x, float z, float up = 0) { var p = at + Vector3.Transform(new(x, 0, z), turn); return land.On(p.X, p.Z, up); }
            // The way to the door bends as feet have made it
            var path = Spline.Smooth([By(0, h.d / 2 + .5f), By(rng.Range(-1f, 1), h.d / 2 + 4.5f), On(h.angle + rng.Range(-16f, 16), 17), On(h.angle + rng.Range(-9f, 9), 6)], false, 1.5f); Paths.Add(path);
            land.PaintPath(path, rng.Range(1.1f, 1.7f), new(1, 0, 0), .75f);
            // A fence around the back of the yard, and a garden behind every other house
            World.Show(Kit.Fence([.. new Vector2[] { new(-1, .9f), new(-1, .1f), new(-1, -1), new(-.33f, -1), new(.33f, -1), new(1, -1), new(1, -.1f), new(1, .7f) }.Select(k => By(k.X * (h.w / 2 + 4.6f), k.Y * (h.d / 2 + 4.4f)))]), null, default, null, BodyKind.Static);
            if (i % 2 == 1) Homestead.Garden(By(-h.w / 2 - 8.6f, .5f), yaw, i);
            World.Show(Kit.Logs.Value, null, By(-h.w / 2 - 1.3f, -.4f), turn * Maths.Yaw(90), BodyKind.Static); World.Show(Kit.Barrel.Value, null, By(h.w / 2 - .6f, h.d / 2 + .6f), null, BodyKind.Dynamic).Add<Knocks>();
            if (i % 2 == 0) World.Show(Kit.Bench.Value, null, By(-h.w * .3f, h.d / 2 + .7f), turn, BodyKind.Static);
            World.Lamp(By(h.w * .16f, h.d / 2 + .55f, 2.25f), new(1, .62f, .3f), 0, 9).Node.Add<Nightlight>(l => l.Power = 14);
            Land.Grass.Clearings.Add(new(at.X, at.Z, MathF.Max(h.w, h.d) * .62f));
        }
        // ---- the hearth in the middle
        for (int i = 0; i < 11; ++i) World.Show(Mesh.Rock(.5f, 50 + i, .4f, 10), Surfaces.Rock(Scan.Boulder), On(i * 32.7f, 1.25f, .06f), Maths.Yaw(i * 50), BodyKind.Static);
        Hearth = Fx.Fire(On(0, 0, .05f), 1.3f); for (int i = 0; i < 4; ++i) { float a = 45 + i * 90; World.Show(Kit.Bench.Value, null, On(a, 3.6f), Maths.Yaw(a), BodyKind.Static); }
        land.Paint(c, 7, new(1, 0, 0), .85f);
        // ---- a fold for the sheep
        var fold = Enumerable.Range(0, 27).Select(i => { var p = On(180, 66) + Maths.Around(i * 12.4f + 20) * new Vector3(15, 0, 12); return land.On(p.X, p.Z); }).ToList(); World.Show(Kit.Fence(fold), null, default, null, BodyKind.Static);

        Homestead.Make(On);
        World.Spawn<Windows>(c); Folk(); Harbour();
        foreach (var t in Land.Trails) Cross(t);
    }

    static void Folk()
    {
        Person One(string who, string name, Vector3 at, float yaw, string clip, params string[] lines) => Add(who, name, at, yaw, clip, "", lines);
        Person Add(string who, string name, Vector3 at, float yaw, string clip, string script, params string[] words) { var p = World.Spawn(name).Add<Person>(p => { p.Node.Position = at; p.Node.Rotation = Maths.Yaw(yaw); p.Who = who; p.Name = name; p.Clip = clip; p.Words = words; p.Script = script; }); People.Add(p); return p; }
        Add("elder", "Old Runar", On(200, 2.6f), 20, "idle", "dialogue/runar.txt").Pitch = .84f;
        One("hunter", "Eirik", On(135, 3.6f, 0), 315, "sit", "Deer? Try the long meadow, a little before dusk. Walk, don't run. They hear boots from here to the pass.", "I sat up at Ravenwood once with that beacon burning. You could read by it.");
        One("worker", "Tor", On(102, 24.4f), 282, "work", "If you take to the air, keep to the slopes the wind blows against. It has to go somewhere, and it takes you along.", "This roof was my grandfather's. The grass on it is older than I am.");
        One("woman", "Liv", On(300, 9), 120, "talk", "The boat at the landing is mine. Bring it back with the mast on, that's all I ask.", "Holm is the round island. The beacon is on top, and the only soft landing is on the north side.");
        One("man", "Aksel", On(292, 10), 300, "listen", "Whistle for the horse and she comes. Most days.", "From the White Crown you can see the open sea. I never went. My knees went before me.");
        var walk = One("woman", "Signe", On(40, 14), 0, "idle", "Five fires, one for every winter my mother was a child. That's how she counted.", "The sheep know when the weather turns. Watch which way they face."); walk.Round = [On(40, 14), On(110, 17), On(230, 16), On(330, 18), On(180, 22)];
        World.Spawn<Dog>(On(60, 8));
        Grazer.Herd("sheep", On(180, 66), 9, 9, 4, 3.4f); Grazer.Herd("goat", Land.Hills[0] + new Vector3(24, 0, 30), 6, 16, 9, 6);
        Grazer.Herd("deer", Land.Meadow, 9, 34, 30, 11); Grazer.Herd("deer", Land.Ground.On(Land.Axis(900) - 110, 900), 7, 30, 30, 11); Grazer.Herd("deer", Land.Ground.On(Land.Axis(-420) - 95, -420), 6, 30, 30, 11);
        World.Spawn<Horse>(On(8, 15, .2f), h => h.Node.Rotation = Maths.Yaw(120)); World.Spawn<Gulls>(Land.Pier + new Vector3(0, 6, -130));
    }

    static void Harbour()
    {
        var p = Land.Pier; Kit.Stage(new(p.X, 1.05f, p.Z), 24); World.Lamp(new(p.X + 1.1f, 3, p.Z - 17), new(1, .62f, .3f), 0, 14).Node.Add<Nightlight>(l => l.Power = 30);
        World.Spawn<Skiff>(new(p.X + 2.5f, .15f, p.Z - 15), s => s.Node.Rotation = Maths.Yaw(180));
        for (int i = 0; i < 3; ++i) World.Show(Kit.Barrel.Value, null, new(p.X - .8f, 1.1f, p.Z - 6 - i * .75f), null, BodyKind.Dynamic).Add<Knocks>();
    }

    /// <summary>A bridge wherever a trail meets the river.</summary>
    static void Cross(List<Vector3> trail)
    {
        float wide = Land.River.Width; int best = -1; float near = wide * .3f;
        for (int i = 0; i < trail.Count; ++i) { float d = Land.River.Distance(trail[i].X, trail[i].Z, wide); if (d < near) { near = d; best = i; } }
        if (best < 0) return;
        // Straight across the flow, long enough to stand on dry land at both ends
        var at = trail[best]; var flow = Land.River.At(at.X, at.Z)?.flow.Flat().Unit() ?? Vector3.UnitZ; var over = Vector3.Cross(Vector3.UnitY, flow).Unit(); if (Vector3.Dot(over, trail[Math.Min(best + 4, trail.Count - 1)] - trail[Math.Max(best - 4, 0)]) < 0) over = -over;
        float a = wide * .5f, b = a, level = Land.River.At(at.X, at.Z)?.height ?? at.Y; Vector3 End(float s) { var p = at + over * s; return Land.Ground.On(p.X, p.Z); }
        while (a < 26 && End(-a).Y < level + 1.1f) a += .5f; while (b < 26 && End(b).Y < level + 1.1f) b += .5f; Kit.Bridge(End(-a), End(b));
        foreach (var end in new[] { End(-a - 3), End(b + 3) }) Land.Trees.Clearings.Add(new(end.X, end.Z, 5));
    }
}

/// <summary>Light behind every window when it gets dark.</summary>
public sealed class Windows : Component
{
    public override void Frame() { float want = 5 * (1 - Maths.Smooth(.3f, .7f, Game.Sky?.Day ?? 1)); if (MathF.Abs(Kit.Pane.GlowPower - want) > .05f) Kit.Pane.GlowPower = want; }
}
/// <summary>A lamp that people light when it gets dark.</summary>
public sealed class Nightlight : Component
{
    public float Power = 20;
    public override void Frame() { var l = Need<Light>(); float want = Power * (1 - Maths.Smooth(.35f, .75f, Game.Sky?.Day ?? 1)); if (MathF.Abs(l.Power - want) > .05f) l.Power = want; }
}
