using System.Text.RegularExpressions;

/// <summary>The guide, read inside the Hub.</summary>
sealed partial class Hub
{
    static string guideOf = ""; static List<(string title, List<Block> blocks)> guide = []; static int topic; static string wanted = ""; static List<Block> hits = [];
    static void LearnPage(Rect r)
    {
        if (Newest is not { } e) { NoEngine(r); return; }
        var strip = Head(ref r, "Learn", "Everything there is to know, in the order in which it is needed.");
        if (guideOf != e.Root) { guideOf = e.Root; var file = Path.Combine(e.Root, "core", "GUIDE.md"); guide = File.Exists(file) ? Block.Read(File.ReadLines(file)) : []; topic = 0; wanted = ""; }
        if (Look.Search(strip.CutRight(MathF.Min(320, strip.W)), "search guide", ref wanted, "Search the guide and every type"))
        {
            var words = wanted.Split(' ', StringSplitOptions.RemoveEmptyEntries); hits = []; Ui.Reveal("guide", 0, 1, 1);
            if (wanted.Trim().Length > 1)
            {
                foreach (var (title, all) in guide) if (all.Where(b => b.Has(words)).ToList() is { Count: > 0 } here) { hits.Add(new Block(title)); hits.AddRange(here); }
                hits.Add(new Block("Types and members")); hits.AddRange(Block.Read(Manual.Api(wanted, Path.Combine(e.Root, "core")).Split('\n'))[0].Item2);
            }
        }
        bool searching = wanted.Trim().Length > 1;
        var list = r.CutLeft(196, 26);
        for (int i = 0; i < guide.Count; ++i)
        {
            var row = list.CutTop(31, 1); var a = Ui.Press(Ui.Id("topic" + i), row); if (a.Clicked) { topic = i; wanted = ""; searching = false; Ui.Reveal("guide", 0, 1, 1); }
            if (topic == i && !searching) Ui.Box(new(row.X, row.Y + 7, 2.5f, row.H - 14), Look.Blue, 1); Ui.Text(guide[i].title, new Rect(row.X + 14, row.Y, row.W - 14, row.H), 13, Color.Mix(Look.Dim, Look.Text, topic == i && !searching ? 1 : a.Warm), font: topic == i && !searching ? Font.Medium : Font.Regular);
        }
        if (guide.Count == 0) return;
        float w = MathF.Min(r.W - 24, 760); var blocks = searching ? hits : guide[topic].blocks; float height = blocks.Sum(b => b.Height(w)) + 40;
        using (Ui.Group(topic)) using (Ui.Scroll(new(r.X, r.Y, r.W + 14, r.H), "guide", height, out var c))
            foreach (var b in blocks) { var at = c.CutTop(b.Height(w)); if (at.Bottom > r.Y && at.Y < r.Bottom) b.Draw(new(at.X, at.Y, w, at.H)); }
    }

    /// <summary>A paragraph, a heading, a list item, a table or a piece of code of a Markdown file.</summary>
    sealed class Block
    {
        enum Kind { Text, Heading, Item, Code, Table }
        Kind kind; string text = ""; List<string[]> rows = []; float measured, height; List<Word> words = []; List<(float Y, float H, float[] X, List<List<Word>> Cells)> table = [];
        record struct Word(string Text, Vector2 At, Font Font, Color Color, bool Code);
        const float Size = 14, Line = 23, CodeSize = 12.6f; List<(string code, string note)> lines = [];
        /// <summary>A line of code apart from its comment. What does not fit goes on below: the comment under itself, code a little further in.</summary>
        static IEnumerable<(string code, string note)> Broken(string l, int most)
        {
            int at = l.IndexOf(l.TrimStart().StartsWith('#') ? "#" : "//"); if (at < 0) at = Regex.Match(l, @"\s#\s") is { Success: true } m ? m.Index + 1 : l.Length;
            string code = l[..at], note = l[at..], inner = new(' ', code.TakeWhile(c => c == ' ').Count() + 8);
            while (code.Length > most) { int cut = code.LastIndexOf(' ', most); if (cut <= inner.Length) cut = most; yield return (code[..cut], ""); code = inner + code[cut..].TrimStart(); }
            if (note != "" && code.Length > most - 24) { yield return (code, ""); code = inner; }
            while (code.Length + note.Length > most) { int cut = note.LastIndexOf(' ', most - code.Length); if (cut < 4) cut = most - code.Length; yield return (code, note[..cut]); code = new(' ', code.Length); note = "   " + note[cut..].TrimStart(); }
            yield return (code, note);
        }

        Block() { }
        /// <summary>A heading.</summary>
        public Block(string heading) { kind = Kind.Heading; text = heading; }
        public bool Has(string[] words) => words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase) || rows.Any(r => r.Any(c => c.Contains(w, StringComparison.OrdinalIgnoreCase))));
        public static List<(string, List<Block>)> Read(IEnumerable<string> file)
        {
            var found = new List<(string, List<Block>)> { ("Beginning", []) };
            Block? open = null; bool code = false;
            foreach (var raw in file)
            {
                var l = raw.TrimEnd(); void Add(Kind k, string t) => found[^1].Item2.Add(open = new() { kind = k, text = t });
                if (l.StartsWith("```")) { code = !code; if (code) Add(Kind.Code, ""); else open = null; continue; }
                if (code) { open!.text += (open.text == "" ? "" : "\n") + l; continue; }
                if (l == "") { open = null; continue; }
                if (l.StartsWith("# ")) continue;
                if (l.StartsWith("## ")) { found.Add((l[3..], [])); open = null; }
                else if (l.StartsWith("### ")) { Add(Kind.Heading, l[4..]); open = null; }
                else if (l.StartsWith("- ")) Add(Kind.Item, l[2..]);
                else if (l.StartsWith('|')) { if (open?.kind != Kind.Table) Add(Kind.Table, ""); if (!Regex.IsMatch(l, @"^[|\s:-]+$")) open!.rows.Add([.. l.Trim('|').Split('|').Select(c => c.Trim())]); }
                else if (open is { kind: Kind.Text or Kind.Item }) open.text += " " + l.Trim(); else Add(Kind.Text, l);
            }
            return found;
        }

        /// <summary>Lay words out between two edges. Returns how high that is.</summary>
        static float Flow(string text, float left, float width, float size, Color color, List<Word> into, Font? usual = null)
        {
            float x = left, y = 0; float space = Ui.Measure(" ", size);
            foreach (Match m in Regex.Matches(text, @"`([^`]+)`|\*\*(.+?)\*\*|\[([^\]]+)\]\([^)]*\)|([^`*\[]+|.)"))
            {
                var (font, tint, words, code) = m.Groups[1].Success ? (Font.Mono, Color.Parse("#c8d3f7"), m.Groups[1].Value, true) : m.Groups[2].Success ? (Font.Strong, Look.Text, m.Groups[2].Value, false) : m.Groups[3].Success ? (Font.Medium, Look.Blue, m.Groups[3].Value, false) : (usual ?? Font.Regular, color, m.Value, false);
                float s = code ? size - 1.2f : size; if (words.StartsWith(' ')) x += space;
                var parts = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; ++i)
                {
                    float w = Ui.Measure(parts[i], s, font); if (x + w > left + width && x > left) { x = left; y += Line * size / Size; }
                    into.Add(new(parts[i], new(x, y + (code ? 1 : 0)), font, tint, code)); x += w + (i + 1 < parts.Length || words.EndsWith(' ') ? space : 0);
                }
            }
            return y + Line * size / Size;
        }
        public float Height(float width)
        {
            if (measured == width) return height;
            measured = width; words = []; table = []; const string soft = "#c3c8ce";
            switch (kind)
            {
                case Kind.Heading: height = Flow(text, 0, width, 16, Look.Text, words, Font.Strong) + 10; break;
                case Kind.Item: height = Flow(text, 20, width - 20, Size, soft, words) + 5; break;
                case Kind.Code: lines = [.. text.Split('\n').SelectMany(l => Broken(l, (int)((width - 28) / Ui.Measure("m", CodeSize, Font.Mono))))]; height = lines.Count * 19 + 24 + 14; break;
                case Kind.Table:
                    int columns = rows.Max(r => r.Length); var need = Enumerable.Range(0, columns).Select(i => rows.Max(r => i < r.Length ? Ui.Measure(r[i].Replace("`", "").Replace("**", ""), 13) + 26 : 0)).ToArray(); float all = need.Sum();
                    if (all > width) { float narrow = need.Where(n => n < width / columns).Sum(), wide = all - narrow; for (int i = 0; i < columns; ++i) if (need[i] >= width / columns) need[i] *= (width - narrow) / wide; } else need[^1] += width - all;
                    float y = 0;
                    foreach (var r in rows)
                    {
                        float x = 0, h = 0; var cells = new List<List<Word>>(); var at = new float[r.Length];
                        for (int i = 0; i < r.Length; ++i) { var cell = new List<Word>(); h = MathF.Max(h, Flow(r[i], 0, need[i] - 24, 13, rows[0] == r ? Look.Dim : soft, cell, rows[0] == r ? Font.Medium : null)); cells.Add(cell); at[i] = x + 12; x += need[i]; }
                        table.Add((y, h + 12, at, cells)); y += h + 12;
                    }
                    height = y + 16; break;
                default: height = Flow(text, 0, width, Size, soft, words) + 13; break;
            }
            return height;
        }
        static void Say(List<Word> words, float x, float y, float size)
        {
            for (int i = 0; i < words.Count; ++i) // code first: one box behind all of its words on a line
            {
                if (!words[i].Code) continue; int last = i; while (last + 1 < words.Count && words[last + 1].Code && words[last + 1].At.Y == words[i].At.Y) ++last;
                var (from, to) = (words[i], words[last]); Ui.Box(new(x + from.At.X - 4, y + from.At.Y, to.At.X + Ui.Measure(to.Text, size - 1.2f, to.Font) - from.At.X + 8, 19), Color.White.Fade(.06f), 4); i = last;
            }
            foreach (var w in words) Ui.Text(w.Text, x + w.At.X, y + w.At.Y + 1, w.Code ? size - 1.2f : size, w.Color, font: w.Font);
        }
        public void Draw(Rect r)
        {
            switch (kind)
            {
                case Kind.Code:
                    var well = new Rect(r.X, r.Y, r.W, r.H - 14); Ui.Box(well, Look.Well, 8); Ui.Outline(well, Look.Line, 1, 8); float y = r.Y + 12;
                    foreach (var (code, note) in lines) { Ui.Text(code, r.X + 14, y, CodeSize, "#d7dbe0", font: Font.Mono); if (note != "") Ui.Text(note, r.X + 14 + Ui.Measure(code, CodeSize, Font.Mono), y, CodeSize, "#7d8790", font: Font.Mono); y += 19; }
                    if (Skin.Tool(new(well.Right - 34, well.Y + 6, 28, 28), "copy", "Copy")) Copy(text);
                    break;
                case Kind.Table:
                    foreach (var (top, h, x, cells) in table) { if (top > 0) Ui.Box(new(r.X, r.Y + top, r.W, 1), Look.Line); for (int i = 0; i < cells.Count; ++i) Say(cells[i], r.X + x[i], r.Y + top + 6, 13); }
                    break;
                case Kind.Item: Ui.Circle(new(r.X + 7, r.Y + 11), 2.2f, Look.Blue); Say(words, r.X, r.Y, Size); break;
                default: Say(words, r.X, r.Y, kind == Kind.Heading ? 16 : Size); break;
            }
        }
    }
}
