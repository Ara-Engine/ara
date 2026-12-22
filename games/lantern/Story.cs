/// <summary>What the air looks like somewhere.</summary>
readonly record struct Mood(Color Ambient, Color Top, Color Bottom, Color Mist, float Density)
{
    public static Mood Mix(Mood a, Mood b, float t) => new(Color.Mix(a.Ambient, b.Ambient, t), Color.Mix(a.Top, b.Top, t), Color.Mix(a.Bottom, b.Bottom, t), Color.Mix(a.Mist, b.Mist, t), Maths.Lerp(a.Density, b.Density, t));
}
/// <summary>What is kept when the game is closed.</summary>
sealed class Kept { public int Post = -1; public List<int> Seeds = []; public bool Claws, Wings; public float Seconds, Best; }

/// <summary>From the title to the end: camera, air, music, words on the screen and progress.</summary>
sealed class Story : Component
{
    enum Part { Title, Playing, Won, End }
    public static Story Now { get; private set; } = null!; public static bool Straight; // into the game without the title
    public FlatCamera View = null!; public Kept Kept = new(); public int Seeds; public bool Running => part == Part.Playing;
    Part part; Mood air; Mist mist = null!; Motes flies = null!; Sprite logo = null!; FlatLight moon = null!; PauseMenu pause = null!; float dark = 1, darkTo, title = 1, said, sayLong, dawn, seedShown, ended, clock; string line = "", more = "", count = "0"; int choice; Voice? music, beds, wind; string song = ""; readonly List<(Parallax layer, Sprite look, int area)> far = [];

    static readonly Mood Wood = new("#202a56", "#070e28", "#35608e", "#6f8fc8", .15f), Hall = new("#121a30", "#04060c", "#0d1a26", "#4a7a90", .16f), High = new("#2c3466", "#050820", "#74508e", "#a89ad8", .16f), Nest = new("#221a3c", "#0a0618", "#5a2444", "#a06a98", .22f), Dawn = new("#8a7488", "#3a66b4", "#ffae6a", "#ffd0a0", .08f);

    public override void Start()
    {
        Now = this; Input.Bind("Jump", Pad.A, Key.Space, Key.W, Key.Up); air = Wood; var k = Keeper.Now;
        View = Flat.Camera(k.Node, setup: c => { c.Offset = new(0, 2.3f); c.Vignette = .45f; c.Bounce = .8f; }); mist = Flat.Mist("#7f9fd0", .3f); flies = Flat.Motes(Air.Fireflies, .7f); Flat.Motes(Air.Dust, .22f);
        moon = Flat.Lamp(default, "#8fb0ff", 20, .45f, l => { l.Kind = Shine.Everywhere; l.Aim = -58; l.Halo = 0; });
        void Far(int area, string sheet, float distance, float y, float drift = 0, Color? haze = null, Color? tint = null) { var p = Flat.Backdrop(sheet, distance, y, drift, s => { if (tint is { } t) s.Tint = t; }); p.Rest = null; if (haze is { } h) p.Haze = h; far.Add((p, p.Get<Sprite>()!, area)); }
        Far(0, "stars.png", 1, 0); Far(0, "mountains.png", .92f, -1); Far(0, "clouds.png", .95f, 5, .12f); Far(0, "woodfar.png", .8f, -2); Far(0, "woodmid.png", .6f, -2.6f); Far(0, "woodnear.png", .35f, -3.4f);
        Far(1, "hallfar.png", .7f, -29); Far(1, "hallmid.png", .4f, -30);
        Far(2, "stars.png", 1, 30); Far(2, "mountains.png", .96f, -107, 0, null, "#c0a4dc"); Far(2, "sea1.png", .9f, -58, .15f); Far(2, "sea2.png", .8f, -27, .3f); Far(2, "sea3.png", .55f, -1, .5f);
        var sky = World.Spawn("Moon").Add<Parallax>(l => l.Distance = 1); far.Add((sky, Flat.Sprite("moon.png", new(5.6f, 2.3f), Depth.Sky, s => { s.Order = -50; s.Glow = .2f; s.Tint = "#e6e4ff"; s.Lit = 0; s.Node.Parent = sky.Node; }), 2));
        logo = Flat.Sprite("logo.png", default, Depth.Over, s => { s.Order = 50; s.Lit = 0; s.Glow = 1.1f; });
        pause = Node.Add<PauseMenu>(p => { p.Title = "Lantern"; p.Restart = Fresh; p.Entries.Add(("Main menu", () => { Remember(); App.Restart(); })); });
        Kept = Save.Read<Kept>("lantern"); beds = Sound.Load("engine/sounds/crickets.ogg")?.Play(0, 1, Bus.Ambience, true); wind = Sound.Load("engine/sounds/wind.ogg")?.Play(0, 1, Bus.Ambience, true); Play("calm");
        World.After(.1f, () => darkTo = 0); if (Straight) { Straight = false; Begin(false); }
        else if (App.Arguments.FirstOrDefault(a => a.StartsWith("at=")) is { } there) { Begin(false); var v = there[3..].Split(','); k.Put(new(float.Parse(v[0]), float.Parse(v[1]))); k.Claws = k.Wings = true; View.Jump(); } // "ara run games/lantern at=140,-20" to work on a place
        else { k.Free = false; choice = Kept.Post >= 0 ? 0 : 1; k.Look.Play("rest"); }
    }
    static void Fresh() { var best = Now.Kept.Best; Save.Write("lantern", new Kept { Best = best }); Straight = true; App.Restart(); }

    // ---- progress
    void Begin(bool on)
    {
        var k = Keeper.Now; part = Part.Playing; if (!on) { Kept = new() { Best = Kept.Best }; }
        else { foreach (var s in World.All<Seed>().Where(s => Kept.Seeds.Contains(s.Number)).ToArray()) s.Node.Destroy(); foreach (var p in World.All<Post>()) if (p.Number == Kept.Post) { p.Light(false); k.Put(new(p.Position.X, p.Position.Y)); View.Jump(); } k.Claws = Kept.Claws; k.Wings = Kept.Wings; foreach (var s in World.All<Shrine>()) s.Taken = s.Wings ? Kept.Wings : Kept.Claws; }
        Seeds = Kept.Seeds.Count; count = Seeds.ToString(); k.Free = true; k.Look.Play("idle");
    }
    public void Remember() { if (part != Part.Playing) return; Kept.Claws = Keeper.Now.Claws; Kept.Wings = Keeper.Now.Wings; Save.Write("lantern", Kept); }
    public void Reach(Post post) { if (Kept.Post == post.Number) return; Kept.Post = post.Number; Remember(); }
    public void Take(int seed) { Kept.Seeds.Add(seed); ++Seeds; count = Seeds.ToString(); seedShown = 1; }
    /// <summary>The keeper starts again at the last post.</summary>
    public void Back()
    {
        var k = Keeper.Now; var post = World.All<Post>().FirstOrDefault(p => p.Number == Kept.Post); k.Put(post != null ? new(post.Position.X, post.Position.Y) : Level.Begin); k.Look.Play("idle"); foreach (var c in World.All<IComesBack>().ToArray()) c.Again();
        View.Height = 11.25f; View.Jump(); Play(Song());
    }
    /// <summary>Close the eyes, do something, and open them.</summary>
    public void Wink(Action between, Action after) { darkTo = 1; World.After(.32f, () => { between(); World.After(.08f, () => darkTo = 0); World.After(.2f, after); }); }
    public void Say(string line, string more, float seconds = 4) { this.line = line; this.more = more; said = sayLong = seconds; }

    // ---- the end
    public void Won()
    {
        part = Part.Won; Play(""); var lamp = World.All<GreatLamp>().First(); World.After(3.8f, () => { lamp.Light(); foreach (var m in World.All<Moth>().ToArray()) m.Flared(new(m.Position.X, m.Position.Y), 1); World.Tween(6, t => dawn = t); Play("calm"); });
        World.After(8.5f, () => { part = Part.End; Keeper.Now.Free = false; Keeper.Now.Look.Play("idle"); if (Kept.Best == 0 || Kept.Seconds < Kept.Best) Kept.Best = Kept.Seconds; Save.Write("lantern", new Kept { Best = Kept.Best }); });
    }

    string Song() => part == Part.Title ? "calm" : Gloom.Now.Awake && !Gloom.Now.Over ? "action" : Area == 1 ? "tense" : "calm";
    /// <summary>0 the wood, 1 the halls and the shaft, 2 the heights.</summary>
    int Area { get { var p = Keeper.Now.Position; return p.X > 176 || p.X > 164.5f && p.Y > 23 ? 2 : p.X > 90 && p.Y < -3.5f || p.X > 151 ? 1 : 0; } }
    void Play(string name) { if (song == name) return; song = name; var old = music; if (old != null) { float g = old.Gain; World.Tween(1.6f, t => old.Gain = g * (1 - t), Ease.InOut, () => old.Stop()); } music = name == "" ? null : Sound.Load($"engine/sounds/music_{name}.ogg")?.Play(0, 1, Bus.Music, true); if (music is { } m) World.Tween(2.5f, t => m.Gain = t * (name == "action" ? .42f : .3f)); }

    public override void Tick()
    {
        float dt = Time.Delta; var k = Keeper.Now; if (part == Part.Playing) { Kept.Seconds += dt; if (k.Free && !(Gloom.Now.Awake && !Gloom.Now.Over)) Play(Song()); }
        if (part == Part.Playing && k.Position.X > 239 && !Gloom.Now.Awake && !Gloom.Now.Over && k.Free) { Gate.Now.Move(true); Gloom.Now.Wake(); Play("action"); Zoom(13.5f); }
        said -= dt; if (part == Part.End) ended += dt;
    }
    void Zoom(float to) { float from = View.Height; View.PixelPerfect = false; World.Tween(1.6f, t => View.Height = Maths.Lerp(from, to, t), Ease.InOut, () => View.PixelPerfect = true); }

    public override void Frame()
    {
        float dt = Time.Delta; int area = Area; var to = part == Part.Title ? Wood : Gloom.Now.Awake || Keeper.Now.Position.X > 229 ? Nest : area switch { 0 => Wood, 1 => Hall, _ => High }; air = Mood.Mix(air, to, 1 - MathF.Exp(-1.6f * dt)); var now = dawn > 0 ? Mood.Mix(air, Dawn, dawn) : air;
        View.Ambient = now.Ambient; View.Top = now.Top; View.Bottom = now.Bottom; mist.Color = now.Mist; mist.Density = now.Density; flies.Amount = Maths.Damp(flies.Amount, area switch { 0 => .7f, 1 => 0, _ => .15f }, 1, dt); moon.Power = Maths.Damp(moon.Power, dawn > 0 ? .9f * dawn : area == 1 ? 0 : .38f, 2, dt); moon.Color = Color.Mix("#8fb0ff", "#ffd0a0", dawn);
        foreach (var (layer, look, where) in far) { float a = Maths.Toward(look.Tint.A, where != area ? 0 : look.Lit == 0 || look.Depth == Depth.Sky && look.Order < -88 ? 1 - dawn * .85f : 1, dt * (Time.Frame < 5 ? 100 : .9f)); look.Tint = look.Tint.Fade(1) with { A = a }; look.Enabled = a > .01f; }
        if (beds != null) beds.Gain = Maths.Damp(beds.Gain, area == 0 ? .16f : 0, 1.5f, dt); if (wind != null) wind.Gain = Maths.Damp(wind.Gain, area == 2 ? .22f : area == 1 ? .07f : .03f, 1.5f, dt);
        title = Maths.Damp(title, part == Part.Title ? 1 : 0, 3, dt); logo.Enabled = title > .01f; logo.Node.Position = new(Flat.Eye + new Vector2(0, 2.7f + MathF.Sin((float)Time.Now * .9f) * .08f), 0); logo.Tint = new(1, 1, 1, title); logo.Glow = (1.05f + Noise.At((float)Time.Now * 3, 0) * .35f) * title;
        pause.Allowed = part == Part.Playing; seedShown = Maths.Damp(seedShown, 0, 4, dt); clock += App.FrameStep;
        if (part == Part.Title && title > .9f)
        {
            if (Kept.Post >= 0 && (Input.Pressed(Key.Up) || Input.Pressed(Key.Down) || Input.Pressed(Key.W) || Input.Pressed(Key.S) || Input.Pressed(Pad.Up) || Input.Pressed(Pad.Down))) { choice ^= 1; Sound.Play("engine/sounds/ui_move", .4f); }
            if (Input.Pressed(Key.Space) || Input.Pressed(Key.Enter) || Input.Pressed(Pad.A) || Input.Pressed(Key.Mouse1)) { Sound.Play("engine/sounds/ui_ok", .5f); if (Kept.Post >= 0 && choice == 0) Wink(() => Begin(true), () => { }); else Begin(false); }
        }
        if (part == Part.End && ended > 3 && (Input.Pressed(Key.Space) || Input.Pressed(Pad.A))) { part = Part.Won; darkTo = 1; World.After(.5f, App.Restart); }
    }

    // ---- the screen
    /// <summary>{Jump} and others become the key or button for it.</summary>
    static string Names(string text) => text.Contains('{') ? text.Replace("{Walk}", Input.UsingPad ? "Stick" : "A D").Replace("{Jump}", Input.UsingPad ? "A" : "Space").Replace("{Flare}", Input.UsingPad ? "B" : "J").Replace("{Dash}", Input.UsingPad ? "X" : "Shift") : text;
    /// <summary>Lines, with a | between them, that end above a point.</summary>
    public static void Lines(string text, float x, float y, Color color) { text = Names(text); float p = Letters.Pixel; int n = text.Count(c => c == '|') + 1, i = 0; foreach (var part in text.Split('|')) Letters.Write(part, x, y - (n - i++) * 11 * p, color, .5f); }
    static string Clock(float s) => $"{(int)s / 60}:{(int)s % 60:00}";
    public override void Draw()
    {
        float p = Letters.Pixel, w = Ui.Width, h = Ui.Height, hud = Running ? 1 - title : 0; Color cream = "#ffe9c4", gold = "#ffb35c";
        if (hud > .02f)
        {
            for (int i = 0; i < Keeper.Most; ++i) Letters.Sign(i < Keeper.Now.Flames ? (int)(clock * 9 + i * 1.7f) % 4 : 4, (7 + i * 13) * p, 6 * p, new(1, 1, 1, hud));
            Letters.Sign(5, 7 * p, (22 - seedShown * 2) * p, new(1, 1, 1, hud)); Letters.Write(count, 20 * p, 25 * p, Color.Mix(cream, "#ffffff", seedShown).Fade(hud));
        }
        if (said > 0) { float a = MathF.Min(1, MathF.Min(said * 2, (sayLong - said) * 2)); Letters.Write(line, w / 2, h * .24f, gold.Fade(a), .5f); Letters.Write(Names(more), w / 2, h * .24f + 13 * p, cream.Fade(a), .5f); }
        if (title > .02f)
        {
            float a = title * (part == Part.Title ? 1 : title), y = h * .82f; if (Kept.Post >= 0) { Letters.Write(choice == 0 ? "- Continue -" : "Continue", w / 2, y, (choice == 0 ? gold : cream.Fade(.6f)).Fade(a), .5f); Letters.Write(choice == 1 ? "- New game -" : "New game", w / 2, y + 13 * p, (choice == 1 ? gold : cream.Fade(.6f)).Fade(a), .5f); }
            else Letters.Write(Input.UsingPad ? "Press A" : "Press Space", w / 2, y, cream.Fade(a * (.55f + .45f * MathF.Sin(clock * 3))), .5f);
        }
        if (part == Part.End)
        {
            float a = Maths.Clamp01(ended / 1.5f); Ui.Box(Ui.Screen, new Color(.05f, .02f, .08f, .12f * a)); Letters.Write("The light is back", w / 2, h * .3f, gold.Fade(a), .5f);
            Letters.Write($"Time {Clock(Kept.Seconds)}   Best {Clock(Kept.Best)}", w / 2, h * .3f + 20 * p, cream.Fade(Maths.Clamp01(ended - 1)), .5f); Letters.Write($"Seeds of light {Seeds} / {Level.Seeds}", w / 2, h * .3f + 33 * p, cream.Fade(Maths.Clamp01(ended - 1.5f)), .5f); if (ended > 3) Letters.Write(Input.UsingPad ? "Press A" : "Press Space", w / 2, h * .8f, cream.Fade(.55f + .45f * MathF.Sin(clock * 3)), .5f);
        }
        dark = Maths.Toward(dark, darkTo, App.FrameStep * 4); if (dark > 0) Ui.Box(Ui.Screen, new(.01f, .01f, .03f, dark));
    }
}
