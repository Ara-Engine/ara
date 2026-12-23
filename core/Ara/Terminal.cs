using System.Globalization;
using System.Reflection;
using System.Text;
namespace Ara;

/// <summary>
/// Puts a method, field or property on the console, where it can be called or changed while the game runs:
/// <code>[Command("Gives coins")] static void Give(int coins) => Purse += coins;
/// [Command("Nothing hurts you", Cheat = true)] static bool God;</code>
/// Members of a component work as well and mean every living one. The name is that of the member unless Name says something else.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Field | AttributeTargets.Property)]
public sealed class CommandAttribute(string help = "") : Attribute { public string Help => help; public string Name { get; init; } = ""; /// <summary>Only works while Terminal.Cheats is on, and sets Terminal.Cheated.</summary>
    public bool Cheat { get; init; } }

/// <summary>The console of every game: the log with its levels and a search, and commands with completion and history. The key left of 1 opens it while developing. Players of a shipped game find a switch in the settings.</summary>
public static class Terminal
{
    /// <summary>It is on the screen. The game gets no keys then.</summary>
    public static bool Open { get; private set; }
    /// <summary>Whether the key opens it. On while developing, and in a shipped game once the player switches it on.</summary>
    public static bool Allowed { get => field || !App.Shipped || Settings.Now.Console; set; }
    /// <summary>Whether commands marked Cheat work. Switched off, everything they changed goes back. Guests in a game over the network never have them.</summary>
    public static bool Cheats { get => field && (!Net.On || Net.Hosting); set { field = value; if (!value) foreach (var (e, was) in before) e.Put(was); if (!value) before.Clear(); } } = true;
    /// <summary>A cheat was used since the start, for games that keep scores or achievements honest.</summary>
    public static bool Cheated { get; private set; }

    // ---- what there is
    sealed class Entry
    {
        public required string Name, Help; public required bool Cheat; public required MemberInfo Member; public Type? Value; public ParameterInfo[] Given = [];
        bool Lives => !(Member switch { MethodInfo m => m.IsStatic, FieldInfo f => f.IsStatic, PropertyInfo p => (p.GetMethod ?? p.SetMethod)!.IsStatic, _ => true });
        /// <summary>What it works on: nothing for static members, otherwise every living component of its class.</summary>
        IEnumerable<object?> Those() => Lives ? World.Everything().SelectMany(n => n.Below<Component>().Where(c => c.Node == n)).Where(c => Member.DeclaringType!.IsInstanceOfType(c)).Distinct() : new object?[] { null };
        public object? Get() { var of = Those().ToList(); return of.Count == 0 ? throw new Wrong($"there is no {Member.DeclaringType!.Name} now") : Member is FieldInfo f ? f.GetValue(of[0]) : ((PropertyInfo)Member).GetValue(of[0]); }
        public void Put(object? value) { foreach (var o in Those()) if (Member is FieldInfo f) f.SetValue(o, value); else ((PropertyInfo)Member).SetValue(o, value); }
        public object? Call(object?[] with) { var of = Those().ToList(); if (of.Count == 0) throw new Wrong($"there is no {Member.DeclaringType!.Name} now"); object? last = null; foreach (var o in of) last = ((MethodInfo)Member).Invoke(o, with); return last; }
        public string Usage => Value != null ? $"{Name} [{Kind(Value)}]" : string.Join(" ", Given.Select(p => p.IsOptional ? $"[{p.Name}]" : $"<{p.Name}>").Prepend(Name));
    }
    sealed class Wrong(string text) : Exception(text);
    static Dictionary<string, Entry>? entries; static readonly Dictionary<Entry, object?> before = [];
    static Dictionary<string, Entry> All
    {
        get
        {
            if (entries != null) return entries;
            entries = new(StringComparer.OrdinalIgnoreCase); const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var type in typeof(Terminal).Assembly.GetTypes().Concat(App.Game.GetTypes()))
                foreach (var m in type.GetMembers(any)) if (m.GetCustomAttribute<CommandAttribute>() is { } a)
                {
                    var name = (a.Name != "" ? a.Name : m.Name).ToLowerInvariant(); if (entries.ContainsKey(name) && !m.Module.Equals(typeof(Terminal).Module) && entries[name].Member.Module.Equals(m.Module)) name = $"{type.Name}.{name}".ToLowerInvariant();
                    var value = m switch { FieldInfo f => f.FieldType, PropertyInfo p => p.PropertyType, _ => null }; entries[name] = new() { Name = name, Help = a.Help, Cheat = a.Cheat, Member = m, Value = value, Given = m is MethodInfo c ? c.GetParameters() : [] };
                }
            return entries;
        }
    }
    static string Kind(Type t) => t == typeof(bool) ? "on, off" : t == typeof(int) || t == typeof(uint) ? "whole number" : t == typeof(float) || t == typeof(double) ? "number" : t == typeof(Vector3) ? "x,y,z" : t == typeof(Color) ? "#colour" : t.IsEnum ? string.Join(", ", Enum.GetNames(t).Take(8)).ToLowerInvariant() : t.Name.ToLowerInvariant();

    // ---- running one
    /// <summary>Run a line as if it was typed, such as "give 3". Returns what it answers. Mistakes come back as text too and are logged as errors.</summary>
    public static string Run(string line)
    {
        line = line.Trim(); if (line == "") return "";
        Log.Add("typed", line); string answer = "";
        foreach (var one in Split(line, ';')) try { answer = Do(one.Trim()); if (answer != "") Log.Add("answer", answer); }
            catch (Exception e) when (e is Wrong or FormatException or ArgumentException or InvalidOperationException) { Log.Error(answer = e.Message); }
            catch (TargetInvocationException e) { Log.Error(answer = $"{one.Trim()}: {e.InnerException?.Message}"); }
        return answer;
    }
    static string Do(string line)
    {
        var words = Split(line, ' ').Where(w => w != "").Select(w => w.Length > 1 && w[0] == '"' && w[^1] == '"' ? w[1..^1] : w).ToList(); if (words.Count == 0) return "";
        if (!All.TryGetValue(words[0], out var e)) { var near = All.Keys.OrderBy(k => Far(k, words[0].ToLowerInvariant())).First(); throw new Wrong($"There is no command {words[0]}. Did you mean {near}? help shows all"); }
        words.RemoveAt(0); if (e.Cheat && (words.Count > 0 || e.Value == null || e.Value == typeof(bool))) { if (!Cheats) throw new Wrong(Net.On ? $"{e.Name} is a cheat, and only the host may use those" : $"{e.Name} is a cheat, and cheats are off"); Cheated = true; }
        if (e.Value is { } type)
        {
            object? old = e.Get(); if (words.Count == 0 && type != typeof(bool)) return $"{e.Name} is {Write(old)}{(e.Help != "" ? $". {e.Help}" : "")}";
            var value = words.Count == 0 ? !(bool)old! : Parse(type, string.Join(" ", words), e.Name); if (e.Member.GetCustomAttribute<RangeAttribute>() is { } r && value is float or int) { var held = Math.Clamp(Convert.ToSingle(value), r.Min, r.Max); value = Convert.ChangeType(held, type); }
            if (e.Cheat) before.TryAdd(e, old); e.Put(value); return $"{e.Name} is {Write(e.Get())}";
        }
        var with = new object?[e.Given.Length]; if (e.Given.Length > 0 && e.Given[^1].ParameterType == typeof(string) && words.Count > e.Given.Length) { var rest = string.Join(" ", words.Skip(e.Given.Length - 1)); words.RemoveRange(e.Given.Length - 1, words.Count - e.Given.Length + 1); words.Add(rest); }
        if (words.Count > with.Length || words.Count < e.Given.Count(p => !p.IsOptional)) throw new Wrong($"Use it like this: {e.Usage}");
        for (int i = 0; i < with.Length; ++i) with[i] = i < words.Count ? Parse(e.Given[i].ParameterType, words[i], e.Given[i].Name!) : e.Given[i].DefaultValue;
        return e.Call(with) switch { null => "", string s => s, IEnumerable<string> many => string.Join("\n", many), var v => Write(v) };
    }
    /// <summary>A value from what somebody typed.</summary>
    internal static object Parse(Type type, string s, string what)
    {
        var c = CultureInfo.InvariantCulture; type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string)) return s;
        if (type == typeof(bool)) return s.ToLowerInvariant() switch { "1" or "true" or "on" or "yes" => true, "0" or "false" or "off" or "no" => false, _ => throw new Wrong($"{what} is on or off, not {s}") };
        if (type == typeof(float) && float.TryParse(s, NumberStyles.Float, c, out var f)) return f;
        if (type == typeof(double) && double.TryParse(s, NumberStyles.Float, c, out var d)) return d;
        if (type == typeof(int) && int.TryParse(s, NumberStyles.Integer, c, out var i)) return i;
        if (type == typeof(Color)) return Color.Parse(s);
        if (type == typeof(Vector3) && s.Split(',', ':', ' ') is { Length: 3 } v && v.All(x => float.TryParse(x, NumberStyles.Float, c, out _))) return new Vector3([.. v.Select(x => float.Parse(x, c))]);
        if (type.IsEnum) { var names = Enum.GetNames(type); var fit = names.Where(n => n.Equals(s, StringComparison.OrdinalIgnoreCase)).FirstOrDefault() ?? (names.Where(n => n.StartsWith(s, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: 1 } some ? some[0] : null); return fit != null ? Enum.Parse(type, fit) : throw new Wrong($"{what} is one of {string.Join(", ", names).ToLowerInvariant()}, not {s}"); }
        if (type == typeof(Node)) return World.Everything().FirstOrDefault(n => n.Name.Equals(s, StringComparison.OrdinalIgnoreCase)) ?? throw new Wrong($"There is nothing called {s} in the world");
        throw new Wrong($"{what} is a {Kind(type)}, not {s}");
    }
    static string Write(object? v) => v switch { null => "nothing", bool b => b ? "on" : "off", float f => f.ToString("0.###", CultureInfo.InvariantCulture), Vector3 p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.##},{p.Y:0.##},{p.Z:0.##}"), Enum e => e.ToString().ToLowerInvariant(), IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => v.ToString() ?? "" };
    static List<string> Split(string s, char at)
    {
        var parts = new List<string>(); var b = new StringBuilder(); bool quoted = false;
        foreach (char c in s) { if (c == '"') quoted = !quoted; if (c == at && !quoted) { parts.Add(b.ToString()); b.Clear(); } else b.Append(c); }
        parts.Add(b.ToString()); return parts;
    }
    /// <summary>How many letters differ, less for a name that begins the same way.</summary>
    static int Far(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; ++i) { int corner = row[0]; row[0] = i; for (int k = 1; k <= b.Length; ++k) { int up = row[k]; row[k] = Math.Min(Math.Min(up, row[k - 1]) + 1, corner + (a[i - 1] == b[k - 1] ? 0 : 1)); corner = up; } }
        return row[^1] * 2 - (a.StartsWith(b[..Math.Min(2, b.Length)]) ? 3 : 0);
    }
    /// <summary>What the last word of this line may become, each with a word about it.</summary>
    internal static List<(string line, string word, string help)> Complete(string line)
    {
        var words = Split(line, ' '); var last = words[^1]; string front = line[..^last.Length];
        if (words.Count == 1) return [.. All.Values.Where(e => e.Name.Contains(last, StringComparison.OrdinalIgnoreCase)).OrderBy(e => !e.Name.StartsWith(last, StringComparison.OrdinalIgnoreCase)).ThenBy(e => e.Name).Select(e => (e.Name + (e.Value == typeof(bool) || e.Given.Length == 0 && e.Value == null ? "" : " "), e.Usage, e.Help + (e.Cheat ? " (cheat)" : "")))];
        if (!All.TryGetValue(words[0], out var one)) return [];
        var type = one.Value ?? (words.Count - 2 < one.Given.Length ? one.Given[words.Count - 2].ParameterType : null); var from = one.Name switch { "help" => All.Keys.Order(), "set" when words.Count == 2 => Commands.Looks(), "go" => World.Everything().Select(n => n.Name).Distinct().Order(), _ => type == null ? [] : type == typeof(bool) ? ["on", "off"] : type.IsEnum ? Enum.GetNames(type).Select(n => n.ToLowerInvariant()) : type == typeof(Node) ? World.Everything().Select(n => n.Name).Distinct().Order() : [] };
        return [.. from.Where(w => w.Contains(last, StringComparison.OrdinalIgnoreCase)).OrderBy(w => !w.StartsWith(last, StringComparison.OrdinalIgnoreCase)).Take(60).Select(w => (front + (w.Contains(' ') ? $"\"{w}\"" : w), w, ""))];
    }
    internal static IEnumerable<string> Help(string about) => All.Values.Where(e => about == "" || e.Name.Contains(about, StringComparison.OrdinalIgnoreCase) || e.Help.Contains(about, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Name).Select(e => $"{e.Usage,-34} {e.Help}{(e.Cheat ? " (cheat)" : "")}{(e.Value != null && about != "" ? $". It is {Safe(e)}" : "")}");
    static string Safe(Entry e) { try { return Write(e.Get()); } catch (Wrong) { return "nowhere"; } }

    // ---- on the screen
    static float shown; static string line = "", search = "", drafted = ""; static int past = -1, pick, back, seenErrors; static bool looked, focus; static List<string>? history; static readonly bool[] levels = [true, true, true];
    static List<string> History => history ??= App.Headless ? [] : Save.Read<List<string>>("console");
    /// <summary>Put it on the screen or away.</summary>
    public static void Show(bool open)
    {
        if (Open == open || open && !Allowed) return;
        Open = open; line = ""; past = -1; pick = 0; back = 0; Input.Muted = open || Commands.Flying; seenErrors = Errors(); if (open) { looked = App.MouseLook; App.MouseLook = false; focus = true; } else { App.MouseLook = looked; Ui.Drop(); if (!App.Headless) Save.Write("console", History); }
    }
    static int Errors() { lock (Log.lines) return Log.lines.Count(l => l.Level == "error"); }
    internal static void Fresh() { Show(false); Cheats = false; Cheats = true; Cheated = false; }

    internal static void Draw()
    {
        bool muted = Input.Muted; Input.Muted = false; var theme = Ui.Theme;
        try
        {
            if (Input.Pressed(Key.Backquote)) { Show(!Open); Input.Taken(); } else if (Open && Input.Pressed(Key.Escape)) { Show(false); Input.Taken(); }
            shown = App.Headless ? Open ? 1 : 0 : Maths.Damp(shown, Open ? 1 : 0, 22, App.FrameStep); if (!App.Shipped && !App.Headless && !Open) Badge(); if (shown < .01f) { muted = Open; return; }
            Ui.Layer = 3; Ui.Theme = new() { Size = 17, Radius = 6, Pad = 14, Row = 34, Accent = "#ffb13d", Shade = Color.Clear }; using var plain = Ui.AsIs(Ui.Screen); using (Ui.Fade(shown)) Panel(); muted = Open || Commands.Flying;
        }
        finally { Ui.Theme = theme; Ui.Layer = 0; Input.Muted = muted; }
    }
    /// <summary>Something went wrong that nobody has read yet.</summary>
    static void Badge()
    {
        int n = Errors() - seenErrors; if (n <= 0) return;
        using var plain = Ui.AsIs(Ui.Screen); Ui.Layer = 3; var text = n == 1 ? "1 error" : $"{n} errors"; float w = Ui.Measure(text, 16, Font.Strong) + 58; var r = new Rect(Ui.Width - w - 14, App.ShowStats ? Ui.Height - 50 : 14, w, 34); Ui.Box(r, "#3a1512e6", 17); Ui.Icon("triangle-alert", new(r.X + 12, r.Y, 20, r.H), 17, "#ff8a7a"); Ui.Text(text, new Rect(r.X + 38, r.Y, w, r.H), 16, "#ffd9d3", font: Font.Strong); Ui.Layer = 0;
    }
    static readonly Dictionary<string, Color> inks = new() { ["info"] = "#c9d2da", ["warning"] = "#ffcf66", ["error"] = "#ff8373", ["typed"] = "#ffb13d", ["answer"] = "#8fd3ff" };
    static void Panel()
    {
        var t = Ui.Theme; const float size = 16, row = 23; float high = MathF.Round(Ui.Height * .56f); var r = new Rect(0, -(1 - shown) * 40, Ui.Width, high); Ui.Shadow(r, new(0, 0, 0, .5f), 40); Ui.Glass(r, new(.03f, .037f, .047f, .88f)); Ui.Box(new(0, r.Bottom - 2, r.W, 2), t.Accent.Fade(.7f));
        r = r.Shrink(22, 14); var head = r.CutTop(34, 10); var foot = r.CutBottom(38, 10);
        List<Log.Line> all; lock (Log.lines) all = [.. Log.lines]; int Count(string level) => all.Count(l => l.Level == level);
        // ---- levels, search and what to do with the text
        void Level(int i, string name, string icon)
        {
            int n = Count(name); var text = n.ToString(); float w = Ui.Measure(text, 16, Font.Strong) + 52; var b = head.CutLeft(w, 6); var a = Ui.Press(Ui.Id("level " + name), b, false); if (a.Clicked) levels[i] = !levels[i];
            float on = levels[i] ? 1 : .35f; Ui.Box(b, Color.Mix(t.Fill, t.Hover, a.Warm).Fade(on), 6); Ui.Icon(icon, new(b.X + 10, b.Y, 20, b.H), 16, inks[name].Fade(on)); Ui.Text(text, new Rect(b.X + 36, b.Y, w, b.H), 16, t.Text.Fade(on), font: Font.Strong);
        }
        Level(0, "info", "info"); Level(1, "warning", "triangle-alert"); Level(2, "error", "circle-x"); var tools = head.CutRight(200); if (Ui.Button(tools.CutRight(92, 8), "Clear##log")) { Log.Clear(); seenErrors = 0; }
        if (Ui.Button(tools.CutRight(92), "Copy##log")) unsafe { Native.ara_clipboard_set(string.Join("\n", all.Where(Fits).Select(l => $"{l.At:HH:mm:ss} {l.Level} {l.Text}"))); }
        Ui.Field(head.CutRight(MathF.Min(420, head.W * .4f), 12).Shift(-12, 0), "Search##log", ref search, "Search", true);
        bool Fits(Log.Line l) => l.Level switch { "info" => levels[0], "warning" => levels[1], "error" => levels[2], _ => true } && (search == "" || l.Text.Contains(search, StringComparison.OrdinalIgnoreCase));

        // ---- the lines, newest at the bottom. What says the same again and again is counted.
        int fit = Math.Max(20, (int)((r.W - 110) / Ui.Measure("0", size, Font.Mono))); var rows = new List<(string time, string text, Color ink, int times)>(); int need = (int)(r.H / row) + 1; if (Ui.Over(r) && Input.Wheel.Y != 0) back += (int)MathF.Round(Input.Wheel.Y * 3); if (Input.Pressed(Key.PageUp)) back += need - 2; if (Input.Pressed(Key.PageDown)) back -= need - 2; back = Math.Max(0, back);
        for (int i = all.Count - 1; i >= 0 && rows.Count < need + back; --i)
        {
            var l = all[i]; if (!Fits(l)) continue; int times = 1; while (i > 0 && all[i - 1].Text == l.Text && all[i - 1].Level == l.Level) { --i; ++times; }
            var parts = new List<string>(); foreach (var one in l.Text.Split('\n')) for (int k = 0; k == 0 || k < one.Length; k += fit) parts.Add(one.Substring(k, Math.Min(fit, one.Length - k)));
            for (int k = parts.Count - 1; k >= 0; --k) rows.Add((k == 0 ? l.Level is "typed" ? ">" : l.At.ToString("HH:mm:ss") : "", parts[k], inks.GetValueOrDefault(l.Level, t.Text), k == 0 ? times : 1));
        }
        back = Math.Min(back, Math.Max(0, rows.Count - need + 1));
        using (Ui.Clip(r))
        {
            float y = r.Bottom - row; for (int i = back; i < rows.Count && y > r.Y - row; ++i, y -= row)
            {
                var (time, text, ink, times) = rows[i]; Ui.Text(time, time == ">" ? r.X + 74 : r.X, y, size - 1, time == ">" ? t.Accent : t.Faint, font: Font.Mono); float w = Ui.Text(text, r.X + 92, y, size, ink, font: Font.Mono);
                if (times > 1) { var many = $"× {times}"; float m = Ui.Measure(many, 13, Font.Strong) + 14; var b = new Rect(r.X + 104 + w, y + 1, m, 18); Ui.Box(b, ink.Fade(.2f), 9); Ui.Text(many, b, 13, ink, Align.Center, Font.Strong); }
            }
            if (back > 0) Ui.Text($"{back} newer lines below", r.Right, r.Bottom - 20, 14, t.Accent, Align.Right, Font.Strong);
        }

        // ---- the line to type in
        var field = foot; Ui.Box(field, "#00000060", 6); Ui.Icon("chevron-right", new(field.X + 8, field.Y, 20, field.H), 18, t.Accent); field = field.Shrink(24, 0); uint id = Ui.Id("command##terminal");
        var options = line == "" && past < 0 ? [] : Complete(line); if (options.Count == 1 && options[0].line.Trim() == line.Trim()) options.Clear(); pick = Math.Clamp(pick, 0, Math.Max(0, Math.Min(options.Count, 8) - 1));
        if (Input.Pressed(Key.Tab) && options.Count > 0) { Put(options[pick].line); Input.Taken(); }
        else if (Input.Pressed(Key.Up)) Recall(1); else if (Input.Pressed(Key.Down)) Recall(-1);
        else if (Input.Pressed(Key.Enter) && line.Trim() != "" && search == searched) { var run = line; History.Remove(run); History.Add(run); if (History.Count > 80) History.RemoveAt(0); back = 0; past = -1; Put(""); Input.Taken(); Run(run); if (!Open) return; }
        void Put(string text) { line = text; Ui.Edit(id, text); pick = 0; }
        void Recall(int step) { if (past < 0) drafted = line; past = Math.Clamp(past + step, -1, History.Count - 1); Put(past < 0 ? drafted : History[^(past + 1)]); }
        searched = search; if (focus) { focus = false; Ui.Edit(id, line); }
        if (Ui.Field(field, "command##terminal", ref line, "help lists the commands, Tab completes", true, Font.Mono, false)) { pick = 0; past = -1; }
        if (options.Count > 0 && line != "" && past < 0)
        {
            int most = Math.Min(options.Count, 8); var box = new Rect(field.X, foot.Bottom + 18, MathF.Min(900, field.W), most * 28 + 12); Ui.Shadow(box, new(0, 0, 0, .5f), 24, 8); Ui.Box(box, "#12171cf4", 8); Ui.Outline(box, t.Line, 1, 8); box = box.Shrink(6);
            for (int i = 0; i < most; ++i)
            {
                var (to, word, help) = options[i]; var o = box.CutTop(28); var a = Ui.Press(Ui.Id("option " + i), o, false); if (a.Clicked) Put(to); if (i == pick || a.Hover) Ui.Box(o, i == pick ? t.Accent.Fade(.2f) : t.Fill, 5);
                Ui.Text(word, new Rect(o.X + 10, o.Y, 330, o.H), 16, t.Text, font: Font.Mono); Ui.Text(help, new Rect(o.X + 350, o.Y, o.W - 360, o.H), 15, t.Dim);
            }
        }
    }
    static string searched = "";
}

/// <summary>The commands every game has.</summary>
static class Commands
{
    [Command("Lists the commands, or those about something")] static IEnumerable<string> Help(string about = "") => Terminal.Help(about);
    [Command("Empties the console")] static void Clear() => Log.Clear();
    [Command("Frame times and what takes them")] static bool Stats { get => App.ShowStats; set => App.ShowStats = value; }
    [Command("How fast time runs, 1 is normal", Cheat = true)] [Range(0, 20)] static float Speed { get => Time.Scale; set => Time.Scale = value; }
    [Command("Changes the look or the weather: set bloom 2, set rain 1. Without a value it tells the one it has")]
    static string Set(string name, string value = "")
    {
        var word = name[(name.IndexOf('.') + 1)..]; foreach (object target in new object[] { World.Picture, World.Weather }) if ((!name.Contains('.') || target.GetType().Name.Equals(name[..name.IndexOf('.')], StringComparison.OrdinalIgnoreCase)) && Property.Of(target.GetType()).FirstOrDefault(p => p.Name.Equals(word, StringComparison.OrdinalIgnoreCase)) is { } p)
        { if (value != "") p.Set(target, Terminal.Parse(p.Type, value, p.Name)); return $"{p.Name} is {p.Get(target)}"; }
        throw new ArgumentException($"Neither the picture nor the weather has {name}");
    }
    internal static IEnumerable<string> Looks() => Property.Of(World.Picture.GetType()).Concat(Property.Of(World.Weather.GetType())).Select(p => p.Name.ToLowerInvariant()).Distinct().Order();
    [Command("How fine the picture is")] static Quality Quality { get => World.Picture.Quality; set { Settings.Now.Quality = value; Settings.Apply(); } }
    [Command("Speaks another language, such as ar")] static string Speak(string code) { Language.Use(code); return Language.Name(Language.Now); }
    [Command("Adds the texts a language lacks to its file, for a translator to fill in")]
    static string Texts(string code)
    {
        if (App.Shipped) throw new InvalidOperationException("Only while developing"); var gaps = Language.Missing(code).ToList(); var path = Path.Combine(App.AssetRoot, "languages", code + ".txt"); if (gaps.Count == 0) return $"{Language.Name(code)} has every text";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.AppendAllLines(path, gaps.Select(g => $"# {g.Replace("\n", "\\n")} = ").Prepend("\n# Still to translate. Take the # away once a line is done")); return $"{gaps.Count} texts added to {path}";
    }
    [Command("Shows what collides")] static bool Shapes { get; set; }
    [Command("Shows lines and values that the code draws with Sketch")] static bool Sketches { get => Sketch.On; set => Sketch.On = value; }
    [Command("Leaves the camera and flies freely: WASD, Q and E, Shift is fast", Cheat = true)]
    static bool Fly
    {
        get => flying != null; set { if (value == Fly) return; if (!value) { flying!.Node.Destroy(); flying = null; return; } var (at, turn) = Camera.Eye; flying = World.Spawn("Flying camera", at, turn).Add<Flight>(); }
    }
    static Flight? flying; internal static bool Flying => flying is { Alive: true };
    [Command("Puts the player somewhere: go 10,2,-4, or the name of something", Cheat = true)]
    static string Go(string to)
    {
        var who = World.Find<Character>() ?? throw new ArgumentException("Nobody here walks"); Vector3 at; try { at = (Vector3)Terminal.Parse(typeof(Vector3), to, "to"); } catch (Exception) { at = ((Node)Terminal.Parse(typeof(Node), to, "to")).Position + Vector3.UnitY * .2f; }
        who.Node.Teleport(at); return "";
    }
    [Command("What is in the world, or what has this in its name")] static IEnumerable<string> Nodes(string name = "") { var all = World.Everything().Where(n => n.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList(); return name == "" ? all.GroupBy(n => n.Name).OrderByDescending(g => g.Count()).Take(20).Select(g => $"{g.Count(),5}  {g.Key}").Prepend($"{all.Count} nodes, most of them:") : all.Take(20).Select(n => string.Create(CultureInfo.InvariantCulture, $"{n.Name}  {n.Position.X:0.0},{n.Position.Y:0.0},{n.Position.Z:0.0}  {string.Join(" ", n.Below<Component>().Where(c => c.Node == n).Select(c => c.GetType().Name))}")); }
    [Command("Begins again")] static void Restart() => App.Restart();
    [Command("Ends the game")] static void Quit() => App.Quit();

    internal static void Frame()
    {
        if (!Shapes) return; var eye = Camera.Eye.at; bool on = Sketch.On; Sketch.On = true;
        foreach (var b in World.All<Body>()) if ((b.Position - eye).LengthSquared() < 60 * 60) Editor.Stage.Solids(b, b.Kind == BodyKind.Static ? "#6fd3ffb0" : b.Kind == BodyKind.Dynamic ? "#ffb13dd0" : "#c58fffd0");
        foreach (var c in World.All<Character>()) if ((c.Position - eye).LengthSquared() < 60 * 60) Sketch.Solid(Shape.Capsule(c.Radius, c.Height).At(new(0, c.Height / 2, 0)), Matrix4x4.CreateTranslation(c.Position), "#58e08a"); Sketch.On = on;
    }
    /// <summary>A camera that goes anywhere. The game gets no keys meanwhile.</summary>
    sealed class Flight : Component
    {
        float yaw, pitch; Vector3 pace; bool looked;
        public override void Start() { Node.Add<Camera>(c => { c.Priority = 2_000_000; c.Fov = Camera.Main?.Fov ?? 60; c.Far = Camera.Main?.Far ?? 5000; }); var f = Node.Forward; yaw = MathF.Atan2(f.X, f.Z); pitch = -MathF.Asin(Math.Clamp(f.Y, -1, 1)); looked = App.MouseLook; Input.Muted = true; }
        public override void Frame()
        {
            if (Terminal.Open) return; Input.Muted = false; float dt = App.FrameStep; App.MouseLook = true;
            yaw += Input.MouseDelta.X * .0022f * Input.LookSpeed; pitch = Math.Clamp(pitch + Input.MouseDelta.Y * .0022f * Input.LookSpeed, -1.5f, 1.5f); Node.Rotation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0);
            var way = new Vector3(Input.Axis(Key.A, Key.D), Input.Axis(Key.Q, Key.E), Input.Axis(Key.S, Key.W)); pace = Maths.Damp(pace, Vector3.Transform(way, Node.Rotation) * (Input.Down(Key.LeftShift) ? 40 : 7), 9, dt); Node.Position += pace * dt; Input.Muted = true;
        }
        public override void Stop() { Input.Muted = false; App.MouseLook = looked; }
    }
}
