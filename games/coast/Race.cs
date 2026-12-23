public enum Phase { Menu, Grid, Racing, Finished }

/// <summary>One car in the race and how it is doing.</summary>
public sealed class Racer
{
    public required Car Car; public required Pilot Pilot; public required string Name;
    /// <summary>Which of the people at this screen drives it, from 1 on. 0 is a rival.</summary>
    public int Seat;
    public bool Player => Seat > 0;
    /// <summary>Metres driven since the start line, below zero on the grid.</summary>
    public float Distance;
    public int Place, Laps; public double LapStarted; public float Last, Best, Finished;
    internal float Along;
    /// <summary>What its driver is told, in large and in small.</summary>
    public string Call = "", Note = ""; public double CallUntil, NoteUntil;
    public void Say(string text, float seconds) => (Call, CallUntil) = (text, Time.Now + seconds);
    public void Tell(string text) => (Note, NoteUntil) = (text, Time.Now + 3.5f);
}

/// <summary>The game: settings, grid, start lights, laps and places.</summary>
public sealed class Race : Component
{
    // ---- settings, kept between sessions
    public sealed class Choice { public int Laps { get; set; } = 3; public int Rivals { get; set; } = 7; public int Pace { get; set; } = 1; public int Weather { get; set; } = 2; public int Help { get; set; } = 1; public bool Automatic { get; set; } = true; public int Paint { get; set; } public int People { get; set; } = 1; }
    public Choice Settings = Save.Read<Choice>("settings");
    public static readonly string[] Paces = ["Relaxed", "Quick", "Flat out"], Weathers = ["Dry", "Drizzle", "Rain", "Storm"], Helps = ["Off", "Sport", "Full"];
    static readonly string[] names = ["Moreau", "Lindqvist", "Tanaka", "Novak", "Haddad", "Reyes", "Okafor"];

    public Track Track = null!;
    public Phase Phase { get; private set; }
    /// <summary>In order of their places.</summary>
    public readonly List<Racer> Racers = [];
    /// <summary>The people at this screen.</summary>
    public readonly List<Racer> Players = [];
    /// <summary>The one whose code runs, or the first.</summary>
    public Racer Player => Players[Math.Clamp(Seats.Now - 1, 0, Players.Count - 1)];
    /// <summary>Seconds since the lights went green.</summary>
    public float Clock => Phase is Phase.Menu or Phase.Grid ? 0 : (float)(Time.Now - green);
    /// <summary>The results are shown.</summary>
    public bool Ended;
    /// <summary>The car drives itself, to show the game.</summary>
    public bool Demo;
    double green, lights; Camera camera = null!; readonly List<View> views = [];

    public override void Start()
    {
        Input.Bind("Camera", Pad.Y, Key.C, Key.Home); Input.Bind("Look back", Pad.RightStick, Key.B, Key.End); Input.Bind("Tyres", Pad.Up, Key.T, Key.Insert); Input.Bind("Back to the road", Pad.Back, Key.R, Key.Delete);
        Seats.Stacked = true; camera = World.Camera(default, default, 36); camera.Priority = 5; camera.Near = .1f; Weather(true); ToMenu();
        if (Demo) Begin();
    }

    // ---- weather
    public void Weather(bool now = false)
    {
        var w = Ara.Weather.Overcast; int k = Settings.Weather;
        (w.Rain, w.Wetness, w.Puddles, w.CloudDensity, w.WaveHeight, w.Fog) = k switch { 0 => (0f, 0f, 0f, 1.2f, .8f, .0016f), 1 => (.18f, .7f, .28f, 1.35f, 1.1f, .0026f), 2 => (.5f, .95f, .5f, 1.5f, 1.6f, .0034f), _ => (1f, 1f, .72f, 1.9f, 2.8f, .005f) };
        w.Wind = new(-3 - k * 2.4f, 0, 2 + k * 1.4f); w.Gusts = 1 + k * .4f; w.Lightning = k == 3 ? 6 : 0; w.Ocean = true; w.Haze = 2; w.WaterColor = new(.012f, .06f, .075f);
        if (now) World.Weather = w; else World.ChangeWeather(w, 2.5f);
    }

    // ---- course of a race
    void Clear() { foreach (var r in Racers) r.Car.Node.Destroy(); Racers.Clear(); Players.Clear(); Track.Red = 0; Track.Green = false; }
    Racer Add(string name, int place, int seat)
    {
        bool player = seat > 0; var (right, lap) = Track.Grid(place); int paint = (Settings.Paint + (player ? seat - 1 : place + Settings.People)) % Car.Paints.Length;
        var car = World.Spawn<Car>(default, c => { c.Node.Seat = seat; c.Paint = paint; c.Player = player; c.Name = name; c.Lamps = Settings.Weather > 0; }).Ready();
        var pilot = car.Node.Add<Pilot>(p => { p.Route = Track.Line; p.Width = Track.Width; p.Go = false; p.Enabled = !player || Demo; });
        pilot.Skill = player ? .86f : .70f + Settings.Pace * .075f + (Settings.Pace == 2 ? .02f : 0) - place * .008f;
        car.Vehicle.Help = !player ? 1 : Settings.Help * .5f; car.Vehicle.Automatic = !player || Settings.Automatic;
        pilot.Place(lap + Track.StartAt, right);
        var r = new Racer { Car = car, Pilot = pilot, Name = name, Seat = seat, Distance = lap, Along = lap + Track.StartAt, Place = place + 1 }; Racers.Add(r); if (player) Players.Add(r); return r;
    }
    public void ToMenu()
    {
        Phase = Phase.Menu; Time.Scale = 1; Clear(); Seats.Count = Settings.People; Add("You", 0, 1); Player.Car.Vehicle.Held = true; Player.Car.Vehicle.Handbrake = true; Control(Player, false); foreach (var v in views) v.Node.Active = false; camera.Cut(); menu = 0;
    }
    public void Begin()
    {
        Save.Write("settings", Settings); Time.Scale = 1; Clear(); Seats.Count = Settings.People; int people = Seats.Count, rivals = Math.Clamp(Settings.Rivals, 0, 8 - people), first = Math.Min(rivals, 6 - people);
        for (int i = 0, k = 0; i < rivals + people; ++i) { int seat = i >= first && i < first + people ? i - first + 1 : 0; Add(seat == 0 ? names[k++] : people == 1 ? "You" : $"Player {seat}", i, seat).Car.Vehicle.Held = true; }
        if (views.Count != people) { foreach (var v in views) v.Node.Destroy(); views.Clear(); for (int i = 1; i <= people; ++i) { var n = World.Spawn("View"); n.Seat = i; views.Add(n.Add<View>(v => v.Race = this).Ready()); } }
        Phase = Phase.Grid; lights = Time.Now + 2; foreach (var p in Players) Control(p, true); foreach (var v in views) { v.Node.Active = true; v.Show(); }
    }
    void Control(Racer r, bool on) { if (r.Car.Get<Driver>() is { } d) d.Enabled = on && !Demo; }
    void Go()
    {
        Phase = Phase.Racing; green = Time.Now; Track.Green = true; foreach (var p in Players) p.Say("Go", 1.2f); Sound.Load("engine/sounds/go.ogg")?.Play(.7f);
        foreach (var r in Racers) { r.Car.Vehicle.Held = false; r.Pilot.Go = true; r.LapStarted = green; }
        After(4, () => { Track.Red = 0; Track.Green = false; });
    }
    public static string Ordinal(int n) => n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };
    public static string Clocked(float s) => s <= 0 ? "–:––.–––" : $"{(int)(s / 60)}:{s % 60:00.000}";

    public override void Tick()
    {
        if (Phase == Phase.Menu) return;
        if (Phase == Phase.Grid)
        {
            float since = (float)(Time.Now - lights); int red = Math.Clamp((int)MathF.Floor(since) + 1, 0, 5);
            if (red > Track.Red) { Track.Red = red; Sound.Load("engine/sounds/beep.ogg")?.Play(.6f); }
            if (since > 5.2f + Rng.Game.Value * .02f) Go();
            return;
        }
        foreach (var r in Racers)
        {
            float along = Track.Line.Nearest(r.Car.Position, r.Along, 40), moved = along - r.Along; moved -= MathF.Round(moved / Track.Length) * Track.Length; r.Along = along; r.Distance += moved;
            if (r.Finished == 0 && r.Distance >= (r.Laps + 1) * Track.Length) Lap(r);
            if ((!r.Player || Demo) && r.Pilot.Stuck > 5) Rescue(r);
        }
        Racers.Sort((a, b) => a.Finished > 0 || b.Finished > 0 ? (a.Finished > 0 ? a.Finished : 1e6f).CompareTo(b.Finished > 0 ? b.Finished : 1e6f) : b.Distance.CompareTo(a.Distance));
        for (int i = 0; i < Racers.Count; ++i) Racers[i].Place = i + 1;
    }
    void Lap(Racer r)
    {
        r.Laps++; r.Last = (float)(Time.Now - r.LapStarted); r.LapStarted = Time.Now; bool best = r.Best == 0 || r.Last < r.Best; if (best) r.Best = r.Last;
        if (r.Laps >= Settings.Laps)
        {
            r.Finished = Clock;
            if (!r.Player) return;
            r.Place = Racers.Count(o => o.Finished > 0); if (Players.TrueForAll(p => p.Finished > 0)) Phase = Phase.Finished; r.Say(r.Place == 1 ? "Winner" : $"Finished {Ordinal(r.Place)}", 3.2f); Control(r, false); r.Pilot.Enabled = true; r.Pilot.Skill = .55f; r.Pilot.Go = true;
        }
        else if (r.Player) r.Tell(Clocked(r.Last) + (best && r.Laps > 1 ? "  best lap" : "") + (r.Laps == Settings.Laps - 1 ? "  final lap" : ""));
    }
    /// <summary>Back on the road where it left it, standing still.</summary>
    public void Rescue(Racer r)
    {
        float aside = 0; for (int i = 0; i < 5 && Racers.Any(o => o != r && Vector3.Distance(o.Car.Position, Track.Line.Pose(r.Along, aside).at) < 5); ++i) aside = i % 2 == 0 ? 3 : -3;
        r.Pilot.Place(r.Along, aside); r.Car.Get<Dents>()?.Repair();
    }

    // ---- a slow walk around the car in the menu
    float menu;
    public override void LateFrame()
    {
        camera.Enabled = Phase == Phase.Menu; if (!camera.Enabled) return; var car = Player.Car;
        menu += App.FrameStep; float a = (152 + MathF.Sin(menu * .06f) * 26) * Maths.Degrees; var focus = car.Position + new Vector3(0, .62f, 0);
        var eye = focus + Vector3.Transform(new(MathF.Sin(a) * 6.4f, .42f + .2f * MathF.Sin(menu * .11f), -MathF.Cos(a) * 6.4f), car.Node.Rotation); eye.Y = MathF.Max(eye.Y, Terrain.Main!.Height(eye.X, eye.Z) + .35f);
        camera.Node.Position = eye; camera.Node.Rotation = Maths.Look(focus - eye) * Maths.Angles(2, -7);
    }
}

/// <summary>What one player sees: from behind, further behind, the bonnet or the driver's seat. Everybody at this screen has their own, and the display of the race on it.</summary>
public sealed class View : Component
{
    public Race Race = null!; Chase chase = null!; Camera camera = null!; int from; float still;
    Racer Me => Race.Players[Node.Seat - 1];
    /// <summary>The camera sits in the car, which has its own dials.</summary>
    public bool Inside => from == 3;
    public override void Start() { camera = Node.Add<Camera>(c => { c.Fov = 50; c.Priority = 1; }); chase = Node.Add<Chase>(); Node.Add<Board>(b => (b.Race, b.View) = (Race, this)); }
    /// <summary>Follow the car, which is a new one in every race.</summary>
    public void Show() => Show(from);
    void Show(int to)
    {
        from = to; chase.Enabled = from < 2; chase.Target = Me.Car.Node; (chase.Distance, chase.Height, chase.Aim, chase.Fov, chase.Rush) = from == 1 ? (7.4f, 2.1f, 1, 52, 22) : (5.6f, 1.52f, .9f, 52, 22);
        camera.Near = Inside ? .05f : .12f; if (from < 2) chase.Reset(); else camera.Cut();
        Me.Car.Node.Get<Cockpit>()?.Remove(); if (Inside) Me.Car.Node.Add<Cockpit>(c => c.Race = Race);
    }
    public override void Tick()
    {
        if (Race.Phase is Phase.Menu or Phase.Grid) return; var car = Me.Car; bool fallen = car.Position.Y < Race.Track.Pose(Me.Distance).at.Y - 7 || car.Node.Up.Y < .2f && car.Vehicle.Speed < 3; still = fallen ? still + Time.Delta : 0;
        if (Input.Pressed("Back to the road") || still > 1.5f) { still = 0; Race.Rescue(Me); chase.Reset(); }
    }
    public override void LateFrame()
    {
        var car = Me.Car; if (Input.Pressed("Camera")) Show((from + 1) % 4); bool back = Input.Down("Look back");
        if (from >= 2)
        {
            var push = car.Vehicle.Push * .0035f; var at = from == 2 ? new Vector3(0, .98f, .75f) : new Vector3(-.38f, 1.02f, -.02f);
            camera.Node.Position = car.Node.ToWorld(at - new Vector3(push.X, 0, push.Z)); camera.Node.Rotation = car.Node.Rotation * Maths.Angles(3, back ? 180 : car.Vehicle.Steer * 5); camera.Fov = 58 + 10 * Maths.Clamp01(car.Vehicle.Speed / 90);
        }
        else if (back) { var d = camera.Node.Position - car.Position; camera.Node.Position = car.Position + new Vector3(-d.X, d.Y, -d.Z); camera.Node.Rotation = Maths.Look((car.Position + Vector3.UnitY - camera.Node.Position)); }
    }
}
