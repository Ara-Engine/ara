/// <summary>Everything flat: the title over the mountain, life and flask while playing, what people say, and the last page.</summary>
sealed class Interface : Component
{
    static readonly Color Bone = "#efe4d0", Dim = "#b7a892", Fire = "#ff8a3c", Blood = "#c8452e", Coal = "#0d0a08";
    static readonly Material Seal = new(Color.White); Quest quest = null!; bool settings; float shown, blow, abbot, hurt = 1;
    public override void Start() { quest = Get<Quest>()!; var t = Ui.Theme; t.Accent = Fire; t.OnAccent = "#1c0f06"; t.Text = Bone; t.Dim = Dim; t.Fill = "#2a201acc"; t.Hover = "#4a3626"; t.Radius = 3; }
    public override void Draw()
    {
        if (Film.Showing && quest.Phase != Phase.End) return; Ui.Navigation = quest.Phase is Phase.Title or Phase.End;
        switch (quest.Phase) { case Phase.Title: Title(); break; case Phase.Playing: Playing(); break; case Phase.Fallen: Fallen(); break; case Phase.End: End(); break; }
    }
    static void Letters(string text, float x, float y, float size, Color color, float gap, Align align = Align.Left) { Ui.Shadow(new(x - 40, y - 10, 700, size + 30), Coal.Fade(.35f), 90); Ui.Text(text, x, y, size, color, align, Font.Display, gap); }
    void Title()
    {
        Ui.Shade(new(0, 0, 980, 1080), Coal.Fade(.72f), Coal.Fade(0)); float x = 150; Letters("EMBER", x - 6, 250, 210, Bone, 34); Ui.Box(new(x, 492, 420, 2), Fire); Ui.Text("The abbey's fire has gone out. You carry the last of it.", x, 516, 29, Bone.Fade(.88f));
        var r = new Rect(x, 610, 420, 420); if (quest.Saved.Lit > 0 && Ui.Button(r.CutTop(62, gap: 14), "Continue", strong: true, icon: "flame")) Go(quest.Saved.Lit); if (Ui.Button(r.CutTop(62, gap: 14), quest.Saved.Lit > 0 ? "Begin again" : "Begin", strong: quest.Saved.Lit == 0, icon: "swords")) { quest.Saved = new() { Best = quest.Saved.Best }; Go(0); }
        if (Ui.Button(r.CutTop(54, gap: 14), "Settings", icon: "settings")) settings = !settings; if (Ui.Button(r.CutTop(54), "Quit", icon: "log-out")) App.Quit(); if (quest.Saved.Best > 0) Ui.Text($"Best time {Clock(quest.Saved.Best)}", x, 1010, 23, Dim);
        if (settings) { var s = new Rect(Ui.Width - 760, 190, 640, 700); Ui.Glass(s, "#0d0a08d8", 4); Settings.Draw(s.Shrink(38)); }
    }
    void Go(int lit) { settings = false; Vista.End(); quest.Begin(lit); }
    static string Clock(float s) => $"{(int)s / 60}:{(int)s % 60:00}";

    static void Bar(Rect r, float share, float late, Color color)
    {
        Ui.Box(new(r.X - 2, r.Y - 2, r.W + 4, r.H + 4), Coal.Fade(.7f)); if (late > share) Ui.Box(r with { W = r.W * late }, "#e8d2a8"); Ui.Box(r with { W = r.W * share }, color, 0, new Color(color.R * .55f, color.G * .55f, color.B * .55f));
    }
    void Playing()
    {
        if (PauseMenu.Showing) return; var hero = quest.Hero; var f = hero.Fighter; float dt = Time.Delta; if (f == null) return; shown = Maths.Damp(shown, hero.Life.Share, 14, dt); hurt = MathF.Max(shown, Maths.Damp(hurt, shown, 2.2f, dt)); blow = Maths.Damp(blow, f.Steady, 12, dt); Hud.Wounds(hero.Life);
        // Life, balance, and the sips that are left
        Bar(new(64, 58, 420, 15), shown, hurt, Blood); Bar(new(64, 82, 260, 6), blow, 0, blow < .3f ? "#ffd23c" : "#c9b48a"); for (int i = 0; i < Knight.Sips; ++i) Ui.Icon("flask-round", new(60 + i * 38, 100, 34, 34), 30, i < hero.Flask ? Fire : Dim.Fade(.35f)); for (int i = 0; i < 5; ++i) Ui.Icon("flame", new(Ui.Width - 250 + i * 36, 52, 32, 32), 26, i < quest.Lit ? Fire : Dim.Fade(.3f));
        foreach (var (_, m) in quest.Foes) if (m is { Alive: true, Life.Dead: false } && (m.Life.Share < .999f && Time.Now - m.Life.HurtAt < 6 || f.Lock == m.Life)) Hud.Life(m.Position + Vector3.UnitY * ((m.Get<Character>()?.Height ?? 1.8f) + .28f), m.Life.Share, m.Life.Max > 200 ? 110 : 52, Blood);
        if (f.Lock is { Alive: true, Dead: false } l && Camera.ToScreen(l.Position + Vector3.UnitY * (l.Get<Character>()?.Height ?? 1.8f) * .62f) is { Z: > 0 } p) { Ui.Circle(new(p.X, p.Y), 7, Coal.Fade(.6f)); Ui.Circle(new(p.X, p.Y), 4.5f, Bone); }
        bool boss = quest.Abbot is { Awake: true, Life.Dead: false }; abbot = Maths.Damp(abbot, boss ? 1 : 0, 3, dt); if (abbot > .01f && quest.Abbot.Alive) using (Ui.Fade(abbot)) { float w = 900, x = (Ui.Width - w) / 2; Ui.Text("The Abbot", new Rect(x, 936, w, 40), 32, Bone, Align.Center, Font.Display, 6); Bar(new(x, 984, w, 13), quest.Abbot.Life.Share, 0, "#d9632a"); foreach (float at in (float[])[.64f, .3f]) Ui.Box(new(x + w * at, 981, 2, 19), Bone.Fade(.6f)); }
        if (hero.Offer != "") Hud.Prompt("Use", hero.Offer, Ui.Width / 2, 860); else Teach(quest.Hint); Said(); Announce();
    }
    void Teach(string what)
    {
        float y = 890, x = Ui.Width / 2; if (what == "move") { Ui.Text("Follow the road up to the abbey", new Rect(0, y, Ui.Width, 40), 27, Bone, Align.Center); }
        else if (what == "fight") { Hud.Prompt("Attack", "Strike, hold for a heavy blow", x - 480, y); Hud.Prompt("Dodge", "Roll", x, y); Hud.Prompt("Lock on", "Keep your eyes on one", x + 420, y); }
        else if (what == "guard") { Hud.Prompt("Block", "Shield. At the last moment it throws them off balance", x, y); }
    }
    void Said() { float left = (float)(quest.WordsUntil - Time.Now); if (left <= 0) return; using (Ui.Fade(Maths.Clamp01(left * 3))) { Ui.Shadow(new(Ui.Width / 2 - 520, 776, 1040, 60), Coal.Fade(.55f), 60); Ui.Text(quest.Speaker, new Rect(0, 752, Ui.Width, 26), 21, Fire, Align.Center, Font.Strong); Ui.Text(quest.Words, new Rect(0, 780, Ui.Width, 40), 30, Bone, Align.Center); } }
    void Announce() { float left = (float)(quest.NoticeUntil - Time.Now); if (left <= 0) return; float a = Maths.Clamp01(left) * Maths.Clamp01((3.6f - left) * 2.5f); using (Ui.Fade(a)) { Ui.Shadow(new(Ui.Width / 2 - 520, 330, 1040, 110), Coal.Fade(.6f), 90); Ui.Text(quest.Notice.ToUpperInvariant(), new Rect(0, 330, Ui.Width, 90), 68, Bone, Align.Center, Font.Display, 12 + (3.6f - left) * 1.5f); Ui.Box(new(Ui.Width / 2 - 190, 428, 380, 2), Fire); } }
    void Fallen() { float a = Maths.Clamp01(quest.Hero.Life.Dead ? (float)(Time.Now - quest.Hero.Life.HurtAt - .5) * .6f : 0); Ui.Box(Ui.Screen, Coal.Fade(a * .92f)); using (Ui.Fade(a)) { Ui.Text("THE EMBER FADES", new Rect(0, 450, Ui.Width, 110), 96, Blood, Align.Center, Font.Display, 18); Ui.Text(quest.Lit > 0 ? "It still glows at the last fire you lit" : "Once more, from the road", new Rect(0, 570, Ui.Width, 40), 28, Dim, Align.Center); } }
    void End()
    {
        Ui.Shade(new(0, 0, 1000, 1080), Coal.Fade(.75f), Coal.Fade(0)); float x = 150; Letters("IT BURNS AGAIN", x - 4, 280, 120, Bone, 12); Ui.Box(new(x, 430, 420, 2), Fire); Ui.Text($"Up the mountain in {Clock(quest.Total.seconds)}", x, 462, 32, Bone); Ui.Text(quest.Total.falls == 0 ? "and never fell" : quest.Total.falls == 1 ? "and fell once" : $"and fell {quest.Total.falls} times", x, 506, 28, Dim); if (quest.Saved.Best > 0) Ui.Text($"Best time {Clock(quest.Saved.Best)}", x, 548, 24, Dim);
        var r = new Rect(x, 640, 420, 220); if (Ui.Button(r.CutTop(62, gap: 14), "Climb again", strong: true, icon: "swords")) { Vista.End(); quest.Begin(0); } if (Ui.Button(r.CutTop(54, gap: 14), "Title", icon: "flame")) { quest.Phase = Phase.Title; } if (Ui.Button(r.CutTop(54), "Quit", icon: "log-out")) App.Quit();
    }
}

/// <summary>A camera that drifts past the abbey, behind the title and after the end.</summary>
sealed class Vista : Component
{
    static Vista? now; Camera eye = null!; float t; readonly (Vector3 from, Vector3 to, Vector3 look, float fov)[] views = [(new(-46, 21, -92), new(-40, 24, -78), new(4, 15, 0), 46), (new(-3.4f, 1.9f, -124), new(-6.5f, 3, -112), new(-4, 12, -58), 52), (new(-15, 14, 25), new(-15, 14.6f, 14), new(3, 14, -2), 56), (new(3.6f, 16.6f, 80), new(-2.4f, 17.2f, 86), new(0, 22, 116), 58)];
    public static void Begin() { End(); World.Spawn<Vista>(default, v => now = v); }
    public static void End() { if (now is { Alive: true }) now.Node.Destroy(); now = null; }
    public override void Start() { eye = Node.Spawn("Eye").Add<Camera>(c => { c.Priority = 5; c.Fov = 50; }); App.MouseLook = false; Set(); }
    public override void Stop() { if (now == this) now = null; }
    void Set() { const float each = 11; var v = views[(int)(t / each) % views.Length]; float k = t / each % 1; eye.Fov = v.fov; eye.Node.Position = Vector3.Lerp(v.from, v.to, k); eye.Node.LookAt(v.look); }
    public override void Frame() { t += Time.Delta; Set(); }
    public override void Draw() { const float each = 11; float k = t / each % 1 * each, dark = MathF.Max(1 - k * 1.2f, 1 - (each - k) * 1.2f); if (dark > 0 && Quest.Now is { Phase: Phase.Title }) Ui.Box(Ui.Screen, new Color(.02f, .015f, .01f, Maths.Clamp01(dark))); }
}

/// <summary>The great fire takes, the bell that has been silent begins, and the picture leaves through the rose window.</summary>
static class Ending
{
    public static void Play(Quest q)
    {
        var a = Abbey.Altar; World.After(4.6f, () => Bran(q, "Listen. The bell."), q.Node);
        new Film { Skippable = true }
            .Shot(0, 5, a + new Vector3(4.6f, 1.2f, -9), a + new Vector3(3, 1.5f, -8), toward: a + Vector3.UnitY * 2.4f, fov: 44)
            .Shot(5, 6, new(-3, Abbey.Nave + 1.7f, 78), new(-1, Abbey.Nave + 5, 84), toward: new(0, Abbey.Nave + 8, 116), fov: 50)
            .Shot(11, 9, new(-30, 34, 50), new(-62, 42, -40), toward: new(0, 18, 40), fov: 48)
            .Sound(3.6f, "Sounds/bell.ogg", 1).Sound(8.4f, "Sounds/bell.ogg", .9f).Sound(13.2f, "Sounds/bell.ogg", .8f).Black((0, 0), (19, 0))
            .Play().Done += () => { q.Phase = Phase.End; Vista.Begin(); };
    }
    static void Bran(Quest q, string words) { if (q.Bran.Alive) q.Bran.Say(words); }
}
