using System.IO.Compression;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>Makes a folder and a zip that run on a computer without anything of Ara.</summary>
static class Pack
{
    public static void Run(List<string> args)
    {
        var system = args.Option("--for") ?? Engine.Here; var to = args.Option("--to");
        if (system is not ("windows" or "linux")) throw new Stop("--for takes linux or windows");
        var game = Game.Take(args); var library = Engine.Library(system);
        if (!File.Exists(library)) throw new Stop($"{library} is missing. Build the engine once on {(system == "windows" ? "Windows" : "Linux")} and copy that file here");
        var program = game.Build();
        to = to != null ? Path.GetFullPath(to) : Path.Combine(game.Output("pack"), $"{game.Name}-{system}");
        if (Directory.Exists(to))
        {
            if (Directory.EnumerateFileSystemEntries(to).Any() && !File.Exists(Path.Combine(to, "engine", "surfaces.txt"))) throw new Stop($"{to} holds other files. Choose an empty folder");
            Directory.Delete(to, true);
        }
        string In(params string[] parts) => Path.Combine([to, "engine", .. parts]);
        void Bring(string from, string into) { Directory.CreateDirectory(into); File.Copy(from, Path.Combine(into, Path.GetFileName(from)), true); }
        Directory.CreateDirectory(In());

        Console.WriteLine("Compiling shaders");
        if (Shell.Read(program, ["--cook", In()]) is { Code: not 0 } broken) throw new Stop(broken.Text);

        Console.WriteLine("Publishing");
        string icon = Path.Combine(game.Folder, "icon.png"), drawn = Path.Combine(game.Folder, "icon.ico");
        if (!File.Exists(drawn) && File.Exists(icon)) drawn = Icon(icon, game.Output("icon.ico"));
        game.Publish(to, system, system == "windows" && File.Exists(drawn) ? [$"-p:AraIcon={drawn}"] : []);
        foreach (var extra in Directory.GetFiles(to).Where(f => f.EndsWith(".pdb") || f.EndsWith(".xml"))) File.Delete(extra);
        Bring(library, In()); Bring(Path.Combine(Engine.Built, system == "windows" ? "SDL2.dll" : "libSDL2-2.0.so.0"), In());
        foreach (var part in new[] { "fonts", "leaves", "assets/sounds", "assets/effects", "assets/icons" }) Shell.Copy(Path.Combine(Engine.Built, part), In(part));

        Console.WriteLine("Collecting what starts make");
        var began = DateTime.UtcNow.AddSeconds(-1); // a start touches the files it uses
        var start = Shell.Read(program, ["--shot", game.Output("pack.png"), "--at", "0.1", "--size", "640x360"]);
        if (start.Code != 0) Console.WriteLine($"The game did not start here, so the first start on another computer takes longer:\n{start.Text[Math.Max(0, start.Text.Length - 600)..]}");
        var cache = game.Output("cache"); var names = Named(game.Folder);
        if (Path.Combine(cache, "scans.txt") is var seen && File.Exists(seen)) names.UnionWith(File.ReadAllText(seen).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); // every scan that was ever on screen here
        foreach (var (folder, kind) in new[] { ("scans", "*.scan"), ("assets/models", "*.glb") })
        {
            Directory.CreateDirectory(In(folder));
            foreach (var f in Directory.EnumerateFiles(Path.Combine(Engine.Built, folder), kind)) if (names.Contains(Path.GetFileNameWithoutExtension(f))) Bring(f, In(folder));
        }
        Directory.CreateDirectory(In("ready"));
        if (Directory.Exists(cache)) foreach (var f in Directory.EnumerateFiles(cache)) if (File.GetLastWriteTimeUtc(f) >= began || Path.GetFileName(f) == "levels.bin") Bring(f, In("ready"));
        Shell.Copy(Path.Combine(Engine.Root, "licenses"), In("licenses"));
        foreach (var name in new[] { "LICENSE.txt", "ThirdPartyNotices.txt" }) if (Path.Combine(Dotnet.Home, name) is var text && File.Exists(text)) File.Copy(text, In("licenses", "dotnet-" + name), true);
        if (Directory.Exists(Path.Combine(game.Folder, "Assets"))) Shell.Copy(Path.Combine(game.Folder, "Assets"), Path.Combine(to, "Assets"));
        foreach (var scan in Directory.Exists(Path.Combine(to, "Assets")) ? Directory.GetFiles(Path.Combine(to, "Assets"), "*.scan", SearchOption.AllDirectories) : [])
            foreach (var map in Directory.GetFiles(Path.GetDirectoryName(scan)!, Path.GetFileNameWithoutExtension(scan) + "_*")) // the scan holds what its photos hold in a third of the space
            {
                var name = Path.GetFileNameWithoutExtension(map); bool part = name[(Path.GetFileNameWithoutExtension(scan).Length + 1)..] is "color" or "albedo" or "diff" or "height" or "disp" or "normal" or "nor" or "rough" or "roughness" or "ao" or "occlusion";
                if (part && File.GetLastWriteTimeUtc(map) <= File.GetLastWriteTimeUtc(scan) && !names.Contains(name.ToLowerInvariant())) File.Delete(map);
            }
        foreach (var half in Directory.Exists(Path.Combine(to, "Assets")) ? Directory.GetFiles(Path.Combine(to, "Assets"), "*.scan.part", SearchOption.AllDirectories) : []) File.Delete(half);
        if (File.Exists(icon)) Bring(icon, to);

        var archive = to + ".zip"; File.Delete(archive);
        ZipFile.CreateFromDirectory(to, archive, CompressionLevel.Optimal, true);
        long size = Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        Console.WriteLine($"{to}  {size / 1e6:0} MB\n{archive}  {new FileInfo(archive).Length / 1e6:0} MB");
    }

    // What parts of the engine load by themselves, by the name a game or a scene uses for them
    static readonly Dictionary<string, string[]> brings = new()
    {
        ["Terrain"] = ["grass", "soil", "gravel", "cliff", "sand", "snow"], ["River"] = ["mossrock"], ["Lake"] = ["mossrock"], ["Forest"] = ["bark", "pine"], ["Oak"] = ["bark"], ["Birch"] = ["bark"], ["Dead"] = ["bark"],
        ["Palm"] = ["pine"], ["Pine"] = ["pine"], ["OakBark"] = ["bark"], ["BirchBark"] = ["bark"], ["PineBark"] = ["pine"], ["Fx"] = ["boulder"], ["Explosive"] = ["boulder"], ["Breakable"] = ["boulder"]
    };
    /// <summary>What a game names: the words in its strings, scenes and materials, and the engine's scans and surfaces in its code.</summary>
    static HashSet<string> Named(string folder)
    {
        HashSet<string> names = [], code = [];
        foreach (var f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(folder, f);
            if (path.StartsWith(".ara") || Path.GetExtension(f) is not (".cs" or ".mat" or ".scene" or ".land")) continue;
            var text = File.ReadAllText(f);
            foreach (Match m in Regex.Matches(text, @"\b[A-Z]\w+")) code.Add(m.Value);
            foreach (Match m in Regex.Matches(text, "\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                foreach (Match w in Regex.Matches(m.Groups[1].Value.ToLowerInvariant(), @"\w+")) names.Add(w.Value);
                if (Regex.Match(m.Groups[1].Value, @"^(\w+) \d") is { Success: true } plant) code.Add(char.ToUpper(plant.Groups[1].Value[0]) + plant.Groups[1].Value[1..].ToLowerInvariant()); // a plant in a scene: "oak 1 9"
            }
            foreach (Match m in Regex.Matches(text, @"\bScan\.(\w+)")) names.Add(m.Groups[1].Value.ToLowerInvariant());
        }
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(Engine.Core, "Ara", "Surfaces.cs")), @"\[""(\w+)""\] = \[([^\]]+)\]"))
            if (code.Contains(m.Groups[1].Value)) foreach (Match w in Regex.Matches(m.Groups[2].Value, @"\w+")) names.Add(w.Value);
        foreach (var (part, scans) in brings) if (code.Contains(part)) names.UnionWith(scans);
        return names;
    }

    /// <summary>A Windows icon that holds the PNG as it is.</summary>
    static string Icon(string png, string target)
    {
        var data = File.ReadAllBytes(png); int w = data[18] << 8 | data[19], h = data[22] << 8 | data[23];
        if (Math.Max(w, h) > 256) throw new Stop("icon.png can be at most 256 x 256 for Windows");
        using var f = new BinaryWriter(File.Create(target));
        f.Write((short)0); f.Write((short)1); f.Write((short)1); f.Write((byte)w); f.Write((byte)h); f.Write((short)0); f.Write((short)1); f.Write((short)32); f.Write(data.Length); f.Write(22); f.Write(data);
        return target;
    }
}
