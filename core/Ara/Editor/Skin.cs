namespace Ara.Editor;

/// <summary>Look and small controls of the editor. One unit is one pixel at 100 percent.</summary>
static class Skin
{
    /// <summary>Graphite, with Ara's blue for what is chosen. Warm is for warnings, and for marks in the 3D view, where it is seen on grass, sand and sky alike.</summary>
    public static readonly Color Ground = "#08080a", Panel = "#131316", Raised = "#1b1b1f", Well = "#0a0a0c", Line = "#ffffff0f",
        Text = "#e8e8eb", Dim = "#9a9aa3", Faint = "#65656e", Accent = "#7ea3ff", Fill = "#3d74f5", Warm = "#ffb13d", Red = "#ff6b6e", Green = "#4fd08a", Blue = "#7ea3ff", Select = "#3d74f552",
        X = "#f0616d", Y = "#7bc65a", Z = "#5b8df7";
    /// <summary>Between panels, and how round they are.</summary>
    public const float Gap = 6, Round = 10;
    public static readonly Theme Theme = new()
    {
        Shade = Color.Clear,
        Font = Font.Regular, Strong = Font.Medium, Size = 13, Radius = 6, Pad = 14, Row = 28,
        Text = Text, Dim = Dim, Faint = Faint, Accent = Fill, OnAccent = "#ffffff", Panel = "#1c1c21", Fill = "#ffffff0c", Hover = "#ffffff1a", Line = "#ffffff1a", Track = "#ffffff16"
    };

    // ---- tooltips
    static uint tipFor, tipSeen; static double tipSince; static string tipText = "", tipKeys = ""; static Rect tipAt;
    /// <summary>Explain a control after resting on it for a moment.</summary>
    public static void Tip(uint id, in Act a, Rect r, string text, string keys = "")
    {
        if (!a.Hover || a.Held || text == "" && keys == "") return;
        if (tipFor != id) { tipFor = id; tipSince = App.Clock; }
        (tipSeen, tipText, tipKeys, tipAt) = (id, text, keys, r);
    }
    public static void DrawTip()
    {
        if (tipSeen == 0) { tipFor = 0; return; }
        tipSeen = 0;
        if (App.Clock - tipSince < .45 || Ui.AnyOpen) return;
        float keys = tipKeys == "" ? 0 : Ui.Measure(tipKeys, 11.5f) + 16;
        float w = MathF.Min(300, Ui.Measure(tipText, 12.5f)), h = tipText == "" ? 18 : Ui.ParagraphHeight(tipText, w + 1, 12.5f);
        var r = new Rect(tipAt.Center.X - (w + keys + 20) / 2, tipAt.Bottom + 7, w + keys + 20, h + 12);
        r.X = Math.Clamp(r.X, 6, Ui.Width - r.W - 6);
        if (r.Bottom > Ui.Height - 6) r.Y = tipAt.Y - 7 - r.H;
        Ui.Layer = 3;
        Ui.Shadow(r.Shift(0, 4), Color.Black.Fade(.55f), 18, 6);
        Ui.Box(r, "#26262c", 7); Ui.Outline(r, "#ffffff1c", 1, 7);
        Ui.Paragraph(tipText, new(r.X + 10, r.Y + 6, w + 1, h), 12.5f, Text);
        if (keys > 0) Ui.Text(tipKeys, new Rect(r.Right - keys - 2, r.Y, keys - 6, r.H), 11.5f, Dim, Align.Right);
        Ui.Layer = 0;
    }

    // ---- buttons
    /// <summary>A square button with only an icon.</summary>
    public static bool Tool(Rect r, string icon, string tip, bool on = false, string keys = "", bool enabled = true, Color? color = null, float size = 15)
    {
        var id = Ui.Id(icon + tip);
        var a = Ui.Press(id, r, false);
        Tip(id, a, r, tip, keys);
        if (on) Ui.Box(r, Color.White.Fade(.15f + a.Warm * .05f), 6); else if (enabled && a.Warm > 0) Ui.Box(r, Color.White.Fade(.08f * a.Warm + (a.Held ? .05f : 0)), 6);
        Ui.Icon(icon, r, size, !enabled ? Faint.Fade(.6f) : on ? Color.White : color ?? Color.Mix(Dim, Text, a.Warm));
        return a.Clicked && enabled;
    }
    /// <summary>A flat button with text, for toolbars and lists.</summary>
    public static bool Flat(Rect r, string label, string? icon = null, string tip = "", bool on = false, Color? color = null, Align align = Align.Center, bool filled = true)
    {
        var id = Ui.Id(label + icon);
        var a = Ui.Press(id, r, false);
        Tip(id, a, r, tip);
        var shown = label.Split("##")[0];
        Ui.Box(r, on ? Fill.Fade(.3f + a.Warm * .1f) : Color.White.Fade((filled ? .06f : 0) + a.Warm * .07f + (a.Held ? .04f : 0)), 7);
        var c = on ? Color.White : color ?? Color.Mix(filled ? Text : Dim, Text, a.Warm);
        float w = icon == null ? 0 : 20, text = Ui.Measure(shown, 13), x = align == Align.Center ? r.X + (r.W - text - w) / 2 : r.X + 9;
        if (icon != null) Ui.Icon(icon, new(x - 1, r.Y, 16, r.H), 14, on ? Color.White : color ?? Dim);
        Ui.Text(shown, new Rect(x + w, r.Y, r.Right - x - w, r.H), 13, c);
        return a.Clicked;
    }
    /// <summary>Text for keyboard shortcuts.</summary>
    public static float Keys(float right, Rect r, string keys)
    {
        if (keys == "") return right;
        float w = Ui.Measure(keys, 11);
        Ui.Text(keys, new Rect(right - w, r.Y, w, r.H), 11, Faint);
        return right - w - 8;
    }
    /// <summary>A row of tabs. Returns what is left of the strip.</summary>
    public static Rect Tabs(Rect strip, string[] names, string[] icons, ref int at, int[]? badges = null)
    {
        for (int i = 0; i < names.Length; ++i)
        {
            string badge = badges?[i] > 0 ? badges[i] > 999 ? "999" : badges[i].ToString() : "";
            float w = Ui.Measure(names[i], 13, Font.Medium) + 38 + (badge == "" ? 0 : Ui.Measure(badge, 10.5f) + 14);
            var r = strip.CutLeft(w, 2).Shrink(0, 4);
            var id = Ui.Id("tab " + names[i]);
            var a = Ui.Press(id, r, false);
            if (a.Clicked) at = i;
            float on = Ui.Follow(id + 1, at == i ? 1 : 0, 22);
            Ui.Box(r, Color.White.Fade(.09f * on + .04f * a.Warm * (1 - on)), 7);
            Ui.Icon(icons[i], new(r.X + 9, r.Y, 14, r.H), 14, Color.Mix(Color.Mix(Faint, Dim, a.Warm), Text, on));
            Ui.Text(names[i], r.X + 28, r.Y + (r.H - 16) / 2, 13, Color.Mix(Color.Mix(Dim, Text, a.Warm), Text, on), font: Font.Medium);
            if (badge != "") { float b = Ui.Measure(badge, 10.5f) + 9; var pill = new Rect(r.Right - b - 7, r.Center.Y - 7.5f, b, 15); Ui.Box(pill, Red.Fade(.85f), 7.5f); Ui.Text(badge, pill, 10.5f, Color.White, Align.Center, Font.Medium); }
        }
        return strip;
    }
    public static bool Search(Rect r, string label, ref string text, string hint)
    {
        Ui.Box(r, Well, 7); Ui.Outline(r, Line, 1, 7);
        Ui.Icon("search", new(r.X + 5, r.Y, 18, r.H), 13, Faint);
        bool changed = Ui.Field(new(r.X + 18, r.Y, r.W - (text == "" ? 20 : 42), r.H), label, ref text, hint, true, frame: false);
        if (text != "" && Tool(new(r.Right - 22, r.Y + (r.H - 20) / 2, 20, 20), "x", "Clear", size: 12)) { text = ""; changed = true; }
        return changed;
    }
    public static void Note(Rect r, string icon, string title, string text)
    {
        var m = r.Middle(MathF.Min(r.W - 24, 300), 96);
        Ui.Icon(icon, new(m.X, m.Y, m.W, 28), 24, Faint);
        Ui.Text(title, new Rect(m.X, m.Y + 34, m.W, 20), 13.5f, Dim, Align.Center, Font.Medium);
        float y = m.Y + 56;
        Ui.Paragraph(text, new(m.X, y, m.W, 60), 12.5f, Faint, Align.Center);
    }
    /// <summary>A border between panels that can be dragged. Returns the new size.</summary>
    public static float Splitter(string name, Rect r, float size, float min, float max, bool sideways, float sign)
    {
        var id = Ui.Id(name);
        var a = Ui.Press(id, r, false);
        if (a.Hover || a.Held) Ui.Cursor(sideways ? 3 : 4);
        if (a.Held) size += sign * (sideways ? Ui.MouseDelta.X : Ui.MouseDelta.Y);
        if (a.Warm > 0) Ui.Box(sideways ? new(r.Center.X - 1, r.Y + 8, 2, r.H - 16) : new(r.X + 8, r.Center.Y - 1, r.W - 16, 2), Color.White.Fade(a.Warm * (a.Held ? .5f : .25f)), 1);
        return Math.Clamp(size, min, MathF.Max(min, max));
    }

    // ---- menus
    public sealed record Item(string Label, string Icon = "", string Keys = "", Action? Do = null, bool Enabled = true, bool Danger = false, bool On = false, bool Fact = false)
    {
        public static readonly Item Break = new("-");
    }
    static List<Item> menu = []; static Vector2 menuAt; static uint menuId;
    /// <summary>Open a list of actions at a point, or at the pointer.</summary>
    public static void Menu(IEnumerable<Item> items, Vector2? at = null)
    {
        menu = [.. items]; menuAt = at ?? Ui.Mouse; menuId = Ui.Id("menu" + menuAt);
        if (!Ui.IsOpen(menuId)) Ui.Open(menuId);
    }
    public static void DrawMenu()
    {
        if (menuId == 0 || !Ui.IsOpen(menuId)) return;
        float w = 170, h = 10;
        foreach (var i in menu) { w = MathF.Max(w, Ui.Measure(i.Label, 13) + (i.Keys == "" ? 0 : Ui.Measure(i.Keys, 11) + 28) + 56); h += i.Label == "-" ? 9 : 27; }
        var r = new Rect(menuAt.X, menuAt.Y, w, h);
        if (r.Bottom > Ui.Height - 6 && menuAt.Y > h + 6 && menuAt.Y > Ui.Height * .6f) r.Y = menuAt.Y - h;
        Ui.Popup(menuId, r, a =>
        {
            a = a.Shrink(5);
            for (int k = 0; k < menu.Count; ++k)
            {
                var i = menu[k];
                if (i.Label == "-") { var s = a.CutTop(9); Ui.Box(new Rect(s.X + 4, s.Center.Y, s.W - 8, 1), Line); continue; }
                var row = a.CutTop(27);
                var id = Ui.Id("item" + k); Ui.Called(id, i.Label); var p = Ui.Press(id, row, false);
                if (i.Enabled && p.Hover) Ui.Box(row, i.Danger ? Red.Fade(.2f) : Color.White.Fade(.09f), 6);
                var c = i.Fact ? Dim : !i.Enabled ? Faint : i.Danger ? Red : Text;
                if (i.On) Ui.Icon("check", new(row.X + 7, row.Y, 16, row.H), 14, Text); else if (i.Icon != "") Ui.Icon(i.Icon, new(row.X + 7, row.Y, 16, row.H), 14, i.Enabled ? i.Danger ? Red : Dim : Faint);
                Ui.Text(i.Label, new Rect(row.X + 31, row.Y, row.W - 38, row.H), 13, c);
                Keys(row.Right - 9, row, i.Keys);
                if (p.Clicked && i.Enabled) { Ui.Close(); Studio.Later(() => i.Do?.Invoke()); }
            }
        });
    }

    // ---- short messages
    static readonly List<(string text, string icon, Color color, double until)> toasts = [];
    public static void Say(string text, string icon = "check", Color? color = null, float seconds = 3) { toasts.RemoveAll(t => t.text == text); toasts.Add((text, icon, color ?? Green, App.Clock + seconds)); if (toasts.Count > 4) toasts.RemoveAt(0); }
    public static void DrawToasts(Rect view)
    {
        toasts.RemoveAll(t => t.until < App.Clock);
        float y = view.Bottom - 16;
        Ui.Layer = 1;
        for (int i = toasts.Count - 1; i >= 0; --i)
        {
            var t = toasts[i];
            float w = MathF.Min(view.W - 40, Ui.Measure(t.text, 13) + 50), k = Maths.Clamp01((float)(t.until - App.Clock) * 4);
            var r = new Rect(view.Center.X - w / 2, y - 34, w, 34); y -= 40;
            using var _ = Ui.Fade(k);
            Ui.Shadow(r.Shift(0, 4), Color.Black.Fade(.5f), 18, 8);
            Ui.Box(r, "#222227fa", 9); Ui.Outline(r, "#ffffff1a", 1, 9);
            Ui.Icon(t.icon, new(r.X + 10, r.Y, 18, r.H), 15, t.color);
            Ui.Text(t.text, new Rect(r.X + 36, r.Y, r.W - 44, r.H), 13, Text);
        }
        Ui.Layer = 0;
    }

    // ---- questions
    static (string title, string text, string yes, Action act, bool danger, string? field, (string name, Action act)? other)? ask; static string answer = ""; static bool fresh;
    static Action<string>? answered;
    public static bool Asking => ask != null;
    public static void Ask(string title, string text, string yes, Action act, bool danger = false, (string name, Action act)? other = null) { ask = (title, text, yes, act, danger, null, other); answered = null; }
    /// <summary>Ask for a line of text.</summary>
    public static void AskText(string title, string start, string yes, Action<string> act) { ask = (title, "", yes, () => { }, false, start, null); answer = start; answered = act; fresh = true; }
    public static void DrawAsk()
    {
        if (ask is not { } q) return;
        Ui.Layer = 1;
        Ui.Box(Ui.Screen, Color.Black.Fade(.5f));
        Ui.Press(Ui.Id("ask shade"), Ui.Screen, false);
        float text = q.text == "" ? 0 : Ui.ParagraphHeight(q.text, 372, 13) + 6;
        var r = Ui.Screen.Middle(420, 112 + text + (q.field != null ? 40 : 0));
        Ui.Shadow(r.Shift(0, 12), Color.Black.Fade(.6f), 40, 14);
        Ui.Box(r, "#1b1b20", 14); Ui.Outline(r, "#ffffff1a", 1, 14);
        r = r.Shrink(24, 20);
        Ui.Text(q.title, r.CutTop(24, 8), 16, Text, font: Font.Strong);
        if (q.text != "") Ui.Paragraph(q.text, r.CutTop(text), 13, Dim);
        bool yes = Input.Pressed(Key.Enter), no = Input.Pressed(Key.Escape);
        if (q.field != null)
        {
            var f = r.CutTop(32, 8);
            if (fresh) { Ui.Edit(Ui.Id("answer"), answer); fresh = false; }
            Ui.Field(f, "answer", ref answer, "", true);
        }
        var buttons = r.CutBottom(32);
        if (Ui.Button(buttons.CutRight(MathF.Max(96, Ui.Measure(q.yes, 13) + 40), 8), q.yes, !q.danger) || yes) { ask = null; q.act(); answered?.Invoke(answer.Trim()); }
        else if (Ui.Button(buttons.CutRight(88, 8), "Cancel") || no) ask = null;
        else if (q.other is { } o && Ui.Button(buttons.CutLeft(Ui.Measure(o.name, 13) + 32), o.name)) { ask = null; o.act(); }
        Ui.Layer = 0;
    }

    /// <summary>A panel of the editor.</summary>
    public static void Card(Rect r) => Ui.Box(r, Panel, Round);
    /// <summary>What lies over the 3D view: a dark glass.</summary>
    public static void Glass(Rect r) { Ui.Shadow(r.Shift(0, 3), Color.Black.Fade(.3f), 14, 9); Ui.Glass(r, "#121215d0", 9); Ui.Outline(r, "#ffffff17", 1, 9); }

    /// <summary>"DrawDistance" reads better as "Draw distance".</summary>
    public static string Words(string name)
    {
        if (words.TryGetValue(name, out var known)) return known;
        var b = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; ++i) { if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) b.Append(' ').Append(char.ToLowerInvariant(name[i])); else b.Append(name[i] == '_' ? ' ' : name[i]); }
        return words[name] = b.ToString();
    }
    static readonly Dictionary<string, string> words = [];
    public static string Size(long bytes) => bytes < 1024 ? $"{bytes} B" : bytes < 1 << 20 ? $"{bytes / 1024.0:0.#} KB" : bytes < 1L << 30 ? $"{bytes / 1048576.0:0.#} MB" : $"{bytes / 1073741824.0:0.##} GB";
}
