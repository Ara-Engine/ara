// The Hub: every game on this computer in one place, new ones from the examples, the engines they need, and the guide.
if (Hub.Renewed(args)) return 0;
App.Tool(1300, 840);
return App.Run(args, "Ara", () => { World.Spawn("Hub").Add<Hub>(); Hub.Go(App.Arguments.FirstOrDefault(), App.Arguments.ElementAtOrDefault(1)); });

enum Page { Home, Explore, Learn, Engines, Agents, New, Work }

/// <summary>The window: places on the left, and one page beside them. The pages are in files of their own.</summary>
sealed partial class Hub : Component
{
    static Page page; static float turned;
    static readonly (Page page, string name, string icon)[] places = [(Page.Home, "Home", "house"), (Page.Explore, "Explore", "compass"), (Page.Learn, "Learn", "book-open"), (Page.Engines, "Engines", "box"), (Page.Agents, "Agents", "bot")];

    /// <summary>What the command line asks for: a page, and the game it is about.</summary>
    public static void Go(string? name, string? game) { if (game != null) working = Path.GetFullPath(game); if (Enum.TryParse<Page>(name, true, out var p)) page = p; }
    public static void Go(Page to) { if (page == to) return; page = to; turned = 0; Ui.Close(); App.Wake(1); }

    public override void Start() { Ui.Theme = Look.Theme; Told(); Refresh(true); }
    public override void Stop() => Work.StopAll();
    public override void Frame()
    {
        Job.Pump(); Refresh(App.Clock - searched > 4 * 3600); turned = MathF.Min(1, turned + Time.Delta * 5);
        if (Job.Working || Offers == null) App.Wake(); FindAgents();
        Dropped();
    }

    // ---- what is on this computer, looked up again now and then
    static double looked = -10, searched;
    public static List<Book.Project> Games = []; public static List<Book.Installed> Engines = [];
    /// <summary>What can be downloaded: null while nobody knows yet, empty without a network.</summary>
    public static List<Book.Offer>? Offers; static Book.Offer? newHub; public static string Offline = "";
    public static Book.Installed? Newest => Engines.FirstOrDefault();
    /// <summary>A version that is newer than everything here.</summary>
    static Book.Offer? Fresh => Offers is [var o, ..] && Newest is { } n && Book.Newer.Compare(o.Version, n.Version) > 0 ? o : null;
    static readonly string version = System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(Hub).Assembly)!.InformationalVersion;
    public static void Refresh(bool all)
    {
        if (!all && App.Clock - looked < 1.5) return;
        looked = App.Clock; Games = Book.Projects; Engines = Book.Installs;
        if (!all) return;
        searched = App.Clock; if (App.Shipped) Book.Sweep(AppContext.BaseDirectory);
        Task.Run(() =>
        {
            try { var found = Book.Offers(); var hub = Book.Offers("hub").FirstOrDefault(); Soon(() => { Offers = found; newHub = App.Shipped && hub != null && Book.Newer.Compare(hub.Version, version) > 0 ? hub : null; Offline = ""; App.Wake(1); StayNew(); }); }
            catch (Exception e) when (e is HttpRequestException or IOException or System.Text.Json.JsonException or InvalidOperationException or TaskCanceledException) { Soon(() => { Offers ??= []; Offline = "The list of versions could not be loaded."; App.Wake(1); }); }
        });
    }
    static readonly System.Collections.Concurrent.ConcurrentQueue<Action> later = [];
    /// <summary>Do it on the thread that draws.</summary>
    public static void Soon(Action act) => later.Enqueue(act);

    static unsafe void Dropped()
    {
        while (later.TryDequeue(out var act)) act();
        if (System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)Native.ara_dropped()) is not { Length: > 0 } files) return;
        foreach (var f in files.Split('\n', StringSplitOptions.RemoveEmptyEntries)) if (f.EndsWith(".zip")) InstallFile(f); else AddGames(Directory.Exists(f) ? f : Path.GetDirectoryName(f)!);
    }

    // ---- the frame
    static readonly Fader light = new();
    /// <summary>The picture whose light falls on the window. A page sets it.</summary>
    static string lit = "";
    public override void Draw()
    {
        Ui.Box(Ui.Screen, Look.Ground); var r = Ui.Screen; float high = MathF.Min(r.H, 700);
        float glow = Ui.Follow(1, lit == "" ? 0 : 1, 6); light.Draw(Pictures.Light(lit), (t, a) => Ui.Image(new(0, 0, r.W, high), t, Color.White.Fade(.3f * a * glow), bottom: Color.White.Fade(0)));
        var side = r.CutLeft(224); Ui.Box(side, Color.Black.Fade(.3f)); Sidebar(side.Shrink(14, 0)); Ui.Box(new(side.Right - 1, 0, 1, side.H), Color.White.Fade(.05f));
        float wide = MathF.Min(r.W - 64, 1240); r = new(r.X + (r.W - wide) / 2, r.Y + (1 - Ease(turned)) * 10, wide, r.H);
        using (Ui.Fade(Ease(turned))) using (Ui.Group(page)) switch (page)
            {
                case Page.Home: HomePage(r); break; case Page.New: NewPage(r); break; case Page.Work: WorkPage(r); break; case Page.Explore: ExplorePage(r); break;
                case Page.Learn: LearnPage(r); break; case Page.Engines: EnginesPage(r); break; default: AgentsPage(r); break;
            }
        DrawFolders(); DrawTrouble();
        Skin.DrawMenu(); Skin.DrawAsk(); Skin.DrawToasts(Ui.Screen); Skin.DrawTip();
        if (turned < 1) App.Wake();
    }
    static float Ease(float t) => 1 - MathF.Pow(1 - t, 3);
    static Texture Mark => field ??= Texture.Load(System.IO.Path.Combine(App.Root, "icon.png"), compress: false)!;
    static void Sidebar(Rect r)
    {
        var top = r.CutTop(86); Ui.Image(new(top.X + 9, 26, 32, 32), Mark); Ui.Text("Ara Hub", new Rect(top.X + 51, 26, 120, 32), 19, Color.White, font: Font.Strong);
        if (Look.Press(r.CutTop(40, 16), "New game", "plus", page != Page.New)) Go(Page.New);
        foreach (var (to, name, icon) in places)
        {
            var row = r.CutTop(38, 2); var a = Ui.Press(Ui.Id(name + "##side"), row); if (a.Clicked) Go(to);
            float on = Ui.Follow(Ui.Id(name + "##on"), page == to ? 1 : 0, 18); var ink = Color.Mix(Color.Mix(Look.Dim, Look.Text, a.Warm), Color.White, on);
            Ui.Box(row, Color.White.Fade(.09f * on + .045f * a.Warm * (1 - on)), 10); if (a.Focused) Ui.Outline(row, Look.Text.Fade(.6f), 2, 10);
            Ui.Icon(icon, new(row.X + 12, row.Y, 18, row.H), 17, ink); Ui.Text(name, new Rect(row.X + 42, row.Y, row.W - 42, row.H), 14, ink, font: Font.Medium);
            if (to == Page.Engines && (Fresh != null || newHub != null)) Ui.Circle(new(row.Right - 16, row.Center.Y), 3.5f, Look.Blue);
        }
        // Games an agent works on stay in sight.
        var busy = Work.Busy.ToList(); if (page == Page.Work && working != "" && !busy.Any(w => w.Folder == working)) busy.Add(Work.Of(working));
        if (busy.Count > 0) { r.CutTop(14); Ui.Text("At work", new Rect(r.X + 13, r.CutTop(24).Y, 100, 18), 12, Look.Faint, font: Font.Medium); }
        foreach (var w in busy)
        {
            using var _ = Ui.Group(w.Folder); var row = r.CutTop(38, 2); var a = Ui.Press(Ui.Id("work##side"), row); if (a.Clicked) Together(w.Folder); bool on = page == Page.Work && working == w.Folder; Ui.Box(row, Color.White.Fade(on ? .09f : .045f * a.Warm), 10);
            if (w.Running) Look.Spinner(new(row.X + 21, row.Center.Y), 7, Look.Text); else Ui.Icon("sparkles", new(row.X + 12, row.Y, 18, row.H), 16, Look.Dim); Ui.Text(Look.Fit(w.Name, row.W - 54, 14), new Rect(row.X + 42, row.Y, row.W - 48, row.H), 14, on ? Color.White : Look.Dim, font: Font.Medium);
        }
        r.CutBottom(16); var foot = r.CutBottom(20);
        Ui.Circle(new(foot.X + 13, foot.Center.Y), 3, Newest == null ? Look.Warm : Look.Green); Ui.Text(Newest is { } n ? $"Ara {n.Version}" : "No engine yet", foot.Shift(24, 0), 12.5f, Look.Faint);
        if (page != Page.Engines && (newHub?.Version ?? Fresh?.Version) is { } news)
        {
            bool here = newHub != null && ready == newHub.Version; r.CutBottom(8); var card = r.CutBottom(62, 12); var a = Ui.Press(Ui.Id("fresh"), card); if (a.Clicked) { if (here) Again(); else Go(Page.Engines); }
            Ui.Box(card, Color.White.Fade(.06f + .05f * a.Warm), 12); Ui.Outline(card, Look.Line, 1, 12); Ui.Icon("sparkles", new(card.X + 13, card.Y, 18, card.H), 17, Look.Blue);
            Ui.Text(here ? $"Hub {news} is ready" : $"Ara {news} is out", card.X + 43, card.Y + 13, 13, Look.Text, font: Font.Medium); Ui.Text(here ? "Restart now" : "See what is new", card.X + 43, card.Y + 33, 12, Look.Dim);
        }
    }
    /// <summary>The title of a page and a line about it. Returns the strip beside it for buttons, and takes both off the page.</summary>
    static Rect Head(ref Rect r, string title, string about)
    {
        var head = r.CutTop(112); Look.Title(title, head.X, 32, 30); Ui.Text(about, head.X, 74, 14, Look.Dim);
        return new(head.X + 260, 34, head.W - 260, 38);
    }
    /// <summary>A wide picture with something written on it, and buttons below that.</summary>
    static void Hero(Rect r, Texture? picture, string kicker, string title, string about, Fader fade, Action<Rect> buttons)
    {
        const float radius = 18; var a = Ui.Press(Ui.Id("hero"), r, false); Ui.Shadow(r.Shift(0, 14), Color.Black.Fade(.45f), 40, radius); Ui.Box(r, Look.Card, radius);
        fade.Draw(picture, (t, k) => Ui.Image(r, t, Color.White.Fade(k), Look.Cover(t, r, 1 + .02f * a.Warm, new(0, -.2f)), radius));
        Ui.Shade(new(r.X, r.Y, r.W * .62f, r.H), Color.Black.Fade(.4f), Color.Black.Fade(0), new Vector4(radius, 0, 0, radius)); Ui.Box(new(r.X, r.Y + r.H * .42f, r.W, r.H * .58f), Color.Black.Fade(0), new Vector4(0, 0, radius, radius), Color.Black.Fade(.7f)); Ui.Outline(r, Color.White.Fade(.09f), 1, radius);
        var t = r.Shrink(34, 30); var row = t.CutBottom(40, 20);
        float w = MathF.Min(t.W, 620), h = about == "" ? 0 : Ui.ParagraphHeight(about, w, 14.5f, leading: 1.5f); if (h > 0) Ui.Paragraph(about, new(t.X, t.Bottom - h, w, h), 14.5f, Look.Text.Fade(.78f), leading: 1.5f); t.H -= h + (h > 0 ? 10 : 0);
        Look.Title(title, t.X, t.Bottom - 50, 42, Color.White); if (kicker != "") Ui.Text(kicker, t.X + 1, t.Bottom - 76, 13.5f, Look.Text.Fade(.72f), font: Font.Medium);
        buttons(row);
    }
    /// <summary>A page that scrolls. Shadows may reach over its edges.</summary>
    static Ui.Scroller Rolling(Rect r, string name, float height, out Rect c) { const float edge = 32; var s = Ui.Scroll(new(r.X - edge, r.Y, r.W + edge * 2, r.H), name, height, out c); c.X = r.X; c.W = r.W; return s; }
    /// <summary>Cells with a wide picture and some text below, as many beside each other as fit. Returns how high they are together.</summary>
    static float Grid(Rect r, int count, float least, float text, Action<int, Rect>? cell)
    {
        const float gap = 20; int across = Math.Max(1, (int)((r.W + gap) / (least + gap))); float w = (r.W - gap * (across - 1)) / across, h = w * 9 / 16 + text;
        for (int i = 0; i < count && cell != null; ++i) { var at = new Rect(r.X + i % across * (w + gap), r.Y + i / across * (h + gap), w, h); if (at.Bottom > -40 && at.Y < Ui.Height + 40) using (Ui.Group(i)) cell(i, at); }
        return (count + across - 1) / across * (h + gap);
    }
    static unsafe void Copy(string text) { Native.ara_clipboard_set(text); Skin.Say("Copied", "copy"); }
}
