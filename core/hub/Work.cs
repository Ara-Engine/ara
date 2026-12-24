using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>An agent at work on one game: what it was asked, what it says and does, and how to stop it. Kept in the game's .ara folder, so that the talk goes on after the Hub was closed.</summary>
sealed class Work
{
    /// <summary>Kind is ask, say, do or fail.</summary>
    public sealed record Line(string Kind, string Text, string Icon = "") { public int Times = 1; }
    static readonly Dictionary<string, Work> all = [];
    public static Work Of(string folder) => all.TryGetValue(folder, out var w) ? w : all[folder] = new(folder);
    public static IEnumerable<Work> Busy => all.Values.Where(w => w.Running);

    public string Folder { get; } public string Name => Look.Named(Path.GetFileName(Folder));
    public List<Line> Lines { get; } = []; public string Agent { get; private set; } = ""; string session = "";
    public bool Running => process != null; public double Since { get; private set; }
    Process? process; bool stopped; int asked; Book.Installed? with; readonly StringBuilder errors = new();
    /// <summary>What somebody wrote while the agent was busy. It is asked as soon as the agent is done.</summary>
    public string Next = "";
    string File => Path.Combine(Folder, ".ara", "agent.json");
    /// <summary>The newest picture anybody took of the game.</summary>
    public string Seen => Path.Combine(Folder, ".ara", "seen") is var f && System.IO.File.Exists(f) ? f : Covers.FileOf(Folder);

    /// <summary>How the game came along: the pictures taken while an agent worked on it, the newest last.</summary>
    public List<string> Steps { get; private set; } = []; DateTime last; double checkedAt;
    public void Watch()
    {
        if (App.Clock - checkedAt < .7) return; checkedAt = App.Clock; var folder = Path.Combine(Folder, ".ara", "steps"); var seen = Path.Combine(Folder, ".ara", "seen");
        try
        {
            if (Running && System.IO.File.Exists(seen) && System.IO.File.GetLastWriteTimeUtc(seen) is var at && at != last && (DateTime.UtcNow - at).TotalSeconds > .3)
            {
                last = at; Directory.CreateDirectory(folder); int next = Steps.Count == 0 ? 1 : int.Parse(Path.GetFileName(Steps[^1])) + 1; System.IO.File.Copy(seen, Path.Combine(folder, $"{next:0000}")); Steps = [];
            }
            if (Steps.Count == 0 && Directory.Exists(folder)) { Steps = [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal)]; while (Steps.Count > 24) { System.IO.File.Delete(Steps[0]); Steps.RemoveAt(0); } }
        }
        catch (IOException) { }
    }

    Work(string folder)
    {
        Folder = folder; if (!System.IO.File.Exists(File)) return;
        try
        {
            var j = JsonNode.Parse(System.IO.File.ReadAllText(File))!; Agent = (string?)j["agent"] ?? ""; session = (string?)j["session"] ?? "";
            foreach (var l in j["lines"]!.AsArray()) Lines.Add(new((string)l!["kind"]!, (string)l["text"]!, (string?)l["icon"] ?? "") { Times = (int?)l["times"] ?? 1 });
        }
        catch (Exception e) when (e is JsonException or NullReferenceException or InvalidOperationException) { }
    }
    void Keep()
    {
        var lines = new JsonArray(); foreach (var l in Lines.TakeLast(400)) lines.Add((JsonNode)new JsonObject { ["kind"] = l.Kind, ["text"] = l.Text, ["icon"] = l.Icon, ["times"] = l.Times });
        try { Directory.CreateDirectory(Path.GetDirectoryName(File)!); System.IO.File.WriteAllText(File, new JsonObject { ["agent"] = Agent, ["session"] = session, ["lines"] = lines }.ToJsonString()); } catch (IOException) { }
    }

    const string Manner = """
        You work in the Hub of the Ara engine: somebody watches the newest picture of the game and your short messages, and cannot answer questions while you work. Decide yourself and go on.
        Use the ara tools: "guide" once before anything else, "api" for exact names, "shot", "play" and "step" to see and play the game. Look at every picture as a player would: is it beautiful, is it clear what to do, is it fun? Better pictures come from light, weather, terrain, models from "models" and movement than from more code.
        Now and then say in one short sentence, without technical words, what you are doing. Do not ask for permission and do not start windows of your own.
        """;
    /// <summary>What the first message says besides the idea.</summary>
    public static string Begin(string idea, string from) => $"{idea}\n\nBuild this game in the current folder. It holds a copy of the example \"{from}\", which already runs: keep what helps and replace the rest. It is done when somebody can play it from a start to an end and again, with sound, a goal that is clear from the screen, and good pictures. Write [Test] methods for the rules that matter.";

    public void Ask(string text, string agent, Book.Installed engine, string? shown = null)
    {
        if (Running) return; if (agent != Agent) session = ""; Agent = agent; Lines.Add(new("ask", shown ?? text)); asked = Lines.Count; stopped = false; with = engine; errors.Clear(); Since = App.Clock;
        var path = Hub.PathOf(agent); var info = new ProcessStartInfo(path.EndsWith(".cmd") ? "cmd.exe" : path) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        if (path.EndsWith(".cmd")) { info.ArgumentList.Add("/c"); info.ArgumentList.Add(path); }
        var servers = Path.Combine(Folder, ".ara", "mcp.json"); Directory.CreateDirectory(Path.GetDirectoryName(servers)!);
        System.IO.File.WriteAllText(servers, new JsonObject { ["mcpServers"] = new JsonObject { ["ara"] = new JsonObject { ["command"] = engine.Tool, ["args"] = new JsonArray((JsonNode)"mcp") } } }.ToJsonString());
        string[] args = agent == "claude"
            ? ["-p", "--output-format", "stream-json", "--verbose", "--permission-mode", "acceptEdits", "--mcp-config", servers, "--allowedTools", "mcp__ara,Read,Write,Edit,Glob,Grep,Bash(ara:*),Bash(ls:*),Bash(cat:*),Bash(grep:*),Bash(head:*),Bash(sed:*),Bash(find:*)", .. session != "" ? (string[])["--resume", session] : []]
            : ["exec", "--json", "--skip-git-repo-check", "--sandbox", "workspace-write", "-c", $"mcp_servers.ara.command='{engine.Tool}'", "-c", "mcp_servers.ara.args=['mcp']", "-c", "mcp_servers.ara.default_tools_approval_mode='approve'", .. session != "" ? (string[])["resume", session, "-"] : ["-"]];
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var own in info.Environment.Keys.Where(k => k is "CLAUDECODE" or "CLAUDE_CODE_ENTRYPOINT").ToList()) info.Environment.Remove(own); // the Hub may itself have been started by an agent
        info.Environment["PATH"] = engine.Root + Path.PathSeparator + info.Environment["PATH"]; Dotnet.Environment(info.Environment);
        try
        {
            var p = process = Process.Start(info)!; bool first = session == "";
            p.OutputDataReceived += (_, e) => { if (e.Data is { } l) Hub.Soon(() => { Hear(l); App.Wake(1); }); };
            p.ErrorDataReceived += (_, e) => { if (e.Data is { Length: > 0 } l) lock (errors) errors.AppendLine(l); };
            p.EnableRaisingEvents = true; p.Exited += (_, _) => { p.WaitForExit(); Hub.Soon(() => Ended(p)); };
            p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.StandardInput.Write(first ? Manner + "\n\n" + text : text); p.StandardInput.Close();
        }
        catch (System.ComponentModel.Win32Exception e) { Lines.Add(new("fail", e.Message)); process = null; }
        catch (IOException) { } // it ended before it read the question, and Ended says why
        Keep();
    }
    public void Stop() { stopped = true; try { process?.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
    public static void StopAll() { foreach (var w in Busy.ToList()) w.Stop(); }
    void Ended(Process p)
    {
        int code = p.ExitCode; p.Dispose(); process = null; App.Wake(1);
        if (stopped) Lines.Add(new("do", "Stopped", "square")); else if (code != 0) { string why; lock (errors) why = errors.ToString().Trim(); Lines.Add(new("fail", why == "" ? $"{Agent} ended with {code}" : why.Length > 600 ? why[^600..] : why)); }
        else if (Lines.Count == asked) Lines.Add(new("fail", $"{(Agent == "claude" ? "Claude Code" : "Codex")} said nothing. Start \"{Agent}\" once in a terminal: it may have to be signed in."));
        else if (Lines[^1].Kind != "fail" && Next == "") Skin.Say($"{Name} is ready to look at", "bot", seconds: 6);
        Keep(); Covers.Take(Folder); if (Next != "" && with != null) { var next = Next; Next = ""; if (stopped) return; Ask(next, Agent, with); }
    }

    // ---- what the agent says, in the words of both programs
    void Say(string text) { if (text.Trim() != "") Lines.Add(new("say", text.Trim())); }
    void Do(string icon, string text) { if (Lines.Count > 0 && Lines[^1] is { Kind: "do" } l && l.Text == text) l.Times++; else Lines.Add(new("do", text, icon)); }
    void Hear(string line)
    {
        JsonNode? j; try { j = JsonNode.Parse(line); } catch (JsonException) { return; }
        if (j is not JsonObject o) return; static string S(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        switch (S(o["type"]))
        {
            case "system": if (S(o["session_id"]) is { Length: > 0 } id) session = id; break;
            case "assistant":
                if (o["parent_tool_use_id"] != null) break;
                foreach (var c in o["message"]?["content"] as JsonArray ?? []) if (S(c?["type"]) == "text") Say(S(c!["text"])); else if (S(c?["type"]) == "tool_use") Tool(S(c!["name"]), c["input"] as JsonObject ?? []);
                break;
            case "result": if ((bool?)o["is_error"] == true) Lines.Add(new("fail", S(o["result"]) is { Length: > 0 } r ? r : S(o["subtype"]).Replace('_', ' '))); break;
            case "thread.started": session = S(o["thread_id"]); break;
            case "turn.failed": case "error": Lines.Add(new("fail", S(o["error"]?["message"]) is { Length: > 0 } m ? m : S(o["message"]))); break;
            case "item.completed":
                var i = o["item"] as JsonObject ?? [];
                switch (S(i["type"]))
                {
                    case "agent_message": Say(S(i["text"])); break;
                    case "file_change": foreach (var f in i["changes"] as JsonArray ?? []) Do("file-pen-line", $"Wrote {Path.GetFileName(S(f?["path"]))}"); break;
                    case "command_execution": Tool("Bash", new() { ["command"] = S(i["command"]) }); break;
                    case "mcp_tool_call": Tool("mcp__" + S(i["server"]) + "__" + S(i["tool"]), i["arguments"] as JsonObject ?? []); break;
                }
                break;
        }
        if (Lines.Count % 8 == 0) Keep();
        void Tool(string name, JsonObject a)
        {
            string T(string key) => a[key] is JsonValue v ? v.ToString() : ""; string file = Path.GetFileName(T("file_path"));
            switch (name)
            {
                case "Write": case "Edit": case "MultiEdit": Do("file-pen-line", $"Wrote {file}"); break;
                case "Read": Do("file-text", $"Read {file}"); break;
                case "Glob": case "Grep": Do("search", "Searched the files"); break;
                case "Bash": var c = T("command"); if (c.Contains("ara shot")) Do("camera", "Took a picture"); else if (c.Contains("ara test")) Do("circle-check", "Ran the tests"); else if (c.Contains("ara film")) Do("film", "Made a film"); else Do("terminal", "Ran a command"); break;
                case "mcp__ara__guide": Do("book-open", T("topic") == "" ? "Read the guide" : $"Read about {T("topic").ToLowerInvariant()}"); break;
                case "mcp__ara__api": Do("book-open", $"Looked up {T("search")}"); break;
                case "mcp__ara__shot": Do("camera", T("look") != "" ? $"Looked at {T("look")}" : T("at") != "" ? $"Took a picture at {T("at").Replace(",", ", ").Replace("..", " to ")} s" : "Took a picture"); break;
                case "mcp__ara__look": Do("eye", T("look") != "" ? $"Looked at {T("look")}" : "Looked around"); break;
                case "mcp__ara__play": Do("play", "Started the game"); break;
                case "mcp__ara__step": Do("gamepad-2", T("input") != "" ? $"Played: {T("input")}" : $"Played on for {(T("seconds") == "" ? "1" : T("seconds"))} s"); break;
                case "mcp__ara__test": Do("circle-check", "Ran the tests"); break;
                case "mcp__ara__build": Do("hammer", "Compiled the game"); break;
                case "mcp__ara__models": Do("package-search", $"Looked for models: {T("words")}"); break;
                case "mcp__ara__get": Do("package-plus", $"Added {T("models").Replace('_', ' ')}"); break;
                case "mcp__ara__change": Do("sliders-horizontal", $"Tried something with {T("node")}"); break;
                case "mcp__ara__film": Do("film", "Made a film"); break;
                case "mcp__ara__show": Do("box", $"Looked inside {T("model").Replace('_', ' ')}"); break;
                case "mcp__ara__nodes": Do("list-tree", T("find") != "" ? $"Looked for {T("find")} in the game" : "Looked at what is in the game"); break;
                case "mcp__ara__node": Do("list-tree", $"Read the values of {T("node")}"); break;
                case "mcp__ara__stop": Do("square", "Ended the game"); break;
                case var x when x.StartsWith("mcp__ara__"): Do("wrench", $"Used {x[10..]}"); break;
            }
        }
    }
}

/// <summary>The page where an agent and somebody make a game together: its newest picture on the left, the talk on the right.</summary>
sealed partial class Hub
{
    static string working = "", message = "", idea = ""; static int whom; static readonly Fader heroOfWork = new(); static int counted; static string countedFor = "", looking = "";
    /// <summary>The agents that can work on their own here.</summary>
    static List<Agent> Makers => [.. agents.Where(a => a.Program is "claude" or "codex" && a.Path != "")];
    public static string PathOf(string program) => agents.Find(a => a.Program == program)!.Path;
    static void Together(string folder) { working = folder; looking = ""; Go(Page.Work); }

    /// <summary>The box on the page for new games: say what it should be.</summary>
    static void Describe(Rect r, Action<string> build)
    {
        Look.Panel(r, 18); r = r.Shrink(20, 18); var head = r.CutTop(24, 10); Ui.Icon("sparkles", head.CutLeft(18, 10), 17, Look.Blue); Ui.Text("Or let your agent build it", head, 15, Look.Text, font: Font.Strong);
        var foot = r.CutBottom(38); r.CutBottom(10); Look.Field(r); var makers = Makers;
        bool sent = Ui.Area(r.Shrink(3), "idea", ref idea, "A lighthouse keeper in a storm. Row out at night, find the ships by their horns and guide them home …");
        if (makers.Count == 0) { Ui.Paragraph("Claude Code or Codex can do this. Neither was found on this computer.", foot, 12.5f, Look.Faint); return; }
        whom = Math.Min(whom, makers.Count - 1); bool ready = idea.Trim().Length > 3 && problem == "";
        if (Look.Right(ref foot, "Build it", "arrow-up", true, ready) || sent && ready) build(makers[whom].Program);
        if (makers.Count > 1) { if (Skin.Flat(foot.CutLeft(MathF.Min(foot.W, 132)), makers[whom].Name, "bot")) whom = (whom + 1) % makers.Count; } else Ui.Text($"With {makers[0].Name}", foot, 12.5f, Look.Faint);
    }

    static void WorkPage(Rect r)
    {
        if (working == "" || !Directory.Exists(working)) { Go(Page.Home); return; }
        FindAgents(); var w = Work.Of(working); var g = new Book.Project(working, default); var job = Job.Of(working); w.Watch(); if (looking != "" && !w.Steps.Contains(looking)) looking = ""; var shown = looking != "" ? looking : w.Seen; lit = shown; r.Y += 30; r.H -= 30; r.H -= 24;
        var talk = r.CutRight(Math.Clamp(r.W * .36f, 340, 440), 24);

        // ---- the game
        float tall = MathF.Min(r.W * 9 / 16, r.H - 130); var frame = r.CutTop(tall, 18); Ui.Shadow(frame.Shift(0, 14), Color.Black.Fade(.45f), 40, 18); Ui.Box(frame, Look.Card, 18);
        heroOfWork.Draw(Pictures.Get(shown, 1600) ?? Pictures.Invent(Path.GetFileName(working)), (t, k) => Ui.Image(frame, t, Color.White.Fade(k), Look.Cover(t, frame), 18)); Ui.Outline(frame, Color.White.Fade(.09f), 1, 18);
        if (w.Running) { var chip = new Rect(frame.X + 16, frame.Y + 16, 0, 30) { W = 58 + Ui.Measure(Doing(w), 13, Font.Medium) }; Ui.Box(chip, "#101013e6", 15); Ui.Outline(chip, Color.White.Fade(.1f), 1, 15); Look.Spinner(new(chip.X + 18, chip.Center.Y), 7, Color.White); Ui.Text(Doing(w), new Rect(chip.X + 36, chip.Y, chip.W, chip.H), 13, Color.White, font: Font.Medium); }
        var head = r.CutTop(44, 8); Look.Title(w.Name, head.X, head.Y, 28); Ui.Text(Look.Fit(Look.Short(working), r.W, 13), r.CutTop(20, 14), 13, Look.Faint);
        var row = r.CutTop(40);
        if (job is { Up: false }) { Look.Spinner(new(row.X + 14, row.Center.Y), 11, Color.White, job.Share); Ui.Text(Doing(job), new Rect(row.X + 38, row.Y, 260, row.H), 14, Look.Text, font: Font.Medium); }
        else { if (Look.Left(ref row, "Play", "play", !w.Running, job == null)) Run(working, "Game", "run"); if (Look.Left(ref row, "Open the editor", "pencil-ruler", enabled: job == null)) Edit(working); }
        if (Look.Left(ref row, "##folder", "folder-open")) Files.Outside(working);
        int fits = Math.Max(1, (int)((r.W + 12) / 142)); float small = (r.W - 12 * (fits - 1)) / fits;
        if (w.Steps.Count > 1 && r.H > small * 9 / 16 + 60)
        {
            r.CutTop(26); Look.Heading("How it came along", r.X, r.CutTop(32).Y); var recent = w.Steps.TakeLast(fits * Math.Max(1, (int)((r.H + 12) / (small * 9 / 16 + 12)))).ToList();
            for (int i = 0; i < recent.Count; ++i) using (Ui.Group(recent[i])) if (Look.Tile(new(r.X + i % fits * (small + 12), r.Y + i / fits * (small * 9 / 16 + 12), small, small * 9 / 16), Pictures.Get(recent[i], 320), "", recent[i] == shown || looking == "" && i == recent.Count - 1, 9).Clicked) looking = i == recent.Count - 1 ? "" : recent[i];
        }

        // ---- the talk
        Look.Panel(talk, 18); talk = talk.Shrink(18, 16); var makers = Makers; var box = talk.CutBottom(96); talk.CutBottom(12);
        if (!w.Running && message == "" && makers.Count > 0)
        {
            var chips = talk.CutBottom(32); talk.CutBottom(10); void Chip(string label, string icon, string text) { if (Skin.Flat(chips.CutLeft(Ui.Measure(label, 13) + 44, 8), label, icon) && EngineFor(working) is { } with) w.Ask(text, (makers.Find(a => a.Program == w.Agent) ?? makers[Math.Min(whom, makers.Count - 1)]).Program, with, label); }
            if (File.Exists(Path.Combine(working, ".ara", "last.play"))) Chip("Look at what I played", "history", "I just played the game, and what I did is recorded. Look at it with replay \"last\": pictures through all of it, most of all of its last ten seconds, and the sound. Tell me in a few sentences what went wrong or did not feel good, and fix it.");
            Chip("Find mistakes", "scan-search", "Let the engine check this game for mistakes, at its start and at the moments that matter later on. Fix what it finds, look at pictures of the result, and tell me in a few sentences what you changed.");
        }
        float width = talk.W - 12; if (countedFor != working) { countedFor = working; counted = -1; }
        float Height(Work.Line l) => l.Kind switch { "ask" => Ui.ParagraphHeight(l.Text, width - 28, 14, leading: 1.5f) + 20 + 16, "do" => 27, "fail" => Ui.ParagraphHeight(l.Text, width, 13) + 14, _ => Ui.ParagraphHeight(Bare(l.Text), width, 14, leading: 1.5f) + 22 };
        float all = w.Lines.Sum(Height) + 8 + (w.Next == "" ? 0 : Height(new("ask", w.Next)));
        using (Ui.Scroll(talk, "talk " + working, all, out var c))
        {
            foreach (var l in w.Lines)
            {
                var at = c.CutTop(Height(l)); if (at.Bottom < talk.Y || at.Y > talk.Bottom) continue; at.W = width;
                switch (l.Kind)
                {
                    case "ask": at.H -= 16; Ui.Box(at, Color.White.Fade(.08f), 12); Ui.Paragraph(l.Text, at.Shrink(14, 10), 14, Look.Text, leading: 1.5f); break;
                    case "do": Ui.Icon(l.Icon, new(at.X, at.Y, 16, 22), 14, Look.Faint); Ui.Text(Look.Fit(l.Text + (l.Times > 1 ? $" ×{l.Times}" : ""), at.W - 26, 13), new Rect(at.X + 26, at.Y, at.W - 26, 22), 13, Look.Dim); break;
                    case "fail": Ui.Paragraph(l.Text, at, 13, Look.Red); break;
                    default: at.Y += 7; Ui.Paragraph(Bare(l.Text), at, 14, Look.Text, leading: 1.5f); break;
                }
            }
            if (w.Next != "") { var at = c with { W = width, H = Height(new("ask", w.Next)) - 16 }; Ui.Outline(at, Color.White.Fade(.14f), 1, 12); Ui.Paragraph(w.Next, at.Shrink(14, 10), 14, Look.Dim, leading: 1.5f); if (Skin.Tool(new(at.Right - 28, at.Y + 6, 22, 22), "x", "Do not ask this", size: 13)) w.Next = ""; }
        }
        if (w.Lines.Count == 0) Ui.Paragraph("Say what should change, or what is missing. Your agent writes it, plays it and shows you.", talk.Shrink(0, 6), 14, Look.Dim, leading: 1.5f);
        if (w.Lines.Count + (w.Next == "" ? 0 : 1) is var lines && counted != lines) { counted = lines; Ui.Reveal("talk " + working, all - 1, 1, talk.H); }

        Look.Field(box); var send = new Rect(box.Right - 46, box.Bottom - 46, 38, 38);
        if (makers.Count == 0) { Ui.Paragraph("Claude Code or Codex can do this. Neither was found on this computer.", box.Shrink(14, 12), 13, Look.Faint); return; }
        whom = Math.Min(whom, makers.Count - 1); var mine = makers.Find(a => a.Program == w.Agent) ?? makers[whom];
        bool enter = Ui.Area(new(box.X + 2, box.Y + 2, box.W - 54, box.H - 4), "message", ref message, w.Running ? "It is working. What you write now comes next" : $"Ask {mine.Name}"); bool ready = message.Trim() != "";
        if (w.Running && !ready) { if (Look.Round(send.Center, 18, "square", "Stop", true)) w.Stop(); }
        else if (w.Running) { if (Look.Round(send.Center, 18, "arrow-up", "Ask this when it is done", true) || enter) { w.Next = w.Next == "" ? message.Trim() : w.Next + "\n" + message.Trim(); message = ""; } }
        else if ((Look.Round(send.Center, 18, "arrow-up", "Send", ready) || enter) && ready && EngineFor(working) is { } e) { w.Ask(message.Trim(), mine.Program, e); message = ""; }
    }
    static string Doing(Work w) { int s = (int)(App.Clock - w.Since); App.Wake(1); return w.Lines.LastOrDefault(l => l.Kind == "do")?.Text is { } last && w.Lines[^1].Kind != "ask" ? $"{Look.Fit(last, 260, 13)}   {s / 60}:{s % 60:00}" : $"Thinking   {s / 60}:{s % 60:00}"; }
    /// <summary>What agents write has marks for bold and code in it. Here it is plain text.</summary>
    /// <summary>A line of Markdown as plain words: without bold, code and the targets of links.</summary>
    static string Bare(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1").Replace("**", "").Replace("`", "");
}
