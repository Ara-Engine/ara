namespace Ara;

/// <summary>What the player chooses once and every start remembers: picture, window, loudness and controls. Every game has it without
/// asking. PauseMenu shows it, and Settings.Draw puts it into a menu of your own.</summary>
public sealed class Settings
{
    /// <summary>The settings in use. Change them, then call Apply.</summary>
    public static Settings Now { get; private set; } = new();
    public Quality Quality = Quality.Auto;
    public bool Fullscreen, Vsync = true;
    public float Master = 1, Music = 1, Effects = 1, Voices = 1;
    /// <summary>How far loud and quiet may lie apart.</summary>
    public Comfort Comfort = Comfort.Comfortable;
    /// <summary>The player's language, by the name of its file. Empty follows the computer.</summary>
    public string Language = "";
    /// <summary>What is said, to read along: 0 off, 1 small, 2 medium, 3 large.</summary>
    [Range(0, 3)] public int Subtitles = 2;
    /// <summary>The key left of 1 opens the console, in a shipped game.</summary>
    public bool Console;
    /// <summary>Multiplies how fast the view turns.</summary>
    public float Look = 1;
    public bool InvertY;
    /// <summary>Controls that were moved to other keys, by the names given to Input.Bind.</summary>
    public Dictionary<string, Key[]> Keys = [];
    /// <summary>Mods the player switched off, by name.</summary>
    public List<string> ModsOff = [];

    /// <summary>What Automatic came to on this card, after seeing how long pictures take.</summary>
    [Hide] public Quality Proven = Quality.Auto; [Hide] public string Card = "";
    static readonly float[] times = new float[100]; static int taken, slow; static bool lowered;
    /// <summary>Automatic quality is a guess until the game runs. Two hundred slow pictures in a row lower it by a step. If there is much time left it goes up, unless that was too much before.</summary>
    internal static void Judge()
    {
        if (Now.Quality != Quality.Auto || World.Picture.Quality is var q && q > Quality.High) return;
        times[taken++] = App.Stats.Gpu; if (taken < times.Length) return;
        taken = 0; Array.Sort(times); float usual = times[times.Length / 2]; slow = usual > (Native.ara_adapter_shared() != 0 ? 24 : 17.5f) ? slow + 1 : 0; // sixty pictures a second, or forty on a chip that shares its memory
        if (slow > 1 && q > Quality.Low) { q--; lowered = true; } else if (usual is > .5f and < 7 && q < Quality.High && !lowered && Now.Proven == Quality.Auto) q++; else return;
        slow = 0; Now.Proven = q; Log.Info($"A picture takes the graphics card {usual:0} ms, so the quality is {q} now"); Apply();
    }

    static (bool full, bool sync) window;
    internal static void Open(bool fullscreen, bool vsync) { Now = Save.Read<Settings>("options"); if (Now.Card != App.Adapter) { Now.Card = App.Adapter; Now.Proven = Quality.Auto; } Now.Fullscreen |= fullscreen; Now.Vsync &= vsync; window = (fullscreen, vsync); }
    /// <summary>Use and remember the settings as they are now.</summary>
    public static void Apply(bool save = true)
    {
        var s = Now; var q = s.Quality == Quality.Auto ? Picture.For(Quality.Auto).Quality : s.Quality;
        if (World.Picture.Quality != q) World.Picture.Apply(q);
        if (window != (s.Fullscreen, s.Vsync) && !App.Editing && !App.Headless) { window = (s.Fullscreen, s.Vsync); App.Window(0, 0, s.Fullscreen, s.Vsync); } // the size stays what the player made it
        Input.LookSpeed = s.Look; Input.InvertY = s.InvertY; Loud(); if (save && !App.Headless) Save.Write("options", s);
    }
    static void Loud()
    {
        Audio.Chosen(Bus.Master, Now.Master); Audio.Chosen(Bus.Music, Now.Music); Audio.Chosen(Bus.Voices, Now.Voices); foreach (var b in (ReadOnlySpan<Bus>)[Bus.Effects, Bus.Ambience, Bus.Engine, Bus.Interface]) Audio.Chosen(b, Now.Effects);
        Audio.Comfort = Now.Comfort;
    }

    static string[] pages => Mods.All.Count > 0 ? ["Picture", "Sound", "Controls", "Game", "Mods"] : ["Picture", "Sound", "Controls", "Game"];
    static int page; static string? waiting; static readonly string[] levels = ["Automatic", "Low", "Medium", "High", "Ultra"], ranges = ["Full", "Comfortable", "Night"], sizes = ["Off", "Small", "Medium", "Large"];
    /// <summary>All settings, drawn into a rectangle about 560 wide and 500 high. Changes take effect at once.</summary>
    public static void Draw(Rect r)
    {
        var t = Ui.Theme; bool changed = false; var tabs = r.CutTop(46, 26);
        var pages = Settings.pages; for (int i = 0; i < pages.Length; ++i)
        {
            var title = Say(pages[i]); float w = Ui.Measure(title, t.Size, t.Strong) + 34; var tab = tabs.CutLeft(w, 6); var a = Ui.Press(Ui.Id(pages[i] + "##page"), tab); if (a.Clicked) { page = i; waiting = null; Click(); }
            Ui.Text(title, tab, t.Size, page == i ? t.Text : Color.Mix(t.Dim, t.Text, a.Warm), Align.Center, t.Strong); if (page == i) Ui.Box(new(tab.X + 17, tab.Bottom - 3, w - 34, 3), t.Accent, 1.5f); if (a.Focused) Ui.Outline(tab, t.Accent, 2, t.Radius);
        }
        Rect Row(string name, float wide = .5f) { var row = r.CutTop(t.Row, 12); Ui.Text(Say(name), row, t.Size, t.Text); Ui.Reach(row); return row.CutRight(row.W * wide); }
        switch (page)
        {
            case 0:
                int q = (int)Now.Quality; if (Ui.Choice(Row("Quality"), "##quality", ref q, levels)) { Now.Quality = (Quality)q; changed = true; }
                Rect line = r.CutTop(t.Row, 12); changed |= Ui.Toggle(line, "Full screen", ref Now.Fullscreen); line = r.CutTop(t.Row, 12); changed |= Ui.Toggle(line, "Wait for the screen", ref Now.Vsync);
                Ui.Paragraph(Now.Quality switch { Quality.Low => Say("For laptops and old cards. Shadows and light are simpler."), Quality.Medium => Say("Good light and shadows at half the cost of High."), Quality.High => Say("The full picture, with light that bounces."), Quality.Ultra => Say("Rays for shadows, light and mirrors. Needs a fast card."), _ => Ara.Language.Say("Chosen for this graphics card: {0}.", Say(World.Picture.Quality.ToString())) }, r, t.Size * .8f, t.Dim);
                break;
            case 1:
                void Loudness(string name, ref float value) { if (Ui.Slider(Row(name, .58f), "##" + name, ref value, 0, 1, "0 %")) changed = true; }
                Loudness("Everything", ref Now.Master); Loudness("Music", ref Now.Music); Loudness("Effects", ref Now.Effects); Loudness("Voices", ref Now.Voices);
                int range = (int)Now.Comfort; if (Ui.Choice(Row("Range", .58f), "##range", ref range, ranges)) { Now.Comfort = (Comfort)range; changed = true; }
                Ui.Paragraph(Say(Now.Comfort switch { Comfort.Full => "Nothing is held back. For good speakers in a quiet room.", Comfort.Night => "Quiet things come up and loud ones stay down, so nobody wakes.", _ => "What stays loud for long is turned down a little." }), r.CutTop(60), t.Size * .8f, t.Dim);
                break;
            case 2:
                if (Ui.Slider(Row("Look speed", .58f), "##look", ref Now.Look, .2f, 3, "0.0")) changed = true;
                line = r.CutTop(t.Row, 16); changed |= Ui.Toggle(line, "Up is down", ref Now.InvertY);
                var names = Input.Actions.ToList(); float row = t.Row * .82f; using (Ui.Scroll(r, "controls", names.Count * (row + 4), out var c))
                    foreach (var name in names)
                    {
                        var one = c.CutTop(row, 4); Ui.Reach(one); Ui.Text(Say(name), one, t.Size * .92f, t.Text); var b = one.CutRight(one.W * .5f - 14).Shift(-14, 0); var a = Ui.Press(Ui.Id("key " + name), b);
                        Ui.Box(b, Color.Mix(t.Fill, t.Hover, a.Warm), t.Radius * .7f); if (a.Focused || waiting == name) Ui.Outline(b, t.Accent, 2, t.Radius * .7f);
                        Ui.Text(waiting == name ? Say("Press a key") : Input.Keys(name), b.Shrink(12, 0), t.Size * .85f, waiting == name ? t.Accent : t.Dim, Align.Center); if (a.Clicked) { waiting = name; since = App.Clock; Click(); }
                    }
                if (waiting != null && App.Clock - since > .15 && Input.AnyPressed() is { } key) { if (key != Key.Escape) { Now.Keys[waiting] = [key]; changed = true; Click(); } waiting = null; }
                break;
            case 4:
                if (Mods.Changed) { Ui.Text(Say("Counts when the game is started again"), r.CutTop(30, 8), t.Size * .8f, t.Accent); }
                using (Ui.Scroll(r, "mods", Mods.All.Sum(m => m.About != "" || m.By != "" ? t.Row + 46 : t.Row + 12), out var many))
                    foreach (var m in Mods.All)
                    {
                        bool on = m.On; line = many.CutTop(t.Row, m.About != "" || m.By != "" ? 0 : 12); Ui.Reach(line); if (Ui.Toggle(line, m.Title + "##mod " + m.Name, ref on)) m.On = on; if (m.About == "" && m.By == "") continue;
                        Ui.Text(m.About != "" && m.By != "" ? $"{m.About}  ·  {m.By}" : m.About + m.By, many.CutTop(34, 12), t.Size * .78f, t.Dim);
                    }
                break;
            default:
                var known = Ara.Language.All; int spoken = known.ToList().IndexOf(Ara.Language.Now);
                if (known.Count > 1 && Ui.Choice(Row("Language"), "##language", ref spoken, [.. known.Select(Ara.Language.Name)])) { Now.Language = known[spoken]; Ara.Language.Use(Now.Language); changed = true; }
                if (Ara.Subtitles.Used && Ui.Choice(Row("Subtitles"), "##subtitles", ref Now.Subtitles, sizes)) changed = true;
                if (App.Shipped) { line = r.CutTop(t.Row, 12); changed |= Ui.Toggle(line, "Console", ref Now.Console); }
                break;
        }
        if (changed) Apply();
    }
    static string Say(string text) => Ara.Language.Say(text);
    static double since; internal static bool Listening => waiting != null;
    internal static void Click(string sound = "ui_click") => Sound.Load($"engine/sounds/{sound}.ogg")?.Play(.5f);
}

/// <summary>The menu behind Escape and the Start button: carry on, settings, start over, quit. It stops the game and its sounds while it is open.
/// Add your own entries, and turn Allowed off where it makes no sense, such as on a title screen.</summary>
[Menu("Gameplay", "menu")]
public sealed class PauseMenu : Component
{
    /// <summary>True while any pause menu is open. Look and named controls answer nothing then.</summary>
    public static bool Showing { get; private set; }
    public string Title { get; set; } = "Paused";
    [Hide] public bool Allowed { get; set; } = true;
    /// <summary>What "Start over" does. Null takes the entry away.</summary>
    [Hide] public Action? Restart { get; set; } = App.Restart;
    /// <summary>More entries, between settings and quit.</summary>
    [Hide] public List<(string label, Action act)> Entries { get; } = [];
    /// <summary>Raised when it opens or closes.</summary>
    public event Action<bool>? Switched;
    [Hide] public bool Open { get; private set; }
    bool settings, looked; float shown, speed = 1;
    public void Show(bool open)
    {
        if (Open == open) return;
        Open = Showing = open; settings = false; Settings.Click(open ? "ui_ok" : "ui_back");
        if (open) { speed = Time.Scale; looked = App.MouseLook; if (!Net.On) Time.Scale = 0; // others play on
            App.MouseLook = false; } else { Time.Scale = speed; App.MouseLook = looked; }
        Mix.Paused.Blend(open ? Net.On ? .4f : 1 : 0, .25f);
        Ui.Navigation = open; if (open) Ui.Focus("Continue"); Switched?.Invoke(open);
    }
    public override void Stop() { if (Open) Show(false); }
    public override void Frame()
    {
        if (Settings.Listening || Ui.AnyOpen || !Input.Pressed(Key.Escape) && !Input.Pressed(Pad.Start) && !(Open && Input.Pressed(Pad.B))) return;
        if (Open && settings) { settings = false; Ui.Focus("Settings"); Settings.Click("ui_back"); } else if (Open || Allowed) Show(!Open);
    }
    public override void Draw()
    {
        shown = Maths.Damp(shown, Open ? 1 : 0, 16, App.FrameStep); if (shown < .01f) return;
        int layer = Ui.Layer; Ui.Layer = 3; var t = Ui.Theme;
        using (Ui.Fade(shown))
        {
            Ui.Box(Ui.Screen, new(.01f, .013f, .018f, .34f)); Ui.Shade(new(0, 0, 900, Ui.Height), new(.01f, .013f, .018f, .86f), default); // what the game shows stays clear, to look at it in peace
            float x = 110 - 30 * (1 - shown), y = Ui.Height * .22f; Ui.Text(Language.Say(Title), x, y, 76, t.Text, font: Font.Display, spacing: 1); y += 130;
            var list = new Rect(x - 18, y, 380, Ui.Height - y);
            bool Entry(string label)
            {
                var r = list.CutTop(58, 8); var a = Ui.Press(Ui.Id(label), r); float k = MathF.Max(a.Warm, a.Focused ? 1 : 0); if (label == "Settings" && settings) k = 1;
                if (k > .01f) { Ui.Box(r, t.Fill.Fade(k), t.Radius); Ui.Box(new(r.X, r.Y + 14, 4, r.H - 28), t.Accent.Fade(k), 2); }
                Ui.Text(Language.Say(label), r.Shrink(18, 0).Shift(k * 8, 0), 32, Color.Mix(t.Dim, t.Text, .35f + .65f * k), font: t.Strong); if (a.Clicked) Settings.Click(); return a.Clicked;
            }
            if (Entry("Continue")) Show(false);
            if (Entry("Settings")) { settings = !settings; if (settings) Ui.Focus("Picture##page"); }
            if (Restart != null && Entry("Start over")) { var again = Restart; Show(false); World.After(0, again); }
            foreach (var (label, act) in Entries.ToArray()) if (Entry(label)) { Show(false); act(); }
            if (Entry("Quit")) { Show(false); App.Quit(); }
            if (settings) { var panel = new Rect(x + 430, y - 20, 680, MathF.Min(640, Ui.Height - y - 40)); Ui.Glass(panel, new(.012f, .015f, .02f, .72f), radius: 14); Settings.Draw(panel.Shrink(40, 24)); }
        }
        Ui.Layer = layer;
    }
}
