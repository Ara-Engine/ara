/// <summary>What everybody at this screen shares: the title menu, pause and results.</summary>
public sealed class Hud : Component
{
    public Race Race = null!;
    internal static readonly Color Ink = new(.93f, .94f, .945f), Hot = new(1, .48f, .09f), Water = new(.47f, .78f, 1), Faint = new(1, 1, 1, .12f), Glass = new(.05f, .06f, .07f, .66f);
    internal static Font Big => Font.DisplayBold.Lean;
    /// <summary>The colour of a player in lists and on the map.</summary>
    internal static Color Hue(Racer r) => r.Seat switch { 0 => Ink, 1 => Hot, 2 => new(.35f, .68f, 1), 3 => new(.45f, .85f, .5f), _ => new(1, .82f, .3f) };
    PauseMenu menu = null!; double ended; Phase? last;

    public override void Start() { menu = Node.Add<PauseMenu>(m => { m.Restart = Race.Begin; m.Entries.Add(("Back to title", Race.ToMenu)); }); }
    public override void Draw()
    {
        var r = Race; menu.Allowed = r.Phase is Phase.Grid or Phase.Racing; if (r.Phase != last) { last = r.Phase; ended = r.Phase == Phase.Finished ? Time.Now + 3.4 : 0; if (last == Phase.Menu) Ui.Focus("Start race"); }
        bool results = r.Ended = r.Phase == Phase.Finished && Time.Now > ended; App.MouseLook = r.Phase != Phase.Menu && !menu.Open && !results; Ui.Navigation = !App.MouseLook;
        if (r.Phase == Phase.Menu) Title(); else if (results) Results();
    }

    // ---- title
    void Title()
    {
        var s = Race.Settings; Ui.Shade(new(0, 0, 900, Ui.Height), new(.015f, .02f, .025f, .82f), default);
        float x = 96, y = 120; Ui.Text("Storm Coast", x - 4, y, 124, Ink, font: Big); Ui.Text("4.3 km of open seafront, whatever the weather", x, y + 150, 27, Ink.Fade(.66f), font: Font.Regular); y += 236;
        int Turn(int v, int d, int from, int to) => v + d > to ? from : v + d < from ? to : v + d;
        void Row(string name, string value, Action<int> change)
        {
            var row = new Rect(x, y, 520, 50); y += 58; var a = Ui.Press(Ui.Id(name), row); int d = 0;
            Ui.Box(row, Color.Mix(new(1, 1, 1, .05f), new(1, 1, 1, .15f), a.Warm), 6); if (a.Focused && Ui.Navigation) Ui.Outline(row, Hot.Fade(.8f), 2, 6);
            var part = row.Shrink(20, 0); Ui.Text(name, part, 23, Ink.Fade(.72f)); var pick = new Rect(row.Right - 250, row.Y, 250, row.H); Ui.Text(value, pick, 24, Ink, Align.Center, Font.Strong);
            Ui.Icon("chevron-left", new(pick.X + 6, pick.Y, 40, pick.H), 22, Ink.Fade(.4f + .5f * a.Warm)); Ui.Icon("chevron-right", new(pick.Right - 46, pick.Y, 40, pick.H), 22, Ink.Fade(.4f + .5f * a.Warm));
            if (a.Clicked) d = Ui.Mouse.X < pick.Center.X && Ui.Mouse.X > pick.X && !Input.UsingPad ? -1 : 1; if (a.Focused) { if (Input.Pressed(Key.Left) || Input.Pressed(Pad.Left)) d = -1; if (Input.Pressed(Key.Right) || Input.Pressed(Pad.Right)) d = 1; }
            if (d != 0) { change(d); Sound.Load("engine/sounds/tick.ogg")?.Play(.5f); }
        }
        Row("Car", Car.Paints[s.Paint].name, d => { s.Paint = Turn(s.Paint, d, 0, Car.Paints.Length - 1); Race.ToMenu(); });
        Row("Players here", $"{s.People}", d => Seats.Count = s.People = Turn(s.People, d, 1, Seats.Most));
        Row("Laps", $"{s.Laps}", d => s.Laps = Turn(s.Laps, d, 1, 10)); Row("Rivals", $"{Math.Min(s.Rivals, 8 - s.People)}", d => s.Rivals = Turn(s.Rivals, d, 0, 8 - s.People)); Row("Rival pace", Race.Paces[s.Pace], d => s.Pace = Turn(s.Pace, d, 0, 2));
        Row("Weather", Race.Weathers[s.Weather], d => { s.Weather = Turn(s.Weather, d, 0, 3); Race.Weather(); Race.Player.Car.Lamps = s.Weather > 0; });
        Row("Driver aids", Race.Helps[s.Help], d => s.Help = Turn(s.Help, d, 0, 2)); Row("Gearbox", s.Automatic ? "Automatic" : "Manual", _ => s.Automatic = !s.Automatic);
        y += 18; if (Go(new(x, y, 520, 66), "Start race")) { Sound.Load("engine/sounds/go.ogg")?.Play(.5f); Race.Begin(); } y += 80; if (Go(new(x, y, 520, 50), "Quit", false)) App.Quit();

        (string, string)[] keys = [("W S", "Throttle, brake"), ("A D", "Steer"), ("Space", "Handbrake"), ("Q E", "Shift down, up"), ("C", "Camera"), ("B", "Look back"), ("T", "Tyres"), ("R", "Back to the road"), ("Esc", "Pause")];
        var box = new Rect(Ui.Width - 392, Ui.Height - 60 - keys.Length * 34 - 32, 320, keys.Length * 34 + 32); Ui.Glass(box, Glass, 10); float ky = box.Y + 16;
        foreach (var (key, does) in keys) { Ui.Text(key, new(box.X + 24, ky, 80, 34), 20, Ink, font: Font.Strong); Ui.Text(does, new(box.X + 112, ky, 200, 34), 20, Ink.Fade(.7f)); ky += 34; }
        if (s.People == 1) return; box = new(box.X, box.Y - 32 - s.People * 34 - 20, 320, s.People * 34 + 32); Ui.Glass(box, Glass, 10); ky = box.Y + 16;
        for (int i = 1; i <= s.People; ++i, ky += 34) { string with = Seats.Device(i); Ui.Text($"Player {i}", new(box.X + 24, ky, 100, 34), 20, Ink, font: Font.Strong); Ui.Text(with == "" ? "needs a gamepad" : with, new(box.X + 124, ky, 180, 34), 20, with == "" ? Hot : Ink.Fade(.7f)); }
    }
    static bool Go(Rect r, string label, bool strong = true)
    {
        var a = Ui.Press(Ui.Id(label), r); Ui.Box(r, strong ? Color.Mix(Hot, new(1, .60f, .24f), a.Warm) : Color.Mix(new(1, 1, 1, .08f), new(1, 1, 1, .2f), a.Warm), 6); if (a.Focused && Ui.Navigation) Ui.Outline(r.Shrink(-4), Ink.Fade(.7f), 2, 9);
        Ui.Text(label, r, strong ? 28 : 23, strong ? new(.09f, .05f, .02f) : Ink, Align.Center, Font.Strong); return a.Clicked;
    }

    Rect Panel(string title, float height)
    {
        Ui.Box(Ui.Screen, new(0, 0, 0, .35f)); var box = Ui.Screen.Middle(620, height); Ui.Glass(box, new(.04f, .05f, .06f, .72f), 14); Ui.Text(title, box.X + 44, box.Y + 34, 62, Ink, font: Big); return new(box.X + 44, box.Y + 130, box.W - 88, box.H - 170);
    }
    void Results()
    {
        var best = Race.Players.MinBy(r => r.Place)!; var p = Panel(best.Place == 1 ? $"{best.Name} won" : $"{best.Name} finished {Race.Ordinal(best.Place)}", 358 + Race.Racers.Count * 40); var head = p.CutTop(28); Ui.Text("Time", new(head.X + 230, head.Y, 150, 28), 18, Ink.Fade(.5f), Align.Right); Ui.Text("Best lap", new(head.X + 380, head.Y, head.W - 392, 28), 18, Ink.Fade(.5f), Align.Right);
        foreach (var r in Race.Racers)
        {
            var row = p.CutTop(40); var c = Hue(r); if (r.Player) Ui.Box(row, c.Fade(.16f), 5); Ui.Text($"{r.Place}", new(row.X + 12, row.Y, 30, 40), 25, c.Fade(.7f), font: Font.Display); Ui.Text(r.Name, new(row.X + 52, row.Y, 200, 40), 26, c, font: Font.Display);
            Ui.Text(r.Finished > 0 ? Race.Clocked(r.Finished) : "still racing", new(row.X + 230, row.Y, 150, 40), 25, Ink.Fade(r.Finished > 0 ? 1 : .5f), Align.Right, Font.Display); if (r.Best > 0) Ui.Text(Race.Clocked(r.Best), new(row.X + 380, row.Y, row.W - 392, 40), 25, Ink.Fade(.6f), Align.Right, Font.Display);
        }
        p.CutTop(24); if (Go(p.CutTop(62, 14), "Race again")) Race.Begin(); if (Go(p.CutTop(54, 14), "Back to title", false)) Race.ToMenu();
    }
}

/// <summary>The display of the race for one player.</summary>
public sealed class Board : Component
{
    public Race Race = null!; public View View = null!; bool tyres; float revs, shown; Vector2 mapFrom; float mapScale; Vector2[] map = [];
    static Color Ink => Hud.Ink; static Color Hot => Hud.Hot; static Color Water => Hud.Water; static Color Faint => Hud.Faint; static Color Glass => Hud.Glass; static Font Big => Hud.Big;
    public override void Draw()
    {
        if (Race.Phase == Phase.Menu) return; if (Input.Pressed("Tyres")) tyres = !tyres;
        if (!Race.Ended) { Places(); Times(); if (!View.Inside) Dial(); if (tyres) Tyres(); }
        Map(); Centre();
    }
    void Places()
    {
        var me = Race.Player; string n = $"{me.Place}"; float w = Ui.Text(n, 56, 42, 104, Ink, font: Big); Ui.Text($"/{Race.Racers.Count}", 62 + w, 100, 44, Ink.Fade(.85f), font: Font.Display);
        if (Race.Racers.Count < 2) return; var box = new Rect(40, 178, 262, Race.Racers.Count * 34 + 20); Ui.Glass(box, Glass, 8); float y = box.Y + 10;
        foreach (var r in Race.Racers)
        {
            var c = Hud.Hue(r); if (r == me) Ui.Box(new(box.X, y, box.W, 34), c.Fade(.13f)); Ui.Text($"{r.Place}", new(box.X + 14, y, 26, 34), 23, c.Fade(.7f), font: Font.Display); Ui.Text(r.Name, new(box.X + 46, y, 130, 34), 25, c, font: Font.Display);
            if (r != me && Race.Phase != Phase.Grid) { float gap = (r.Distance - me.Distance) / MathF.Max(18, (r.Distance > me.Distance ? me : r).Car.Vehicle.Speed); Ui.Text($"{(gap >= 0 ? "+" : "−")}{MathF.Abs(gap):0.0}", new(box.Right - 94, y, 80, 34), 23, Ink.Fade(.6f), Align.Right, Font.Display); }
            y += 34;
        }
    }
    void Times()
    {
        var me = Race.Player; var box = new Rect(Ui.Width - 266, 40, 226, 190); Ui.Glass(box, Glass, 8); float now = me.Finished > 0 ? me.Last : Race.Phase == Phase.Grid ? 0 : (float)(Time.Now - me.LapStarted);
        Ui.Text(Race.Phase == Phase.Grid ? "0:00.000" : Race.Clocked(now), new(box.X, box.Y + 14, box.W - 18, 54), 54, Ink, Align.Right, Font.DisplayBold); float y = box.Y + 78;
        void Pair(string a, string b) { Ui.Text(a, new(box.X, y, 98, 34), 26, Ink.Fade(.6f), Align.Right, Font.Display); Ui.Text(b, new(box.X + 104, y, box.W - 122, 34), 26, Ink, Align.Right, Font.Display); y += 34; }
        Pair("Lap", $"{Math.Min(me.Laps + 1, Race.Settings.Laps)} of {Race.Settings.Laps}"); Pair("Last", Race.Clocked(me.Last)); Pair("Best", Race.Clocked(me.Best));
    }
    void Dial()
    {
        var v = Race.Player.Car.Vehicle; var o = new Vector2(Ui.Width - 216, Ui.Height - 206); const float from = -130, sweep = 260, top = 9000; revs = Maths.Damp(revs, v.Rpm, 30, App.FrameStep); float At(float rpm) => sweep * Maths.Clamp01(rpm / top);
        Ui.Circle(o, 166, new(.04f, .05f, .06f, .5f)); Ui.Arc(o, 148, 15, from, sweep, Faint); Ui.Arc(o, 148, 15, from + At(8100), sweep - At(8100), new(1, .2f, .1f, .5f)); Ui.Arc(o, 148, 15, from, At(revs), revs > 7900 ? new(1, .25f, .12f) : Ink);
        for (int i = 0; i <= 9; ++i) { var (s, c) = MathF.SinCos((from + At(i * 1000)) * Maths.Degrees); var d = new Vector2(s, -c); Ui.Line(o + d * 127, o + d * 136, Ink.Fade(.5f), 2); }
        Ui.Arc(o, 116, 5, -130, 80, Faint); Ui.Arc(o, 116, 5, -130, 80 * v.Brake, new(1, .25f, .15f)); Ui.Arc(o, 116, 5, 50, 80, Faint); float push = 80 * v.Throttle; Ui.Arc(o, 116, 5, 130 - push, push, new(.45f, .9f, .5f));
        Ui.Text(v.Gear switch { < 0 => "R", 0 => "N", var g => $"{g}" }, new Rect(o.X - 80, o.Y - 74, 160, 106), 122, Ink, Align.Center, Font.DisplayBold); shown = Maths.Damp(shown, MathF.Abs(v.Kph), 18, App.FrameStep);
        Ui.Text($"{shown:0}", new Rect(o.X - 80, o.Y + 42, 160, 50), 56, Ink, Align.Center, Font.Display.Lean); Ui.Text("km/h", new Rect(o.X - 60, o.Y + 88, 120, 26), 21, Ink.Fade(.65f), Align.Center);
        float lift = 0, slip = 0; foreach (var w in v.Wheels) if (w.Grounded) { slip = MathF.Max(slip, w.Sliding); lift = MathF.Max(lift, Aquaplaning(v, w)); }
        float x = o.X - 128, y = o.Y + 160; void Aid(string name, bool on, Color c) => x += Ui.Text(name, x, y, 23, on ? c : Ink.Fade(.42f), font: Font.Display) + 20;
        Aid("ABS", v.Help > 0 && v.Brake > .3f && slip > .1f, Hot); Aid("TC", v.Help > 0 && v.Throttle > .3f && slip > .1f, Hot); Aid("ESC", v.Help > 0 && MathF.Abs(v.SlideAngle) > .1f && v.Speed > 8, Hot); Aid("AQUAPLANING", lift > .3f, Water);
    }
    static float Aquaplaning(Vehicle v, Wheel w) => Maths.Clamp01(w.Ground.Water / .004f) * Maths.Smooth(22, 55, v.Speed);
    void Tyres()
    {
        var v = Race.Player.Car.Vehicle; var box = new Rect(Ui.Width - 660, Ui.Height - 360, 250, 300); Ui.Glass(box, Glass, 8); Ui.Text("Tyres", box.X + 20, box.Y + 12, 24, Ink, font: Font.Display);
        for (int i = 0; i < 4; ++i)
        {
            var w = v.Wheels[i]; var o = new Vector2(box.X + (i % 2 == 0 ? 72 : 178), box.Y + (i < 2 ? 108 : 226)); float used = MathF.Max(w.Sliding, Maths.Clamp01(w.Speed.Length() > 1 ? MathF.Abs(w.Speed.Y) / w.Speed.Length() * 6 : 0));
            var c = Color.Mix(Color.Mix(new(.45f, .85f, .5f), new(1, .3f, .12f), used), Water, Aquaplaning(v, w)); float h = 88 * Maths.Clamp01(w.Load / 9000); Ui.Box(new(o.X - 15, o.Y - 44, 30, 88), Faint, 4); Ui.Box(new(o.X - 15, o.Y + 44 - h, 30, h), c, 4);
        }
    }
    void Map()
    {
        if (map.Length == 0)
        {
            var line = Race.Track.Line.Line; Vector2 a = new(1e9f), b = -a; foreach (var p in line) { a = Vector2.Min(a, p.XZ()); b = Vector2.Max(b, p.XZ()); }
            mapFrom = a; mapScale = MathF.Min(250 / (b.X - a.X), 214 / (b.Y - a.Y)); map = [.. line.Where((_, i) => i % 14 == 0).Select(p => p.XZ()).Append(line[0].XZ())];
        }
        Vector2 At(Vector2 p) => new(52 + (p.X - mapFrom.X) * mapScale, Ui.Height - 48 - (p.Y - mapFrom.Y) * mapScale); Vector2[] path = [.. map.Select(At)];
        Ui.Lines(path, new(0, 0, 0, .4f), 9); Ui.Lines(path, Ink.Fade(.9f), 4); var start = At(Race.Track.Pose(0).at.XZ()); Ui.Line(start - new Vector2(0, 8), start + new Vector2(0, 8), Ink, 3);
        foreach (var r in Race.Racers.AsEnumerable().Reverse().OrderBy(r => r == Race.Player ? 2 : r.Player ? 1 : 0)) { var p = At(r.Car.Position.XZ()); Ui.Circle(p, r.Player ? 9 : 6.5f, new(0, 0, 0, .7f)); Ui.Circle(p, r.Player ? 7.5f : 5, r.Player ? Hud.Hue(r) : new(.62f, .68f, .73f)); }
    }
    void Centre()
    {
        var me = Race.Player; float left = (float)(me.CallUntil - Time.Now); if (left > 0) using (Ui.Fade(Maths.Clamp01(left * 3))) Ui.Text(me.Call, new Rect(0, 250, Ui.Width, 130), 118, Ink, Align.Center, Big);
        left = (float)(me.NoteUntil - Time.Now); if (left > 0) using (Ui.Fade(Maths.Clamp01(left * 3))) Ui.Text(me.Note, new Rect(0, 176, Ui.Width, 50), 38, Ink, Align.Center, Font.Display);
        if (Race.Phase == Phase.Racing && !me.Pilot.Enabled && Vector3.Dot(me.Car.Node.Forward, Race.Track.Line.Direction(me.Distance + Track.StartAt)) < -.3f && me.Car.Vehicle.Speed > 4) Ui.Text("Wrong way", new Rect(0, 236, Ui.Width, 60), 54, Hot, Align.Center, Big);
    }
}
