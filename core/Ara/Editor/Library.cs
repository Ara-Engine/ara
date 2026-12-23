using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
namespace Ara.Editor;

/// <summary>Free models and scanned surfaces to look through and put into the scene: everything "ara find" knows. Fetching one is the work of "ara get", which also keeps where it came from.</summary>
static class Library
{
    /// <summary>One model or surface on offer, as "ara find --json" writes it.</summary>
    public sealed record Offer(string Name, string Title, string Kind, string About, string Size, long Triangles, string Picture, long Fame, string Words)
    {
        /// <summary>Where the game has it, or empty.</summary>
        public string Here => new[] { $"Models/{Name}/{Name}.gltf", $"Models/{Name}.glb", $"engine/models/{Name}.glb", $"Surfaces/{Name}.mat" }.FirstOrDefault(Assets.Exists) ?? "";
    }
    static List<Offer>? all; static string trouble = "", search = "", kind = ""; static bool asked; static List<Offer> shown = []; static (string, string, int) shownFor;
    static readonly HashSet<string> coming = []; static readonly ConcurrentQueue<Action> done = [];
    static readonly (string name, string label)[] kinds = [("", "Everything"), ("thing", "Things"), ("person", "People"), ("animal", "Animals"), ("surface", "Surfaces")];

    /// <summary>So many triangles are for close-ups in films, not for a game with a hundred things in it.</summary>
    const long Heavy = 700_000;
    static string Tool { get { var root = Path.GetFullPath(Path.Combine(App.EngineRoot, "..", "..", "..")); return new[] { OperatingSystem.IsWindows() ? "ara.exe" : "ara", "ara.cmd" }.Select(n => Path.Combine(root, n)).FirstOrDefault(File.Exists) ?? ""; } }
    static (int code, string text) Ask(params string[] args)
    {
        if (Tool == "") return (1, "The command line \"ara\" is not beside this engine.");
        var info = new ProcessStartInfo(Tool) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 }; foreach (var a in args) info.ArgumentList.Add(a);
        try { using var p = Process.Start(info)!; var wrong = p.StandardError.ReadToEndAsync(); var text = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return (p.ExitCode, p.ExitCode == 0 ? text : wrong.Result + text); }
        catch (System.ComponentModel.Win32Exception e) { return (1, e.Message); }
    }
    /// <summary>What finished in the background. Called once per picture.</summary>
    public static void Run() { while (done.TryDequeue(out var act)) act(); }
    static void Load()
    {
        if (asked) return; asked = true; trouble = "";
        Task.Run(() => { var (code, text) = Ask("find", "--json"); List<Offer>? list = null; if (code == 0) try { list = JsonSerializer.Deserialize<List<Offer>>(text); } catch (JsonException e) { text = e.Message; } done.Enqueue(() => { all = list; trouble = list == null ? text.Trim() : ""; }); });
    }

    /// <summary>Fetch it if the game does not have it yet, and put it at a place, or in the middle of the view. A surface goes onto the thing given, or onto what is selected.</summary>
    public static void Take(Offer o, Vector3? at = null, Node? on = null)
    {
        if (o.Kind == "surface")
        {
            Node[] things = on != null ? [on] : [.. Studio.Selected];
            Bring(o, path =>
            {
                Func<object?>[] views = [.. things.Where(n => n.Alive).Select(n => n.Get<MeshView>()).OfType<MeshView>().Select(History.Find)];
                if (views.Length == 0 || Material.Load(path) is not { } m) Skin.Say($"{o.Title} is in the folder Surfaces. Drag it onto something", "layers", Skin.Dim);
                else History.Set($"material of {(things.Length == 1 ? things[0].Name : $"{views.Length} things")}", Property.Of(typeof(MeshView)).First(p => p.Name == "Material"), views, m);
            });
            return;
        }
        void Place(string path) { if (Files.Instance(path) is not { } n) { Skin.Say($"{o.Title} cannot be loaded", "triangle-alert", Skin.Warm); return; } n.Position += at ?? Stage.Center(); World.Settle(n); History.Made($"add {n.Name}", [n]); Studio.Select(n); }
        Bring(o, Place);
    }
    static void Bring(Offer o, Action<string> then)
    {
        if (o.Here is { Length: > 0 } here) { then(here); return; }
        if (coming.Add(o.Name)) Work(["get", App.Root, o.Name], $"{o.Title} did not arrive", ok => { coming.Remove(o.Name); if (ok && o.Here is { Length: > 0 } path) then(path); });
    }
    /// <summary>Let "ara" do something in the background, then go on here.</summary>
    static void Work(string[] args, string wrong, Action<bool> then) => Task.Run(() => { var (code, text) = Ask(args); done.Enqueue(() => { if (code != 0) { Skin.Say(wrong + ". The console says why", "triangle-alert", Skin.Warm); Log.Warn(text.Trim()); } Files.Refresh(); then(code == 0); }); });
    /// <summary>A surface without seams from a picture of the game: what "ara surface" does.</summary>
    public static void Grow(string photo) => Skin.AskText("Its name, and the metres it shows", Path.GetFileNameWithoutExtension(photo).Replace(' ', '_') + " 2", "Grow", said =>
    {
        var words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (words.Length == 0) return; var name = "Surfaces/" + words[0];
        if (Assets.Exists(name + ".mat")) { Skin.Say("That name is taken", "triangle-alert", Skin.Warm); return; }
        Skin.Say($"{words[0]} is growing", "layers", Skin.Dim); Work(["surface", App.Root, Assets.Full(photo), words[0], "--metres", words.Length > 1 ? words[1] : "2"], $"{words[0]} did not grow", ok => { if (ok) Files.Show(name + ".mat"); });
    });

    static readonly ConcurrentDictionary<string, uint[]> photos = []; static readonly Dictionary<string, Texture?> seen = []; static readonly HttpClient web = new() { Timeout = TimeSpan.FromSeconds(30), DefaultRequestHeaders = { { "User-Agent", "asset-fetch/1.0" } } }; static readonly SemaphoreSlim lanes = new(6);
    /// <summary>A picture from a file or an address, small. Those from the net stay beside the engines of this computer, where "ara" keeps them too.</summary>
    static Texture? Photo(string from, string name)
    {
        if (seen.TryGetValue(name, out var t)) { if (t == null && photos.TryRemove(name, out var px)) seen[name] = t = Texture.Create(Thumbs.Side, Thumbs.Side, px, false, false); return t; }
        seen[name] = null;
        Task.Run(async () =>
        {
            var file = from;
            if (from.StartsWith("http"))
            {
                var home = Environment.GetEnvironmentVariable("ARA_HOME") is { Length: > 0 } set ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ara Engine"); file = Path.Combine(home, "pictures", name + ".png");
                if (!File.Exists(file)) { await lanes.WaitAsync(); try { var data = await web.GetByteArrayAsync(from); Directory.CreateDirectory(Path.GetDirectoryName(file)!); var part = $"{file}.{Environment.ProcessId}"; File.WriteAllBytes(part, data); File.Move(part, file, true); } catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException) { return; } finally { lanes.Release(); } }
            }
            if (Thumbs.Small(file) is { } small) photos[name] = small; else if (from.StartsWith("http")) File.Delete(file); // not a picture after all: ask again next time
        });
        return null;
    }

    public static void Draw(Rect r)
    {
        Load(); var top = r.CutTop(36).Shrink(8, 5);
        foreach (var (name, label) in kinds) if (Skin.Flat(top.CutLeft(Ui.Measure(label, 13) + 22, 4), label, on: kind == name, filled: false)) kind = name;
        Skin.Search(top.CutRight(MathF.Min(260, top.W), 8), "library search", ref search, "Search models and surfaces");
        if (all == null)
        {
            if (trouble == "") { Skin.Note(r, "library", "Opening the library", ""); return; }
            Skin.Note(r, "cloud-off", "The library cannot be opened", trouble); if (Skin.Flat(r.Middle(110, 28).Shift(0, 64), "Try again", "refresh-cw")) asked = false; return;
        }
        if (shownFor != (search, kind, all.Count))
        {
            shownFor = (search, kind, all.Count); var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            shown = [.. all.Where(o => (kind == "" || o.Kind == kind) && words.All(w => o.Words.Contains(w.Length > 4 && w.EndsWith('s') ? w[..^1] : w, StringComparison.OrdinalIgnoreCase))).OrderByDescending(o => words.Length > 0 && words.All(w => o.Title.Contains(w, StringComparison.OrdinalIgnoreCase))).ThenBy(o => o.Triangles > Heavy).ThenByDescending(o => o.Kind != "thing" && kind == "" ? o.Kind == "surface" ? -1 : 0 : o.Fame)];
        }
        Ui.Text($"{shown.Count:N0} {(kind == "surface" ? "surfaces" : "found")}, free for every use", new Rect(top.X + 6, top.Y, top.W - 12, top.H), 12, Skin.Faint, Align.Right);
        if (shown.Count == 0) { Skin.Note(r, "search", "Nothing matches", "Other words may help, in English and one at a time."); return; }
        const float w = 124, h = 142; int across = Math.Max(1, (int)((r.W - 16) / w)), rows = (shown.Count + across - 1) / across; float wide = (r.W - 16) / across;
        using var scroll = Ui.Scroll(r, "library", rows * h + 12, out var inside);
        for (int i = Math.Max(0, (int)((r.Y - inside.Y - 4) / h)) * across; i < shown.Count; ++i)
        {
            var cell = new Rect(inside.X + 8 + i % across * wide, inside.Y + 4 + i / across * h, wide - 6, h - 6); if (cell.Y > r.Bottom) break;
            using (Ui.Group(shown[i].Name)) Tile(cell, shown[i]);
        }
    }
    static void Tile(Rect c, Offer o)
    {
        var id = Ui.Id("offer"); var a = Ui.Press(id, c, false); if (a.Warm > 0) Ui.Box(c, Color.White.Fade(.055f * a.Warm), 9);
        var image = new Rect(c.X + (c.W - 100) / 2, c.Y + 5, 100, 100); if (o.Kind is "person" or "animal") Ui.Box(image, Color.White.Fade(.05f), 8);
        if (Photo(o.Picture, o.Name) is { } t) Ui.Image(image, t, radius: 8); else Ui.Icon(o.Kind == "animal" ? "paw-print" : o.Kind == "person" ? "person-standing" : o.Kind == "surface" ? "layers" : "component", image, 26, Skin.Faint);
        bool busy = coming.Contains(o.Name), here = o.Here is var path && path != "" && !path.StartsWith("engine/");
        if (busy) { Ui.Box(image, Color.Black.Fade(.6f), 8); Ui.Arc(image.Center, 13, 2.4f, (float)(App.Clock * 1.1 % 1) * 360, 110, Color.White); }
        else if (a.Hover) { var plus = new Rect(image.Right - 30, image.Y + 4, 26, 26); Ui.Circle(plus.Center, 13, Skin.Fill); Ui.Icon("plus", plus, 15, Color.White); }
        if (o.Triangles > Heavy) { var t2 = $"{o.Triangles / 1e6:0.0} M"; var chip = new Rect(image.X + 4, image.Bottom - 20, Ui.Measure(t2, 10.5f) + 12, 16); Ui.Box(chip, "#101013d8", 8); Ui.Text(t2, chip, 10.5f, Skin.Warm, Align.Center); }
        if (here) { Ui.Circle(new(image.X + 13, image.Y + 13), 8, "#101013d8"); Ui.Icon("check", new(image.X + 5, image.Y + 5, 16, 16), 11, Skin.Green); }
        Ui.Text(o.Title, new Rect(c.X + 4, c.Bottom - 27, c.W - 8, 20), 12, a.Hover ? Skin.Text : Skin.Dim, Ui.Measure(o.Title, 12) > c.W - 8 ? Align.Left : Align.Center);
        Skin.Tip(id, a, c, $"{o.Title}\n{(o.Kind == "surface" ? $"{o.Size}. {o.About}" : o.Kind == "thing" ? $"{o.Size}, {o.Triangles:N0} triangles{(o.Triangles > Heavy ? ", heavy for a game" : "")}" : $"{o.About}. Walks, runs and more")}\n{(here ? "The game has it. " : "")}{(o.Kind == "surface" ? "Drag it onto something, or click to give it to what is selected" : "Click to add it, or drag it into the scene")}");
        if (Ui.Dragging(id) && Studio.Carried == null) Studio.Carry(o, o.Title, o.Kind == "surface" ? "layers" : "component"); else if (a.Clicked && Studio.Carried == null) Take(o);
        if (a.RightClicked) Skin.Menu([new(o.Kind == "surface" ? "Give it to what is selected" : "Add to the scene", "plus", Do: () => Take(o)), new("Copy the name", "copy", Do: () => Native.ara_clipboard_set(o.Name))]);
    }
}
