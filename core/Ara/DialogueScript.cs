using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
namespace Ara;

/// <summary>A conversation as it was written: parts with lines, choices, conditions and effects. The guide describes the format.</summary>
sealed partial class Script
{
    public enum Kind { Line, Choice, Go, Do, Block }
    public sealed class Step
    {
        public Kind Kind; public int Row; public Func<Dialogue, object?>? If, Act; public bool Else, Always; public string Who = "", Mood = "", Text = "", Voice = "", Target = "", Key = "";
        public List<Step> Inside = []; public List<(string name, Func<Dialogue, object?> value)> Values = [];
    }
    /// <summary>Somebody described at the top of the file: Runa = Old Runa, #ffc46b, portraits/runa.png, 0.9</summary>
    public sealed record Role(string Title, Color Color, string Portrait, float Pitch);
    public readonly string Path, Name; public readonly Dictionary<string, List<Step>> Parts = new(StringComparer.OrdinalIgnoreCase); public readonly string First = "";
    public readonly Dictionary<string, Role> Cast = new(StringComparer.OrdinalIgnoreCase); public readonly List<string> Problems = [];
    readonly List<(string name, int row, bool call)> names = []; readonly HashSet<string> written = new(StringComparer.OrdinalIgnoreCase); readonly List<(string target, int row)> jumps = [];
    readonly List<(int indent, string text, int row)> lines = []; int next; string part = "";

    static readonly Dictionary<string, (DateTime time, Script script)> cache = [];
    public static Script? Load(string path)
    {
        if (Assets.Find(path) is not { } full) return null;
        var time = File.GetLastWriteTimeUtc(full); if (cache.TryGetValue(path, out var c) && (App.Shipped || c.time == time)) return c.script;
        var s = new Script(path, File.ReadAllLines(full)); cache[path] = (time, s); return s;
    }
    /// <summary>Every text a player can read in the conversations of this game, for the translators.</summary>
    public static IEnumerable<string> AllTexts()
    {
        var folder = System.IO.Path.Combine(App.AssetRoot, "dialogue"); if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, "*.txt", SearchOption.AllDirectories).Order().Select(f => Load(System.IO.Path.GetRelativePath(App.AssetRoot, f).Replace('\\', '/'))).OfType<Script>().SelectMany(s => s.Texts).Distinct();
    }
    public IEnumerable<string> Texts => Cast.Values.Select(r => r.Title).Concat(Parts.Values.SelectMany(Read)).Where(t => t != "").Distinct();
    IEnumerable<string> Read(List<Step> steps) => steps.SelectMany(s => (s.Who != "" && !Cast.ContainsKey(s.Who) ? new[] { s.Who, s.Text } : [s.Text]).Concat(Read(s.Inside)));

    void Wrong(int row, string what) => Problems.Add($"{Path}:{row}: {what}");

    [GeneratedRegex(@"^==+\s*(.+?)\s*=*$")] private static partial Regex PartLine();
    [GeneratedRegex(@"^([^:=\[\]>*+""{}]+?)\s+=\s+(.+)$")] private static partial Regex CastLine();
    // Up to three words and then a colon: more is a sentence that happens to have one.
    [GeneratedRegex(@"^([\p{L}\p{N}][\p{L}\p{M}\p{N}_'’.-]*(?: [\p{L}\p{M}\p{N}_'’.-]+){0,2})\s*(?:\(([^)]+)\))?\s*[:：]\s+(.+)$")] private static partial Regex Spoken();
    [GeneratedRegex(@"\s*->\s*([^>]+)$")] private static partial Regex Jump();
    [GeneratedRegex(@"\s+@(\S+)$")] private static partial Regex Recording();
    [GeneratedRegex(@"\{([^{}:]+)(:[^{}]*)?\}")] private static partial Regex Value();

    public Script(string path, IReadOnlyList<string> text)
    {
        Path = path; Name = System.IO.Path.GetFileNameWithoutExtension(path);
        for (int i = 0; i < text.Count; ++i) { var t = text[i].Replace("\t", "    ").TrimEnd(); var body = t.TrimStart(); if (body != "" && body[0] != '#') lines.Add((t.Length - body.Length, body, i + 1)); }
        while (next < lines.Count && CastLine().Match(lines[next].text) is { Success: true } m && !lines[next].text.StartsWith("==")) { Describe(m.Groups[1].Value, m.Groups[2].Value, lines[next].row); ++next; }
        while (next < lines.Count)
        {
            var (_, line, row) = lines[next]; if (PartLine().Match(line) is { Success: true } p) { part = p.Groups[1].Value; ++next; } else part = "start";
            if (First == "") First = part; if (Parts.ContainsKey(part)) Wrong(row, $"there are two parts called \"{part}\""); Parts[part] = Block(0);
        }
        if (Parts.Count == 0) Wrong(1, "nothing is said here");
        foreach (var (target, row) in jumps) if (!target.Equals("end", StringComparison.OrdinalIgnoreCase) && !Parts.ContainsKey(target)) Wrong(row, $"there is no part called \"{target}\"");
    }
    void Describe(string who, string about, int row)
    {
        string title = "", portrait = ""; Color color = "#ffc873"; float pitch = 1;
        foreach (var (word, k) in about.Split(',', StringSplitOptions.TrimEntries).Select((w, k) => (w, k)))
            if (word.StartsWith('#')) color = word; else if (float.TryParse(word, CultureInfo.InvariantCulture, out var n)) pitch = n; else if (System.IO.Path.HasExtension(word) && !word.Contains(' ')) portrait = word; else if (k == 0) title = word; else Wrong(row, $"\"{word}\" is no colour, picture or pitch");
        Cast[who] = new(title == "" ? who : title, color, portrait, pitch);
    }

    /// <summary>Everything from here on that stands at least this far in.</summary>
    List<Step> Block(int indent)
    {
        var steps = new List<Step>(); int at = -1;
        while (next < lines.Count && lines[next].indent >= indent && !(lines[next].text.StartsWith("==") && PartLine().IsMatch(lines[next].text)))
        {
            var (far, line, row) = lines[next]; if (at < 0) at = far;
            if (far > at)
            {
                var last = steps[^1];
                if (last.Kind is Kind.Choice or Kind.Block) last.Inside.AddRange(Block(far)); else if (last.Kind == Kind.Line && !Marked(line)) { last.Text += " " + line; ++next; } else { Wrong(row, "this stands further in than the line it follows, which only works below a choice or a condition"); at = far; }
                continue;
            }
            if (far < at) { if (steps.Count > 0) at = far; }
            ++next; steps.Add(Parse(line, row));
        }
        foreach (var s in steps) Finish(s);
        return steps;
    }
    static bool Marked(string line) => line[0] is '*' or '+' or '>' or '[' || line.StartsWith("->") || Spoken().IsMatch(line);
    Step Parse(string line, int row)
    {
        var s = new Step { Row = row };
        if (line[0] is '*' or '+' && line.Length > 1 && line[1] == ' ') { s.Kind = Kind.Choice; s.Always = line[0] == '+'; line = line[2..].TrimStart(); }
        if (line.StartsWith('[') && Closing(line) is > 0 and int close)
        {
            var inside = line[1..close].Trim(); line = line[(close + 1)..].TrimStart();
            if (inside.StartsWith("else", StringComparison.OrdinalIgnoreCase) && (inside.Length == 4 || inside[4] == ' ')) { s.Else = true; inside = inside[4..].Trim(); if (inside.StartsWith("if ", StringComparison.OrdinalIgnoreCase)) inside = inside[3..]; }
            if (inside != "") s.If = Term(inside, row, $"{Name}/{part}/{inside} {line}");
            if (line == "") { if (s.Kind == Kind.Choice) Wrong(row, "a choice without words"); else s.Kind = Kind.Block; return s; }
        }
        if (s.Kind != Kind.Choice && line.StartsWith("->")) { s.Kind = Kind.Go; s.Target = line[2..].Trim(); jumps.Add((s.Target, row)); return s; }
        if (s.Kind != Kind.Choice && line[0] == '>') { s.Kind = Kind.Do; s.Act = Act(line[1..].Trim(), row); return s; }
        if (Jump().Match(line) is { Success: true } j) { s.Target = j.Groups[1].Value.Trim(); jumps.Add((s.Target, row)); line = line[..j.Index]; }
        if (Recording().Match(line) is { Success: true } v) { s.Voice = v.Groups[1].Value; line = line[..v.Index]; }
        if (line.StartsWith(": ")) line = line[2..]; else if (s.Kind == Kind.Line && Spoken().Match(line) is { Success: true } m) { s.Who = m.Groups[1].Value; s.Mood = m.Groups[2].Value.Trim().ToLowerInvariant(); line = m.Groups[3].Value; }
        s.Text = line.Trim(); return s;
    }
    /// <summary>What needs the whole text, after the lines that go on below were added.</summary>
    void Finish(Step s)
    {
        s.Text = s.Text.Replace("\\n", "\n"); if (s.Kind == Kind.Choice) { s.Key = $"{Name}/{part}/* {s.Text}"; if (s.Inside.Count > 0 && s.Target != "") s.Inside.Add(new() { Kind = Kind.Go, Row = s.Row, Target = s.Target }); }
        foreach (Match m in Value().Matches(s.Text)) if (s.Values.All(x => x.name != m.Groups[1].Value)) s.Values.Add((m.Groups[1].Value, Term(m.Groups[1].Value, s.Row, "")));
    }
    static int Closing(string line) { int deep = 0; bool quoted = false; for (int i = 0; i < line.Length; ++i) if (line[i] == '"') quoted = !quoted; else if (!quoted && line[i] == '[') ++deep; else if (!quoted && line[i] == ']' && --deep == 0) return i; return -1; }

    /// <summary>The text of a step in the player's language, with its values.</summary>
    public static string Say(Step s, Dialogue d)
    {
        if (s.Values.Count == 0) return Language.Text(s.Text);
        var values = s.Values.Select(v => v.value(d) switch { string or bool or null => v.value(d), ICollection c => c.Count, Enum e => Language.Quiet(e.ToString()).ToString(), var x => x }).ToArray();
        return Language.Text(s.Text, m => Value().Replace(m, x => { int k = s.Values.FindIndex(v => v.name == x.Groups[1].Value); return k < 0 ? x.Value : $"{{{k}{x.Groups[2].Value}}}"; }), values);
    }

    // ---- conditions and effects
    [GeneratedRegex("""\G\s*(?:(?<n>\d+(?:\.\d+)?)|"(?<s>[^"]*)"|(?<w>[\p{L}_][\p{L}\p{M}\p{N}_.]*)|(?<o>==|!=|<=|>=|\+=|-=|&&|\|\||[-+*/()<>=!,]))""")] private static partial Regex Token();
    sealed class Reader(string text) { public List<(char kind, string text)> all = []; public int at; public string Text = text; public (char kind, string text) Now => at < all.Count ? all[at] : (' ', ""); public bool Take(params ReadOnlySpan<string> any) { if (Now.kind is 'o' or 'w') foreach (var a in any) if (Now.text.Equals(a, StringComparison.OrdinalIgnoreCase)) { ++at; return true; } return false; } }
    Reader Tokens(string text, int row)
    {
        var r = new Reader(text); int i = 0;
        while (i < text.TrimEnd().Length) { var m = Token().Match(text, i); if (!m.Success) { Wrong(row, $"cannot read \"{text[i..]}\""); break; } i += m.Length; r.all.Add(m.Groups["n"].Success ? ('n', m.Groups["n"].Value) : m.Groups["s"].Success ? ('s', m.Groups["s"].Value) : m.Groups["w"].Success ? ('w', m.Groups["w"].Value) : ('o', m.Groups["o"].Value)); }
        return r;
    }
    Func<Dialogue, object?> Term(string text, int row, string key) { var r = Tokens(text, row); var t = Or(r, row, key); if (r.at < r.all.Count) Wrong(row, $"\"{text}\": did not expect \"{r.Now.text}\""); return t; }
    Func<Dialogue, object?> Act(string text, int row)
    {
        var r = Tokens(text, row);
        if (r.all.Count > 1 && r.all[0].kind == 'w' && r.all[1].text is "=" or "+=" or "-=")
        {
            string name = r.all[0].text, how = r.all[1].text; r.at = 2; var value = Or(r, row, ""); if (r.at < r.all.Count) Wrong(row, $"\"{text}\": did not expect \"{r.Now.text}\""); written.Add(name); names.Add((name, row, false));
            return d => { d.Set(name, how switch { "+=" => Number(d.Get(name)) + Number(value(d)), "-=" => Number(d.Get(name)) - Number(value(d)), _ => value(d) }, $"{Path}:{row}"); return null; };
        }
        r.at = 0; var act = Or(r, row, ""); if (r.at < r.all.Count) Wrong(row, $"\"{text}\": did not expect \"{r.Now.text}\""); return act;
    }
    Func<Dialogue, object?> Or(Reader r, int row, string key) { var a = And(r, row, key); while (r.Take("or", "||")) { var (x, y) = (a, And(r, row, key)); a = d => Truth(x(d)) || Truth(y(d)); } return a; }
    Func<Dialogue, object?> And(Reader r, int row, string key) { var a = Compare(r, row, key); while (r.Take("and", "&&")) { var (x, y) = (a, Compare(r, row, key)); a = d => Truth(x(d)) && Truth(y(d)); } return a; }
    Func<Dialogue, object?> Compare(Reader r, int row, string key)
    {
        var a = Sum(r, row, key); var how = r.Now.text; if (r.Now.kind != 'o' || !r.Take("==", "=", "!=", "<=", ">=", "<", ">")) return a;
        var b = Sum(r, row, key); return how switch { "==" or "=" => d => Same(a(d), b(d)), "!=" => d => !Same(a(d), b(d)), "<=" => d => Number(a(d)) <= Number(b(d)), ">=" => d => Number(a(d)) >= Number(b(d)), "<" => d => Number(a(d)) < Number(b(d)), _ => d => Number(a(d)) > Number(b(d)) };
    }
    Func<Dialogue, object?> Sum(Reader r, int row, string key) { var a = Product(r, row, key); while (r.Now is ('o', "+" or "-")) { bool plus = r.Take("+"); if (!plus) r.Take("-"); var (x, y) = (a, Product(r, row, key)); a = plus ? d => Number(x(d)) + Number(y(d)) : d => Number(x(d)) - Number(y(d)); } return a; }
    Func<Dialogue, object?> Product(Reader r, int row, string key) { var a = Single(r, row, key); while (r.Now is ('o', "*" or "/")) { bool times = r.Take("*"); if (!times) r.Take("/"); var (x, y) = (a, Single(r, row, key)); a = times ? d => Number(x(d)) * Number(y(d)) : d => Number(x(d)) / Number(y(d)); } return a; }
    Func<Dialogue, object?> Single(Reader r, int row, string key)
    {
        if (r.Take("not", "!")) { var a = Compare(r, row, key); return d => !Truth(a(d)); }
        if (r.Take("-")) { var a = Single(r, row, key); return d => -Number(a(d)); }
        if (r.Take("(")) { var a = Or(r, row, key); if (!r.Take(")")) Wrong(row, $"\"{r.Text}\": a bracket is missing"); return a; }
        var (kind, text) = r.Now; ++r.at;
        if (kind == 'n') { double n = double.Parse(text, CultureInfo.InvariantCulture); return _ => n; }
        if (kind == 's') return _ => text;
        if (kind != 'w') { Wrong(row, $"\"{r.Text}\" is not complete"); return _ => null; }
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("yes", StringComparison.OrdinalIgnoreCase)) return _ => true;
        if (text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("no", StringComparison.OrdinalIgnoreCase)) return _ => false;
        if (text.Equals("once", StringComparison.OrdinalIgnoreCase)) return d => Dialogue.Count(key) == 1;
        var given = new List<Func<Dialogue, object?>>(); bool call = false;
        if (r.Take("(")) { call = true; while (r.Now.text != ")" && r.Now.kind != ' ') { given.Add(Or(r, row, key)); if (!r.Take(",")) break; } if (!r.Take(")")) Wrong(row, $"\"{r.Text}\": a bracket is missing"); }
        names.Add((text, row, call)); var place = $"{Path}:{row}";
        return call ? d => d.Call(text, [.. given.Select(g => g(d))], place) : d => d.Get(text);
    }
    /// <summary>Names that mean nothing to the game: spelling mistakes, found before a player gets there.</summary>
    public IEnumerable<string> Unknown(Dialogue d) => names.Where(n => !d.Knows(n.name, n.call) && !written.Contains(n.name)).Select(n => $"{Path}:{n.row}: the game knows nothing called \"{n.name}\"{(n.call ? " that takes values" : "")}").Distinct();

    public static double Number(object? v) => v switch { null => 0, bool b => b ? 1 : 0, string s => double.TryParse(s, CultureInfo.InvariantCulture, out var n) ? n : s == "" ? 0 : 1, ICollection c => c.Count, Enum e => Convert.ToInt64(e), IConvertible c => c.ToDouble(CultureInfo.InvariantCulture), _ => 1 };
    public static bool Truth(object? v) => Number(v) != 0;
    static bool Same(object? a, object? b) => a is string or Enum || b is string or Enum ? string.Equals(a?.ToString() ?? "", b?.ToString() ?? "", StringComparison.OrdinalIgnoreCase) : Math.Abs(Number(a) - Number(b)) < 1e-9;
    public static object? Fit(object? v, Type to)
    {
        to = Nullable.GetUnderlyingType(to) ?? to; if (v == null || to.IsInstanceOfType(v)) return v;
        if (to == typeof(bool)) return Truth(v); if (to == typeof(string)) return Convert.ToString(v, CultureInfo.InvariantCulture); if (to.IsEnum) return Enum.TryParse(to, v.ToString(), true, out var e) ? e : Enum.ToObject(to, (int)Number(v));
        return Convert.ChangeType(Number(v), to, CultureInfo.InvariantCulture);
    }
}
