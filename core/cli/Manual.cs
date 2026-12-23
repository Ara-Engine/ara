using System.Text;
using System.Text.RegularExpressions;
namespace Ara.Tool;

/// <summary>GUIDE.md and API.md, for agents and for the page in the Hub.</summary>
static class Manual
{
    /// <summary>The beginning of the guide, or the part about something.</summary>
    public static string Guide(string? topic, string core)
    {
        var lines = File.ReadAllLines(Path.Combine(core, "GUIDE.md")); var heads = Enumerable.Range(0, lines.Length).Where(i => lines[i].StartsWith("## ")).ToList();
        string Part(int k) => string.Join('\n', lines[heads[k]..(k + 1 < heads.Count ? heads[k + 1] : lines.Length)]);
        var list = "Topics: " + string.Join(", ", heads.Select(i => lines[i][3..]));
        if (topic == null) return string.Join('\n', lines[..heads[0]]) + "\n" + Part(0) + "\n" + list;
        var words = topic.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = Enumerable.Range(0, heads.Count).Where(k => lines[heads[k]].Contains(topic, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0) found = [.. Enumerable.Range(0, heads.Count).Where(k => words.All(w => Part(k).Contains(w, StringComparison.OrdinalIgnoreCase))).Take(3)];
        return found.Count > 0 ? string.Join("\n\n", found.Select(Part)) : $"Nothing about {topic}. {list}";
    }
    /// <summary>Whole types whose name fits, and single members that have all the words.</summary>
    /// <summary>What API.md has for some words, as Markdown: whole types when one is called that, else the members that fit.</summary>
    public static string Api(string search, string core)
    {
        var words = search.Split([' ', '.', ','], StringSplitOptions.RemoveEmptyEntries); var types = new List<(string Head, List<string> Lines)>();
        foreach (var l in File.ReadLines(Path.Combine(core, "API.md"))) { if (l.StartsWith("**")) types.Add((l, [])); else if (l.StartsWith("- `") && types.Count > 0) types[^1].Lines.Add(l); }
        static string Name(string head) => Regex.Match(head, @"^\*\*(?:[\w ]+ )?([\w.<>]+)\*\*").Groups[1].Value;
        var b = new StringBuilder();
        foreach (var (head, members) in types.Where(t => words.Any(w => Name(t.Head).Equals(w, StringComparison.OrdinalIgnoreCase))).Take(4)) b.Append(head).Append('\n').AppendJoin('\n', members).Append("\n\n");
        if (b.Length == 0 || words.Length > 1)
            foreach (var (head, members) in types)
            {
                bool All(string text) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
                var hits = All(head) ? members.Take(12).ToList() : [.. members.Where(m => All(Name(head) + " " + m))];
                if ((hits.Count > 0 || All(head)) && b.Length < 16000) b.Append(head).Append('\n').AppendJoin('\n', hits).Append("\n\n");
            }
        return b.Length > 0 ? b.ToString() : $"Nothing with {search}. Try one word, or the guide.";
    }
}
