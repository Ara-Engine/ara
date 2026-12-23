/// <summary>What the Hub looks like: Ara's graphite colours, near-white for the one thing to do next, and the pictures of the games for everything else.</summary>
static class Look
{
    public static readonly Color Ground = "#0b0b0d", Card = "#16161a", Raised = "#232328", Well = "#0e0e11", Line = "#ffffff10", Text = "#ececee", Dim = "#9b9ba4", Faint = "#64646d", Blue = "#7ea3ff", Green = "#34d399", Red = "#ff6b6e", Warm = "#ffb03a";
    public static readonly Theme Theme = new()
    {
        Shade = Color.Clear, Font = Font.Regular, Strong = Font.Medium, Size = 13.5f, Radius = 9, Pad = 16, Row = 36,
        Text = Text, Dim = Dim, Faint = Faint, Accent = Text, OnAccent = "#0c0c0e", Panel = "#1c1c20", Fill = "#ffffff0f", Hover = "#ffffff1f", Line = "#ffffff1a", Track = "#ffffff16"
    };

    // ---- type
    public static void Title(string text, float x, float y, float size, Color? color = null) => Ui.Text(text, x, y, size, color ?? Text, font: Font.Strong, spacing: size * -.018f);
    public static float Heading(string text, float x, float y) => Ui.Text(text, x, y, 17, Text, font: Font.Strong, spacing: -.2f);

    // ---- buttons
    /// <summary>A button as wide as its text, cut off the left end of a strip. strong is the one thing to do next.</summary>
    public static bool Left(ref Rect strip, string label, string icon = "", bool strong = false, bool enabled = true, bool glass = false) => Press(strip.CutLeft(Wide(label, icon), 8), label, icon, strong, enabled, glass);
    /// <summary>The same, from the right end.</summary>
    public static bool Right(ref Rect strip, string label, string icon = "", bool strong = false, bool enabled = true) => Press(strip.CutRight(Wide(label, icon), 8), label, icon, strong, enabled, false);
    static float Wide(string label, string icon) { var text = label.Split("##")[0]; return (text == "" ? 0 : Ui.Measure(text, 13.5f, Font.Medium) + 30) + (icon == "" ? 0 : text == "" ? 38 : 22); }
    /// <summary>glass lies on a picture.</summary>
    public static bool Press(Rect r, string label, string icon = "", bool strong = false, bool enabled = true, bool glass = false, string tip = "")
    {
        var id = Ui.Id(label + icon + tip); var a = enabled ? Ui.Press(id, r) : default; if (tip != "") Skin.Tip(id, a, r, tip); var text = label.Split("##")[0]; float round = MathF.Min(10, r.H / 2);
        if (a.Held) r = r.Shrink(.75f);
        if (strong) { if (enabled) Ui.Shadow(r.Shift(0, 3), Color.Black.Fade(.3f), 12, round); Ui.Box(r, enabled ? Color.Mix(Text, Color.White, a.Warm) : Color.White.Fade(.1f), round); }
        else Ui.Box(r, glass ? Color.Mix(Color.White.Fade(.16f), Color.White.Fade(.3f), a.Warm) : Color.White.Fade(.065f + .07f * a.Warm), round);
        if (glass && !strong) Ui.Outline(r, Color.White.Fade(.12f), 1, round); if (a.Focused) Ui.Outline(r.Shrink(-3), Text.Fade(.6f), 2, round + 3);
        var ink = !enabled ? Faint : strong ? Color.Parse("#0c0c0e") : Text; float w = text == "" ? 0 : Ui.Measure(text, 13.5f, Font.Medium), all = w + (icon == "" ? 0 : text == "" ? 16 : 23), x = r.Center.X - all / 2;
        if (icon != "") { Ui.Icon(icon, new(x, r.Y, 16, r.H), 16, ink); x += 23; }
        if (text != "") Ui.Text(text, x, r.Center.Y - 8.6f, 13.5f, ink, font: Font.Medium);
        return a.Clicked;
    }
    /// <summary>A round button on a picture.</summary>
    public static bool Round(Vector2 at, float radius, string icon, string tip, bool strong = false)
    {
        var r = Rect.Around(at, radius * 2, radius * 2); var id = Ui.Id(icon + tip); var a = Ui.Press(id, r, false); Skin.Tip(id, a, r, tip); if (a.Held) radius -= 1;
        Ui.Circle(at, radius, strong ? Color.Mix(Text, Color.White, a.Warm) : Color.Mix(Color.Black.Fade(.5f), Color.Black.Fade(.75f), a.Warm)); if (!strong) Ui.Outline(Rect.Around(at, radius * 2, radius * 2), Color.White.Fade(.16f), 1, radius);
        Ui.Icon(icon, r, radius * .92f, strong ? Color.Parse("#0c0c0e") : Text); return a.Clicked;
    }
    /// <summary>A small remark in a capsule. Returns how wide it is.</summary>
    public static float Chip(float x, float y, string text, Color? color = null, bool glass = false)
    {
        float w = Ui.Measure(text, 11.5f, Font.Medium) + 16; var r = new Rect(x, y, w, 20); Ui.Box(r, glass ? Color.Black.Fade(.45f) : (color ?? Text).Fade(color == null ? .07f : .15f), 10); Ui.Text(text, r, 11.5f, color ?? (glass ? Text : Dim), Align.Center, Font.Medium); return w;
    }
    /// <summary>A surface with something on it.</summary>
    public static void Panel(Rect r, float radius = 14) { Ui.Box(r, Card, radius, "#131316"); Ui.Outline(r, Line, 1, radius); }
    public static void Field(Rect r, bool on = false) { Ui.Box(r, Well, 9); Ui.Outline(r, Line, 1, 9); }
    public static bool Search(Rect r, string name, ref string text, string hint)
    {
        Field(r); Ui.Icon("search", new(r.X + 10, r.Y, 16, r.H), 15, Faint); bool changed = Ui.Field(new(r.X + 24, r.Y, r.W - (text == "" ? 28 : 54), r.H), name, ref text, hint, true, frame: false);
        if (text != "" && Skin.Tool(new(r.Right - 30, r.Center.Y - 12, 24, 24), "x", "Clear", size: 13)) { text = ""; changed = true; }
        return changed;
    }
    public static void Spinner(Vector2 at, float radius, Color color, float share = -1)
    {
        Ui.Arc(at, radius, radius * .17f, 0, 360, color.Fade(.18f)); float t = (float)(App.Clock * .9 % 1);
        if (share >= 0) Ui.Arc(at, radius, radius * .17f, 0, MathF.Max(8, share * 360), color); else Ui.Arc(at, radius, radius * .17f, t * 360, 100, color); App.Wake();
    }

    // ---- pictures
    /// <summary>The middle part of a picture that has the shape of a frame. zoom goes into it, slide moves it.</summary>
    public static Rect Cover(Texture t, Rect frame, float zoom = 1, Vector2 slide = default)
    {
        float k = MathF.Max(frame.W / t.Width, frame.H / t.Height) * zoom, w = frame.W / k / t.Width, h = frame.H / k / t.Height; return new((1 - w) * (.5f + slide.X * .5f), (1 - h) * (.5f + slide.Y * .5f), w, h);
    }
    /// <summary>A picture one can press. Under the pointer it comes a little closer, or starts to move when there is a strip of pictures for that.</summary>
    public static Act Tile(Rect r, Texture? picture, string strip = "", bool chosen = false, float radius = 13)
    {
        var a = Ui.Press(Ui.Id("tile"), r); float warm = a.Warm; if (warm > 0) Ui.Shadow(r.Shift(0, 8), Color.Black.Fade(.45f * warm), 22, radius);
        Ui.Box(r, Card, radius); if (picture != null) Ui.Image(r, picture, Color.White.Fade(1) * (.93f + .07f * warm), Cover(picture, r, 1 + .035f * warm), radius);
        if (strip != "" && (a.Hover || warm > .5f) && Pictures.Get(strip, Strip.Side) is { } film)
        {
            uint key = Ui.Id("since"); float on = Ui.Follow(key, a.Hover ? 1 : 0, 9); Ui.Image(r, film, Color.White.Fade(on), Strip.Frame(App.Clock), radius); App.Wake();
        }
        Ui.Outline(r, chosen ? Text : Color.White.Fade(.07f + .16f * warm), chosen ? 2 : 1, radius); if (a.Focused) Ui.Outline(r.Shrink(-3), Text.Fade(.6f), 2, radius + 3);
        return a;
    }

    /// <summary>Text cut in the middle where it is too long, so that both ends of a path can be read.</summary>
    public static string Fit(string text, float width, float size)
    {
        if (Ui.Measure(text, size) <= width) return text;
        for (int keep = text.Length - 2; keep > 6; --keep) { var s = text[..(keep / 3)] + "…" + text[^(keep - keep / 3)..]; if (Ui.Measure(s, size) <= width) return s; }
        return "…";
    }
    /// <summary>The name of a folder as a title: small letters only look like a mistake there.</summary>
    public static string Named(string folder) => folder.Any(char.IsUpper) || folder == "" ? folder : char.ToUpperInvariant(folder[0]) + folder[1..].Replace('-', ' ').Replace('_', ' ');
    public static string Short(string path) { var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return path.StartsWith(home + Path.DirectorySeparatorChar) ? "~" + path[home.Length..] : path; }
    public static string Ago(DateTime at)
    {
        var t = DateTime.UtcNow - at.ToUniversalTime(); string Many(int n, string one) => n == 1 ? $"{one} ago" : $"{n} {one.Split(' ')[^1]}s ago";
        return at == default ? "" : t.TotalMinutes < 2 ? "Just now" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} minutes ago" : t.TotalDays < 1 ? Many((int)t.TotalHours, "An hour") : t.TotalDays < 2 ? "Yesterday" : t.TotalDays < 30 ? Many((int)t.TotalDays, "A day") : at.ToLocalTime().ToString("d MMMM yyyy");
    }
}

/// <summary>A few seconds of a game as one image with many small ones, six across and four down.</summary>
static class Strip
{
    public const int Across = 6, Down = 4, Side = 2400; const double Rate = 10;
    public static Rect Frame(double clock) { int i = (int)(clock * Rate) % (Across * Down); return new(i % Across / (float)Across, i / Across / (float)Down, 1f / Across, 1f / Down); }
}

/// <summary>Pictures from files, read on other threads in the size somebody asks for, and again when the file changes.</summary>
static class Pictures
{
    sealed class Entry { public Texture? Picture, Glow; public DateTime Of; public double Looked = -10; public bool Loading; }
    static readonly Dictionary<(string, int), Entry> all = [];
    public static Texture? Get(string file, int side = 720) => Of(file, side).Picture;
    /// <summary>Only the light of a picture, without anything in it.</summary>
    public static Texture? Glow(string file) => Of(file, 720).Glow;
    static Entry Of(string file, int side)
    {
        if (!all.TryGetValue((file, side), out var e)) all[(file, side)] = e = new();
        if (e.Loading || App.Clock - e.Looked < 1.5) return e;
        e.Looked = App.Clock; if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) is var at && at == e.Of) return e;
        e.Of = at; e.Loading = true;
        Task.Run(() =>
        {
            var (pixels, w, h) = Read(file, side); var glow = pixels != null && side == 720 ? Blur(pixels, w, h) : null;
            Hub.Soon(() => { e.Loading = false; if (pixels == null) return; e.Picture?.Free(); e.Picture = Texture.Create(w, h, pixels); if (glow != null) { e.Glow?.Free(); e.Glow = Texture.Create(glowWide, glowHigh, glow); } App.Wake(1); });
        });
        return e;
    }
    static unsafe (uint[]?, int, int) Read(string file, int side)
    {
        var px = new uint[side * side]; int w, h; fixed (uint* p = px) if (Native.ara_image_small(file, side, (byte*)p, &w, &h) == 0) return (null, 0, 0);
        float k = MathF.Min(1, side / (float)Math.Max(w, h)); int wide = Math.Max(1, (int)(w * k)), high = Math.Max(1, (int)(h * k)), left = (side - wide) / 2, top = (side - high) / 2; var cut = new uint[wide * high];
        for (int y = 0; y < high; ++y) Array.Copy(px, (y + top) * side + left, cut, y * wide, wide);
        return (cut, wide, high);
    }
    const int glowWide = 160, glowHigh = 90;
    static uint[] Blur(uint[] px, int w, int h)
    {
        const int cw = 16, ch = 9; var cells = new Vector3[cw * ch];
        for (int cy = 0; cy < ch; ++cy) for (int cx = 0; cx < cw; ++cx)
            {
                Vector3 sum = default; float n = 0;
                for (int y = cy * h / ch; y < (cy + 1) * h / ch; y += 4) for (int x = cx * w / cw; x < (cx + 1) * w / cw; x += 4) { uint c = px[y * w + x]; var v = new Vector3(c & 255, c >> 8 & 255, c >> 16 & 255); float k = 1 + (v.X + v.Y + v.Z) * (v.X + v.Y + v.Z) * .002f; sum += v * k; n += k; } // what is bright shines further
                sum /= n * 255f; float grey = (sum.X + sum.Y + sum.Z) / 3; cells[cy * cw + cx] = Vector3.Clamp(new Vector3(grey) + (sum - new Vector3(grey)) * 1.3f, Vector3.Zero, Vector3.One); // a little more colour than there is
            }
        var made = new uint[glowWide * glowHigh];
        Parallel.For(0, glowHigh, y =>
        {
            for (int x = 0; x < glowWide; ++x)
            {
                Vector3 sum = default; float all = 0; float u = (x + .5f) / glowWide * cw, v = (y + .5f) / glowHigh * ch;
                for (int cy = 0; cy < ch; ++cy) for (int cx = 0; cx < cw; ++cx) { float d = new Vector2(cx + .5f - u, cy + .5f - v).LengthSquared(), k = MathF.Exp(-d / 3.4f); sum += cells[cy * cw + cx] * k; all += k; }
                sum /= all; made[y * glowWide + x] = new Color(sum.X, sum.Y, sum.Z).Bytes;
            }
        });
        return made;
    }
    /// <summary>Soft light in colours that follow from a name, so that a new game looks like something too.</summary>
    public static Texture Invent(string name)
    {
        if (invented.TryGetValue(name, out var known)) return known;
        uint seed = 2166136261; foreach (var c in name) seed = (seed ^ c) * 16777619;
        float Next() { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return (seed >> 8) / 16777216f; }
        float hue = Next(); var spots = Enumerable.Range(0, 5).Select(i => (at: new Vector2(Next() * 1.8f, Next()), size: .3f + Next() * .45f, color: Color.Hsv((hue + (Next() - .5f) * .3f + 1) % 1, .5f + Next() * .35f, .4f + Next() * .5f))).ToArray(); var ground = Color.Hsv(hue, .55f, .2f);
        return invented[name] = Texture.Paint(320, 180, (u, v) => { var c = ground; var p = new Vector2(u * 1.78f, v); foreach (var s in spots) c = Color.Mix(c, s.color, MathF.Exp(-Vector2.DistanceSquared(p, s.at) / (s.size * s.size)) * .85f); return c; });
    }
    static readonly Dictionary<string, Texture> invented = [];

    /// <summary>The light of an invented picture is that picture: there is nothing in it but light.</summary>
    public static Texture? Light(string file) => file == "" ? null : File.Exists(file) ? Glow(file) : Invent(Path.GetFileNameWithoutExtension(file));
}

/// <summary>Shows a picture and goes over softly to the next one.</summary>
sealed class Fader
{
    Texture? now, before; double since = -10;
    public void Draw(Texture? want, Action<Texture, float> draw)
    {
        if (want != null && want != now) { before = now is { Id: > 0 } ? now : null; now = want; since = before == null ? App.Clock - 10 : App.Clock; }
        float t = Maths.Smooth(0, .45f, (float)(App.Clock - since)); if (t < 1) App.Wake();
        if (before != null && t < 1) draw(before, 1); if (now != null) draw(now, before == null ? 1 : t);
    }
}
