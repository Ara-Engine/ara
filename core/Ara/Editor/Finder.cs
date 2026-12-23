namespace Ara.Editor;

/// <summary>One searchable list for everything: commands, components, assets, nodes.</summary>
static class Finder
{
    public sealed record Entry(string Name, string Icon, Action Pick, string Detail = "", string Keys = "", string? Preview = null, Color? Tint = null, Func<Texture?>? Look = null);
    static List<Entry> all = [], shown = []; static string text = "", last = "", hint = ""; static int at; static bool open, fresh, tiles; static Rect? anchor;
    public static bool IsOpen => open;
    /// <summary>Below a control when it is given, else in the middle of the window. Tiles show pictures side by side.</summary>
    public static void Open(string hint, IEnumerable<Entry> entries, Rect? below = null, bool tiles = false) { Finder.tiles = tiles; all = [.. entries]; shown = all; text = last = ""; at = 0; open = fresh = true; Finder.hint = hint; anchor = below; Ui.Close(); }
    public static void Close() => open = false;
    /// <summary>Each word has to be there, best at the start of one, or be the first letters of the words: "pfg" is Play from the Game's start.</summary>
    static int Score(string name, string query)
    {
        int score = 0;
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int best = -1;
            for (int k = name.IndexOf(word, StringComparison.OrdinalIgnoreCase); k >= 0; k = name.IndexOf(word, k + 1, StringComparison.OrdinalIgnoreCase)) best = Math.Max(best, word.Length * 10 + (k == 0 ? 30 : Starts(name, k) ? 20 : 0));
            if (best < 0 && word.Length > 1) { int i = 0; for (int k = 0; k < name.Length && i < word.Length; ++k) if (Starts(name, k) && char.ToLowerInvariant(name[k]) == char.ToLowerInvariant(word[i])) i++; if (i == word.Length) best = word.Length * 8; }
            if (best < 0) return -1; score += best;
        }
        return score - name.Length / 4;
    }
    static bool Starts(string name, int k) => char.IsLetterOrDigit(name[k]) && (k == 0 || !char.IsLetterOrDigit(name[k - 1]) || char.IsUpper(name[k]) && char.IsLower(name[k - 1]));
    public static void Draw()
    {
        if (!open) return;
        if (text != last)
        {
            last = text; at = 0;
            shown = text.Trim() == "" ? all : [.. all.Select(e => (e, s: Math.Max(Score(e.Name, text), Score(e.Name + " " + e.Detail, text) - 12))).Where(x => x.s >= 0).OrderByDescending(x => x.s).Select(x => x.e)];
        }
        bool middle = anchor == null; float row = tiles ? 100 : 30, w = middle ? 560 : MathF.Max(tiles ? 442 : 300, anchor!.Value.W), most = tiles ? 4.4f : middle ? 12 : 11;
        int across = tiles ? (int)((w - 20) / 84) : 1, rows = (shown.Count + across - 1) / across;
        float h = 46 + MathF.Min(most, MathF.Max(1, rows)) * row + 8;
        var r = middle ? new Rect((Ui.Width - w) / 2, MathF.Min(120, Ui.Height * .14f), w, h) : new Rect(anchor!.Value.X, anchor.Value.Bottom + 4, w, h);
        if (!middle) { if (r.Bottom > Ui.Height - 8) r.Y = MathF.Max(8, anchor!.Value.Y - 4 - h); r.X = Math.Clamp(r.X, 8, Ui.Width - w - 8); }
        if (Input.Pressed(Key.Escape) || (Input.Pressed(Key.Mouse1) || Input.Pressed(Key.Mouse2)) && !r.Contains(Ui.Mouse) && !fresh) { open = false; return; }
        if (Input.Pressed(Key.Down)) at = Math.Min(shown.Count - 1, at + across);
        if (Input.Pressed(Key.Up)) at = Math.Max(0, at - across);
        Entry? chosen = Input.Pressed(Key.Enter) && at < shown.Count ? shown[at] : null;
        uint id = Ui.Id("finder");
        if (!Ui.IsOpen(id)) Ui.Open(id);
        bool start = fresh; fresh = false;
        Ui.Popup(id, r, a =>
        {
            var top = a.CutTop(42); Ui.Icon("search", new(top.X + 12, top.Y, 18, top.H), 15, Skin.Dim);
            var old = Ui.Theme; Ui.Theme = big;
            if (start || !Ui.Editing) Ui.Edit(Ui.Id("find"), text);
            Ui.Field(new(top.X + 32, top.Y, top.W - 44, top.H), "find", ref text, hint, true, frame: false);
            Ui.Theme = old;
            Ui.Box(new Rect(a.X, a.Y, a.W, 1), Skin.Line);
            a = a.Shrink(5); a.Y += 1;
            if (shown.Count == 0) { Ui.Text("Nothing matches", a.CutTop(row).Shrink(12, 0), 13, Skin.Faint); return; }
            using var scroll = Ui.Scroll(a, "found", rows * row, out var inside);
            if (Input.Pressed(Key.Down) || Input.Pressed(Key.Up)) Ui.Reveal("found", at / across * row, row, a.H);
            for (int i = Math.Max(0, (int)((a.Y - inside.Y) / row)) * across; i < shown.Count; ++i)
            {
                var line = new Rect(inside.X + i % across * (inside.W / across), inside.Y + i / across * row, inside.W / across, row); if (line.Y > a.Bottom) break;
                var e = shown[i]; var p = Ui.Press(Ui.Id("found" + i), line, false);
                if (p.Hover && Input.MouseDelta != default) at = i;
                if (i == at) Ui.Box(line, Color.White.Fade(.09f), 7);
                if (tiles)
                {
                    var tile = new Rect(line.X + (line.W - 68) / 2, line.Y + 6, 68, 68); var look = e.Preview != null ? Thumbs.Of(e.Preview) : e.Look?.Invoke();
                    if (look != null) Ui.Image(tile, look); else { Ui.Box(tile.Shrink(6), Skin.Line, 8); Ui.Icon(e.Icon, tile, 20, Skin.Dim); }
                    Ui.Text(e.Name, new Rect(line.X + 3, line.Bottom - 24, line.W - 6, 18), 12, i == at ? Skin.Text : Skin.Dim, Align.Center); if (e.Detail != "") Skin.Tip(Ui.Id("found" + i), p, line, e.Detail);
                    if (p.Clicked) { open = false; Ui.Close(); Studio.Later(e.Pick); }
                    continue;
                }
                var picture = new Rect(line.X + 8, line.Y + 4, 22, 22);
                if (e.Preview != null && Thumbs.Of(e.Preview) is { } t) Ui.Image(picture, t, radius: 3); else Ui.Icon(e.Icon, picture, 15, e.Tint ?? (i == at ? Skin.Text : Skin.Dim));
                float right = Skin.Keys(line.Right - 10, line, e.Keys), x = line.X + 38;
                float name = Ui.Text(e.Name, new Rect(x, line.Y, right - x, line.H), 13.5f, Skin.Text);
                if (e.Detail != "") Ui.Text(e.Detail, new Rect(x + name + 10, line.Y, MathF.Max(0, right - x - name - 12), line.H), 12, Skin.Faint);
                if (p.Clicked) { open = false; Ui.Close(); Studio.Later(e.Pick); }
            }
        });
        if (chosen != null) { open = false; Ui.Close(); Studio.Later(chosen.Pick); }
    }
    static readonly Theme big = new() { Shade = Color.Clear, Font = Font.Regular, Strong = Font.Medium, Size = 15, Radius = 5, Pad = 8, Row = 28, Text = Skin.Text, Dim = Skin.Dim, Faint = Skin.Faint, Accent = Skin.Accent, OnAccent = "#ffffff", Panel = "#1c1c21" };
}
