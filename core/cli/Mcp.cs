using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>
/// The engine as tools for an AI agent, over the Model Context Protocol: JSON messages, one per line, on standard input and output.
/// The agent edits the files of a game itself. What it needs help with is seeing and playing: pictures come back as pictures, and one game can stay open and go on step by step.
/// </summary>
sealed class Mcp
{
    sealed record Tool(string Name, string About, JsonObject Schema, Func<JsonObject, JsonArray> Do);
    readonly List<Tool> tools = [];
    readonly TextWriter wire = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    Live? live;

    const string Intro = """
        Ara is a game engine for C#. A game is a folder with a .csproj, *.cs files, Assets/ and Shaders/. Edit those files yourself; these tools build, show and play the game.
        Before writing code call "guide" without a topic once: it is the whole idea of the engine in a few minutes. Use "api" to look up exact names.
        After every visual change take a "shot" and look at it. "It builds" says nothing about how it looks. Try rules and controls with "play" and "step", or with [Test] methods and "test".
        "frame" says why a pixel looks as it does and what the time goes to.
        "check" finds mistakes that are easy to overlook, with a picture of each: call it before you say that a place is done.
        When the person you work for says that something went wrong while they played, look at it: "shot" with replay: "last" and at: -5.
        Start a new game with "new" from the example that is closest, and copy from the examples in the engine's games folder.
        """;

    public Mcp()
    {
        const string game = "Folder of the game, or the name of an example. Without it the current folder.";
        const string input = "Keys, buttons and mouse with the seconds they are held, from now: W@0-3,Space@1.2,Mouse=4:0@1-2 or Click=Play@1 for the button with that name, Click=960:540@1 for a place (screen 1080 high), At=960:540@1 only points, Type=Ada@2, PadA@1, LY=1@0-2";
        const string replay = "last: what the player did in the last game in a window, input for input, so at is a moment of that. before is the one before, or a file last.play that somebody sent";
        const string look = "Look at one thing instead: a node by name, #number, a component or x,y,z. The camera finds a place that shows all of it, or stands at eye: x,y,z"; const string eye = "Look from x,y,z,pitch,yaw,fov instead of the game's camera. +20 as y is above the ground there. Left-handed: Y up, yaw 0 looks along +Z, positive pitch looks down";
        Add("guide", "How to make games with Ara. Without a topic: the idea, how things fit together, and the list of topics.", [("topic", "A heading of the guide, or words in one")],
            a => Say(Manual.Guide(Text(a, "topic"), Engine.Core)));
        Add("api", "Find types and members of the engine by name or by what they do.", [("!search", "Words such as 'Vehicle' or 'spawn particles'")], a => Say(Manual.Api(Text(a, "search")!, Engine.Core)));
        Add("sounds", "The sounds that come with the engine and what each is: steps, hits, weapons, weather, animals, music, the interface.", [("words", "Such as 'sword' or 'loop'")], a => Say(Manual.Sounds(Text(a, "words"), Path.Combine(Engine.Built, "assets", "sounds"))));
        Add("games", "The examples that come with the engine, and the games on this computer.", [], a => Say("Examples in " + Path.Combine(Engine.Root, "games") + "\n" + string.Join('\n', Game.Examples.Select(e => $"  {e.Name}: {e.About}")) + "\nGames\n" + string.Join('\n', Book.Projects.Select(p => $"  {p.Path}"))));
        Add("new", "Start a game in a new folder.", [("!folder", "Where. Its last part is the name of the game"), ("from", "The example to begin from. Without it: start")],
            a => Say(Quiet(() => Game.New(Text(a, "from") is { } from ? ["--from", from, Text(a, "folder")!] : [Text(a, "folder")!]))));
        Add("build", "Compile a game and list the errors.", [("game", game)], a => { var g = At(a); return Say(g.Compile(out _) is { Length: > 0 } errors ? errors : "It builds" + (g.Advice() is { Length: > 0 } note ? "\n" + note : "")); });
        Add("shot", "Pictures of a game from its start, always the same for the same arguments. Builds first.",
            [("game", game), ("at", "Second of game time, several: 1,2.5,4, or nine from one to another on one picture: 1..3, which shows movement. With replay also -5, five seconds before its end"), ("replay", replay), ("sheet", "Several times on one picture", "boolean"), ("input", input), ("look", look), ("eye", eye), ("bare", "Without the interface", "boolean"), ("size", "Such as 1280x720, which it is without this"), ("scene", "A scene file such as Assets/Level.scene"), ("do", "Call this static method of the game first, such as Night.Dawn. Write one that brings the game to a moment which takes long to play to"), ("set", "Weather.Rain=1,Picture.Exposure=1.4,Robot.Speed=4"), ("quality", "low, medium, high or ultra"), ("buffer", "As a second picture only one property of what is seen: colours, normals, roughness, metal, light, or a part of the renderer: ao, gi, shadow, reflections, velocity, depth"), ("truth", "Also the same moment as a path tracer lights it, and a map of where the game's picture is wrong. Takes a minute. Use it to judge light and materials", "boolean"), ("noise", "Also how much grain and flicker the picture has, and a map of where. Use it with at while something moves", "boolean"), ("stats", "Times per render pass", "boolean"), ("command", "Lines for the console first, such as: speed .5; god"), ("sketch", "With the lines and values that the code draws with Sketch", "boolean"), ("language", "In this language, such as ar"), ("file", "Keep the picture here too")],
            a => Shot(At(a), a));
        Add("film", "A film with sound of a game.", [("game", game), ("!file", "Where to save it, .mp4"), ("at", "Second it begins", "number"), ("seconds", "How long", "number"), ("input", input), ("replay", replay), ("size", "Such as 1920x1080"), ("look", look), ("eye", eye)],
            a => Say(Report(Shell.Read(At(a).Build(), ["--film", Path.GetFullPath(Text(a, "file")!), .. Pass(a, "at", "seconds", "input", "replay", "size", "look", "eye")]))));
        Add("hear", "What a game sounds like, without having to listen: a picture of its tones, how loud each group is, and every sound with its times. Finds sounds that are missing, too loud, too quiet, too far away or never played.",
            [("game", game), ("at", "Second it begins", "number"), ("seconds", "How long, 10 without it", "number"), ("input", input), ("replay", replay), ("do", "Call this static method of the game first"), ("command", "Lines for the console first"), ("file", "Keep the sound here, .wav")],
            a =>
            {
                var file = Path.ChangeExtension(Picture(), ".wav"); var run = Shell.Read(At(a).Build(), ["--hear", file, .. Pass(a, "at", "seconds", "input", "replay", "do", "command")]); var seen = Path.ChangeExtension(file, ".png");
                if (Text(a, "file") is { } keep && File.Exists(file)) File.Copy(file, Path.GetFullPath(keep), true); return File.Exists(seen) ? Show(seen, Clean(run.Text)) : throw new Stop(Report(run));
            });
        Add("check", "Let the engine look for mistakes in a game: the same thing twice in one place, surfaces that flicker, things that hang in the air, are buried or fell out of the world, large things without a body, a black picture, files that are missing, texts that are cut, too small or lie on each other in windows of three shapes. A picture shows each one. Do this whenever a place has changed.",
            [("game", game), ("at", "Second of game time, 3 without it", "number"), ("scene", "A scene file"), ("do", "Call this static method of the game first"), ("input", input), ("replay", replay)],
            a => { var file = Picture(); var g = At(a); var run = Shell.Read(g.Build(), ["--check", file, .. Pass(a, "at", "scene", "do", "input", "replay")]); var text = Clean(run.Text) + (g.Advice() is { Length: > 0 } note ? "\n" + note : ""); return File.Exists(file) ? Show(file, text) : throw new Stop(Report(run)); });
        Add("frame", "Take one picture of a game apart, as a frame debugger does: every pass of the renderer with its time on the graphics card, triangles, how often it drew over a pixel and what it wrote, with a picture of each. With pixel: what that pixel shows, its material, the lamps that reach it or what is in their way, and its value after every pass. Use it when something is too dark, too bright, missing, flickers or is slow.",
            [("game", game), ("at", "Second of game time, 3 without it", "number"), ("pass", "Only this one in full, by the number that the list gives it", "integer"), ("pixel", "x,y in a picture of this size, such as 640,360"), ("size", "Such as 1280x720, which it is without this. Times depend on it"), ("quality", "low, medium, high or ultra"), ("scene", "A scene file"), ("do", "Call this static method of the game first"), ("input", input), ("replay", replay), ("look", look), ("eye", eye)],
            a => { var file = Picture(); bool all = Text(a, "pixel") == null; var run = Shell.Read(At(a).Build(), ["--frame", .. all ? [file] : Array.Empty<string>(), .. Pass(a, "at", "pass", "pixel", "size", "quality", "scene", "do", "input", "replay", "look", "eye")]); string[] seen = [.. Enumerable.Range(1, 9).Select(i => i == 1 ? file : Path.ChangeExtension(file, null) + $"-{i}.jpg").TakeWhile(File.Exists)]; return seen.Length > 0 ? Show(seen, Clean(run.Text)) : Say(Report(run)); });
        Add("test", "Run the [Test] methods of a game.", [("game", game), ("filter", "Only tests with this in their name, several with commas")], a => Say(Report(Shell.Read(At(a).Build(), Text(a, "filter") is { } f ? ["--test", f] : ["--test"]))));
        Add("pack", "Make a folder and a zip that run on any PC. Takes a minute or more.", [("game", game), ("for", "windows or linux. Without it this system")], a => Say(Quiet(() => Pack.Run(Text(a, "for") is { } system ? [At(a).Folder, "--for", system] : [At(a).Folder]))));
        Add("models", "Search free models and scanned surfaces: props, plants, rocks, furniture, people of every trade, animals, and with the word surface materials such as brick, planks, moss or leather. The first ones come with a small picture. Without words: the categories.", [("words", "Such as 'wooden barrel', 'police woman' or 'surface mossy brick'"), ("pictures", "So many of them, 12 without it, up to 40", "integer")], a =>
            {
                List<Models.Offer> found = []; var text = Quiet(() => found = Models.Find([.. (Text(a, "words") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)]));
                var some = found.Take(Math.Clamp((int?)a["pictures"] ?? 12, 0, 40)).ToList(); var files = new string?[some.Count]; Parallel.For(0, some.Count, new() { MaxDegreeOfParallelism = 8 }, i => files[i] = Models.Picture(some[i]));
                var answer = Say(text); for (int i = 0; i < files.Length; ++i) if (files[i] is { } f) { answer.Add(Say(some[i].Name)[0]!.DeepClone()); answer.Add(Show(f, "")[0]!.DeepClone()); }
                return answer;
            });
        Add("get", "Put models or surfaces from that search into a game. People and animals come with movements.", [("game", game), ("!models", "Names, separated by spaces"), ("detail", "1k, 2k or 4k textures")],
            a => Say(Quiet(() => Models.Get([At(a).Folder, .. Text(a, "models")!.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries), .. Text(a, "detail") is { } detail ? (string[])["--detail", detail] : []]))));
        Add("surface", "Grow a surface without seams or repeats from one photo of it (texture synthesis), with its relief and gloss, and see it on a wall, a floor and a ball. Any photo from straight above will do, one you made or found too.",
            [("game", game), ("!photo", "The image file"), ("!name", "What to call it, such as OldWall"), ("metres", "What the photo shows from left to right, 2 without it", "number"), ("size", "Pixels of the result, 2048 without it", "integer"), ("relief", "How deep it is in metres. Without it the engine chooses, below 0 the light parts lie deep", "number"), ("rough", "0 is a mirror, 1 is chalk, .8 without it", "number"), ("seed", "Another number gives another arrangement", "integer")],
            a => { var file = Picture(); var run = Models.Grow([At(a).Folder, Path.GetFullPath(Text(a, "photo")!), Text(a, "name")!, .. new[] { "metres", "size", "relief", "rough", "seed" }.Where(k => a[k] != null).SelectMany(k => (string[])["--" + k, a[k]!.ToString()])], file); return File.Exists(file) ? Show(file, Clean(run.Text)) : throw new Stop(Report(run)); });
        Add("show", "What a model looks like from four sides on squares of a metre, how large it is, and its parts, materials, bones and movements. Look before you place it.", [("game", game), ("!model", "A file such as Models/car/car.gltf, its name, or a figure of the engine: " + "knight, raider, ogre, goblin, scout, hunter, soldier, guard, worker, man, woman, elder, horse, deer, dog, sheep, goat")],
            a => { var file = Picture(); var one = Text(a, "model")!; var run = Models.Show(Text(a, "game") is { } g ? [g, one] : [one], file); return File.Exists(file) ? Show(file, Clean(run.Text)) : throw new Stop(Report(run)); });

        Add("play", "Build a game and keep it running, without a window and without time going on by itself. Ends the one before. Use step, look, nodes, node and change with it.",
            [("game", game), ("scene", "A scene file"), ("do", "Call this static method of the game first"), ("replay", replay + ". Then step without input goes on with it, and with input you take over"), ("at", "With replay: the second to begin at, or -5 for five before its end", "number"), ("size", "Such as 1280x720")], a =>
            {
                live?.Dispose(); live = null; var g = At(a); live = new(g.Build(), [.. Text(a, "size") is { } size ? ["--size", size] : a["replay"] == null ? (string[])["--size", "1280x720"] : [], .. Pass(a, "scene", "do", "command", "language", "replay", "at")]);
                return Say($"{live.Title} is running at {live.Now:0.##} s\n{live.Log()}");
            });
        Add("step", "Let the running game go on, with input, and see what it looks like then.", [("seconds", "How long, 1 without it", "number"), ("input", input), ("pictures", "So many moments of that time on one picture, up to 24, which shows movement", "integer"), ("look", look), ("blind", "No picture", "boolean")], a => Step(a));
        Add("look", "The running game at this moment from another place.", [("look", look), ("eye", eye)], a => { var file = Picture(); Playing.Ask(new() { ["do"] = "look", ["eye"] = Text(a, "eye"), ["look"] = Text(a, "look"), ["file"] = file }); return Show(file, ""); });
        Add("nodes", "What is in the running game: names, numbers, places, components.", [("under", "Only below this node"), ("depth", "Levels, 3 without it", "integer"), ("find", "Only nodes with this name, tag or component")],
            a => Say((string)Playing.Ask(new() { ["do"] = "nodes", ["under"] = a["under"]?.DeepClone(), ["depth"] = a["depth"]?.DeepClone(), ["find"] = a["find"]?.DeepClone() })["text"]!));
        Add("node", "All values of one node of the running game. 'Weather' and 'Picture' show those settings.", [("!node", "Its name, a path such as House/Door, or its number: #12")], a => Say((string)Playing.Ask(new() { ["do"] = "node", ["node"] = Text(a, "node") })["text"]!));
        Add("change", "Change the running game to try something. The files of the game stay as they are.",
            [("!node", "Name, path or #number, or 'Weather' or 'Picture'"), ("values", "Such as {\"Health.Max\": 200, \"Position\": [0, 5, 0]}, for Weather and Picture just {\"Rain\": 1}", "object"), ("new", "Make a node with this name", "boolean"), ("add", "Components to add", "array"), ("remove", "Components to remove", "array"), ("destroy", "Remove the node", "boolean")],
            a => { var order = (JsonObject)a.DeepClone(); order["do"] = "change"; return Say((string)Playing.Ask(order)["text"]!); });
        Add("call", "Call a static method of the running game that takes nothing, such as Night.Dawn, or run a line of the console of the game: 'speed .5', 'fly', 'god', and 'help' for what there is. [Command] in the code of the game adds more.", [("!name", "Class and name of the method, or the line")], a => Say((string)Playing.Ask(new() { ["do"] = "call", ["name"] = Text(a, "name") })["text"]!));
        Add("stop", "End the running game.", [], a => { live?.Dispose(); live = null; return Say("Stopped"); });
    }

    /// <summary>What a tool takes. One that must be given has a ! in front of its name.</summary>
    readonly record struct Take(string Name, string About, string Type = "string")
    {
        public static implicit operator Take((string, string) t) => new(t.Item1, t.Item2);
        public static implicit operator Take((string, string, string) t) => new(t.Item1, t.Item2, t.Item3);
    }
    void Add(string name, string about, Take[] takes, Func<JsonObject, JsonArray> act)
    {
        var fields = new JsonObject(); var needed = new JsonArray();
        foreach (var (field, text, type) in takes)
        {
            var key = field.TrimStart('!'); var schema = new JsonObject { ["type"] = type, ["description"] = text };
            if (type == "array") schema["items"] = new JsonObject { ["type"] = "string" };
            fields[key] = schema; if (field[0] == '!') needed.Add((JsonNode)key);
        }
        tools.Add(new(name, about, new() { ["type"] = "object", ["properties"] = fields, ["required"] = needed }, act));
    }

    // ---- the protocol
    public int Serve()
    {
        while (Console.In.ReadLine() is { } line)
        {
            if (line.Trim() == "") continue;
            JsonNode? id = null;
            try
            {
                var m = JsonNode.Parse(line)!.AsObject(); id = m["id"]?.DeepClone(); var p = m["params"] as JsonObject ?? [];
                if (id == null) continue; // a notification
                switch ((string?)m["method"])
                {
                    case "initialize":
                        Answer(id, new() { ["protocolVersion"] = (string?)p["protocolVersion"] ?? "2025-06-18", ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() }, ["serverInfo"] = new JsonObject { ["name"] = "ara", ["title"] = "Ara", ["version"] = Engine.Version }, ["instructions"] = Intro });
                        break;
                    case "ping": Answer(id, []); break;
                    case "tools/list": Answer(id, new() { ["tools"] = new JsonArray([.. tools.Select(t => (JsonNode)new JsonObject { ["name"] = t.Name, ["description"] = t.About, ["inputSchema"] = t.Schema.DeepClone() })]) }); break;
                    case "tools/call": Answer(id, Call((string?)p["name"], p["arguments"] as JsonObject ?? [])); break;
                    case var other: Send(new() { ["id"] = id, ["error"] = new JsonObject { ["code"] = -32601, ["message"] = $"No method {other}" } }); break;
                }
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or NullReferenceException) { Send(new() { ["id"] = id, ["error"] = new JsonObject { ["code"] = -32700, ["message"] = e.Message } }); }
        }
        live?.Dispose();
        return 0;
    }
    JsonObject Call(string? name, JsonObject args)
    {
        var tool = tools.Find(t => t.Name == name);
        if (tool == null) return new() { ["content"] = Say($"No tool {name}. There are: {string.Join(", ", tools.Select(t => t.Name))}"), ["isError"] = true };
        foreach (var field in tool.Schema["required"]!.AsArray()) if (args[(string)field!] == null) return new() { ["content"] = Say($"{name} needs {field}"), ["isError"] = true };
        foreach (var a in args) if (tool.Schema["properties"]![a.Key] == null) return new() { ["content"] = Say($"{name} has no {a.Key}. It takes: {string.Join(", ", tool.Schema["properties"]!.AsObject().Select(p => p.Key))}"), ["isError"] = true };
        try { return new() { ["content"] = tool.Do(args) }; }
        catch (Exception e) when (e is Stop or IOException or HttpRequestException or UnauthorizedAccessException or InvalidOperationException) { return new() { ["content"] = Say(e.Message), ["isError"] = true }; }
    }
    void Answer(JsonNode id, JsonObject result) => Send(new() { ["id"] = id, ["result"] = result });
    void Send(JsonObject m) { m.Insert(0, "jsonrpc", "2.0"); wire.WriteLine(m.ToJsonString()); }

    // ---- answers
    static JsonArray Say(string text) => [(JsonNode)new JsonObject { ["type"] = "text", ["text"] = text.Length > 60000 ? text[..60000] + "\n… cut" : text }];
    static JsonArray Show(IEnumerable<string> files, string text)
    {
        var all = text.Trim() == "" ? [] : Say(text);
        foreach (var f in files) all.Add((JsonNode)new JsonObject { ["type"] = "image", ["data"] = Convert.ToBase64String(File.ReadAllBytes(f)), ["mimeType"] = f.EndsWith("png") ? "image/png" : "image/jpeg" });
        return all;
    }
    static JsonArray Show(string file, string text) => Show([file], text);
    /// <summary>What a command prints is its answer here. Standard output belongs to the protocol.</summary>
    static string Quiet(Action act)
    {
        var usual = Console.Out; var text = new StringWriter(); Console.SetOut(text);
        try { act(); } finally { Console.SetOut(usual); }
        return text.ToString();
    }
    static string? Text(JsonObject a, string key) => a[key] switch { null => null, JsonValue v when v.TryGetValue<string>(out var s) => s == "" ? null : s, var v => v.ToJsonString() };
    static Game At(JsonObject a) => Game.Take(Text(a, "game") is { } g ? [g] : []);
    static IEnumerable<string> Pass(JsonObject a, params string[] names) => names.Where(n => Text(a, n) != null).SelectMany(n => new[] { "--" + n, Text(a, n)! });
    /// <summary>The lines of a run that say something about the game.</summary>
    internal static string Clean(string text) => string.Join('\n', text.Split('\n').Where(l => l.Trim() != "" && !Regex.IsMatch(l, @"^(Saved |Ready after|\[\d|Initialized|\s*Adapter|wi::|.*threads:)")));
    static string Report((int Code, string Text) run) => (Clean(run.Text) is { Length: > 0 } text ? text : "Done") + (run.Code == 0 ? "" : $"\nEnded with {run.Code}");

    static readonly string scratch = Path.Combine(Path.GetTempPath(), $"ara-mcp-{Environment.ProcessId}"); static int pictures;
    static string Picture() { Directory.CreateDirectory(scratch); foreach (var old in Directory.GetFiles(scratch)) if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddMinutes(-10)) File.Delete(old); return Path.Combine(scratch, $"{++pictures}.jpg"); }

    static JsonArray Shot(Game game, JsonObject a)
    {
        var program = game.Build(); var file = Picture(); var stem = Path.GetFileNameWithoutExtension(file);
        var run = Shell.Read(program, ["--shot", file, .. Pass(a, "at", "input", "replay", "look", "eye", "size", "scene", "do", "set", "quality", "buffer", "command", "language"), .. new[] { "stats", "sheet", "bare", "sketch", "truth", "noise" }.Where(f => (bool?)a[f] == true).Select(f => "--" + f)], 300);
        var made = Directory.GetFiles(scratch).Where(f => Path.GetFileNameWithoutExtension(f) is var n && (n == stem || n.StartsWith(stem + "-"))).Order(StringComparer.Ordinal).ToList();
        if (Text(a, "file") is { } keep) foreach (var f in made) File.Copy(f, made.Count == 1 ? Path.GetFullPath(keep) : Path.ChangeExtension(Path.GetFullPath(keep), null) + Path.GetFileNameWithoutExtension(f)[stem.Length..] + Path.GetExtension(f), true);
        return made.Count == 0 ? throw new Stop(Report(run)) : Show(made, Clean(run.Text));
    }
    Live Playing => live is { Gone: false } ? live : throw new Stop("No game is running. Start one with play");
    JsonArray Step(JsonObject a)
    {
        bool blind = (bool?)a["blind"] == true; var file = blind ? null : Picture();
        var done = Playing.Ask(new() { ["do"] = "step", ["seconds"] = a["seconds"]?.DeepClone() ?? 1, ["input"] = Text(a, "input"), ["pictures"] = a["pictures"]?.DeepClone(), ["look"] = Text(a, "look"), ["file"] = file });
        var text = $"{done["now"]} s{((bool?)done["ended"] == true ? ", and the game has ended itself" : "")}\n{live!.Log()}";
        return blind ? Say(text) : Show(file!, text);
    }

    /// <summary>A game that runs with --remote.</summary>
    sealed class Live : IDisposable
    {
        readonly Process process; readonly System.Collections.Concurrent.BlockingCollection<string> answers = []; readonly StringBuilder log = new();
        public string Title { get; } public double Now { get; }
        public bool Gone => process.HasExited;
        public Live(string program, IEnumerable<string> args)
        {
            var info = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false) };
            info.ArgumentList.Add("--remote"); foreach (var a in args) info.ArgumentList.Add(a);
            Dotnet.Environment(info.Environment); process = Process.Start(info)!;
            void Line(string? l) { if (l == null) return; if (l.StartsWith("@ ")) answers.Add(l[2..]); else lock (log) log.Append(l).Append('\n'); }
            process.OutputDataReceived += (_, e) => { Line(e.Data); if (e.Data == null) answers.CompleteAdding(); }; process.ErrorDataReceived += (_, e) => Line(e.Data);
            process.BeginOutputReadLine(); process.BeginErrorReadLine();
            var ready = Wait(); (Title, Now) = ((string)ready["title"]!, (double)ready["now"]!);
        }
        /// <summary>What the game said since the last time.</summary>
        public string Log() { lock (log) { var text = Clean(log.ToString()); log.Clear(); return text; } }
        JsonObject Wait()
        {
            if (!answers.TryTake(out var line, TimeSpan.FromMinutes(5))) throw new Stop($"The game {(Gone || answers.IsCompleted ? "ended" : "does not answer")}\n{Log()}");
            var answer = JsonNode.Parse(line)!.AsObject();
            return answer["error"] is { } error ? throw new Stop((string)error!) : answer;
        }
        public JsonObject Ask(JsonObject order) { process.StandardInput.WriteLine(order.ToJsonString()); process.StandardInput.Flush(); return Wait(); }
        public void Dispose()
        {
            try { process.StandardInput.Close(); if (!process.WaitForExit(4000)) process.Kill(true); } catch (Exception e) when (e is InvalidOperationException or IOException) { }
            process.Dispose();
        }
    }
}
