/// <summary>The examples: what each of them is, and a way into it.</summary>
sealed partial class Hub
{
    sealed record Example(string Name, string Title, string Kind, string About);
    static string examplesOf = ""; static List<Example> examples = [];
    /// <summary>What the newest engine brings, the simplest first. The first comment in Game.cs says what it is.</summary>
    static List<Example> Examples
    {
        get
        {
            if (Newest is not { } e) return []; if (examplesOf == e.Root) return examples;
            examplesOf = e.Root; string[] first = ["start", "blank"]; var games = Path.Combine(e.Root, "games");
            return examples = Directory.Exists(games) ? [.. Directory.GetDirectories(games).Where(d => File.Exists(Path.Combine(d, "Game.cs"))).Select(d => Path.GetFileName(d)).OrderBy(n => Array.IndexOf(first, n) is >= 0 and var i ? i : 9).ThenBy(n => n).Select(n =>
                new Example(n, n switch { "blank" => "Empty world", "start" => "First steps", _ => Look.Named(n) }, Kinds.GetValueOrDefault(n, ""), File.ReadLines(Path.Combine(games, n, "Game.cs")).FirstOrDefault(l => l.Trim() != "") is { } l && l.StartsWith("//") ? l[2..].Trim() : ""))] : [];
        }
    }
    static readonly Dictionary<string, string> Kinds = new() { ["start"] = "Third person", ["blank"] = "Ground and sky", ["bastion"] = "Tower defence", ["works"] = "Factory building", ["breach"] = "First-person shooter", ["coast"] = "Racing", ["splash"] = "Multiplayer party game", ["void"] = "Space combat", ["wilds"] = "Open world", ["ember"] = "Sword fights", ["burrow"] = "Digging and caves", ["museum"] = "First-person horror", ["foundry"] = "Molten iron and steam", ["lantern"] = "2D platformer" };
    /// <summary>Title and kind below a picture.</summary>
    static void Caption(Rect cell, Example e, bool chosen = false) { Ui.Text(e.Title, cell.X + 2, cell.Bottom - 43, 14, Look.Text, font: Font.Medium); Ui.Text(e.Kind, cell.X + 2, cell.Bottom - 23, 12.5f, chosen ? Look.Text : Look.Dim); }
    static string ExampleFile(string name, string end = ".jpg") => Newest is { } e && Path.Combine(e.Root, "docs", "pictures", name + end) is var file && File.Exists(file) ? file : Path.Combine(own, name + end);
    static Texture? ExamplePicture(string name, int side = 720) => Pictures.Get(ExampleFile(name), side) ?? (File.Exists(ExampleFile(name)) ? null : Pictures.Invent(name));
    static string ExampleStrip(string name) => ExampleFile(name, ".strip.jpg") is var f && File.Exists(f) ? f : "";
    /// <summary>Pictures of the examples that the Hub itself brings, for as long as there is no engine.</summary>
    static readonly string own = new[] { Path.Combine(App.Root, "Assets", "Pictures"), Path.GetFullPath(Path.Combine(App.Root, "..", "..", "docs", "pictures")) }.FirstOrDefault(Directory.Exists) ?? "";
    static readonly Fader first = new();
    /// <summary>What every page is before there is an engine: one press gets everything.</summary>
    static void NoEngine(Rect r)
    {
        string[] all = [.. Kinds.Keys.Where(n => n is not ("blank" or "start") && File.Exists(Path.Combine(own, n + ".jpg")))]; var frame = new Rect(r.X, r.Y + 30, r.W, r.H - 60);
        var name = all.Length == 0 ? "" : all[(int)(App.Clock / 6) % all.Length]; if (all.Length > 1) App.Wake(.3f); lit = name == "" ? "" : Path.Combine(own, name + ".jpg");
        var offer = Offers?.FirstOrDefault(); var job = Job.Of("engine") ?? Job.Of("dotnet"); string more = Dotnet.Here ? "" : " Microsoft's .NET SDK comes with it, about 300 MB.";
        Hero(frame, name == "" ? Pictures.Invent("Ara") : Pictures.Get(lit, 1920), "", "Make a world", "Land, sky, light, physics, people, sound and an editor in one engine, for you and for your AI agent." + (offer != null && job == null ? $" It takes {offer.Size / 1e6:0} MB and goes into a folder of its own.{more}" : ""), first, row =>
        {
            void Wait(string text, float share)
            {
                Look.Spinner(new(row.X + 16, row.Center.Y), 13, Color.White, share); Ui.Text(text, new Rect(row.X + 44, row.Y, row.W - 60, row.H), 14, Color.White, font: Font.Medium); App.Wake();
            }
            if (job != null) Wait($"{job.Title}   {job.Last}", job.Share);
            else if (Offers == null) Wait("Looking for the newest engine", -1);
            else if (offer != null) { if (Look.Left(ref row, $"Get Ara {offer.Version}", "arrow-down-to-line", true)) Install(offer, null, true); }
            else { if (Look.Left(ref row, "Look again", "refresh-cw", true)) { Offers = null; Refresh(true); } Ui.Text(Offline != "" ? Offline : "There is no engine to download yet. Drop the archive of one on this window.", new Rect(row.X + 10, row.Y, row.W - 10, row.H), 14, Look.Text.Fade(.8f)); }
        });
        if (name != "") { var said = $"{Look.Named(name)}, one of the examples"; Ui.Text(said, frame.Right - 34 - Ui.Measure(said, 12.5f), frame.Bottom - 48, 12.5f, Look.Text.Fade(.6f)); }
    }

    static string seen = ""; static readonly Fader heroOfExplore = new();
    static void ExplorePage(Rect r)
    {
        if (Newest == null) { NoEngine(r); return; }
        var list = Examples.Where(e => e.Name != "blank").ToList(); if (list.Count == 0) return; var e = list.Find(x => x.Name == seen) ?? list.Find(x => x.Name == "wilds") ?? list[0]; seen = e.Name; lit = ExampleFile(e.Name);
        float tall = Math.Clamp(r.H * .56f, 380, 560), wide = r.W, grid = Grid(new(0, 0, wide, 0), list.Count, 220, 52, null); var folder = Path.Combine(Newest.Root, "games", e.Name); var job = Job.Of(folder);
        using var _ = Rolling(r, "explore", 30 + tall + 34 + 44 + grid + 20, out var c); c.W = wide; c.CutTop(30);
        Hero(c.CutTop(tall, 34), ExamplePicture(e.Name, 1920), job is { Up: true } ? "Running" : e.Kind, e.Title, e.About, heroOfExplore, row =>
        {
            if (job is { Up: false }) { Look.Spinner(new(row.X + 16, row.Center.Y), 13, Color.White); Ui.Text("Starting. The first time takes longer", new Rect(row.X + 44, row.Y, 340, row.H), 14, Color.White, font: Font.Medium); return; }
            if (Look.Left(ref row, "Play", "play", true, job == null)) Command(folder, "Game", Newest, ["run", folder]);
            if (Look.Left(ref row, "Make a game from it", "copy-plus", glass: true)) { from = e.Name; Go(Page.New); }
            if (Look.Left(ref row, "Open in the editor", "pencil-ruler", enabled: job == null, glass: true)) Command(folder, "Editor", Newest, ["edit", folder]);
            if (Look.Left(ref row, "##code", "folder-code", glass: true)) Files.Outside(folder);
        });
        Look.Heading("Examples", c.X, c.CutTop(44).Y + 4);
        Grid(c, list.Count, 220, 52, (i, cell) =>
        {
            var x = list[i]; if (Look.Tile(new(cell.X, cell.Y, cell.W, cell.H - 52), ExamplePicture(x.Name), ExampleStrip(x.Name), x.Name == seen).Clicked) { seen = x.Name; Ui.Reveal("explore", 0, 1, 1); }
            Caption(cell, x, x.Name == seen);
        });
    }
}
