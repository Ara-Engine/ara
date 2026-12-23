using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>
/// Free models and surfaces. Things come from Poly Haven (CC0, no credit needed) and land in Assets/Models/NAME/NAME.gltf of the game with their textures, scanned surfaces from the same place in
/// Assets/Surfaces with a material NAME.mat. People and animals come from
/// Microsoft Rocketbox (MIT, keep the notice), have all movements of the engine's own figures and land in Assets/Models/NAME.glb. Assets/sources.json remembers where every one came from.
/// </summary>
static class Models
{
    /// <summary>What Poly Haven has of a type: models or textures.</summary>
    static JsonObject Catalog(string type = "models")
    {
        var file = Path.Combine(Book.Folder, type + ".json");
        if (!File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(7))
            try { Shell.Fetch($"https://api.polyhaven.com/assets?type={type}", file); } catch (HttpRequestException) when (File.Exists(file)) { } // an old list is better than none
        return JsonNode.Parse(File.ReadAllText(file))!.AsObject();
    }
    static IEnumerable<string> Words(JsonNode? list) => list?.AsArray().Select(w => (string)w!) ?? [];
    /// <summary>People and animals by name, with a few words about each.</summary>
    static Dictionary<string, string> Figures => field ??= File.ReadLines(Path.Combine(Engine.Core, "tools", "figures.txt")).Select(l => l.Split(' ', 2)).ToDictionary(p => p[0], p => p[1]);
    /// <summary>The ones that lie ready for download. The list begins with the place, then come lines as sha256sum writes them.</summary>
    static Dictionary<string, (string Url, string Digest)> Made
    {
        get
        {
            var file = Path.Combine(Engine.Core, "tools", "figures.sha256"); if (!File.Exists(file)) return [];
            var lines = File.ReadAllLines(file);
            return lines[1..].Select(l => l.Split("  ")).ToDictionary(p => p[1][..^4], p => ($"{lines[0]}/{p[1]}", p[0]));
        }
    }
    static bool Animal(string words) => words.Contains("animal");

    /// <summary>Something that can be put into a game. Kind is thing, surface, person or animal, Picture a file or an address, Fame how often it was taken.</summary>
    public sealed record Offer(string Name, string Title, string Kind, string About, string Size, long Triangles, string Picture, long Fame, string Words)
    {
        public string Line => Kind == "surface" ? $"  {Name,-34} {"surface",-20} {Size,-20} {About}" : Kind == "thing" ? $"  {Name,-34} {Triangles,8} triangles   {Size,-20} {About}" : $"  {Name,-34} {Kind,-20} moves   {About}{(File.Exists(Path.Combine(Engine.Built, "assets", "models", Name + ".glb")) ? $"   there already: engine/models/{Name}.glb" : "")}";
    }
    /// <summary>The figures every game has without getting them.</summary>
    static readonly Dictionary<string, string> own = new()
    {
        ["knight"] = "armour sword medieval fantasy soldier", ["raider"] = "bandit viking medieval fantasy enemy", ["ogre"] = "monster giant fantasy enemy", ["goblin"] = "monster green fantasy enemy", ["hunter"] = "hood bow medieval fantasy", ["scout"] = "adventurer backpack explorer", ["soldier"] = "army military gun",
        ["guard"] = "security enemy military gun", ["worker"] = "helmet construction builder", ["man"] = "casual jacket", ["woman"] = "casual", ["elder"] = "old man jacket", ["lark"] = "robot machine friendly", ["horse"] = "animal riding saddle farm", ["deer"] = "animal wild forest", ["dog"] = "animal pet", ["sheep"] = "animal farm wool", ["goat"] = "animal farm"
    };
    /// <summary>Everything on offer. Without a network only people and animals.</summary>
    static List<Offer> Offers()
    {
        var all = new List<Offer>(); JsonObject things; try { things = Catalog(); } catch (HttpRequestException) { things = []; }
        foreach (var (name, m) in things)
        {
            var size = m!["dimensions"] is JsonArray d ? string.Join(" x ", d.Select(v => ((double)v! / 1000).ToString("0.0"))) + " m" : ""; var title = (string)m["name"]!;
            all.Add(new(name, title, "thing", string.Join(", ", Words(m["categories"]).Take(3)), size, (long?)m["polycount"] ?? 0, $"https://cdn.polyhaven.com/asset_img/thumbs/{name}.png?width=256&height=256&format=png", (long?)m["download_count"] ?? 0, string.Join(' ', [name, title, .. Words(m["tags"]), .. Words(m["categories"])])));
        }
        try { things = Catalog("textures"); } catch (HttpRequestException) { things = []; }
        foreach (var (name, m) in things)
        {
            var title = (string)m!["name"]!; var groups = Words(m["categories"]).ToList();
            all.Add(new(name, title, "surface", string.Join(", ", groups.Where(c => !c.StartsWith("collection") && c is not ("man made" or "outdoor" or "indoor" or "clean")).Take(3)), $"{Wide(m):0.##} m wide", 0, $"https://cdn.polyhaven.com/asset_img/thumbs/{name}.png?width=256&height=256&format=png", (long?)m["download_count"] ?? 0, string.Join(' ', [name, title, "surface texture material", .. groups, .. Words(m["tags"]), (string?)m["description"] ?? ""])));
        }
        foreach (var (name, about) in own.Concat(Figures))
        {
            var title = name.Replace('_', ' '); bool animal = Animal(about); if (all.Any(o => o.Name == name)) continue;
            all.Add(new(name, char.ToUpperInvariant(title[0]) + title[1..], animal ? "animal" : "person", about, "", 0, Path.Combine(Engine.Core, "tools", "figures", name + ".jpg"), 0, $"{name} {title} {about}{(animal ? "" : " person people human character")}"));
        }
        return all;
    }
    /// <summary>How many metres one repeat of a scanned surface is.</summary>
    static double Wide(JsonNode surface) => surface["dimensions"] is JsonArray d ? Math.Round((double)d[0]! / 1000, 2) : 2;
    /// <summary>The ones with the most of the words, and how many of the words those are.</summary>
    public static (List<Offer> Found, int Most) Search(IReadOnlyCollection<string> words)
    {
        int Fits(string text) => words.Count(w => Regex.IsMatch(text, $@"(\b|_){Regex.Escape(w.Length > 4 && w.EndsWith('s') ? w[..^1] : w)}", RegexOptions.IgnoreCase));
        var found = Offers().Select(o => (Offer: o, Words: Fits(o.Words))).ToList(); int most = found.Count == 0 ? 0 : found.Max(f => f.Words);
        return (words.Count > 0 && most == 0 ? [] : [.. found.Where(f => f.Words == most).Select(f => f.Offer).OrderBy(o => o.Triangles > 700_000).ThenByDescending(o => o.Fame).ThenBy(o => o.Name, StringComparer.Ordinal)], most);
    }

    /// <summary>Models whose name, tags or categories have all the words. With none, the categories. --json prints everything about them, for programs.</summary>
    public static List<Offer> Find(List<string> words)
    {
        bool json = words.Remove("--json"); var (hits, most) = Search(words);
        if (json) { Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(hits, Plain.Default.ListOffer)); return hits; }
        if (words.Count == 0)
        {
            foreach (var g in hits.Where(o => o.Kind == "thing").SelectMany(o => o.About.Split(", ")).CountBy(c => c).OrderByDescending(g => g.Value)) Console.WriteLine($"  {g.Key,-22} {g.Value}");
            foreach (var g in hits.Where(o => o.Kind != "thing").CountBy(o => o.Kind)) Console.WriteLine($"  {g.Key,-22} {g.Value}{(g.Key == "surface" ? "   ara find surface brick lists only those" : "")}");
            return [];
        }
        if (most == 0) { Console.WriteLine("Nothing found. Other words, or none for the categories."); return []; }
        if (most < words.Count) Console.WriteLine($"Nothing has all of these words. With {(most == 1 ? "one" : most.ToString())} of them:");
        foreach (var o in hits.Take(80)) Console.WriteLine(o.Line);
        Console.WriteLine(hits.Count > 80 ? $"and {hits.Count - 80} more. Another word makes it fewer" : $"{hits.Count} found");
        return hits;
    }
    /// <summary>The first ones side by side on one picture, with their names.</summary>
    public static void Wall(List<Offer> found, string file)
    {
        const int across = 6; var some = found.Take(36).ToList(); if (some.Count == 0) throw new Stop("Nothing to show: ara find WORDS OUT.png"); var files = new string?[some.Count]; Parallel.For(0, some.Count, new() { MaxDegreeOfParallelism = 8 }, i => files[i] = Picture(some[i]));
        var list = Path.Combine(Path.GetTempPath(), $"ara-wall-{Environment.ProcessId}.txt"); File.WriteAllLines(list, some.Select((o, i) => $"{files[i]}|{o.Name}|{(o.Kind is "thing" or "surface" ? o.Size : o.About)}"));
        try { var (code, text) = Shell.Read(new Game(Path.Combine(Engine.Root, "games", "blank")).Build(), ["--shot", file, "--model", "@" + list, "--at", "0.1", "--size", $"{across * 240}x{(some.Count + across - 1) / across * 300}"]); if (code != 0) throw new Stop(text); } finally { File.Delete(list); }
        Console.WriteLine($"Picture: {file}{(found.Count > some.Count ? $", the first {some.Count}" : "")}");
    }
    /// <summary>The small picture of something on offer as a file, which stays for the next time.</summary>
    public static string? Picture(Offer o)
    {
        if (!o.Picture.StartsWith("http")) return File.Exists(o.Picture) ? o.Picture : null;
        var file = Path.Combine(Book.Folder, "pictures", o.Name + ".png");
        try { if (!File.Exists(file)) Shell.Fetch(o.Picture, file); return file; } catch (HttpRequestException) { return null; }
    }

    public static void Get(List<string> args)
    {
        var wish = args.Option("--detail"); var detail = wish ?? "1k"; var game = Game.Take(args);
        if (args.Count == 0) throw new Stop("Which model? Look for one with: ara find WORDS");
        bool Moves(string n) => Figures.ContainsKey(n) || own.ContainsKey(n); var things = args.Where(n => !Moves(n)).ToList(); var known = things.Count > 0 ? Catalog() : [];
        var grounds = things.Any(n => !known.ContainsKey(n)) ? Catalog("textures") : []; var surfaces = things.Where(n => !known.ContainsKey(n) && grounds.ContainsKey(n)).ToList(); things.RemoveAll(surfaces.Contains);
        foreach (var n in things) if (!known.ContainsKey(n))
        {
            var close = known.Concat(grounds).Select(k => k.Key).Concat(Figures.Keys).Where(k => Regex.Split(n.ToLowerInvariant(), @"\W|_").Any(w => w.Length > 2 && k.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(6).ToList();
            throw new Stop($"There is no model {n}.{(close.Count > 0 ? $" Close: {string.Join(", ", close)}" : "")}");
        }
        var book = Path.Combine(game.Folder, "Assets", "sources.json"); var sources = File.Exists(book) ? JsonNode.Parse(File.ReadAllText(book))!.AsObject() : [];
        foreach (var name in surfaces) sources["Surfaces/" + name] = Surface(name, grounds[name]!, wish ?? "2k", Path.Combine(game.Folder, "Assets", "Surfaces"));
        foreach (var name in args.Except(things).Except(surfaces))
        {
            Figure(name, Path.Combine(game.Folder, "Assets", "Models"));
            sources[$"Models/{name}.glb"] = new JsonObject { ["from"] = "https://github.com/microsoft/Microsoft-Rocketbox", ["by"] = new JsonArray("Microsoft"), ["licence"] = "MIT" };
        }
        foreach (var name in things)
        {
            var files = JsonNode.Parse(Shell.Fetch($"https://api.polyhaven.com/files/{name}"))!["gltf"]!.AsObject();
            var main = files[files.ContainsKey(detail) ? detail : files.Select(f => f.Key).Order().First()]!["gltf"]!; var folder = Path.Combine(game.Folder, "Assets", "Models", name);
            var jobs = main["include"]!.AsObject().Select(i => (Item: i.Value!, File: Path.GetFullPath(Path.Combine(folder, i.Key)))).Append((Item: main, File: Path.Combine(folder, $"{name}.gltf"))).ToList();
            if (jobs.Any(j => !j.File.StartsWith(folder + Path.DirectorySeparatorChar))) throw new Stop($"{name} wants to write outside its folder");
            Parallel.ForEach(jobs, new() { MaxDegreeOfParallelism = 6 }, j =>
            {
                var digest = (string)j.Item["md5"]!;
                if (!File.Exists(j.File) || Shell.Digest(j.File, digest) != digest) Shell.Fetch((string)j.Item["url"]!, j.File, digest);
            });
            sources["Models/" + name] = new JsonObject { ["from"] = $"https://polyhaven.com/a/{name}", ["by"] = new JsonArray([.. known[name]!["authors"]!.AsObject().Select(a => (JsonNode)a.Key).OrderBy(a => (string)a!)]), ["licence"] = "CC0" };
            Console.WriteLine($"  Models/{name}/{name}.gltf   {jobs.Sum(j => new FileInfo(j.File).Length) / 1e6:0.0} MB");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(book)!);
        File.WriteAllText(book, new JsonObject(sources.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => KeyValuePair.Create(s.Key, s.Value?.DeepClone()))).Pretty());
    }

    /// <summary>Fetches the maps of a scanned surface, writes a material that uses them, and returns what to note about it.</summary>
    static JsonObject Surface(string name, JsonNode about, string detail, string to)
    {
        var files = JsonNode.Parse(Shell.Fetch($"https://api.polyhaven.com/files/{name}"))!.AsObject(); long bytes = 0;
        Parallel.ForEach(new[] { ("Diffuse", "color"), ("Displacement", "height"), ("nor_gl", "normal"), ("Rough", "rough"), ("AO", "ao") }, map =>
        {
            if (files[map.Item1]?.AsObject() is not { } sizes || (sizes[detail] ?? sizes["2k"] ?? sizes["1k"])?["jpg"] is not { } item) return;
            var file = Path.Combine(to, $"{name}_{map.Item2}.jpg"); var digest = (string)item["md5"]!; if (!File.Exists(file) || Shell.Digest(file, digest) != digest) Shell.Fetch((string)item["url"]!, file, digest);
            Interlocked.Add(ref bytes, new FileInfo(file).Length);
        });
        if (!File.Exists(Path.Combine(to, $"{name}_color.jpg"))) throw new Stop($"{name} has no colour picture");
        var material = Path.Combine(to, name + ".mat"); if (!File.Exists(material)) File.WriteAllText(material, $"{{ \"Roughness\": 0.8, \"Surface\": \"Scanned\", \"Params\": [[1, 0, 0, 0]], \"Scans\": [\"Surfaces/{name}\"] }}\n");
        Console.WriteLine($"  Surfaces/{name}   {bytes / 1e6:0.0} MB   in code: Surfaces.Scanned(Scan.Load(\"Surfaces/{name}\")), in a scene: \"Surfaces/{name}.mat\"");
        return new() { ["from"] = $"https://polyhaven.com/a/{name}", ["by"] = new JsonArray([.. about["authors"]!.AsObject().Select(a => (JsonNode)a.Key).OrderBy(a => (string)a!)]), ["licence"] = "CC0", ["metres"] = Wide(about) };
    }

    /// <summary>A surface without seams from one photo of it, and a picture of what became of it.</summary>
    public static (int Code, string Text) Grow(List<string> args, string picture)
    {
        string N(string option, string usual) { var v = args.Option(option) ?? usual; return double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out _) ? v : throw new Stop($"{option} is a number"); }
        var numbers = new[] { N("--metres", "2"), N("--size", "2048"), N("--seed", "1"), N("--relief", "0"), N("--rough", ".8"), N("--even", ".8") }; var game = Game.Take(args);
        if (args.Count != 2) throw new Stop("ara surface [GAME] PHOTO NAME [OUT.png]    for example: ara surface wall.jpg OldWall --metres 1.5"); if (!File.Exists(args[0])) throw new Stop($"There is no photo {args[0]}");
        var name = "Surfaces/" + args[1]; var (code, text) = Shell.Read(game.Build(), ["--shot", picture, "--model", name, "--grow", string.Join('|', [Path.GetFullPath(args[0]), name, .. numbers])]);
        return (code, code == 0 ? $"{text.TrimEnd()}\nIn a scene: \"{name}.mat\". Its pictures are {name}_color.jpg, _height, _normal, _rough and _ao" : text);
    }

    /// <summary>A person or an animal: one the engine has, one that is ready to download, or made here.</summary>
    static void Figure(string name, string to)
    {
        var target = Path.Combine(to, $"{name}.glb"); Directory.CreateDirectory(to);
        var ours = Path.Combine(Engine.Built, "assets", "models", $"{name}.glb");
        if (File.Exists(ours)) File.Copy(ours, target, true);
        else if (Made.TryGetValue(name, out var made)) Shell.Fetch(made.Url, target, made.Digest, name);
        else if (File.Exists(Path.Combine(Engine.Core, "tools", "cast.py")))
        {
            Console.WriteLine($"  Making {name}, once and for all. It can take half a minute");
            var (code, text) = Shell.Read(OperatingSystem.IsWindows() ? "python" : "python3", [Path.Combine(Engine.Core, "tools", "cast.py"), name, "--to", to]);
            if (code != 0) throw new Stop(text.Contains("ModuleNotFoundError") ? "People and animals are put together here, which needs two Python packages: pip install numpy pillow" : text);
        }
        else throw new Stop($"{name} cannot be fetched with this engine");
        Console.WriteLine($"  Models/{name}.glb   {new FileInfo(target).Length / 1e6:0.0} MB");
    }

    /// <summary>What a model looks like from four sides with its sizes, and in words what it is made of. A game shows it, so everything looks as it will there.</summary>
    public static (int Code, string Text) Show(List<string> args, string picture)
    {
        // Figures and scans of the engine need no game of one's own.
        bool alone = args.Count == 1 && (File.Exists(Path.Combine(Engine.Built, "assets", "models", $"{args[0]}.glb")) || File.Exists(Path.Combine(Engine.Built, "scans", $"{args[0]}.scan"))) && Book.IsGame(Directory.GetCurrentDirectory()) == false;
        var game = alone ? Game.Take(["blank"]) : args.Count == 0 ? null : Game.Take(args);
        if (game == null || args.Count == 0) throw new Stop("Which model? For example: ara show knight, or ara show . Models/car.glb");
        return Shell.Read(game.Build(), ["--shot", picture, "--model", args[0]]);
    }
}
[System.Text.Json.Serialization.JsonSerializable(typeof(List<Models.Offer>))] sealed partial class Plain : System.Text.Json.Serialization.JsonSerializerContext;
