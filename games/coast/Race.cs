public enum Phase { Menu, Grid, Racing, Finished }

/// <summary>One car in the race and how it is doing.</summary>
public sealed class Racer
{
    public required Car Car; public required Pilot Pilot; public required string Name; public bool Player;
    /// <summary>Metres driven since the start line, below zero on the grid.</summary>
    public float Distance;
    public int Place, Laps; public double LapStarted; public float Last, Best, Finished;
    internal float Along;
}

/// <summary>The game: settings, grid, start lights, laps, places and the cameras.</summary>
public sealed class Race : Component
{
    // ---- settings, kept between sessions
    public sealed class Choice { public int Laps { get; set; } = 3; public int Rivals { get; set; } = 7; public int Pace { get; set; } = 1; public int Weather { get; set; } = 2; public int Help { get; set; } = 1; public bool Automatic { get; set; } = true; public int Paint { get; set; } }
    public Choice Settings = Save.Read<Choice>("settings");
    public static readonly string[] Paces = ["Relaxed", "Quick", "Flat out"], Weathers = ["Dry", "Drizzle", "Rain", "Storm"], Helps = ["Off", "Sport", "Full"];
    static readonly string[] names = ["Moreau", "Lindqvist", "Tanaka", "Novak", "Haddad", "Reyes", "Okafor"];

    public Track Track = null!;
    public Phase Phase { get; private set; }
    /// <summary>In order of their places.</summary>
    public readonly List<Racer> Racers = [];
    public Racer Player = null!;
    /// <summary>Seconds since the lights went green.</summary>
    public float Clock => Phase is Phase.Menu or Phase.Grid ? 0 : (float)(Time.Now - green);
    public string Call = ""; public string Note = ""; public double CallUntil, NoteUntil;
    /// <summary>The car drives itself, to show the game.</summary>
    public bool Demo;
    double green, lights; int view; float still; Chase chase = null!; Camera camera = null!;

    public override void Start()
    {
        camera = World.Camera(default, default, 50); chase = camera.Node.Add<Chase>(c => c.Enabled = false); Weather(true); ToMenu();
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
    void Clear() { foreach (var r in Racers) r.Car.Node.Destroy(); Racers.Clear(); Track.Red = 0; Track.Green = false; }
    Racer Add(string name, int place, bool player)
    {
        var (right, lap) = Track.Grid(place); int paint = player ? Settings.Paint : (Settings.Paint + 1 + place) % Car.Paints.Length;
        var car = World.Spawn<Car>(default, c => { c.Paint = paint; c.Player = player; c.Name = name; c.Lamps = Settings.Weather > 0; }).Ready();
        var pilot = car.Node.Add<Pilot>(p => { p.Route = Track.Line; p.Width = Track.Width; p.Go = false; p.Enabled = !player || Demo; });
        pilot.Skill = player ? .86f : .70f + Settings.Pace * .075f + (Settings.Pace == 2 ? .02f : 0) - place * .008f;
        car.Vehicle.Help = !player ? 1 : Settings.Help * .5f; car.Vehicle.Automatic = !player || Settings.Automatic;
        pilot.Place(lap + Track.StartAt, right);
        var r = new Racer { Car = car, Pilot = pilot, Name = name, Player = player, Distance = lap, Along = lap + Track.StartAt, Place = place + 1 }; Racers.Add(r); return r;
    }
    public void ToMenu()
    {
        Phase = Phase.Menu; Time.Scale = 1; Clear(); Player = Add("You", 0, true); Player.Car.Vehicle.Held = true; Player.Car.Vehicle.Handbrake = true; Control(false); chase.Enabled = false; menu = 0;
    }
    public void Begin()
    {
        Save.Write("settings", Settings); Time.Scale = 1; Clear(); int rivals = Math.Clamp(Settings.Rivals, 0, 7), mine = Math.Min(rivals, 5);
        for (int i = 0, k = 0; i <= rivals; ++i) { var r = Add(i == mine ? "You" : names[k++], i, i == mine); if (i == mine) Player = r; r.Car.Vehicle.Held = true; }
        Phase = Phase.Grid; lights = Time.Now + 2; Control(true); View(view); chase.Reset(); Call = "";
    }
    void Control(bool on) { if (Player.Car.Get<Driver>() is { } d) d.Enabled = on && !Demo; }
    void Go()
    {
        Phase = Phase.Racing; green = Time.Now; Track.Green = true; Say("Go", 1.2f); Sound.Load("engine/sounds/go.ogg")?.Play(.7f);
        foreach (var r in Racers) { r.Car.Vehicle.Held = false; r.Pilot.Go = true; r.LapStarted = green; }
        After(4, () => { Track.Red = 0; Track.Green = false; });
    }
    void Say(string text, float seconds) { Call = text; CallUntil = Time.Now + seconds; }
    void Tell(string text) { Note = text; NoteUntil = Time.Now + 3.5f; }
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
        var v = Player.Car.Vehicle; bool fallen = Player.Car.Position.Y < Track.Pose(Player.Distance).at.Y - 7 || Player.Car.Node.Up.Y < .2f && v.Speed < 3; still = fallen ? still + Time.Delta : 0;
        if (Input.Pressed(Key.R) || Input.Pressed(Pad.Back) || still > 1.5f) Rescue(Player);
    }
    void Lap(Racer r)
    {
        r.Laps++; r.Last = (float)(Time.Now - r.LapStarted); r.LapStarted = Time.Now; bool best = r.Best == 0 || r.Last < r.Best; if (best) r.Best = r.Last;
        if (r.Laps >= Settings.Laps)
        {
            r.Finished = Clock;
            if (!r.Player) return;
            r.Place = Racers.Count(o => o.Finished > 0); Phase = Phase.Finished; Say(r.Place == 1 ? "Winner" : $"Finished {Ordinal(r.Place)}", 3.2f); Control(false); r.Pilot.Enabled = true; r.Pilot.Skill = .55f; r.Pilot.Go = true;
        }
        else if (r.Player) Tell(Clocked(r.Last) + (best && r.Laps > 1 ? "  best lap" : "") + (r.Laps == Settings.Laps - 1 ? "  final lap" : ""));
    }
    /// <summary>Back on the road where it left it, standing still.</summary>
    void Rescue(Racer r)
    {
        float aside = 0; for (int i = 0; i < 5 && Racers.Any(o => o != r && Vector3.Distance(o.Car.Position, Track.Line.Pose(r.Along, aside).at) < 5); ++i) aside = i % 2 == 0 ? 3 : -3;
        r.Pilot.Place(r.Along, aside); r.Car.Get<Dents>()?.Repair(); still = 0; if (r.Player) chase.Reset();
    }

    // ---- cameras: behind, further behind, bonnet, driver's seat, and a slow walk around the car in the menu
    float menu;
    /// <summary>The camera sits in the car, which has its own dials.</summary>
    public bool Inside => view == 3 && Phase != Phase.Menu;
    void View(int to)
    {
        view = to; chase.Enabled = view < 2; chase.Target = Player.Car.Node; (chase.Distance, chase.Height, chase.Aim, chase.Fov, chase.Rush) = view == 1 ? (7.4f, 2.1f, 1, 52, 22) : (5.6f, 1.52f, .9f, 52, 22);
        camera.Near = view == 3 ? .05f : .12f; if (view < 2) chase.Reset(); else camera.Cut();
        foreach (var r in Racers) r.Car.Node.Get<Cockpit>()?.Remove(); if (Inside) Player.Car.Node.Add<Cockpit>(c => c.Race = this);
    }
    public override void LateFrame()
    {
        var car = Player.Car;
        if (Phase == Phase.Menu)
        {
            menu += App.FrameStep; float a = (152 + MathF.Sin(menu * .06f) * 26) * Maths.Degrees; var focus = car.Position + new Vector3(0, .62f, 0); camera.Near = .1f;
            var eye = focus + Vector3.Transform(new(MathF.Sin(a) * 6.4f, .42f + .2f * MathF.Sin(menu * .11f), -MathF.Cos(a) * 6.4f), car.Node.Rotation); eye.Y = MathF.Max(eye.Y, Terrain.Main!.Height(eye.X, eye.Z) + .35f);
            camera.Node.Position = eye; camera.Node.Rotation = Maths.Look(focus - eye) * Maths.Angles(2, -7); camera.Fov = 36; return;
        }
        if (Input.Pressed(Key.C) || Input.Pressed(Pad.Y)) View((view + 1) % 4);
        bool back = Input.Down(Key.B) || Input.Down(Pad.RightStick);
        if (view >= 2)
        {
            var push = car.Vehicle.Push * .0035f; var at = view == 2 ? new Vector3(0, .98f, .75f) : new Vector3(-.38f, 1.02f, -.02f);
            camera.Node.Position = car.Node.ToWorld(at - new Vector3(push.X, 0, push.Z)); camera.Node.Rotation = car.Node.Rotation * Maths.Angles(3, back ? 180 : car.Vehicle.Steer * 5); camera.Fov = 58 + 10 * Maths.Clamp01(car.Vehicle.Speed / 90);
        }
        else if (back) { var d = camera.Node.Position - car.Position; camera.Node.Position = car.Position + new Vector3(-d.X, d.Y, -d.Z); camera.Node.Rotation = Maths.Look((car.Position + Vector3.UnitY - camera.Node.Position)); }
    }
}
