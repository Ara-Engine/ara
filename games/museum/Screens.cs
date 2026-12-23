/// <summary>The title, the few words of a night, the pages one can read, and the endings.</summary>
sealed class Screens : Component
{
    static readonly Color Ink = "#ece4d2", Gold = "#d8b26a", Night = "#07080b"; static string said = ""; static double saidAt = -99, saidEnd = -99; public static double Ended = -99; public static (string Title, string Text)? Page; PauseMenu menu = null!; float dark = 1, page;

    public static void Say(string text, float seconds) { said = text; saidAt = Time.Now; saidEnd = Time.Now + seconds; }

    public override void Start()
    {
        (saidEnd, Ended, Page) = (-99, -99, null); Ui.Theme = new() { Text = Ink, Accent = Gold, OnAccent = "#1c140a", Shade = "#000000b0", Fill = "#ffffff1c" }; menu = Node.Add<PauseMenu>(m => { m.Title = "Night Shift"; m.Restart = Game.Again; });
    }
    public override void Frame()
    {
        menu.Allowed = Game.Playing && Page == null; bool reading = Page != null; if (Guard.Me != null && Game.Playing) App.MouseLook = !menu.Open; dark = Maths.Damp(dark, 0, 1.1f, App.FrameStep); page = Maths.Damp(page, reading ? 1 : 0, 12, App.FrameStep);
        if (reading && page > .6f && (Input.Pressed(Key.Escape) || Input.Pressed("Use") || Input.Pressed(Key.Enter) || Input.Pressed(Pad.B) || Input.Move.Length() > .5f)) Page = null;
    }
    public override void Draw()
    {
        if (Game.Stage == Stage.Title) Title(); else if (Game.Playing) { if (!menu.Open) Playing(); } else Over();
        if (dark > .01f) { Ui.Layer = 2; Ui.Box(Ui.Screen, Night.Fade(dark)); Ui.Layer = 0; }
    }

    static void Title()
    {
        Ui.Navigation = true; Ui.Shade(new(0, 0, Ui.Width * .62f, Ui.Height), Night.Fade(.92f), Night.Fade(0)); float x = 120;
        Ui.Text("Night Shift", x, 300, 132, Ink, font: Font.Strong); Ui.Paragraph("Five clocks to wind before six. Four suits of armour that must not be left alone.", new(x + 6, 468, 620, 120), 31, Ink.Fade(.8f));
        if (Ui.Button(new(x + 6, 610, 330, 70), "Begin the night", strong: true)) Game.Play(); if (Ui.Button(new(x + 6, 696, 330, 62), "Quit")) App.Quit();
        Ui.Text("Best alone, in the dark, with headphones", x + 6, Ui.Height - 110, 24, Ink.Fade(.5f));
    }
    void Playing()
    {
        float right = Ui.Width - 56; int minutes = (int)(Game.Hour * 60); Ui.Text($"{(minutes < 60 ? 12 : minutes / 60)}:{minutes % 60 / 5 * 5:00}", right, 40, 46, Game.Hour > 5 && Time.Now % 1 < .5 ? "#e0745a" : Ink.Fade(.9f), Align.Right, Font.Strong);
        for (int i = 0; i < Museum.Clocks.Length; ++i) { var at = new Vector2(right - 10 - (Museum.Clocks.Length - 1 - i) * 30, 116); if (i < Game.Wound) Ui.Circle(at, 7, Gold); else Ui.Arc(at, 7, 2, 0, 360, Ink.Fade(.5f)); }
        Ui.Circle(Ui.Screen.Center, 2.4f, Ink.Fade(.55f)); float t = (float)(Time.Now - saidAt), k = Maths.Smooth(0, .4f, t) * Maths.Smooth(0, .6f, (float)(saidEnd - Time.Now)); if (k > 0) Ui.Text(said, Ui.Width / 2, Ui.Height - 190, 32, Ink.Fade(k), Align.Center);
        if (page > .01f && (Page ?? last) is { } p)
        {
            last = p; using var fade = Ui.Fade(page); Ui.Layer = 1; float high = Ui.ParagraphHeight(p.Text, 620, 29) + 190; var r = Ui.Screen.Middle(760, high); Ui.Shadow(r, "#000000b0", 60); Ui.Box(r, "#d9cfb2", 4, "#c3b78f"); Ui.Text(p.Title, r.X + 70, r.Y + 52, 42, "#2b2115", font: Font.Strong); Ui.Paragraph(p.Text, new(r.X + 70, r.Y + 122, 620, high), 29, "#352a1c"); Ui.Layer = 0;
        }
    }
    static (string Title, string Text)? last;
    static void Over()
    {
        float t = (float)(Time.Now - Ended) - (Game.Stage == Stage.Caught ? 1.1f : 0), k = Maths.Smooth(.2f, 1.6f, t); if (t < 0) return; Ui.Navigation = true; Ui.Box(Ui.Screen, Night.Fade(k * (Game.Stage == Stage.Out ? .8f : .94f))); if (t < 1.2f) return; using var fade = Ui.Fade(Maths.Smooth(1.2f, 2.2f, t));
        var (title, text) = Game.Stage switch
        {
            Stage.Out => ("Morning", "All five clocks run. Behind you, through the wall, something heavy climbs back onto its plinth. You will be paid on Friday."),
            Stage.Late => ("Six o'clock", $"{Museum.Clocks.Length - Game.Wound} of the clocks stand still, and so does everything else. It is his watch now."),
            _ => ("He was behind you", "The day guard counts four suits in the armoury. One of them wears your badge.")
        };
        Ui.Text(title, Ui.Width / 2, 300, 104, Game.Stage == Stage.Out ? Ink : "#d8694f", Align.Center, Font.Strong); Ui.Paragraph(text, Ui.Screen.Middle(880, 160, 10), 32, Ink.Fade(.85f), Align.Center); var b = Ui.Screen.Middle(330, 70, 190);
        if (Ui.Button(b, "Another night", strong: true)) Game.Again(); if (Ui.Button(b.Shift(0, 86), "Quit")) App.Quit();
    }
}
