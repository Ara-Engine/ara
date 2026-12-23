using System.Collections.Concurrent;
using System.Diagnostics;
namespace Ara.Editor;

enum Kind { Other, Folder, Scene, Material, Model, Texture, Sound, Code, Shader, Sheet, Map, Tiles, Film, Moves }

/// <summary>The game's Assets folder: browsing, importing, and what can be done with each kind of file.</summary>
static class Files
{
    static string folder = "", search = "", picked = ""; static Kind only = Editor.Kind.Other;
    static List<string> all = []; static double looked = -10; static FileSystemWatcher? watcher; static volatile bool stale = true;
    /// <summary>Scene files that were written since the editor looked, and when the last one was.</summary>
    public static readonly System.Collections.Concurrent.ConcurrentQueue<string> Scenes = []; public static double Written;
    public static Kind Kind(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".scene" => Editor.Kind.Scene, ".mat" => Editor.Kind.Material, ".glb" or ".gltf" or ".vrm" or ".fbx" or ".obj" => Editor.Kind.Model, ".png" or ".jpg" or ".jpeg" or ".tga" or ".bmp" or ".hdr" or ".dds" or ".ktx2" => Editor.Kind.Texture,
        ".wav" or ".ogg" or ".mp3" or ".flac" => Editor.Kind.Sound, ".aseprite" or ".ase" => Editor.Kind.Sheet, ".tmj" => Editor.Kind.Map, ".tiles" => Editor.Kind.Tiles, ".cs" => Editor.Kind.Code, ".hlsl" or ".hlsli" => Editor.Kind.Shader, ".film" => Editor.Kind.Film, ".moves" => Editor.Kind.Moves, _ => Editor.Kind.Other
    };
    public static string Icon(string path) => Kind(path) switch { Editor.Kind.Sheet => "images", Editor.Kind.Film => "film", Editor.Kind.Moves => "workflow", Editor.Kind.Map or Editor.Kind.Tiles => "grid-3x3", Editor.Kind.Scene => "clapperboard", Editor.Kind.Material => "palette", Editor.Kind.Model => "component", Editor.Kind.Texture => "image", Editor.Kind.Sound => "music", Editor.Kind.Code => "file-code", Editor.Kind.Shader => "sparkles", _ => "file" };
    public static void Refresh() => stale = true;
    static void Look()
    {
        if (watcher == null && Directory.Exists(App.AssetRoot))
        {
            watcher = new(App.AssetRoot) { IncludeSubdirectories = true, EnableRaisingEvents = true };
            watcher.Created += (_, _) => stale = true; watcher.Deleted += (_, _) => stale = true; watcher.Renamed += (_, e) => { stale = true; Wrote(e.FullPath); }; watcher.Changed += (_, e) => { Thumbs.Forget(Local(e.FullPath)); Wrote(e.FullPath); };
            void Wrote(string full) { var path = Local(full); if (Kind(path) == Editor.Kind.Scene && !Scenes.Contains(path)) Scenes.Enqueue(path); Written = App.Clock; }
            static string Local(string full) => Path.GetRelativePath(App.AssetRoot, full).Replace('\\', '/');
        }
        if (!stale || App.Clock - looked < .3) return;
        stale = false; looked = App.Clock;
        all = Directory.Exists(App.AssetRoot) ? [.. Directory.EnumerateFiles(App.AssetRoot, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(App.AssetRoot, f).Replace('\\', '/')).Where(f => !f.StartsWith('.') && !f.EndsWith(".land") && !f.EndsWith(".new") && !f.EndsWith(".bin")).OrderBy(f => f, StringComparer.OrdinalIgnoreCase)] : [];
    }
    public static IEnumerable<string> All(params Kind[] kinds) { Look(); return all.Where(f => kinds.Contains(Kind(f))); }
    /// <summary>Put a model or scene into the world at the origin.</summary>
    public static Node? Instance(string path)
    {
        if (path == World.ScenePath) { Skin.Say("A scene cannot hold itself", "triangle-alert", Skin.Warm); return null; }
        var n = Kind(path) switch { Editor.Kind.Model when Model.Load(path) is not null => World.Model(path).Node, Editor.Kind.Scene => World.Place(path), Editor.Kind.Sheet or Editor.Kind.Map => Plane.Instance(path), Editor.Kind.Texture when Plane.On => Plane.Instance(path), _ => null };
        if (n != null) n.Name = Studio.FreeName(Path.GetFileNameWithoutExtension(path), n);
        return n;
    }
    public static void Outside(string full) { try { Process.Start(new ProcessStartInfo(OperatingSystem.IsWindows() ? "explorer" : "xdg-open", [full]) { UseShellExecute = false })?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { Skin.Say("Cannot open " + Path.GetFileName(full), "triangle-alert", Skin.Warm); } }
    /// <summary>Copy files that were dropped on the window into the open folder.</summary>
    public static void Import(IEnumerable<string> files)
    {
        int n = 0; Directory.CreateDirectory(Path.Combine(App.AssetRoot, folder));
        foreach (var f in files)
        {
            void Copy(string from, string to) { if (Directory.Exists(from)) { Directory.CreateDirectory(to); foreach (var x in Directory.EnumerateFileSystemEntries(from)) Copy(x, Path.Combine(to, Path.GetFileName(x))); } else if (!File.Exists(to)) { File.Copy(from, to); ++n; } else Log.Warn($"{Path.GetFileName(to)} is already there"); }
            var here = Path.Combine(App.AssetRoot, folder); Copy(f, Path.Combine(here, Path.GetFileName(f.TrimEnd('/', '\\'))));
            foreach (var part in Parts(f)) { var from = Path.Combine(Path.GetDirectoryName(f)!, part); var to = Path.Combine(here, part); if (File.Exists(from) && !File.Exists(to)) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); Copy(from, to); } }
        }
        Refresh(); Skin.Say(n == 1 ? "Imported 1 file" : $"Imported {n} files", "download");
    }

    /// <summary>Files next to a .gltf that it cannot do without.</summary>
    static IEnumerable<string> Parts(string file)
    {
        if (!file.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) return [];
        return System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "\"uri\"\\s*:\\s*\"([^\"]+)\"").Select(m => Uri.UnescapeDataString(m.Groups[1].Value)).Where(u => !u.StartsWith("data:") && !u.Contains("..") && !Path.IsPathRooted(u)).Distinct();
    }

    static float side = 170;
    public static void Draw(Rect r)
    {
        Look();
        side = Skin.Splitter("asset folders", new(r.X + side - 2, r.Y, 5, r.H), side, 90, r.W * .4f, true, 1); Ui.Box(new Rect(r.X + side, r.Y, 1, r.H), Skin.Line);
        Folders(new(r.X, r.Y, side, r.H)); r.X += side + 1; r.W -= side + 1;
        var top = r.CutTop(36).Shrink(8, 5);
        if (Skin.Tool(top.CutRight(26, 4), "plus", "Make a scene, material, script or folder")) Skin.Menu(New());
        Skin.Search(top.CutRight(220, 8), "asset search", ref search, "Search assets");
        foreach (var (k, icon, tip) in new[] { (Editor.Kind.Model, "component", "Only models"), (Editor.Kind.Texture, "image", "Only pictures"), (Editor.Kind.Material, "palette", "Only materials"), (Editor.Kind.Sound, "music", "Only sounds") }) if (Skin.Tool(top.CutRight(26, 2), icon, tip, only == k)) only = only == k ? Editor.Kind.Other : k;
        if (Crumb(top, "Assets", "")) folder = ""; float x = top.X + Ui.Measure("Assets", 13) + 20; var part = "";
        foreach (var name in folder.Split('/', StringSplitOptions.RemoveEmptyEntries)) { part = part == "" ? name : part + "/" + name; Ui.Icon("chevron-right", new(x - 4, top.Y, 12, top.H), 12, Skin.Faint); if (Crumb(new(x + 8, top.Y, 200, top.H), name, part)) { folder = part; break; } x += Ui.Measure(name, 13) + 28; }

        bool flat = search != "" || only != Editor.Kind.Other; string root = folder == "" ? "" : folder + "/";
        var files = all.Where(f => (only == Editor.Kind.Other || Kind(f) == only) && (search == "" || f.Contains(search, StringComparison.OrdinalIgnoreCase)) && f.StartsWith(root) && (flat || !f[root.Length..].Contains('/'))).ToList();
        var folders = flat ? [] : Directory.Exists(Assets.Full(folder)) ? Directory.EnumerateDirectories(Assets.Full(folder)).Select(d => root + Path.GetFileName(d)).Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        // A folder that only wraps one model, as "ara get" makes them, is that model.
        for (int i = folders.Count - 1; i >= 0; --i) if (all.Where(f => Kind(f) == Editor.Kind.Model && f.StartsWith(folders[i] + "/")).Take(2).ToList() is [var single] && single.IndexOf('/', folders[i].Length + 1) < 0) { files.Insert(0, single); folders.RemoveAt(i); }
        var ground = Ui.Press(Ui.Id("assets ground"), r, false);
        if (ground.RightClicked) Skin.Menu(New());
        if (ground.Pressed) { picked = ""; Studio.Asset = null; }
        if (files.Count + folders.Count == 0) { Skin.Note(r, "folder-open", flat ? "Nothing matches" : "This folder is empty", flat ? "" : "Drop models, pictures or sounds on the window to import them."); return; }
        const float w = 92, h = 108; int across = Math.Max(1, (int)((r.W - 16) / w)), rows = (files.Count + folders.Count + across - 1) / across;
        using var scroll = Ui.Scroll(r, "assets", rows * h + 12, out var inside);
        for (int i = 0; i < files.Count + folders.Count; ++i)
        {
            var cell = new Rect(inside.X + 8 + i % across * w, inside.Y + 4 + i / across * h, w - 6, h - 6);
            if (cell.Bottom < r.Y) continue; if (cell.Y > r.Bottom) break;
            if (i < folders.Count) Folder(cell, folders[i]); else Tile(cell, files[i - folders.Count]);
        }
    }
    static bool Crumb(Rect r, string name, string path) { r.W = Ui.Measure(name, 13) + 12; var a = Ui.Press(Ui.Id("crumb" + path), r, false); Ui.Text(name, new Rect(r.X + 4, r.Y, r.W, r.H), 13, a.Hover || path == folder ? Skin.Text : Skin.Dim, font: path == folder ? Font.Medium : null); return a.Clicked; }
    static readonly HashSet<string> open = [""];
    static void Folders(Rect r)
    {
        var list = new List<(string path, int depth, bool more)>();
        void Walk(string at, int depth)
        {
            var full = Assets.Full(at); if (!Directory.Exists(full)) return; var inner = Directory.GetDirectories(full);
            list.Add((at, depth, inner.Length > 0)); if (!open.Contains(at)) return;
            foreach (var d in inner.Order(StringComparer.OrdinalIgnoreCase)) if (!Path.GetFileName(d).StartsWith('.')) Walk(at == "" ? Path.GetFileName(d) : at + "/" + Path.GetFileName(d), depth + 1);
        }
        Walk("", 0); r.CutTop(6); using var scroll = Ui.Scroll(r, "folders", list.Count * 24 + 8, out var inside);
        foreach (var (path, depth, more) in list)
        {
            var row = inside.CutTop(24); if (row.Bottom < r.Y || row.Y > r.Bottom) continue;
            var a = Ui.Press(Ui.Id("folder" + path), row, false); bool on = path == folder; float x = row.X + 8 + depth * 12;
            if (on) Ui.Box(row.Shrink(6, 0), Color.White.Fade(.09f), 6); else if (a.Hover) Ui.Box(row.Shrink(6, 0), Color.White.Fade(.045f), 6);
            if (more) Ui.Icon(open.Contains(path) ? "chevron-down" : "chevron-right", new(x, row.Y, 12, 24), 12, Skin.Faint);
            Ui.Icon(on ? "folder-open" : "folder", new(x + 14, row.Y, 16, 24), 14, on ? Skin.Text : Skin.Dim); Ui.Text(path == "" ? "Assets" : Path.GetFileName(path), new Rect(x + 36, row.Y, row.Right - x - 40, 24), 13, on ? Skin.Text : Skin.Dim);
            if (a.Clicked) { if (Ui.Mouse.X < x + 14 && more || on) { if (!open.Remove(path)) open.Add(path); } folder = path; }
        }
    }
    static void Folder(Rect c, string path)
    {
        var a = Ui.Press(Ui.Id("cell" + path), c, false); if (a.Hover) Ui.Box(c, Color.White.Fade(.05f), 6);
        Ui.Icon("folder", new(c.X, c.Y + 6, c.W, 62), 44, "#6f7078"); Label(c, Path.GetFileName(path), false);
        if (a.Double) { folder = path; open.Add(path); }
        if (a.RightClicked) Skin.Menu([new("Open", "folder-open", Do: () => folder = path), new("Show in the file manager", "external-link", Do: () => Outside(Assets.Full(path)))]);
    }
    static void Label(Rect c, string name, bool on) => Ui.Text(name, new Rect(c.X + 3, c.Bottom - 26, c.W - 6, 20), 12, on ? Skin.Text : Skin.Dim, Align.Center);
    static void Tile(Rect c, string path)
    {
        var id = Ui.Id("cell" + path); var a = Ui.Press(id, c, false); bool on = picked == path; var kind = Kind(path);
        if (on) Ui.Box(c, Skin.Select, 8); else if (a.Hover) Ui.Box(c, Color.White.Fade(.05f), 8);
        var image = new Rect(c.X + (c.W - 64) / 2, c.Y + 6, 64, 64);
        if (Thumbs.Of(path) is { } t) Ui.Image(image, t, radius: 7); else { Ui.Box(image, Color.White.Fade(.05f), 7); Ui.Icon(Icon(path), image, 26, kind switch { Editor.Kind.Scene => Skin.Warm, Editor.Kind.Model => Skin.Blue, Editor.Kind.Sound => Skin.Green, _ => Skin.Dim }); }
        Label(c, Path.GetFileNameWithoutExtension(path), on); Skin.Tip(id, a, c, Path.GetFileName(path));
        if (a.Pressed) { picked = path; Studio.Select(); Studio.Asset = path; }
        if (a.Double) Open(path);
        if (Ui.Dragging(id) && Studio.Carried == null) Studio.Carry(path, Path.GetFileName(path), Icon(path));
        if (!a.RightClicked) return;
        picked = path; Studio.Select(); Studio.Asset = path;
        Skin.Menu([new("Open", "folder-open", Do: () => Open(path)), new("Place in the scene", "plus", Enabled: kind is Editor.Kind.Model or Editor.Kind.Scene, Do: () => { if (Instance(path) is { } n) { n.Position += Stage.Center(); World.Settle(n); History.Made($"add {n.Name}", [n]); } }),
            .. kind == Editor.Kind.Texture && !path.EndsWith(".hdr") && !path.EndsWith(".dds") ? (Skin.Item[])[new("Grow a surface from it…", "layers", Do: () => Library.Grow(path))] : [],
            Skin.Item.Break, .. (Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "") is var home && home != folder ? (Skin.Item[])[new("Open its folder", "folder-open", Do: () => { folder = home; search = ""; only = Editor.Kind.Other; })] : [], new("Copy the path", "copy", Do: () => Native.ara_clipboard_set(path)), new("Rename…", "text-cursor-input", Do: () => Skin.AskText("Rename the file", Path.GetFileName(path), "Rename", to => Move(path, (Path.GetDirectoryName(path) is { Length: > 0 } d ? d + "/" : "") + to))), new("Show in the file manager", "external-link", Do: () => Outside(Path.GetDirectoryName(Assets.Full(path))!)),
            Skin.Item.Break, new("Delete…", "trash-2", Danger: true, Do: () => Skin.Ask("Delete " + Path.GetFileName(path) + "?", "It moves to .ara/trash inside the game's folder, so you can still get it back.", "Delete", () => Trash(path), true))]);
    }
    static void Move(string from, string to) { if (to == "" || File.Exists(Assets.Full(to))) { Skin.Say("That name is taken", "triangle-alert", Skin.Warm); return; } File.Move(Assets.Full(from), Assets.Full(to)); Refresh(); Log.Warn($"{from} is now {to}. Scenes and code that use the old name need the new one."); }
    /// <summary>Open the folder of a file and show the file in the inspector.</summary>
    public static void Show(string path) { folder = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? ""; search = ""; only = Editor.Kind.Other; picked = path; Studio.Select(); Studio.Asset = path; }
    static void Trash(string path) { var to = Path.Combine(App.Root, ".ara", "trash", DateTime.Now.ToString("yyyyMMdd-HHmmss"), Path.GetFileName(path)); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Move(Assets.Full(path), to); Refresh(); Studio.Asset = null; Skin.Say("Deleted " + Path.GetFileName(path), "trash-2", Skin.Dim); }
    static void Open(string path)
    {
        switch (Kind(path))
        {
            case Editor.Kind.Scene: Studio.TryOpen(path); break;
            case Editor.Kind.Sound: Sound.Load(path)?.Play(); break;
            case Editor.Kind.Model: if (Instance(path) is { } n) { n.Position += Stage.Center(); World.Settle(n); History.Made($"add {n.Name}", [n]); } break;
            case Editor.Kind.Material: break;
            case Editor.Kind.Film: Timeline.Show(path); break; case Editor.Kind.Moves: Graph.Show(path); break;
            default: Outside(Assets.Full(path)); break;
        }
    }
    static List<Skin.Item> New()
    {
        string At(string name) => folder == "" ? name : folder + "/" + name;
        void Make(string title, string start, string end, Action<string, string> write) => Skin.AskText(title, start, "Create", name => { if (name == "") return; var path = At(name + end); if (File.Exists(Assets.Full(path))) { Skin.Say("That name is taken", "triangle-alert", Skin.Warm); return; } Directory.CreateDirectory(Path.GetDirectoryName(Assets.Full(path))!); write(name, path); Refresh(); picked = path; Studio.Asset = path; });
        return [new("New scene", "clapperboard", Do: () => Make("Name of the scene", "level", ".scene", (_, p) => File.WriteAllText(Assets.Full(p), "{\n  \"nodes\": [\n    { \"name\": \"Sun\", \"at\": [0, 10, 0], \"turn\": [0.34, -0.28, 0.108, 0.89],\n      \"parts\": [\n        { \"type\": \"Light\", \"Kind\": \"Sun\", \"Power\": 8, \"Shadows\": true }\n      ] }\n  ]\n}\n"))),
            new("New material", "palette", Do: () => Make("Name of the material", "material", ".mat", (n, p) => new Material("#b9bdc2", .6f) { Name = n }.Save(p))),
            new("New film", "film", Do: () => Make("Name of the film", "intro", ".film", (_, p) => { new Film().Save(p); Timeline.Show(p); })), new("New movements", "workflow", Do: () => Make("Name of the movements", "hero", ".moves", (_, p) => { var m = new Moves(); m.State("stand", "idle"); m.Save(p); Graph.Show(p); })),
            new("New script", "file-code", Do: () => Skin.AskText("Name of the component", "Spinner", "Create", n => Studio.NewScript(n))), new("New folder", "folder-plus", Do: () => Skin.AskText("Name of the folder", "Folder", "Create", n => { if (n != "") Directory.CreateDirectory(Assets.Full(At(n))); })),
            Skin.Item.Break, new("Show in the file manager", "external-link", Do: () => Outside(Assets.Full(folder)))];
    }
}

/// <summary>Small pictures of files and materials, made in the background and kept on disk.</summary>
static unsafe class Thumbs
{
    public const int Side = 128;
    static readonly Dictionary<string, Texture?> made = []; static readonly ConcurrentQueue<(string path, uint[] pixels, Vector2 size)> ready = []; static readonly HashSet<string> asked = []; static readonly ConcurrentQueue<string> forgotten = [];
    static readonly Dictionary<string, Vector2> sizes = []; static readonly Dictionary<ulong, (Texture texture, long key)> balls = [];
    public static Vector2 Size(string path) => sizes.GetValueOrDefault(path);
    public static void Forget(string path) => forgotten.Enqueue(path);
    public static Texture? Of(string path)
    {
        while (forgotten.TryDequeue(out var f)) { asked.Remove(f); }
        while (ready.TryDequeue(out var r)) { made[r.path] = r.pixels.Length > 0 ? Texture.Create(Side, Side, r.pixels, false, false) : null; sizes[r.path] = r.size; }
        var kind = Files.Kind(path);
        if (kind == Kind.Material) return Material.Load(path) is { } m ? Ball(m) : null;
        if (kind == Kind.Sheet) return Sheet.Load(path)?.Image;
        if (kind is not (Kind.Texture or Kind.Model) || path.EndsWith(".dds") || path.EndsWith(".ktx2") || path.EndsWith(".hdr")) return null;
        if (!asked.Add(path)) return made.GetValueOrDefault(path);
        var full = Assets.Full(path); if (!File.Exists(full)) return null;
        var cache = Path.Combine(App.Root, ".ara", "thumbs", Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(path + File.GetLastWriteTimeUtc(full).Ticks)))[..20]);
        if (File.Exists(cache)) { Task.Run(() => { var data = File.ReadAllBytes(cache); if (data.Length == 8 + Side * Side * 4) ready.Enqueue((path, System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(data.AsSpan(8)).ToArray(), new(BitConverter.ToInt32(data), BitConverter.ToInt32(data, 4)))); }); return null; }
        void Finish(uint[] px, Vector2 size) { Directory.CreateDirectory(Path.GetDirectoryName(cache)!); File.WriteAllBytes(cache, [.. BitConverter.GetBytes((int)size.X), .. BitConverter.GetBytes((int)size.Y), .. System.Runtime.InteropServices.MemoryMarshal.AsBytes(px.AsSpan())]); ready.Enqueue((path, px, size)); }
        Task.Run(() =>
        {
            var px = new uint[Side * Side]; int w = 0, h = 0; bool ok;
            fixed (uint* p = px) ok = (kind == Kind.Texture ? Native.ara_image_small(full, Side, (byte*)p, &w, &h) : Native.ara_model_picture(full, Side, (byte*)p)) != 0;
            if (ok) Finish(px, new(w, h));
        });
        return null;
    }
    /// <summary>A picture file, small enough for a tile, or null.</summary>
    public static uint[]? Small(string file) { var into = new uint[Side * Side]; int w, h; fixed (uint* p = into) return Native.ara_image_small(file, Side, (byte*)p, &w, &h) != 0 ? into : null; }
    /// <summary>A lit ball with the look of a material.</summary>
    public static Texture Ball(Material m, int side = 48)
    {
        long key = HashCode.Combine(m.Color, m.Roughness, m.Metalness, m.Glow, m.GlowPower, m.Clearcoat, side, m.Map); ulong slot = m.Id << 8 | (uint)side;
        if (balls.TryGetValue(slot, out var had) && had.key == key) return had.texture;
        var px = new uint[side * side]; int w, h; bool pictured = false;
        // The engine's surfaces have photographs, tinted here like the shader does.
        if (m.Surface != null && Assets.Full($"engine/surfaces/{m.Name}.png") is var photo && (File.Exists(photo) || File.Exists(photo = Assets.Full($"engine/surfaces/{m.Surface}.png")))) fixed (uint* p = px) pictured = Native.ara_image_small(photo, side, (byte*)p, &w, &h) != 0;
        if (pictured) { if (m.Color != Color.White && m.Name != "Metal") for (int i = 0; i < px.Length; ++i) { var c = new Color((px[i] & 255) / 255f, (px[i] >> 8 & 255) / 255f, (px[i] >> 16 & 255) / 255f, (px[i] >> 24) / 255f); px[i] = Color.FromLinear(c.Linear * m.Color.Linear with { W = 1 }).Bytes; } }
        else Paint(px, side, m);
        if (had.texture is { } old && old.Width == side) old.Update(px); else old = Texture.Create(side, side, px, false, false);
        balls[slot] = (old, key); return old;
    }
    static void Paint(uint[] px, int side, Material m)
    {
        var albedo = m.Color.Linear3; if (m.Surface != null && m.Color == Color.White) albedo = new(.35f, .36f, .37f); var light = Vector3.Normalize(new(-.5f, .7f, -.6f)); var glow = m.Glow.Linear3 * m.GlowPower; float rough = MathF.Max(.06f, m.Roughness), metal = m.Metalness;
        for (int y = 0; y < side; ++y) for (int x = 0; x < side; ++x)
        {
            var p = new Vector2(x + .5f - side / 2f, y + .5f - side / 2f) / (side / 2f - 1); float r = p.Length(), cover = Maths.Clamp01((1 - r) * side / 2 + .5f); if (cover <= 0) continue;
            var n = new Vector3(p.X, -p.Y, -MathF.Sqrt(MathF.Max(0, 1 - r * r))); float lit = MathF.Max(0, Vector3.Dot(n, light)); var half = Vector3.Normalize(light - Vector3.UnitZ); float power = 2 / (rough * rough * rough * rough) - 2, shine = MathF.Pow(MathF.Max(0, Vector3.Dot(n, half)), MathF.Max(1, power)) * (power + 8) / 40, rim = MathF.Pow(1 + n.Z, 4);
            var bounce = Vector3.Reflect(Vector3.UnitZ, n); float sky = Maths.Lerp(.12f, .95f, Maths.Smooth(-.25f, .55f, bounce.Y)); var spec = Vector3.Lerp(new(.04f), albedo, metal);
            var c = albedo * (1 - metal) * (lit * 1.0f + .22f * (n.Y * .5f + .5f) + .08f) + spec * (MathF.Min(6, shine) * lit + sky * (1 - rough * .55f)) + new Vector3(rim * .25f * (1 - rough * .6f)) + glow; c /= Vector3.One + c * .25f;
            px[y * side + x] = (Color.FromLinear(new(c, 1)) with { A = cover }).Bytes;
        }
    }
}
