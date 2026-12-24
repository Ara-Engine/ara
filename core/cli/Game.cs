using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>A folder with a game in it.</summary>
sealed record Game(string Folder)
{
    string Project => Directory.EnumerateFiles(Folder, "*.csproj").Order().First();
    public string Name => Path.GetFileNameWithoutExtension(Project);
    public string Output(string name) => Path.Combine(Folder, ".ara", name);
    /// <summary>An example says what it is in the first comment of its Game.cs.</summary>
    public string About => Path.Combine(Folder, "Game.cs") is var f && File.Exists(f) && File.ReadLines(f).FirstOrDefault(l => l.Trim() != "") is { } first && first.StartsWith("//") ? first[2..].Trim() : "";

    static string Games => Path.Combine(Engine.Root, "games");
    public static IEnumerable<Game> Examples => Directory.Exists(Games) ? Directory.GetDirectories(Games).Where(d => File.Exists(Path.Combine(d, "Game.cs"))).Order(StringComparer.Ordinal).Select(d => new Game(d)) : [];

    static string? Named(string word) => word.StartsWith('-') ? null : new[] { word, Path.Combine(Games, word), Path.Combine(Engine.Root, word) }.FirstOrDefault(Book.IsGame) is { } found ? Path.GetFullPath(found) : null;
    static string? Around() { for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent) if (Book.IsGame(d.FullName)) return d.FullName; return null; }
    /// <summary>Take the game off the front of the arguments, or the one around the current folder.</summary>
    public static Game Take(List<string> args)
    {
        if (args.Count > 0 && Named(args[0]) is { } named) { args.RemoveAt(0); return new(named); }
        return Around() is { } here ? new(here) : throw new Stop($"{(args.Count > 0 && !args[0].StartsWith('-') ? $"No game called {args[0]}" : "No game in this folder")}. Give a folder, or one of the examples: {string.Join(", ", Examples.Select(e => e.Name))}");
    }
    /// <summary>The command line of the engine this game was made with, when that is another one.</summary>
    public static string? Elsewhere(List<string> args)
    {
        if ((args.Count > 0 && Named(args[0]) is { } named ? named : Around()) is not { } folder) return null;
        var text = File.ReadAllText(new Game(folder).Project);
        if (Regex.Match(text, "Import Project=\"([^\"]*core/Game\\.props)\"") is { Success: true } import) // straight from an engine, as the examples do
            return Path.GetFullPath(Path.Combine(folder, import.Groups[1].Value, "..", "..")) is var root && !Book.Same(root, Engine.Root) && Book.IsGame(folder) && File.Exists(new Book.Installed(root, "", false).Tool) ? new Book.Installed(root, "", false).Tool : null;
        var wanted = Book.VersionOf(folder);
        if (wanted == "" || wanted == Engine.Version) return null;
        var name = args.Count > 0 && Named(args[0]) != null ? args[0] : ".";
        var tool = Book.Installs.Find(e => e.Version == wanted)?.Tool ?? throw new Stop($"{Path.GetFileName(folder)} was made with Ara {wanted}, which is not on this computer.\n  ara engine get {wanted}     to get it\n  ara upgrade {name}     to move the game to {Engine.Version}");
        Console.Error.WriteLine($"With Ara {wanted}, the engine this game was made with. To move it to {Engine.Version}: ara upgrade {name}"); return tool;
    }

    public Game Remember() { if (Path.GetDirectoryName(Folder) != Games) Book.Remember(Folder); Book.Know(Engine.Root); return this; }

    /// <summary>A game names the version of its engine, and .ara/engine.props says where that is on this computer.</summary>
    void Link()
    {
        if (!File.ReadAllText(Project).Contains(".ara/engine.props")) return;
        var file = Output("engine.props"); var text = $"<Project><Import Project=\"{Path.Combine(Engine.Core, "Game.props")}\" /></Project>\n";
        if (File.Exists(file) && File.ReadAllText(file) == text) return;
        Directory.CreateDirectory(Output("")); File.WriteAllText(file, text);
    }
    /// <summary>Errors of the compiler the short way: file, line, message.</summary>
    string Short(string text)
    {
        var lines = text.Split('\n').Where(l => l.Contains("error")).Select(l => Regex.Replace(l.Trim(), @" \[[^\]]*\]$", "").Replace(Folder + Path.DirectorySeparatorChar, "")).Distinct().ToList();
        return lines.Count > 0 ? string.Join('\n', lines) : text;
    }
    /// <summary>Compile. Returns the errors, or nothing.</summary>
    public string Compile(out string program)
    {
        program = Path.Combine(Output("bin"), Name + (OperatingSystem.IsWindows() ? ".exe" : ""));
        if (!File.Exists(Engine.Library(Engine.Here))) throw new Stop("The engine is not built yet. Run: ara setup");
        Link();
        var (code, text) = Shell.Read(Dotnet.Program, ["build", "-v", "q", "-nologo", Folder]);
        return code == 0 ? "" : Short(text);
    }
    public string Build() => Compile(out var program) is { Length: > 0 } errors ? throw new Stop(errors) : program;
    public int Play(IEnumerable<string> args) { var program = Build(); if (Advice() is { Length: > 0 } text) Console.Error.WriteLine(text); return Shell.Run(program, args); }
    /// <summary>What makes pictures and tests differ from one time to the next.</summary>
    public string Advice()
    {
        foreach (var file in Directory.EnumerateFiles(Folder, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(".ara")))
            if (File.ReadLines(file).Select((line, i) => (line, i)).FirstOrDefault(x => Regex.IsMatch(x.line, @"(?<!//.*)\b(new (System\.)?Random\(\)|Random\.Shared)")) is { line: not null } found)
                return $"note: {Path.GetRelativePath(Folder, file)}:{found.i + 1} uses System.Random without a seed, so every picture and test is a little different. Rng.Game, or new Rng(5), gives the same game every time";
        return "";
    }
    public void Publish(string to, string system, IEnumerable<string> options)
    {
        var (code, text) = Shell.Read(Dotnet.Program, ["publish", Folder, "-v", "q", "-nologo", "-r", system == "windows" ? "win-x64" : "linux-x64", $"-p:AraPack={system}", $"-p:AraOutput={Output("pack-build")}/", .. options, "-o", to]);
        if (code != 0) throw new Stop(Short(text));
    }

    public static Game New(List<string> args)
    {
        var from = args.Option("--from"); if (from == null && args.Count == 2) { from = args[1]; args.RemoveAt(1); } // "ara new Sea splash" says it too
        from ??= "start"; var source = Path.Combine(Games, from);
        if (!Book.IsGame(source)) throw new Stop($"No example called {from}. There are: {string.Join(", ", Examples.Select(e => e.Name))}");
        if (args.Count != 1) throw new Stop("Give the new game a name: ara new MyGame");
        if (args[0].StartsWith('-')) throw new Stop($"A game cannot be called {args[0]}. See: ara help");
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[0])); var title = Path.GetFileName(target);
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any()) throw new Stop($"{target} is not empty");
        var name = Regex.Replace(title, @"\W", ""); if (name == "") name = "Game";
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var path = Path.GetRelativePath(source, f);
            if (path.StartsWith(".ara") || path.EndsWith(".csproj") || path == "log.txt") continue;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(target, path))!); File.Copy(f, Path.Combine(target, path));
        }
        Directory.CreateDirectory(Path.Combine(target, ".ara")); if (Path.Combine(Engine.Root, "docs", "pictures", from + ".jpg") is var picture && File.Exists(picture)) File.Copy(picture, Path.Combine(target, ".ara", "cover.jpg")); // until it has one of its own
        File.WriteAllText(Path.Combine(target, name + ".csproj"), $"""
            <Project>
              <PropertyGroup>
                <AraVersion>{Engine.Version}</AraVersion>
              </PropertyGroup>
              <!-- Written by "ara": where that engine is on this computer -->
              <Import Project=".ara/engine.props" />
            </Project>

            """);
        File.WriteAllText(Path.Combine(target, ".gitignore"), ".ara/\n");
        var tool = Path.GetFullPath(Engine.Tool); var guide = Path.Combine(Engine.Core, "GUIDE.md");
        File.WriteAllText(Path.Combine(target, "AGENTS.md"), $"""
            # {title}

            A game on Ara {Engine.Version}, written in C#. `ara` is {tool}.

            - Begin with `ara guide`: the whole idea in two pages, and the topics there are. `ara guide sea` is all about one of them, `ara api Vehicle` has the exact names. The whole text is {guide}, but it is long: look up what you need.
            - The examples in {Games} are the best source to copy from. `ara games` says what each one shows.
            - `ara shot . out.png --at 2` shows what the game looks like. Look at the picture after every visual change.
            - `--input "W@0-3,Space@1"` plays with scripted input first, `--at 1..3` shows nine moments of a movement on one picture, `--look Player` one thing from close by, `--do Class.Method` calls a static method of yours that brings the game to a moment.
            - `ara find WORDS` and `ara get . NAME` bring free models, `ara show . NAME out.png` shows one from four sides with its size. Look before you place it. `ara sounds` lists the sounds that are there.
            - `ara test .` runs the methods marked `[Test]`, which play the game at full speed.
            - The MCP server `ara mcp` offers the same as tools, plus a running game that can be stepped, looked at and changed: the fastest way to try things.
            - `ara check . out.png` finds what is easily overlooked, with a picture of each: things in the air or in the ground, flickering surfaces, missing files, texts that are cut. Run it before you call a place done.
            - When somebody says that something went wrong while they played: `ara shot . out.png --replay last --at -5` shows what they saw five seconds before they stopped, `ara film . out.mp4 --replay last --at 60` more of it.
            - Chance comes from `Rng.Game`, so the same input always gives the same game.
            - Game code is in `*.cs`, files in `Assets/`, surface shaders in `Shaders/`. `.ara/` is generated.

            """);
        File.WriteAllText(Path.Combine(target, ".mcp.json"), new System.Text.Json.Nodes.JsonObject { ["mcpServers"] = new System.Text.Json.Nodes.JsonObject { ["ara"] = new System.Text.Json.Nodes.JsonObject { ["command"] = OnPath ? "ara" : tool, ["args"] = new System.Text.Json.Nodes.JsonArray("mcp") } } }.Pretty());
        var code = Path.Combine(target, "Game.cs");
        if (File.Exists(code)) File.WriteAllText(code, new Regex("App\\.Run\\(args, \"[^\"]*\"").Replace(File.ReadAllText(code), $"App.Run(args, \"{title.Replace("$", "$$")}\"", 1));
        var game = new Game(target); game.Link(); game.Remember();
        Console.WriteLine($"{title} is ready.\n  cd {args[0]}\n  ara edit     or  ara run");
        return game;
    }
    static bool OnPath => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Any(p => p != "" && (File.Exists(Path.Combine(p, "ara")) || File.Exists(Path.Combine(p, "ara.exe")) || File.Exists(Path.Combine(p, "ara.cmd"))));

    /// <summary>Move to this engine and see whether it still builds.</summary>
    public void Upgrade()
    {
        var old = Book.VersionOf(Folder);
        if (old == "") throw new Stop($"{Name} names no version. It takes the engine its project file points to");
        File.WriteAllText(Project, File.ReadAllText(Project).Replace($"<AraVersion>{old}<", $"<AraVersion>{Engine.Version}<"));
        Console.WriteLine($"{Name} is on Ara {Engine.Version} now{(old == Engine.Version ? "" : $" and was on {old}")}");
        if (Compile(out _) is { Length: > 0 } errors) throw new Stop($"These parts need a change:\n{errors}");
    }
}
