namespace Ara.Editor;

/// <summary>Everything that was logged, with repeated lines counted.</summary>
static class Messages
{
    static string search = ""; static bool infos = true, warnings = true, errors = true; static int picked = -1, counted; static bool follow = true;
    static int bad; static int badAt;
    public static int Errors { get { lock (Log.lines) { if (badAt > Log.lines.Count) badAt = bad = 0; for (; badAt < Log.lines.Count; ++badAt) if (Log.lines[badAt].Level == "error") ++bad; } return bad; } }
    public static void Clear() { lock (Log.lines) Log.lines.Clear(); bad = badAt = 0; picked = -1; }
    public static void Draw(Rect r)
    {
        var top = r.CutTop(36).Shrink(8, 5); List<(Log.Line line, int count)> rows = [];
        lock (Log.lines)
            foreach (var l in Log.lines)
            {
                if (l.Level == "info" && !infos || l.Level == "warning" && !warnings || l.Level == "error" && !errors || search != "" && !l.Text.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                if (rows.Count > 0 && rows[^1].line.Text == l.Text) rows[^1] = (l, rows[^1].count + 1); else rows.Add((l, 1));
            }
        if (Skin.Flat(top.CutRight(70, 6), "Clear", "trash-2")) Clear();
        if (Skin.Tool(top.CutRight(26, 4), "circle-x", "Errors", errors)) errors = !errors;
        if (Skin.Tool(top.CutRight(26, 2), "triangle-alert", "Warnings", warnings)) warnings = !warnings;
        if (Skin.Tool(top.CutRight(26, 2), "info", "Messages", infos)) infos = !infos;
        Skin.Search(top.CutLeft(MathF.Min(300, top.W)), "log search", ref search, "Search messages");
        if (rows.Count == 0) { Skin.Note(r, "message-square", "Nothing here", "Log.Info from your code and problems show up in this list."); return; }
        if (picked >= rows.Count) picked = -1;
        if (picked >= 0)
        {
            var text = rows[picked].line.Text; var d = r.CutBottom(MathF.Min(r.H * .55f, 96)); Ui.Box(d, Skin.Well); Ui.Box(new Rect(d.X, d.Y, d.W, 1), Skin.Line); var inner = d.Shrink(12, 8);
            if (Skin.Tool(new(d.Right - 30, d.Y + 6, 24, 24), "copy", "Copy the text")) Native.ara_clipboard_set(text);
            inner.W -= 24; using var _ = Ui.Scroll(inner, "log text", Ui.ParagraphHeight(text, inner.W - 12, 12, Font.Mono), out var c); Ui.Paragraph(text, c, 12, Skin.Text, font: Font.Mono);
        }
        const float h = 23; if (rows.Count != counted) { counted = rows.Count; if (follow) Ui.Reveal("log", rows.Count * h, h, r.H); }
        using var scroll = Ui.Scroll(r, "log", rows.Count * h + 6, out var inside); follow = inside.Bottom <= r.Bottom + h * 2;
        for (int i = Math.Max(0, (int)((r.Y - inside.Y) / h)); i < rows.Count; ++i)
        {
            var row = new Rect(inside.X, inside.Y + i * h, inside.W, h); if (row.Y > r.Bottom) break; var (l, n) = rows[i]; var a = Ui.Press(Ui.Id("log" + i), row, false);
            if (a.Clicked) picked = picked == i ? -1 : i; if (i == picked) Ui.Box(row.Shrink(4, 0), Skin.Select, 4); else if (a.Hover) Ui.Box(row.Shrink(4, 0), Color.White.Fade(.04f), 4);
            var c = l.Level == "error" ? Skin.Red : l.Level == "warning" ? Skin.Accent : Skin.Faint; Ui.Icon(l.Level == "error" ? "circle-x" : l.Level == "warning" ? "triangle-alert" : "info", new(row.X + 10, row.Y, 16, h), 13, c);
            Ui.Text(l.At.ToString("HH:mm:ss"), new Rect(row.X + 32, row.Y, 60, h), 11.5f, Skin.Faint, font: Font.Mono); int stop = l.Text.IndexOf('\n'); float right = row.Right - 10;
            if (n > 1) { var t = n.ToString(); float w = Ui.Measure(t, 11) + 12; Ui.Box(new Rect(right - w, row.Y + 4, w, 15), Color.White.Fade(.1f), 7.5f); Ui.Text(t, new Rect(right - w, row.Y + 4, w, 15), 11, Skin.Dim, Align.Center); right -= w + 6; }
            Ui.Text(stop < 0 ? l.Text : l.Text.AsSpan(0, stop), new Rect(row.X + 100, row.Y, right - row.X - 100, h), 13, l.Level == "info" ? Skin.Text : c);
        }
    }
}

/// <summary>Where the time of a frame goes.</summary>
static class Meter
{
    const int Count = 240; static readonly float[] cpu = new float[Count], gpu = new float[Count]; static int at; static string[][] passes = []; static double next; static readonly Dictionary<string, float> smooth = [];
    public static void Sample()
    {
        var s = App.Stats; cpu[at] = s.Cpu; gpu[at] = s.Gpu; at = (at + 1) % Count;
        if (App.Clock < next) return; next = App.Clock + .25;
        passes = [.. App.Profile.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')).Where(p => p.Length == 3)];
        foreach (var p in passes) smooth[p[0]] = Maths.Lerp(smooth.GetValueOrDefault(p[0], float.Parse(p[2])), float.Parse(p[2]), .4f);
    }
    public static void Draw(Rect r)
    {
        r = r.Shrink(12, 10); var s = App.Stats; var left = r.CutLeft(MathF.Min(520, r.W * .5f), 20);
        var facts = left.CutTop(40, 8); void Fact(string name, string value, Color? c = null) { var f = facts.CutLeft(MathF.Max(Ui.Measure(name, 11.5f), Ui.Measure(value, 16, Font.Strong)) + 20); Ui.Text(value, f.X, f.Y, 16, c ?? Skin.Text, font: Font.Strong); Ui.Text(name, f.X, f.Y + 21, 11.5f, Skin.Faint); }
        float ms = MathF.Max(s.Cpu, s.Gpu); Fact("frame", $"{App.FrameTime * 1000:0.0} ms", ms > 33 ? Skin.Red : ms > 17 ? Skin.Accent : Skin.Green); Fact("graphics card", $"{s.Gpu:0.0} ms", Skin.Blue); Fact("processor", $"{s.Cpu:0.0} ms", Skin.Accent); Fact("objects", $"{s.Objects:N0}"); Fact("bodies", $"{s.Bodies:N0}"); Fact("memory", $"{s.Memory >> 20:N0} MB");
        var g = left; Ui.Box(g, Skin.Well, 5); // a single slow frame may leave the top, so that the rest stays readable
        float top = MathF.Max(12, cpu.Concat(gpu).Order().ElementAt(Count * 2 * 97 / 100) * 1.35f), above = g.Bottom + 99;
        using (Ui.Clip(g))
        {
            foreach (var mark in new[] { 8.33f, 16.67f, 33.3f }) if (mark < top) { float y = g.Bottom - mark / top * g.H; if (above - y < 17) continue; above = y; Ui.Box(new Rect(g.X, y, g.W, 1), Color.White.Fade(.09f)); Ui.Text($"{1000 / mark:0} fps", g.X + 6, y - 15, 10.5f, Skin.Faint); }
            float w = g.W / (Count - 1); for (int i = 1; i < Count; ++i) { int a = (at + i - 1) % Count, b = (at + i) % Count; Vector2 P(float[] v, int k, int n) => new(g.X + n * w, g.Bottom - v[k] / top * g.H); Ui.Line(P(gpu, a, i - 1), P(gpu, b, i), Skin.Blue, 1.6f); Ui.Line(P(cpu, a, i - 1), P(cpu, b, i), Skin.Accent, 1.6f); }
        }
        var rows = passes.Where(p => p[0] is not ("GPU Frame" or "CPU Frame")).Select(p => (name: p[0], cpu: float.Parse(p[1]), gpu: smooth.GetValueOrDefault(p[0]))).Where(p => p.gpu > .005f || p.cpu > .02f).OrderByDescending(p => p.gpu).ThenByDescending(p => p.cpu).ToList();
        var head = r.CutTop(22); Ui.Text("Step", head, 11.5f, Skin.Faint); Ui.Text("Processor", new Rect(head.X, head.Y, head.W - 90, head.H), 11.5f, Skin.Faint, Align.Right); Ui.Text("Graphics", new Rect(head.X, head.Y, head.W - 14, head.H), 11.5f, Skin.Faint, Align.Right);
        using var scroll = Ui.Scroll(r, "passes", rows.Count * 21, out var inside); float most = rows.Count > 0 ? MathF.Max(.1f, rows.Max(p => p.gpu)) : 1;
        foreach (var p in rows) { var row = inside.CutTop(21); if (row.Bottom < r.Y || row.Y > r.Bottom) continue; Ui.Box(new Rect(row.X, row.Y + 2, (row.W - 8) * p.gpu / most, 17), Skin.Blue.Fade(.17f), 3); Ui.Text(p.name, new Rect(row.X + 6, row.Y, row.W - 170, 21), 12.5f, Skin.Text); Ui.Text($"{p.cpu:0.00}", new Rect(row.X, row.Y, row.W - 90, 21), 12, Skin.Dim, Align.Right); Ui.Text($"{p.gpu:0.00}", new Rect(row.X, row.Y, row.W - 14, 21), 12, Skin.Text, Align.Right); }
    }
}
