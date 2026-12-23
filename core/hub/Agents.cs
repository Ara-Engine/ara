using System.Text.Json.Nodes;

/// <summary>The page that connects AI agents with the engine.</summary>
sealed partial class Hub
{
    /// <summary>An agent, how to tell it of the engine, and the file where it keeps what it was told. Without a way to tell it, the Hub writes that file.</summary>
    sealed record Agent(string Name, string Program, Func<string, string[]>? Add, string File)
    {
        public string Path = ""; public bool? Knows;
        public string Command(string tool) => Add == null ? "" : $"{Program} {string.Join(' ', Add(tool).Select(a => a.Contains(' ') ? $"\"{a}\"" : a))}";
    }
    static readonly string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static readonly List<Agent> agents =
    [
        new("Claude Code", "claude", t => ["mcp", "add", "--scope", "user", "ara", "--", t, "mcp"], Path.Combine(home, ".claude.json")), new("Codex", "codex", t => ["mcp", "add", "ara", "--", t, "mcp"], Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(home, ".codex"), "config.toml")),
        new("Cursor", "cursor", null, Path.Combine(home, ".cursor", "mcp.json")), new("Gemini", "gemini", null, Path.Combine(home, ".gemini", "settings.json"))
    ];
    static bool asked, found;
    /// <summary>Which agents with a command are installed.</summary>
    static void FindAgents() { if (found) return; found = true; foreach (var a in agents.Where(a => a.Add != null)) a.Path = Where(a.Program); }
    static string Where(string program) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Append(Path.Combine(home, ".local", "bin")).Where(p => p != "").SelectMany(p => OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd" } : [""], (p, end) => Path.Combine(p, program + end)).FirstOrDefault(File.Exists) ?? "";
    static (int Code, string Text) Tell(Agent a, string[] args) => a.Path.EndsWith(".cmd") ? Shell.Read("cmd.exe", ["/c", "call", a.Path, .. args], 40) : Shell.Read(a.Path, args, 40);
    static void Check(Agent a)
    {
        a.Path = Where(a.Program); if (a.Path == "" && a.Add == null && Directory.Exists(Path.GetDirectoryName(a.File))) a.Path = a.File;
        try { a.Knows = File.Exists(a.File) && (a.File.EndsWith(".toml") ? File.ReadLines(a.File).Any(l => l.Trim() == "[mcp_servers.ara]") : JsonNode.Parse(File.ReadAllText(a.File))?["mcpServers"]?["ara"] != null); } catch (System.Text.Json.JsonException) { a.Knows = false; }
    }
    static void Connect(Agent a, string tool) => Job.Start(a.Name, a.Name, () =>
    {
        if (a.Add == null)
        {
            var all = File.Exists(a.File) ? JsonNode.Parse(File.ReadAllText(a.File)) as JsonObject ?? [] : []; if (all["mcpServers"] is not JsonObject servers) all["mcpServers"] = servers = [];
            servers["ara"] = new JsonObject { ["command"] = tool, ["args"] = new JsonArray("mcp") }; File.WriteAllText(a.File, all.Pretty());
        }
        else if (Tell(a, a.Add(tool)) is { Code: not 0 } wrong) throw new Stop(wrong.Text);
        Check(a);
    }, j => { if (j.Code != 0) Trouble($"{a.Name} could not be connected", j.Text); else Skin.Say($"{a.Name} knows the engine now", "bot"); });

    static void AgentsPage(Rect r)
    {
        lit = ""; Head(ref r, "Agents", "An AI agent can build with you: it writes the code, plays the game and looks at the pictures.");
        if (Newest is not { } e) { NoEngine(r); return; }
        if (!asked) { asked = true; foreach (var a in agents) Task.Run(() => { try { Check(a); } catch (Exception x) when (x is System.ComponentModel.Win32Exception or IOException) { a.Knows = false; } Soon(() => App.Wake(1)); }); }
        var tool = OnPath ? "ara" : e.Tool; var here = agents.Where(a => a.Path != "").ToList();
        using var _ = Rolling(r, "agents", 38 + Math.Max(1, here.Count) * 90 + 20 + 38 + 250 + 20 + 180, out var c); 
        Look.Heading("On this computer", c.X, c.CutTop(38).Y + 4); if (here.Count == 0) Ui.Text("No agent was found. Install Claude Code, Codex, Cursor or Gemini, or use the lines below.", c.CutTop(80, 10), 14, Look.Dim);
        foreach (var a in here)
        {
            using var g = Ui.Group(a.Name); var row = Row(ref c, "bot", a.Knows == true ? Look.Green : Look.Text, a.Name, a.Knows switch { true => "Connected. Ask it for a game, in any folder.", false => "Not connected yet", _ => "Asking it" }); var job = Job.Of(a.Name);
            if (job != null || a.Knows == null) Look.Spinner(new(row.Right - 14, row.Center.Y), 11, Look.Text);
            else if (a.Knows == false) { if (Look.Press(row.CutRight(112, 8).Middle(112, 38), "Connect", "", true)) Connect(a, tool); }
            else { Ui.Icon("check", new(row.Right - 24, row.Y, 24, row.H), 18, Look.Green); }
        }
        c.CutTop(20); Look.Heading("What it can do then", c.X, c.CutTop(38).Y + 4);
        (string icon, string title, string text)[] can = [("camera", "See the game", "Pictures of any moment, from anywhere"), ("gamepad-2", "Play it", "Step by step, with keys and mouse"), ("sliders-horizontal", "Try things out", "Weather, light and values, while it runs"), ("scan-search", "Find mistakes", "What floats, flickers, is cut or missing"), ("audio-lines", "Hear it", "Every sound, how loud and from where"), ("history", "See what you played", "\"It broke just now\" is enough"), ("circle-check", "Check its work", "Build, run the tests, read the errors"), ("package-search", "Find models", "Props, plants, people and animals, free"), ("book-open", "Look things up", "The guide, and every part of the engine")];
        float w = (c.W - 28) / 3; for (int i = 0; i < can.Length; ++i) { var at = new Rect(c.X + i % 3 * (w + 14), c.Y + i / 3 * 116, w, 102); Look.Panel(at); Ui.Icon(can[i].icon, new(at.X + 18, at.Y + 17, 20, 20), 19, Look.Text); Ui.Text(can[i].title, at.X + 18, at.Y + 47, 14.5f, Look.Text, font: Font.Strong); Ui.Text(can[i].text, new Rect(at.X + 18, at.Y + 67, at.W - 26, 20), 13, Look.Dim); }
        c.CutTop(366); Look.Heading("By hand, for any other agent", c.X, c.CutTop(38).Y + 4);
        void Line(string command) { var well = c.CutTop(42, 10); Look.Field(well); Ui.Text(command, new Rect(well.X + 14, well.Y, well.W - 60, well.H), 13, "#d7d7dc", font: Font.Mono); using var g = Ui.Group(command); if (Skin.Tool(new(well.Right - 38, well.Y + 5, 32, 32), "copy", "Copy", size: 16)) Copy(command); }
        Line(agents[0].Command(tool)); Line(agents[1].Command(tool)); Line($"{{ \"mcpServers\": {{ \"ara\": {{ \"command\": \"{tool.Replace("\\", "\\\\")}\", \"args\": [\"mcp\"] }} }} }}");
    }
    static readonly bool OnPath = Where("ara") is var found && found != "" && !found.EndsWith(".cmd");
}
