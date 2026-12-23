/// <summary>The page with the engines of this computer, newer ones, and what they need.</summary>
sealed partial class Hub
{
    static void EnginesPage(Rect r)
    {
        lit = ""; var strip = Head(ref r, "Engines", "Versions live beside each other. A game stays with the one it was made with until you move it.");
        if (Look.Right(ref strip, "From a file", "file-archive")) Skin.Say("Drop the archive of an engine on this window", "file-archive", Look.Warm, 5);
        if (Look.Right(ref strip, "Look again", "refresh-cw")) { Offers = null; Refresh(true); }
        var more = (Offers ?? []).Where(o => !Engines.Any(e => e.Ours && e.Version == o.Version)).ToList(); var getting = Job.Of("engine"); var updating = Job.Of("hub");
        float notes = more.Sum(o => 88 + (o == more[0] ? Notes(o.Notes, r.W - 40) + 4 : 0) + 10);
        using (Rolling(r, "engines", 40 + Engines.Count * 90 + 60 + MathF.Max(60, notes) + (newHub != null ? 130 : 0) + 190, out var c))
        {
             void Heading(string text) => Look.Heading(text, c.X, c.CutTop(38).Y + 4);
            if (newHub is { } hub)
            {
                Heading("The Hub"); var row = Row(ref c, "sparkles", Look.Blue, $"Version {hub.Version} is out", updating == null ? $"This is {version}. The Hub starts again by itself when it is there." : updating.Last);
                if (updating != null) Look.Spinner(new(row.Right - 14, row.Center.Y), 12, Look.Text, updating.Share); else if (Look.Press(row.CutRight(112).Middle(112, 38), "Update", "", true)) Update(hub);
                c.CutTop(20);
            }
            Heading("On this computer");
            if (Engines.Count == 0) Ui.Text("None yet. Download one below.", c.CutTop(44, 10), 14, Look.Dim);
            foreach (var e in Engines)
            {
                int used = Games.Count(g => g.Version == e.Version); var row = Row(ref c, "box", e == Newest ? Look.Text : Look.Faint, $"Ara {e.Version}", (e.Ours ? "" : "Your own copy of the source   ") + Look.Fit(Look.Short(e.Root), r.W - 460, 13)); using var _ = Ui.Group(e.Root);
                if (Skin.Tool(row.CutRight(36, 6).Middle(36, 36), e.Ours ? "trash-2" : "x", e.Ours ? "Delete this version" : "Take it off the list", size: 16)) Drop(e);
                if (Skin.Tool(row.CutRight(36, 14).Middle(36, 36), "folder-open", "Show the folder", size: 16)) Files.Outside(e.Root);
                if (used > 0) Look.Chip(row.Right - Ui.Measure(used == 1 ? "1 game" : $"{used} games", 11.5f, Font.Medium) - 16, row.Center.Y - 10, used == 1 ? "1 game" : $"{used} games");
            }
            c.CutTop(20); Heading("To download");
            if (getting != null)
            {
                var row = Row(ref c, "download", Look.Text, getting.Title, getting.Last); var bar = new Rect(row.X, row.Center.Y - 3, row.W, 6); Ui.Box(bar, Look.Theme.Track, 3); if (getting.Share > 0) Ui.Box(new(bar.X, bar.Y, bar.W * getting.Share, bar.H), Look.Text, 3); App.Wake();
            }
            if (Offers == null) { Look.Spinner(new(c.X + 14, c.Y + 22), 9, Look.Text); Ui.Text("Looking for versions", new Rect(c.X + 36, c.Y, 300, 44), 14, Look.Dim); c.CutTop(44); }
            else if (more.Count == 0) Ui.Text(Offline != "" ? Offline + " Everything on this computer works without it." : "You have every version there is.", c.CutTop(44), 14, Look.Dim);
            foreach (var o in more)
            {
                float text = o == more[0] ? Notes(o.Notes, r.W - 60) + 4 : 0; var whole = new Rect(c.X, c.Y, c.W, 80 + text); using var _ = Ui.Group(o.Version); var row = Row(ref c, "arrow-down-to-line", Look.Dim, $"Ara {o.Version}", $"{o.Date.ToLocalTime():d MMMM yyyy}   {o.Size / 1e6:0} MB", 80 + text);
                if (Look.Press(row.CutRight(122).Middle(122, 38), "Download", "", true, getting == null)) Install(o, null);
                if (text > 0) Ui.Paragraph(Plain(o.Notes), new(whole.X + 24, whole.Y + 76, whole.W - 50, text), 13, Look.Dim);
            }
            c.CutTop(20); Heading("What it needs");
            bool here = Dotnet.Here; var sdk = Row(ref c, here ? "circle-check" : "circle-alert", here ? Look.Green : Look.Warm, "The .NET 10 SDK from Microsoft", here ? "It compiles your games   " + Look.Fit(Look.Short(Dotnet.Home), r.W - 480, 13) : "It compiles your games. About 300 MB, kept in Ara's own folder.");
            if (!here && Job.Of("dotnet") is { } job) { Ui.Text(job.Last, new Rect(sdk.X, sdk.Y, sdk.W - 40, sdk.H), 13, Look.Dim, Align.Right); Look.Spinner(new(sdk.Right - 14, sdk.Center.Y), 11, Look.Text, job.Share); } else if (!here && Look.Press(sdk.CutRight(100).Middle(100, 38), "Get it", "", true)) GetDotnet(null);
        }
    }
    static string Plain(string notes) => string.Join('\n', notes.Replace("\r", "").Split('\n').Select(l => l.TrimStart('#', ' ').Replace("**", "").Replace("`", "")).Where(l => l != "").Take(9));
    static float Notes(string notes, float width) => notes.Trim() == "" ? 0 : Ui.ParagraphHeight(Plain(notes), width, 13) + 12;
    /// <summary>A line on a card: icon, name and a remark. Returns what is left of it for buttons.</summary>
    static Rect Row(ref Rect c, string icon, Color tint, string name, string about, float height = 80)
    {
        var row = c.CutTop(height, 10); Look.Panel(row); var disc = new Rect(row.X + 18, row.Y + 19, 42, 42); Ui.Box(disc, Color.White.Fade(.06f), 12); Ui.Icon(icon, disc, 19, tint);
        Ui.Text(name, row.X + 76, row.Y + 21, 15, Look.Text, font: Font.Strong); Ui.Text(about, row.X + 76, row.Y + 44, 13, Look.Dim); return new Rect(row.X + row.W * .55f, row.Y, row.W * .45f - 20, 80);
    }
    static void Drop(Book.Installed e)
    {
        int used = Games.Count(g => g.Version == e.Version);
        if (!e.Ours) { Book.Remove(e); looked = -10; Skin.Say("Off the list. The folder is still there"); return; }
        Skin.Ask($"Delete Ara {e.Version}?", used > 0 ? $"{(used == 1 ? "One game uses" : $"{used} games use")} it and would ask for it again. The games themselves stay." : "No game uses it.", "Delete", () => Job.Start("engine", $"Deleting {e.Version}", () => Book.Remove(e), j => { looked = -10; if (j.Code != 0) Trouble("Cannot delete it", j.Text + "\nClose the editor and the games that run from it first."); else Skin.Say($"Ara {e.Version} is gone"); }), true);
    }
    /// <summary>all takes the .NET SDK along without another question.</summary>
    static void Install(Book.Offer o, Action? then, bool all = false) => Job.Start("engine", $"Ara {o.Version}", () => Book.Get(o), j => Installed(j, then, all));
    static void InstallFile(string file) { Go(Page.Engines); if (Job.Of("engine") == null) Job.Start("engine", Path.GetFileName(file), () => { using var s = File.OpenRead(file); Book.Unpack(s); }, j => Installed(j, null)); }
    static void Installed(Job j, Action? then, bool all = false)
    {
        looked = -10; Refresh(false); if (j.Code != 0) { Trouble("The engine could not be installed", j.Text); return; }
        Skin.Say($"{j.Title} is ready", "box"); if (Dotnet.Here) then?.Invoke(); else if (all) GetDotnet(then); else NeedDotnet(then ?? (() => { }));
    }
    static void GetDotnet(Action? then) => Job.Start("dotnet", "The .NET SDK", Dotnet.Fetch, j => { if (j.Code != 0) Trouble("The .NET SDK could not be downloaded", j.Text); else { Skin.Say("The .NET SDK is ready"); then?.Invoke(); } });
    static void NeedDotnet(Action then) => Skin.Ask("One more thing: the .NET SDK", "Microsoft's compiler turns the code of your games into programs. It is free, about 300 MB, and goes into Ara's own folder. Nothing else on the computer changes.", "Download", () => { Go(Page.Engines); GetDotnet(then); });
    /// <summary>Bring the new Hub into the place of this one and start it.</summary>
    static void Update(Book.Offer o) => Job.Start("hub", $"The Hub {o.Version}", () =>
    {
        var file = Path.Combine(Book.Folder, $"hub-{o.Version}.zip"); Shell.Fetch(o.Url, file, o.Digest, "Downloading");
        using (var s = File.OpenRead(file)) Book.PutHub(s, AppContext.BaseDirectory); File.Delete(file);
    }, j =>
    {
        if (j.Code != 0) { Trouble("The Hub could not be updated", j.Text); return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { WorkingDirectory = AppContext.BaseDirectory }); App.Quit();
    });
}
