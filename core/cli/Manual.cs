using System.Text;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>GUIDE.md and API.md, for agents and for the page in the Hub.</summary>
static class Manual
{
    /// <summary>The beginning of the guide and what else is in it, a whole topic, or the paragraphs that have some words.</summary>
    public static string Guide(string? topic, string core)
    {
        var lines = File.ReadAllLines(Path.Combine(core, "GUIDE.md")); var heads = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith("## ")).ToList();
        string[] Part(int k) => lines[heads[k]..(k + 1 < heads.Count ? heads[k + 1] : lines.Length)];
        static string Text(IEnumerable<string> l) => string.Join('\n', l).TrimEnd();
        string List() => "Topics, and what is in them:\n" + Text(heads.Select((h, k) => $"- {lines[h][3..]}" + (Part(k).Select(l => Regex.Match(l, @"^\*\*([^*]+?)[.:]?\*\*").Groups[1].Value).Where(l => l != "").ToList() is { Count: > 0 } inside ? ": " + string.Join(", ", inside) : "")));
        if (string.IsNullOrWhiteSpace(topic)) return Text(lines[..heads[0]]) + "\n\n" + Text(Part(0)) + "\n\n" + List();
        var words = topic.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries); bool All(string text) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        bool Whole(string text) => words.All(w => Regex.IsMatch(text, $@"\b{Regex.Escape(w)}s?\b", RegexOptions.IgnoreCase)); static string Title(string text) => Regex.Match(text, @"^\*\*([^*]+)\*\*").Groups[1].Value;
        var named = Enumerable.Range(0, heads.Count).Where(k => All(lines[heads[k]])).ToList();
        if (named.Count > 0) return string.Join("\n\n", named.Select(k => Text(Part(k))));
        // What is called that, else what has the words, else what has them inside others.
        var all = Enumerable.Range(0, heads.Count).Select(k => Blocks(Part(k)[1..]).ToList()).ToList(); Func<string, bool> fits = all.Exists(p => p.Exists(t => Whole(Title(t)))) ? t => Whole(Title(t)) : all.Exists(p => p.Exists(Whole)) ? Whole : All;
        var b = new StringBuilder(); int more = fits == Whole || fits == All ? 0 : all.Sum(p => p.Count(t => Whole(t) && !Whole(Title(t))));
        for (int k = 0; k < heads.Count; ++k)
        {
            var hits = all[k].Where(fits).ToList(); if (hits.Count == 0) continue;
            if (b.Length > 9000) { more += hits.Count; continue; }
            b.Append(lines[heads[k]]).Append("\n\n").AppendJoin("\n\n", hits).Append("\n\n");
        }
        if (b.Length == 0 && Api(topic, core) is var api && !api.StartsWith("Nothing")) return $"The guide does not mention {topic}. The list of types does:\n\n{api.TrimEnd()}";
        return b.Length == 0 ? $"Nothing about {topic}. {List()}" : b.ToString().TrimEnd() + (more > 0 ? $"\n\n{more} more places in the guide mention it: {Path.Combine(core, "GUIDE.md")}" : "");
    }
    /// <summary>Paragraphs. Code belongs to the words before it.</summary>
    static IEnumerable<string> Blocks(string[] lines)
    {
        var now = new List<string>(); bool code = false;
        for (int i = 0; i < lines.Length; ++i)
        {
            if (lines[i].StartsWith("```")) code = !code;
            if (code || lines[i] != "") now.Add(lines[i]);
            else if (i + 1 < lines.Length && lines[i + 1].StartsWith("```")) now.Add("");
            else if (now.Count > 0) { yield return string.Join('\n', now).Trim(); now.Clear(); }
        }
        if (now.Count > 0) yield return string.Join('\n', now).Trim();
    }
    /// <summary>The engine's sounds: all, or those with some of the words in their name or description.</summary>
    public static string Sounds(string? search, string core)
    {
        var folder = Path.Combine(core, "sounds"); var words = (search ?? "").Split([' ', ',', '_'], StringSplitOptions.RemoveEmptyEntries); if (!Directory.Exists(folder)) folder = Path.Combine(Engine.Built, "assets", "sounds");
        var all = File.ReadLines(Path.Combine(folder, "sounds.txt")).Select(l => l.Split(" | ", 2)).ToList(); int Fits(string[] s) => words.Count(w => string.Join(' ', s).Contains(w.Length > 4 && w.EndsWith('s') ? w[..^1] : w, StringComparison.OrdinalIgnoreCase));
        int most = all.Max(Fits); if (words.Length > 0 && most == 0) return $"No sound of the engine has to do with {search}. All of them: ara sounds. Sound.Make computes one from a formula, and a game's own go into Assets/Sounds.";
        return string.Join('\n', all.Where(s => Fits(s) == most).Select(s => { int n = Directory.GetFiles(folder, s[0] + "_*.ogg").Count(f => int.TryParse(Path.GetFileNameWithoutExtension(f)[(s[0].Length + 1)..], out _)); return $"  {s[0],-15}{s[1]}{(n > 1 ? $", {n} versions" : "")}"; }))
            + "\n\nSound.Play(\"engine/sounds/NAME\", at) plays one at a place, without at everywhere. Several versions take turns. A loop goes into a SoundSource.";
    }
    /// <summary>What API.md has for some words, as Markdown: whole types when one is called that, else the members that fit.</summary>
    public static string Api(string search, string core)
    {
        var words = search.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries); var types = new List<(string Head, List<string> Lines)>();
        foreach (var l in File.ReadLines(Path.Combine(core, "API.md"))) { if (l.StartsWith("**")) types.Add((l, [])); else if (l.StartsWith("- `") && types.Count > 0) types[^1].Lines.Add(l); }
        static string Name(string head) => Regex.Match(head, @"^\*\*(?:[\w ]+ )?([\w.<>]+)\*\*").Groups[1].Value;
        bool Is(string head, string word) => Name(head).Equals(word, StringComparison.OrdinalIgnoreCase); var b = new StringBuilder();
        if (Regex.Match(search.Trim(), @"^(\w+)\.(\w+)$") is { Success: true } dotted) // one member of a type, and the type that is called like it
        {
            var one = new Regex($@"[ .]{dotted.Groups[2].Value}\b(?=[(;<` ])", RegexOptions.IgnoreCase);
            foreach (var (head, members) in types.Where(t => Is(t.Head, dotted.Groups[1].Value))) if (members.Where(m => one.IsMatch(m.Split("` ")[0] + "`")).ToList() is { Count: > 0 } fit) b.Append(head).Append('\n').AppendJoin('\n', fit).Append("\n\n");
            if (b.Length > 0) { foreach (var (head, members) in types.Where(t => Is(t.Head, dotted.Groups[2].Value))) b.Append(head).Append('\n').AppendJoin('\n', members).Append("\n\n"); return b.ToString(); }
        }
        var shown = types.Where(t => words.Any(w => Is(t.Head, w))).Take(4).ToList(); foreach (var (head, members) in shown) b.Append(head).Append('\n').AppendJoin('\n', members).Append("\n\n");
        if (b.Length == 0 || words.Length > 1)
            foreach (var (head, members) in types.Except(shown))
            {
                bool All(string text) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
                var hits = All(head) ? members.Take(12).ToList() : [.. members.Where(m => All(Name(head) + " " + m))];
                if ((hits.Count > 0 || All(head)) && b.Length < 16000) b.Append(head).Append('\n').AppendJoin('\n', hits).Append("\n\n");
            }
        return b.Length > 0 ? b.ToString() : $"Nothing with {search}. Try one word, or the guide.";
    }
}
