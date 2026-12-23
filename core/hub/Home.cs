/// <summary>The first page: the game somebody worked on last, the others below it, and what can be done with them.</summary>
sealed partial class Hub
{
    static string search = ""; static readonly Fader heroOfHome = new();
    static void HomePage(Rect r)
    {
        if (Games.Count == 0) { Welcome(r); return; }
        var shown = Games.Where((g, i) => search == "" ? i > 0 : g.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList(); var first = Games[0]; var ideas = Games.Count < 5 && search == "" ? Examples.Where(e => e.Name != "blank").Take(Math.Clamp((int)((r.W + 20) / 250), 3, 6)).ToList() : [];
        bool alone = Games.Count == 1; // then the large picture says it all
        float tall = Math.Clamp(r.H * .47f, 330, 460), wide = r.W, grid = alone ? 0 : 52 + Grid(new(0, 0, wide, 0), shown.Count, 270, 58, null), more = ideas.Count > 0 ? 58 + Grid(new(0, 0, wide, 0), ideas.Count, 230, 52, null) : 0;
        using var _ = Rolling(r, "home", 30 + tall + 30 + grid + more + 20, out var c); c.W = wide; c.CutTop(30);
        lit = Covers.FileOf(first.Path); Latest(c.CutTop(tall, 30), first);
        void Add(Rect strip) { if (Look.Right(ref strip, "Add a folder", "folder-plus")) AddFolder(); if (Games.Count > 6) Look.Search(strip.CutRight(230, 8), "search games", ref search, "Search"); }
        if (!alone)
        {
            var part = c.CutTop(grid); var head = part.CutTop(52); Look.Heading(search == "" ? "Your games" : "Found", head.X, head.Y + 6); Add(new(head.X, head.Y, head.W, 34));
            if (shown.Count == 0 && search != "") Ui.Text("Nothing has this name.", part.X, part.Y + 4, 14, Look.Dim); Grid(part, shown.Count, 270, 58, (i, cell) => Card(cell, shown[i]));
        }
        if (ideas.Count == 0) return;
        var last = c.CutTop(58); Look.Heading("Begin with something that works", last.X, last.Y + (alone ? 8 : 16)); if (alone) Add(new(last.X, last.Y, last.W, 34));
        using (Ui.Group("ideas")) Grid(c, ideas.Count, 230, 52, (i, cell) => { var e = ideas[i]; if (Look.Tile(new(cell.X, cell.Y, cell.W, cell.H - 52), ExamplePicture(e.Name), ExampleStrip(e.Name)).Clicked) { from = e.Name; Go(Page.New); } Caption(cell, e); });
    }

    /// <summary>The newest game, large.</summary>
    static void Latest(Rect r, Book.Project g)
    {
        var job = Job.Of(g.Path); var picture = Pictures.Get(Covers.FileOf(g.Path), 1920) ?? Pictures.Invent(g.Name);
        string kicker = job is { Up: true } ? $"{job.Title} is open" : Look.Ago(g.Opened), about = job is { Up: false } ? Look.Fit(job.Last == "" ? "Compiling" : job.Last, 560, 14.5f) : Look.Short(g.Path);
        using (Ui.Group(g.Path)) Hero(r, picture, kicker, Look.Named(g.Name), about, heroOfHome, row =>
        {
            if (job is { Up: false }) { Look.Spinner(new(row.X + 16, row.Center.Y), 13, Color.White, job.Share); Ui.Text(Doing(job), new Rect(row.X + 44, row.Y, 300, row.H), 14, Color.White, font: Font.Medium); }
            else
            {
                if (Look.Left(ref row, "Open the editor", "pencil-ruler", true, job == null)) Edit(g.Path);
                if (Look.Left(ref row, "Play", "play", enabled: job == null, glass: true)) Run(g.Path, "Game", "run");
                if (Look.Left(ref row, "Ask your agent", "sparkles", glass: true)) Together(g.Path);
            }
            if (Look.Left(ref row, "##more", "ellipsis", glass: true)) GameMenu(g); if (g.Version != "") Badge(new(r.Right - 34 - Ui.Measure("Ara " + g.Version, 11.5f, Font.Medium) - 16, r.Y + 26), g, true);
        });
        if (job is { Up: true }) Ui.Circle(new(r.Right - 24, r.Bottom - 24), 4.5f, Look.Green);
    }
    static string Doing(Job j) => j.Title is "Editor" or "Game" ? "Starting" : j.Title;
    static float Badge(Vector2 at, Book.Project g, bool glass = false) { bool gone = !Engines.Any(e => e.Version == g.Version); return Look.Chip(at.X, at.Y, "Ara " + g.Version, gone ? Look.Red : default(Color?), glass); }

    static void Card(Rect cell, Book.Project g)
    {
        var frame = new Rect(cell.X, cell.Y, cell.W, cell.H - 58); var a = Look.Tile(frame, Pictures.Get(Covers.FileOf(g.Path)) ?? Pictures.Invent(g.Name)); var job = Job.Of(g.Path); bool taken = false;
        if (job is { Up: false }) { Ui.Box(frame, Color.Black.Fade(.6f), 13); Look.Spinner(frame.Center - new Vector2(0, 10), 14, Look.Text, job.Share); Ui.Text(Doing(job), new Rect(frame.X, frame.Center.Y + 14, frame.W, 20), 13, Look.Text, Align.Center, Font.Medium); }
        else if (a.Warm > .02f) using (Ui.Fade(a.Warm))
            {
                var at = new Vector2(frame.Right - 30, frame.Bottom - 30); if (job == null) { if (Look.Round(at, 18, "play", "Play", true)) { Run(g.Path, "Game", "run"); taken = true; } at.X -= 44; }
                if (Look.Round(at, 18, "ellipsis", "More")) { GameMenu(g); taken = true; }
                taken |= Vector2.Distance(Ui.Mouse, at) < 20 || Vector2.Distance(Ui.Mouse, at + new Vector2(44, 0)) < 20;
            }
        if (a.RightClicked) GameMenu(g); if (a.Clicked && !taken && job == null) Edit(g.Path);
        Ui.Text(Look.Named(g.Name), new Rect(cell.X + 2, frame.Bottom + 9, cell.W - 4, 20), 14.5f, Look.Text, font: Font.Strong);
        var line = job == null ? Look.Ago(g.Opened) : job.Up ? $"{job.Title} is open" : Look.Fit(job.Last == "" ? "Compiling" : job.Last, cell.W - 10, 12.5f); float x = cell.X + 2; if (job is { Up: true }) { Ui.Circle(new(x + 4, frame.Bottom + 41), 3.5f, Look.Green); x += 14; }
        Ui.Text(line, x, frame.Bottom + 32, 12.5f, Look.Dim); if (g.Version != "" && job == null && (g.Version != Newest?.Version)) Badge(new(x + Ui.Measure(line, 12.5f) + 10, frame.Bottom + 30), g);
    }
    static void GameMenu(Book.Project g)
    {
        var items = new List<Skin.Item>
        {
            new("Open in the editor", "pencil-ruler", Do: () => Edit(g.Path)), new("Play", "play", Do: () => Run(g.Path, "Game", "run")), new("Ask your agent", "sparkles", Do: () => Together(g.Path)), Skin.Item.Break,
            new("Make a package for Windows", "package", Do: () => Package(g, "windows")), new("Make a package for Linux", "package", Do: () => Package(g, "linux")), new("Take a new picture", "camera", Do: () => Covers.Take(g.Path, true)), Skin.Item.Break,
            new("Show the folder", "folder-open", Do: () => Files.Outside(g.Path)), new("Copy the path", "copy", Do: () => Copy(g.Path))
        };
        if (g.Version != "") foreach (var e in Engines.Where(e => e.Version != g.Version).Take(4)) items.Add(new($"Move to Ara {e.Version}", "arrow-right-left", Do: () => Skin.Ask($"Move {g.Name} to Ara {e.Version}?", $"It was made with {g.Version}. If parts of the code no longer fit you will see which. Keep a copy, or have it in Git, to be able to go back.", "Move", () => Command(g.Path, "Moving", e, ["upgrade", g.Path], j => Skin.Say($"{g.Name} is on Ara {e.Version}")))));
        items.AddRange([Skin.Item.Break, new("Take off this list", "x", Do: () => { Book.Forget(g.Path); Refresh(false); looked = -10; Skin.Say($"{g.Name} is off the list. Its folder is still there"); })]);
        Skin.Menu(items);
    }

    // ---- what the buttons do
    static Book.Installed? EngineFor(string folder)
    {
        var version = Book.VersionOf(folder); if (version == "") return Newest;
        return Engines.Find(e => e.Version == version);
    }
    static void Command(string folder, string title, Book.Installed? engine, string[] args, Action<Job>? then = null)
    {
        if (Job.Of(folder) is { Up: false }) return; // one thing at a time
        if (engine == null) { Missing(folder); return; }
        if (!Dotnet.Here) { NeedDotnet(() => Command(folder, title, engine, args, then)); return; }
        Job.Start(folder, title, engine, args, j => { if (j.Code != 0) Trouble($"{Look.Named(Path.GetFileName(folder))} {(j.Text.Contains("error CS") ? "does not compile" : title is "Game" or "Editor" ? "stopped with an error" : $"could not be finished: {title.ToLowerInvariant()}")}", j.Text, folder); else then?.Invoke(j); });
    }
    static void Missing(string folder)
    {
        var version = Book.VersionOf(folder);
        if (Newest == null) { Go(Page.Engines); Skin.Say("Get an engine first", "box", Look.Warm); return; }
        if (Offers?.Find(o => o.Version == version) is { } o) Skin.Ask($"This game needs Ara {version}", "It can be downloaded now and lives beside the other versions.", "Download", () => Install(o, () => Edit(folder)));
        else Skin.Ask($"This game needs Ara {version}", $"That version is not on this computer and cannot be downloaded. You can move the game to {Newest.Version} instead.", $"Move to {Newest.Version}", () => Command(folder, "Moving", Newest, ["upgrade", folder], _ => Edit(folder)));
    }
    public static void Edit(string folder) => Run(folder, "Editor", "edit");
    static void Run(string folder, string title, string how) { if (Newest?.Root is { } root && !folder.StartsWith(root)) Book.Remember(folder); looked = -10; Command(folder, title, EngineFor(folder), [how, folder], _ => Covers.Take(folder)); }
    static void Package(Book.Project g, string system) => Command(g.Path, "Packing", EngineFor(g.Path), ["pack", g.Path, "--for", system], j => { Skin.Say($"{g.Name} for {(system == "windows" ? "Windows" : "Linux")} is ready", "package", seconds: 6); Files.Outside(Path.Combine(g.Path, ".ara", "pack")); });
    static void AddFolder() => ChooseFolder("Add a game", "Choose the folder of a game, or one with several of them in it.", null, AddGames, needsGame: true);
    static void AddGames(string folder)
    {
        var found = Book.IsGame(folder) ? [folder] : Directory.Exists(folder) ? Directory.GetDirectories(folder).Where(Book.IsGame).ToArray() : [];
        found = [.. found.Where(f => File.ReadAllText(Directory.EnumerateFiles(f, "*.csproj").First()) is var t && (t.Contains("Game.props") || t.Contains("engine.props")))];
        foreach (var f in found) Book.Remember(f);
        looked = -10; if (found.Length == 0) { Skin.Say("There is no game of Ara in that folder", "triangle-alert", Look.Warm); return; }
        Skin.Say(found.Length == 1 ? $"{Path.GetFileName(found[0])} is on the list" : $"{found.Length} games are on the list"); Go(Page.Home);
    }

    // ---- when there is nothing yet
    static readonly Fader opening = new();
    static void Welcome(Rect r)
    {
        if (Newest == null) { NoEngine(r); return; }
        var all = Examples.Where(e => e.Name is not ("blank" or "start")).ToList(); var frame = new Rect(r.X, r.Y + 30, r.W, r.H - 60); int at = all.Count == 0 ? 0 : (int)(App.Clock / 6) % all.Count; if (all.Count > 1) App.Wake(.3f);
        var file = all.Count > 0 ? ExampleFile(all[at].Name) : ""; lit = file;
        Hero(frame, file == "" ? Pictures.Invent("Ara") : Pictures.Get(file, 1920), "", "Make a world", "Begin with an example that already runs and change it while it plays, or with an empty place. Your games, their engines and everything to learn are in here.", opening, row =>
        {
            if (Look.Left(ref row, "New game", "plus", true)) Go(Page.New); if (Look.Left(ref row, "See the examples", "compass", glass: true)) Go(Page.Explore); if (Look.Left(ref row, "I have a game already", "folder-open", glass: true)) AddFolder();
        });
        if (all.Count > 0) { var name = $"{all[at].Title}, one of the examples"; Ui.Text(name, frame.Right - 34 - Ui.Measure(name, 12.5f), frame.Bottom - 48, 12.5f, Look.Text.Fade(.6f)); }
    }
}

/// <summary>The picture of a game: one the Hub took, or the one an example comes with.</summary>
static class Covers
{
    public static string FileOf(string folder)
    {
        var own = Path.Combine(folder, ".ara", "cover.jpg"); if (File.Exists(own)) return own;
        return Path.GetFullPath(Path.Combine(folder, "..", "..", "docs", "pictures", Path.GetFileName(folder) + ".jpg"));
    }
    /// <summary>Let the game draw itself. Without force only when it has no picture yet or its code changed since.</summary>
    public static void Take(string folder, bool force = false)
    {
        var file = FileOf(folder);
        if (!force && File.Exists(file) && File.GetLastWriteTimeUtc(file) is var at && (!file.Contains(".ara") || !Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories).Any(f => Path.GetExtension(f) is ".cs" or ".scene" && !f.Contains(".ara") && File.GetLastWriteTimeUtc(f) > at))) return;
        if (Book.VersionOf(folder) is var v && (v == "" ? Hub.Newest : Hub.Engines.Find(e => e.Version == v)) is not { } engine || !Dotnet.Here || Job.Of(folder) != null) return;
        Job.Start(folder, "Taking a picture", engine, ["shot", folder, Path.Combine(folder, ".ara", "cover.jpg"), "--at", "2", "--size", "1600x900", "--bare"], j => { if (j.Code != 0 && force) Hub.Trouble($"No picture of {Path.GetFileName(folder)}", j.Text); });
    }
}
