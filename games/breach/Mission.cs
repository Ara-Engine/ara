/// <summary>What there is to do, who knows about it, and how it ends.</summary>
sealed class Mission : Component
{
    public enum Stage { Attack, Leave, Won, Lost }
    static Mission? now; static readonly Color Ink = "#f3efe6", Amber = "#ffb347", Red = "#ff5b45";
    /// <summary>The picture comes out of black. After the film it is there already.</summary>
    public bool Fade = true;
    public static Health? Player => Soldier.Me?.Life;
    public static bool Over => now?.stage is Stage.Won or Stage.Lost;
    Stage stage; double started, ended, told = -99, alarm = -99; int fallen; float black, panel, tension; bool warned; Voice? quiet, loud; PauseMenu menu = null!; string headline = "", line = "";

    public override void Start()
    {
        now = this; started = Time.Now; Ui.Theme = new() { Text = Ink, Accent = Amber, OnAccent = "#1d1306", Danger = Red };
        menu = Node.Add<PauseMenu>(m => m.Title = "Breach"); Base.Mast.Fell += Escape;
        quiet = Sound.Load("engine/sounds/music_tense.ogg")?.Play(.32f, 1, Bus.Music, true); loud = Sound.Load("engine/sounds/music_action.ogg")?.Play(0, 1, Bus.Music, true);
        if (Fade) { black = 1; World.Tween(1.8f, k => black = 1 - k); } World.After(1.2f, () => Tell("Bring down the mast", "Two charges at its foot, or enough shells. The walls are thinner than they look."), Node);
    }
    public override void Stop() { if (now == this) now = null; }
    void Tell(string title, string text) { headline = title; line = text; told = Time.Now; Sound.Play("engine/sounds/ui_move", .5f); }

    /// <summary>Someone saw the player. The first time a siren starts and the barracks wake up.</summary>
    public static void Alarm(Guard by)
    {
        if (now is not { warned: false } m) return;
        m.warned = true; m.alarm = Time.Now; var siren = World.Spawn("Siren", Base.On(-2, 20, 7)); siren.Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/alarm.ogg"); s.Range = 260; s.Near = 14; s.Gain = .55f; }); World.After(24, siren.Destroy, siren);
        for (int i = 0; i < 4; ++i) { int k = i; World.After(9 + i * 1.6f, () => { if (Over || Player is not { } p) return; var g = World.Spawn<Guard>(Base.On(-26.5f, 1.5f + k % 2 * 9), g => g.Route = [Base.On(-24, 4 + k * 3)]); g.Ready(); g.Get<Senses>()!.Tell(p); }, m.Node); }
    }
    public static void Fell(Guard g) { if (now is { } m && g.Get<Health>()!.Last.From?.Get<Soldier>() != null) ++m.fallen; }
    void Escape()
    {
        if (stage != Stage.Attack) return; stage = Stage.Leave; World.After(5, () => Tell("Get out", "Green smoke marks the way home."), Node);
        Fx.SmokeColumn(Base.On(Base.Exit.X, Base.Exit.Z), 1.5f, new(.16f, .55f, .22f, .8f)); foreach (var g in Guard.All.ToArray()) if (Player is { } p && Vector3.Distance(g.Position, p.Position) < 60) World.After(2.5f, () => { if (g.Alive) g.Get<Senses>()?.Tell(p); }, g.Node);
    }
    public static void End(bool won)
    {
        if (now is not { } m || Over) return;
        m.stage = won ? Stage.Won : Stage.Lost; m.ended = Time.Now; m.menu.Allowed = false; Sound.Play(won ? "engine/sounds/success" : "engine/sounds/fail", .7f); World.After(won ? .4f : 1, () => { App.MouseLook = false; Ui.Navigation = true; Ui.Focus("Again"); }, m.Node);
        if (won && Soldier.Me is { } s) { s.View.Control = false; s.Gun.Trigger = false; s.Life.Immune = true; }
    }

    public override void Tick()
    {
        if (stage == Stage.Leave && Soldier.Me is { } me && Vector3.Distance(me.Position.Flat(), Base.Exit) < 7) End(true);
        tension = Maths.Damp(tension, Guard.Fighting && !Over ? 1 : 0, Guard.Fighting ? 1.2f : .3f, Time.Step); if (quiet != null) quiet.Gain = .32f * (1 - tension) * (Over ? .5f : 1); if (loud != null) loud.Gain = .42f * tension;
    }

    // ---- on the screen
    public override void Draw()
    {
        float dt = App.FrameStep; panel = Maths.Damp(panel, Over && Time.Now - ended > .8 ? 1 : 0, 6, dt);
        if (Soldier.Me is { } me && !PauseMenu.Showing && !Over) Playing(me); Say(); if (panel > .01f) Panel();
        if (black > 0) { Ui.Layer = 2; Ui.Box(Ui.Screen, Color.Black.Fade(black)); Ui.Layer = 0; }
    }
    void Playing(Soldier me)
    {
        Hud.Wounds(me.Life); Hud.Crosshair(me.Spread, 1 - me.Aiming);
        var goal = stage == Stage.Attack ? Base.Mast.Position + Vector3.UnitY * 2 : Base.On(Base.Exit.X, Base.Exit.Z, 2); Hud.Compass([(goal, stage == Stage.Attack ? "radio-tower" : "flag", Amber, true)]);
        // Someone is getting suspicious: an arc that fills towards them
        var (share, at) = Guard.Suspicion; if (share > .05f && Camera.Main is { } eye) { var d = (at - eye.Position).Flat(); float a = (MathF.Atan2(d.X, d.Z) - MathF.Atan2(eye.Node.Forward.X, eye.Node.Forward.Z)) / Maths.Degrees; Ui.Arc(Ui.Screen.Center, 150, 6, a - 16, 32, Ink.Fade(.25f)); Ui.Arc(Ui.Screen.Center, 150, 6, a - 16 * share, 32 * share, Color.Mix(Ink, Amber, share)); }

        // Weapon and what is left
        float x = Ui.Width - 60, y = Ui.Height - 108; var gun = me.Gun; Ui.Shade(new(Ui.Width - 520, y - 34, 520, 160), default, new(0, 0, 0, .42f));
        float small = Ui.Text($"{gun.Reserve}", x, y + 27, 34, Ink.Fade(.65f), Align.Right, Font.Display); Ui.Text(gun.Reloading ? "··" : $"{gun.Loaded}", x - small - 16, y, 68, gun.Loaded <= gun.Magazine / 5 && !gun.Reloading ? Red : Ink, Align.Right, Font.Display); Ui.Text(me.Holding, x, y - 24, 22, Ink.Fade(.7f), Align.Right);
        if (gun.Reloading) Ui.Arc(new(x - small - 128, y + 40), 17, 4, 0, gun.Progress * 360, Amber);
        float left = x - 330; foreach (var (icon, count, key) in ((string, int, string)[])[("bomb", me.Grenades, "Grenade"), ("package", me.Charges, "Place charge")]) { var c = count > 0 ? Ink : Ink.Fade(.3f); Ui.Icon(icon, Rect.Around(new(left, y + 28), 30, 30), 28, c); Ui.Text($"{count}", left + 24, y + 10, 32, c, font: Font.Display); Ui.Text(Input.Keys(key), left, y + 50, 18, Ink.Fade(.5f), Align.Center); left += 82; }

        // Life, only while it matters
        if (me.Life.Share < .999f) { var r = new Rect(60, Ui.Height - 66, 300, 8); Ui.Box(r, new(0, 0, 0, .45f), 4); Ui.Box(new(r.X, r.Y, r.W * me.Life.Share, r.H), me.Life.Share < .35f ? Red : Ink, 4); }

        float line = Ui.Height * .66f, mid = Ui.Width / 2;
        if (me.Offer is { } o) { Hud.Prompt("Use", o.text, mid, line); line += 52; } else if (gun.Loaded == 0 && gun.Reserve > 0 && !gun.Reloading) { Hud.Prompt("Reload", "Reload", mid, line); line += 52; }
        if (me.CanPlace) { Hud.Prompt("Place charge", "Place charge", mid, line); line += 52; } if (me.Placed > 0) Hud.Prompt("Detonate", me.Placed == 1 ? "Detonate" : $"Detonate {me.Placed} charges", mid, line);
        float early = Maths.Smooth(22, 19, (float)(Time.Now - started)) * Maths.Smooth(4, 5, (float)(Time.Now - started)); if (early > .01f) { float py = Ui.Height - 330; foreach (var (action, what) in ((string, string)[])[("Aim", "Aim, and mark guards"), ("Switch weapon", "Launcher"), ("Grenade", "Grenade"), ("Place charge", "Stick a charge to a wall"), ("Crouch", "Crouch")]) { Hud.Prompt(action, what, 60, py, Align.Left, early * .9f); py += 50; } }
    }
    void Say()
    {
        float age = (float)(Time.Now - told), k = Maths.Smooth(0, .5f, age) * Maths.Smooth(5.6f, 4.8f, age); if (k <= 0 || Over) return; float y = 170 - 12 * (1 - k);
        Ui.Shade(new(Ui.Width / 2 - 520, y - 12, 520, 130), default, new(0, 0, 0, .4f * k)); Ui.Shade(new(Ui.Width / 2, y - 12, 520, 130), new(0, 0, 0, .4f * k), default); Ui.Text(headline, Ui.Width / 2, y, 58, Ink.Fade(k), Align.Center, Font.Display, 1); Ui.Text(line, Ui.Width / 2, y + 72, 24, Ink.Fade(k * .85f), Align.Center);
    }
    void Panel()
    {
        using var _ = Ui.Fade(panel); Ui.Glass(Ui.Screen, new(.03f, .024f, .02f, .5f)); bool won = stage == Stage.Won; float x = Ui.Width / 2 - 330, y = Ui.Height / 2 - 260 + 20 * (1 - panel); var me = Soldier.Me; double took = ended - started;
        Ui.Text(won ? "The mast is down" : "They held the station", x, y, 78, Ink, font: Font.Display); Ui.Text(won ? "Nobody here will hear you leave." : stage == Stage.Lost && Base.Mast.Down ? "The mast fell all the same." : "The mast still stands.", x, y + 94, 26, Ink.Fade(.75f)); y += 168;
        (string, string)[] rows = [("Time", $"{(int)took / 60}:{(int)took % 60:00}"), ("Guards down", $"{fallen}"), ("Hits", me is { Shots: > 0 } ? $"{100f * me.Hits / me.Shots:0} %" : "0 %"), ("Things broken", $"{Base.Broken}")];
        foreach (var (name, value) in rows) { Ui.Text(name, x, y, 28, Ink.Fade(.7f)); Ui.Text(value, x + 660, y - 5, 38, Ink, Align.Right, Font.Display); y += 50; Ui.Box(new(x, y - 6, 660, 1), Ink.Fade(.14f)); y += 6; }
        y += 26; if (Ui.Button(new(x, y, 220, 58), "Again", strong: true)) App.Restart(); if (Ui.Button(new(x + 236, y, 180, 58), "Quit")) App.Quit();
    }
}
