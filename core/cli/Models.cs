using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>
/// Free models. Things come from Poly Haven (CC0, no credit needed) and land in Assets/Models/NAME/NAME.gltf of the game with their textures. People and animals come from
/// Microsoft Rocketbox (MIT, keep the notice), have all movements of the engine's own figures and land in Assets/Models/NAME.glb. Assets/sources.json remembers where every one came from.
/// </summary>
static class Models
{
    static JsonObject Catalog()
    {
        var file = Path.Combine(Book.Folder, "models.json");
        if (!File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(7)) Shell.Fetch("https://api.polyhaven.com/assets?type=models", file);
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

    /// <summary>Models whose name, tags or categories have all the words. With none, the categories.</summary>
    public static void Find(List<string> words)
    {
        var all = Catalog();
        if (words.Count == 0)
        {
            foreach (var g in all.SelectMany(m => Words(m.Value!["categories"])).CountBy(c => c).OrderByDescending(g => g.Value)) Console.WriteLine($"  {g.Key,-22} {g.Value}");
            Console.WriteLine($"  {"person",-22} {Figures.Values.Count(w => !Animal(w))}\n  {"animal",-22} {Figures.Values.Count(Animal)}");
            return;
        }
        var found = new List<(int Words, string Line)>();
        int Fits(string text) => words.Count(w => Regex.IsMatch(text, $@"(\b|_){Regex.Escape(w.Length > 4 && w.EndsWith('s') ? w[..^1] : w)}", RegexOptions.IgnoreCase));
        foreach (var (name, m) in all.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var size = m!["dimensions"] is JsonArray d ? string.Join(" x ", d.Select(v => ((double)v! / 1000).ToString("0.0"))) + " m" : "";
            found.Add((Fits(string.Join(' ', [name, (string)m["name"]!, .. Words(m["tags"]), .. Words(m["categories"])])), $"  {name,-34} {(long?)m["polycount"] ?? 0,8} triangles   {size,-20} {string.Join(", ", Words(m["categories"]).Take(3))}"));
        }
        foreach (var (name, about) in Figures) found.Add((Fits($"{name} {name.Replace('_', ' ')} {about}{(Animal(about) ? "" : " person people human character")}"), $"  {name,-34} {(Animal(about) ? "animal" : "person"),-20} moves   {about}"));
        // All of the words if anything has them all, else as many as possible
        int most = found.Max(f => f.Words); if (most == 0) { Console.WriteLine("Nothing found. Other words, or none for the categories."); return; }
        var hits = found.Where(f => f.Words == most).ToList(); if (most < words.Count) Console.WriteLine($"Nothing has all of these words. With {(most == 1 ? "one" : most.ToString())} of them:");
        foreach (var f in hits.Take(80)) Console.WriteLine(f.Line);
        Console.WriteLine(hits.Count > 80 ? $"and {hits.Count - 80} more. Another word makes it fewer" : $"{hits.Count} models");
    }

    public static void Get(List<string> args)
    {
        var detail = args.Option("--detail") ?? "1k"; var game = Game.Take(args);
        if (args.Count == 0) throw new Stop("Which model? Look for one with: ara find WORDS");
        var things = args.Where(n => !Figures.ContainsKey(n)).ToList(); var known = things.Count > 0 ? Catalog() : [];
        foreach (var n in things) if (!known.ContainsKey(n))
        {
            var close = known.Select(k => k.Key).Concat(Figures.Keys).Where(k => Regex.Split(n.ToLowerInvariant(), @"\W|_").Any(w => w.Length > 2 && k.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(6).ToList();
            throw new Stop($"There is no model {n}.{(close.Count > 0 ? $" Close: {string.Join(", ", close)}" : "")}");
        }
        var book = Path.Combine(game.Folder, "Assets", "sources.json"); var sources = File.Exists(book) ? JsonNode.Parse(File.ReadAllText(book))!.AsObject() : [];
        foreach (var name in args.Except(things))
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

    /// <summary>A person or an animal: one the engine has, one that is ready to download, or made here.</summary>
    static void Figure(string name, string to)
    {
        var target = Path.Combine(to, $"{name}.glb"); Directory.CreateDirectory(to);
        var ours = Path.Combine(Engine.Built, "assets", "models", $"{name}.glb");
        if (File.Exists(ours)) File.Copy(ours, target, true);
        else if (Made.TryGetValue(name, out var made)) Shell.Fetch(made.Url, target, made.Digest, name);
        else if (File.Exists(Path.Combine(Engine.Core, "tools", "cast.py")))
        {
            Console.WriteLine($"  Making {name}. An animal takes half a minute");
            var (code, text) = Shell.Read(OperatingSystem.IsWindows() ? "python" : "python3", [Path.Combine(Engine.Core, "tools", "cast.py"), name, "--to", to]);
            if (code != 0) throw new Stop(text.Contains("ModuleNotFoundError") ? "People and animals are put together here, which needs two Python packages: pip install numpy pillow" : text);
        }
        else throw new Stop($"{name} cannot be fetched with this engine");
        Console.WriteLine($"  Models/{name}.glb   {new FileInfo(target).Length / 1e6:0.0} MB");
    }

    /// <summary>What a model looks like from four sides with its sizes, and in words what it is made of. A game shows it, so everything looks as it will there.</summary>
    public static (int Code, string Text) Show(List<string> args, string picture)
    {
        // Figures of the engine need no game of one's own.
        bool alone = args.Count == 1 && File.Exists(Path.Combine(Engine.Built, "assets", "models", $"{args[0]}.glb")) && Book.IsGame(Directory.GetCurrentDirectory()) == false;
        var game = alone ? Game.Take(["blank"]) : args.Count == 0 ? null : Game.Take(args);
        if (game == null || args.Count == 0) throw new Stop("Which model? For example: ara show knight, or ara show . Models/car.glb");
        return Shell.Read(game.Build(), ["--shot", picture, "--model", args[0]]);
    }
}
