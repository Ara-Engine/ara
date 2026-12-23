/// <summary>The page that makes a new game, and the windows that ask or tell something.</summary>
sealed partial class Hub
{
    static string from = "start", title = "My Game", place = ""; static int engine; static string problem = ""; static readonly Fader heroOfNew = new();
    static string Place { get => place != "" ? place : place = Games.Where(g => !Engines.Any(e => g.Path.StartsWith(e.Root))).Select(g => Path.GetDirectoryName(g.Path)!).FirstOrDefault() ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games"); set => place = value; }
    static void NewPage(Rect r)
    {
        if (Newest == null) { NoEngine(r); return; }
        r.Y += 30; r.H -= 30; var form = r.CutRight(324, 24); var chosen = Examples.Find(e => e.Name == from) ?? Examples[0]; lit = ExampleFile(chosen.Name);
        float tall = Math.Clamp(r.H * .5f, 300, 460), wide = r.W, grid = Grid(new(0, 0, wide, 0), Examples.Count, 150, 32, null);
        using (Ui.Scroll(new(r.X, r.Y, r.W + 14, r.H), "templates", tall + 26 + 40 + grid + 20, out var c))
        {
            c.W = wide; Hero(c.CutTop(tall, 26), ExamplePicture(chosen.Name, 1920), "Begin with", chosen.Title, "", heroOfNew, row => Ui.Paragraph(chosen.About, new(row.X, row.Y - 12, MathF.Min(row.W, 560), 60), 14, Look.Text.Fade(.78f), leading: 1.5f));
            Look.Heading("Or with one of these", c.X, c.CutTop(40).Y + 2);
            Grid(c, Examples.Count, 150, 32, (i, cell) => { var e = Examples[i]; if (Look.Tile(new(cell.X, cell.Y, cell.W, cell.H - 32), ExamplePicture(e.Name), ExampleStrip(e.Name), e.Name == from, 11).Clicked) { from = e.Name; Ui.Reveal("templates", 0, 1, 1); } Ui.Text(e.Title, cell.X + 2, cell.Bottom - 26, 13, e.Name == from ? Look.Text : Look.Dim, font: Font.Medium); });
        }

        var whole = form; float upper = 350 + (Engines.Count > 1 ? 72 : 0); Look.Panel(new(form.X, form.Y, form.W, upper), 18); form = form.Shrink(24, 24); Look.Title("New game", form.X, form.CutTop(44).Y - 2, 22);
        void Label(string text) => Ui.Text(text, form.CutTop(24), 13, Look.Dim, font: Font.Medium);
        Label("Name"); var box = form.CutTop(40, 18); Look.Field(box); Ui.Field(box, "game name", ref title, "My Game", true);
        Label("Folder"); var line = form.CutTop(40, 8); Look.Field(line); if (Skin.Tool(line.CutRight(40), "folder-open", "Choose a folder")) ChooseFolder("Where should the game live?", "A folder with the name of the game is made in it.", Place, f => Place = f); var where = Place; if (Ui.Field(line, "game folder", ref where, "", true)) Place = where;
        var name = title.Trim(); var target = name == "" ? "" : Path.Combine(Place, name);
        problem = name == "" ? "Give it a name." : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['"', '<', '>', ':', '|', '?', '*', '\\', '&']) >= 0 ? "The name is also the name of a folder, so it cannot have these characters." : !Path.IsPathRooted(Place) ? "The folder needs a full path." : Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() ? "There already is a folder with this name." : "";
        Ui.Paragraph(problem != "" ? problem : "Goes to " + Look.Fit(Look.Short(target), form.W - 54, 12.5f), form.CutTop(38, 8), 12.5f, problem != "" ? Look.Red : Look.Faint);
        if (Engines.Count > 1) { Label("Engine"); engine = Math.Min(engine, Engines.Count - 1); var pick = form.CutTop(38, 10); Ui.Choice(pick, "##engine", ref engine, [.. Engines.Select(e => $"Ara {e.Version}{(e.Ours ? "" : ", " + Look.Fit(Look.Short(e.Root), 130, 13.5f))}")]); } else engine = 0;
        var busy = Job.Of(target);
        if (Look.Press(form.CutTop(44, 14), busy != null ? "Making it" : "Create", busy != null ? "" : "sparkles", true, problem == "" && busy == null)) Create(target, chosen.Name, Engines[engine]);
        Describe(new(whole.X, whole.Y + upper + 16, whole.W, Math.Clamp(whole.H - upper - 40, 190, 300)), agent => Create(target, chosen.Name, Engines[engine], () => { var w = Work.Of(target); w.Ask(Work.Begin(idea.Trim(), chosen.Name), agent, Engines[engine], idea.Trim()); idea = ""; Together(target); }));
    }
    static void Create(string target, string from, Book.Installed made, Action? then = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Command(target, "Copying", made, ["new", target, "--from", from], _ =>
        {
            var picture = Path.Combine(made.Root, "docs", "pictures", from + ".jpg"); if (File.Exists(picture)) { Directory.CreateDirectory(Path.Combine(target, ".ara")); File.Copy(picture, Path.Combine(target, ".ara", "cover.jpg"), true); }
            looked = -10; Refresh(false); title = "My Game"; if (then != null) then(); else { Go(Page.Home); Edit(target); }
        });
    }

    // ---- choosing a folder, the same way on every system
    static (string title, string about, Action<string> then, bool game)? choosing; static string at = ""; static List<(string name, bool game)> inside = []; static string listed = "";
    static void ChooseFolder(string title, string about, string? start, Action<string> then, bool needsGame = false)
    {
        choosing = (title, about, then, needsGame); at = start != null && Directory.Exists(start) ? start : Games.Count > 0 && Path.GetDirectoryName(Games[0].Path) is { } p && Directory.Exists(p) ? p : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); listed = "";
    }
    static void DrawFolders()
    {
        if (choosing is not { } c) return;
        if (listed != at)
        {
            listed = at;
            try { inside = [.. new DirectoryInfo(at).EnumerateDirectories().Where(d => (d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && !d.Name.StartsWith('.')).OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Select(d => { bool game = false; try { game = Book.IsGame(d.FullName); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } return (d.Name, game); })]; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { inside = []; }
        }
        var r = Window("folders", 620, 500); Ui.Text(c.title, r.CutTop(28, 6), 20, Look.Text, font: Font.Strong); Ui.Paragraph(c.about, r.CutTop(26, 8), 13, Look.Dim);
        var bar = r.CutTop(32, 10); if (Skin.Tool(bar.CutLeft(32, 6), "arrow-up", "Up one folder", enabled: Path.GetDirectoryName(at) != null)) at = Path.GetDirectoryName(at)!; if (Skin.Tool(bar.CutLeft(32, 6), "house", "Your own folder")) at = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows()) foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady).Take(5)) if (Skin.Flat(bar.CutLeft(38, 4), d.Name[..2])) at = d.Name;
        var typed = at; if (Ui.Field(bar, "folder path", ref typed) && Directory.Exists(typed)) at = Path.GetFullPath(typed);
        var foot = r.CutBottom(38); r.CutBottom(12); Look.Field(r); r = r.Shrink(5);
        using (Ui.Scroll(r, "folders " + at, inside.Count * 30, out var list))
            foreach (var (name, game) in inside)
            {
                var row = list.CutTop(30); if (row.Bottom < r.Y || row.Y > r.Bottom) continue; var a = Ui.Press(Ui.Id("in " + name), row); if (a.Warm > 0) Ui.Box(row, Color.White.Fade(.07f * a.Warm), 5);
                Ui.Icon(game ? "gamepad-2" : "folder", new(row.X + 8, row.Y, 18, row.H), 15, game ? Look.Blue : Look.Dim); Ui.Text(name, new Rect(row.X + 34, row.Y, row.W - 110, row.H), 13, Look.Text); if (game) Ui.Text(Games.Any(g => g.Path == Path.Combine(at, name)) ? "in your list" : "game", new Rect(row.X, row.Y, row.W - 12, row.H), 12, Look.Blue, Align.Right);
                if (a.Clicked) at = Path.Combine(at, name);
            }
        if (inside.Count == 0) Ui.Text("No folders in here", r, 13, Look.Faint, Align.Center);
        bool fits = !c.game || Book.IsGame(at) || inside.Any(i => i.game);
        if (Look.Right(ref foot, c.game ? Book.IsGame(at) ? "Add this game" : inside.Count(i => i.game) is var n and > 1 ? $"Add all {n} games" : "Add the game in here" : "Choose this folder", strong: true, enabled: fits)) { choosing = null; c.then(at); }
        if (Look.Right(ref foot, "Cancel") || Input.Pressed(Key.Escape)) choosing = null;
        if (!c.game && Skin.Flat(foot.CutLeft(130), "New folder", "folder-plus")) Skin.AskText("Name of the new folder", "Games", "Make it", name => { try { at = Directory.CreateDirectory(Path.Combine(at, name)).FullName; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Skin.Say(e.Message, "triangle-alert", Look.Warm); } });
    }
    /// <summary>A window over the page. Everything behind it waits.</summary>
    static Rect Window(string name, float w, float h)
    {
        Ui.Box(Ui.Screen, Color.Black.Fade(.55f)); Ui.Press(Ui.Id(name + " shade"), Ui.Screen, false); var r = Ui.Screen.Middle(MathF.Min(w, Ui.Width - 60), MathF.Min(h, Ui.Height - 60));
        Ui.Shadow(r.Shift(0, 14), Color.Black.Fade(.6f), 50, 18); Ui.Box(r, "#1a1a1e", 18); Ui.Outline(r, "#ffffff18", 1, 18); return r.Shrink(26, 24);
    }

    // ---- when something went wrong
    static (string title, string text, string folder)? trouble;
    /// <summary>With the folder of a game an agent can be asked to repair it.</summary>
    public static void Trouble(string title, string text, string folder = "") { trouble = (title, text.Trim(), folder); App.Wake(1); }
    static void DrawTrouble()
    {
        if (trouble is not { } t) return;
        float high = Ui.ParagraphHeight(t.text, 660, 12.5f, Font.Mono) + 24; var r = Window("trouble", 760, 140 + Math.Clamp(high, 90, 380)); var head = r.CutTop(28, 12); Ui.Icon("triangle-alert", head.CutLeft(24, 8), 19, Look.Red); Ui.Text(t.title, head, 18, Look.Text, font: Font.Strong);
        var foot = r.CutBottom(38); r.CutBottom(14); Look.Field(r);
        using (Ui.Scroll(r.Shrink(6), "trouble text", Ui.ParagraphHeight(t.text, r.W - 40, 12.5f, Font.Mono) + 16, out var c)) Ui.Paragraph(t.text, c.Shrink(8, 6), 12.5f, "#d7dbe0", font: Font.Mono);
        if (Look.Right(ref foot, "Close", strong: true) || Input.Pressed(Key.Escape)) trouble = null; if (Look.Right(ref foot, "Copy", "copy")) Copy(t.text);
        if (t.folder != "" && Makers is [var maker, ..] && EngineFor(t.folder) is { } e && Work.Of(t.folder) is { Running: false } w && Look.Left(ref foot, $"Let {maker.Name} fix it", "sparkles"))
        {
            trouble = null; w.Ask($"This went wrong with the game in the current folder:\n\n{t.text[^Math.Min(t.text.Length, 6000)..]}\n\nFind the cause, repair it, and check that the game builds, starts and still looks right.", maker.Program, e, "Repair what is wrong"); Together(t.folder);
        }
    }
}
