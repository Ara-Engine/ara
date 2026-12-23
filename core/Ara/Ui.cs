using System.Globalization;
using System.Runtime.InteropServices;
namespace Ara;

public struct Rect(float x, float y, float w, float h)
{
    public float X = x, Y = y, W = w, H = h;
    public readonly float Right => X + W;
    public readonly float Bottom => Y + H;
    public readonly Vector2 Center => new(X + W / 2, Y + H / 2);
    public readonly bool Contains(Vector2 p) => p.X >= X && p.Y >= Y && p.X < X + W && p.Y < Y + H;
    public readonly Rect Shrink(float by) => new(X + by, Y + by, W - by * 2, H - by * 2);
    public readonly Rect Shrink(float x, float y) => new(X + x, Y + y, W - x * 2, H - y * 2);
    public readonly Rect Shift(float x, float y) => new(X + x, Y + y, W, H);
    /// <summary>A rectangle of this size in the middle, across and from top to bottom. down moves it that much lower: a title at -200, its button at 120.</summary>
    public readonly Rect Middle(float w, float h, float down = 0) => new(X + (W - w) / 2, Y + (H - h) / 2 + down, w, h);
    // Cutting takes a strip off one side and returns it, which makes layouts read top to bottom.
    public Rect CutTop(float h, float gap = 0) { h = MathF.Min(h, H); var r = new Rect(X, Y, W, h); Y += h + gap; H = MathF.Max(0, H - h - gap); return r; }
    public Rect CutBottom(float h, float gap = 0) { h = MathF.Min(h, H); H -= h; var r = new Rect(X, Y + H, W, h); H = MathF.Max(0, H - gap); return r; }
    public Rect CutLeft(float w, float gap = 0) { w = MathF.Min(w, W); var r = new Rect(X, Y, w, H); X += w + gap; W = MathF.Max(0, W - w - gap); return r; }
    public Rect CutRight(float w, float gap = 0) { w = MathF.Min(w, W); W -= w; var r = new Rect(X + W, Y, w, H); W = MathF.Max(0, W - gap); return r; }
    public static Rect Around(Vector2 center, float w, float h) => new(center.X - w / 2, center.Y - h / 2, w, h);
}

public enum Align { Left, Center, Right }

/// <summary>Colours and sizes of the ready-made controls. Replace Ui.Theme to restyle a whole game.</summary>
public sealed class Theme
{
    public Font Font = Font.Medium, Strong = Font.Strong;
    public float Size = 24, Radius = 10, Pad = 18, Row = 52;
    public Color Text = "#f3f5f6", Dim = "#9aa4ab", Faint = "#5d676e", Accent = "#ffb13d", OnAccent = "#17120a";
    public Color Panel = "#12161aee", Fill = "#ffffff14", Hover = "#ffffff26", Line = "#ffffff1f", Danger = "#ff5a4d", Good = "#58d08a", Track = "#ffffff1a";
    /// <summary>Soft dark edge around light text, so it can be read over any picture. Clear for none.</summary>
    public Color Shade = "#00000090";
}

/// <summary>What the pointer did to a control.</summary>
public readonly struct Act
{
    public bool Hover { get; init; }
    public bool Held { get; init; }
    /// <summary>The button went down on it.</summary>
    public bool Pressed { get; init; }
    /// <summary>Pressed and released on it, or chosen with the keyboard or gamepad.</summary>
    public bool Clicked { get; init; }
    public bool Double { get; init; }
    public bool RightClicked { get; init; }
    public bool Focused { get; init; }
    /// <summary>Smoothed 0..1 while hovered or focused, for animation.</summary>
    public float Warm { get; init; }
}

/// <summary>
/// Everything flat: drawing, text and controls. Call it from Component.Draw, every frame.
/// The screen is always 1080 units high, from the top left, whatever the window size. When several people share it, Width and Height are those of the player's part, see Seats.
/// </summary>
public static unsafe class Ui
{
    // ---- space
    static float scale = 1; static Vector2 origin, size;
    public static float Width => size.X;
    public static float Height => size.Y;
    public static Rect Screen => new(0, 0, size.X, size.Y);
    /// <summary>Pixels per unit.</summary>
    public static float Scale => scale;
    public static Theme Theme { get; set; } = new();
    static float opacity = 1;
    internal static Vector2 FromPixels(Vector2 p) { var (w, s) = Turned; p = (p - gameOrigin) / gameScale; return new((p.X - s) * w, p.Y); }
    internal static Vector2 ToPixels(Vector2 u) { var (w, s) = Turned; return new Vector2(u.X * w + s, u.Y) * gameScale + gameOrigin; }

    // In a language that runs from right to left the whole screen does. Every place is counted from the right edge then, so no game has to think of it.
    static float way = 1, edge;
    /// <summary>True while the screen runs from right to left, as in Arabic. Layouts turn around by themselves; x still counts from where reading starts.</summary>
    public static bool Mirrored => way < 0;
    static (float way, float edge) Turned => scale == gameScale && origin == gameOrigin && !onCanvas || !Language.RightToLeft ? (way, edge) : (-1, gameWide);
    /// <summary>Things with a real left and right, such as maps, compasses and dials: inside, x runs from left to right in every language, while the area itself lies where the layout puts it. Until the result is disposed.</summary>
    public static Popper AsIs(Rect area) { turns.Add((way, edge)); if (way < 0) (way, edge) = (1, edge - area.X - area.W - area.X); return new(3, 0); }
    static readonly List<(float way, float edge)> turns = [];
    static Vector2 gameOrigin; static float gameScale = 1, gameWide;
    /// <summary>Part of the window that shows the game, in pixels. The editor docks it.</summary>
    internal static Rect? Dock;

    /// <summary>Know how big things are without drawing.</summary>
    internal static void Fit() { var d = Dock ?? new Rect(0, 0, App.Width, App.Height); gameScale = Unit(d); gameWide = d.W / gameScale; gameOrigin = new(d.X, d.Y); Use(gameOrigin, new(d.W, d.H), gameScale, true); }
    /// <summary>Draw and measure in somebody's part of the window from here on, 0 for all of it.</summary>
    internal static void Sit(int seat)
    {
        var d = Seats.Pixels(seat); gameScale = seat == 0 || !Seats.Divided ? Unit(d) : MathF.Min(d.W / 1440, d.H / 810); gameWide = d.W / gameScale; gameOrigin = new(d.X, d.Y);
        if (!onCanvas) Use(gameOrigin, new(d.W, d.H), gameScale, true);
    }
    static float Unit(Rect d) => App.tool == null ? d.H / 1080 : App.Headless ? 1 : Native.ara_density();
    internal static void Begin(int width, int height)
    {
        foreach (var l in layers) l.Clear();
        layer = 0; opacity = 1; clips.Clear(); seeds.Clear(); seeds.Add(17);
        time = App.Clock; // goes on while the game stands still
        var d = Dock ?? new Rect(0, 0, width, height);
        gameScale = Unit(d); gameWide = d.W / gameScale; gameOrigin = new(d.X, d.Y);
        Use(gameOrigin, new(d.W, d.H), gameScale, true); turns.Clear();
        lastBlockers.Clear(); lastBlockers.AddRange(blockers); blockers.Clear();
        hotNow = 0;
        if (!Input.Down(Key.Mouse1) && !Input.Released(Key.Mouse1)) active = 0;
        BeginNavigation();
    }
    /// <summary>Change to other units, as the editor does.</summary>
    internal static void Use(Vector2 at, Vector2 pixels, float unit, bool game = false)
    {
        origin = at; scale = unit; size = pixels / unit; (way, edge) = game && Language.RightToLeft ? (-1, size.X) : (1, 0);
        clip = new(at.X, at.Y, at.X + pixels.X, at.Y + pixels.Y);
        clips.Clear();
    }
    internal static void End()
    {
        Clickable = clickable; clickable = false;
        // World sketches lie under everything else.
        under.Clear();
        var view = Dock ?? new Rect(0, 0, App.Width, App.Height);
        clip = new(view.X, view.Y, view.Right, view.Bottom);
        Sketch.Flush((a, b, c, w) => { if (OnScreen(ref a, ref b, clip)) { var q = new AraQuad { rect = new(a.X, a.Y, b.X, b.Y), color = c.Raw, color2 = c.Raw, border = w * MathF.Max(1, scale), kind = 4, clip = clip }; under.Add(q); } },
            (at, text, c) => { Use(Vector2.Zero, new(App.Width, App.Height), MathF.Max(1, gameScale)); (clip, sketching) = (new(view.X, view.Y, view.Right, view.Bottom), true); Text(text, at.X / scale + 6, at.Y / scale - 9, 14, c, font: Font.Medium); sketching = false; });
        foreach (var p in popups.ToArray()) p();
        popups.Clear();
        if (open != 0 && !shownOpen && openedAt < time) Close(); // what opened it is gone
        shownOpen = false;
        reach = null;
        hot = hotNow;
        Input.MouseTaken = hot != 0 || active != 0;
        if (editing != 0 && ++unseen > 2) editing = 0;
        opened = false; Input.KeysTaken = editing != 0;
        if (Input.Pressed(Key.Mouse1) && hotNow != editing) StopEditing();
        if (hotCursor != shownCursor) Native.ara_cursor_shape(shownCursor = hotCursor);
        hotCursor = 0;
    }
    internal static void Flush()
    {
        Native.ara_ui(null, 0);
        if (under.Count > 0) fixed (AraQuad* q = CollectionsMarshal.AsSpan(under)) Native.ara_ui(q, under.Count);
        foreach (var l in layers) if (l.Count > 0) fixed (AraQuad* q = CollectionsMarshal.AsSpan(l)) Native.ara_ui(q, l.Count);
    }

    // ---- drawing into images
    static readonly List<AraQuad>[] canvas = [new(256), new(16), new(16), new(16)];
    static readonly List<AraQuad> canvasAll = new(256);
    static Vector2? pointed; static bool onCanvas;
    /// <summary>
    /// Draw into an image from Texture.Canvas instead of the window. Call it from Component.Draw. The area is height units high, 0 for one unit per pixel.
    /// pointer is where the player points, in those units, and makes buttons work. See Screen for a display in the world.
    /// </summary>
    public static void Canvas(Texture on, Action draw, Color? background = null, float height = 0, Vector2? pointer = null)
    {
        var keep = (origin, scale, size, clip, layer, opacity, layers); var turn = (way, edge); var outer = clips.ToArray();
        layers = canvas; foreach (var l in layers) l.Clear();
        layer = 0; opacity = 1; Use(default, new(on.Width, on.Height), height > 0 ? on.Height / height : 1, true);
        onCanvas = true; pointed = pointer * scale; seeds.Add(Hash(seeds[^1], "canvas") + on.Id);
        try { draw(); }
        finally
        {
            canvasAll.Clear(); foreach (var l in layers) canvasAll.AddRange(l);
            var c = (background ?? Color.Black).Raw;
            fixed (AraQuad* q = CollectionsMarshal.AsSpan(canvasAll)) Native.ara_canvas(on.Id, c, q, canvasAll.Count);
            seeds.RemoveAt(seeds.Count - 1); onCanvas = false; pointed = null;
            (origin, scale, size, clip, layer, opacity, layers) = keep; (way, edge) = turn; clips.Clear(); clips.AddRange(outer);
        }
    }

    // ---- quads
    static List<AraQuad>[] layers = [new(4096), new(256), new(256), new(64)];
    static int layer;
    static Vector4 clip;
    static readonly List<Vector4> clips = [];
    static double time;
    /// <summary>Later layers cover earlier ones, whatever the order of calls. 0 to 3.</summary>
    public static int Layer { get => layer; set => layer = Math.Clamp(value, 0, layers.Length - 1); }
    static Vector4 Px(Rect r) => new(origin.X + (way > 0 ? r.X + edge : edge - r.X - r.W) * scale, origin.Y + r.Y * scale, r.W * scale, r.H * scale);
    static Vector2 Px(Vector2 p) => new(origin.X + (p.X * way + edge) * scale, origin.Y + p.Y * scale);
    static Vector4 Snap(Rect r) { var p = Px(r); float x = MathF.Round(p.X), y = MathF.Round(p.Y); return new(x, y, MathF.Round(p.X + p.Z) - x, MathF.Round(p.Y + p.W) - y); }
    static void Put(ref AraQuad q)
    {
        if (opacity <= 0 || clip.Z <= clip.X || clip.W <= clip.Y) return;
        if (q.angle == 0 && q.kind != 4 && (q.rect.X > clip.Z + 64 || q.rect.Y > clip.W + 64 || q.rect.X + q.rect.Z < clip.X - 64 || q.rect.Y + q.rect.W < clip.Y - 64)) return;
        q.clip = clip;
        if (q.kind == 5) q.uv.X = opacity; else { q.color.W *= opacity; q.color2.W *= opacity; } // glass fades as a whole, tint and blur
        (sketching ? under : layers[layer]).Add(q);
    }
    static readonly List<AraQuad> under = [];
    static bool sketching;
    /// <summary>Cut a line to the view, so that ends far outside do not lose precision.</summary>
    static bool OnScreen(ref Vector2 a, ref Vector2 b, Vector4 v)
    {
        float from = 0, to = 1; var d = b - a;
        foreach (var (p, q) in new[] { (-d.X, a.X - v.X + 9), (d.X, v.Z + 9 - a.X), (-d.Y, a.Y - v.Y + 9), (d.Y, v.W + 9 - a.Y) })
        {
            if (p == 0) { if (q < 0) return false; continue; }
            float t = q / p;
            if (p < 0) from = MathF.Max(from, t); else to = MathF.Min(to, t);
        }
        if (from >= to) return false;
        (a, b) = (a + d * from, a + d * to);
        return true;
    }
    /// <summary>Draw only inside a rectangle until the result is disposed.</summary>
    public static Popper Clip(Rect r)
    {
        clips.Add(clip);
        var p = Px(r);
        clip = new(MathF.Max(clip.X, p.X), MathF.Max(clip.Y, p.Y), MathF.Min(clip.Z, p.X + p.Z), MathF.Min(clip.W, p.Y + p.W));
        return new(0, 0);
    }
    /// <summary>Fade everything drawn until the result is disposed.</summary>
    public static Popper Fade(float amount) { var p = new Popper(1, opacity); opacity *= Maths.Clamp01(amount); return p; }
    public readonly ref struct Popper(int kind, float old) { public void Dispose() { if (kind == 0) { if (clips.Count > 0) { clip = clips[^1]; clips.RemoveAt(clips.Count - 1); } } else if (kind == 1) opacity = old; else if (kind == 2) seeds.RemoveAt(seeds.Count - 1); else if (turns.Count > 0) { (way, edge) = turns[^1]; turns.RemoveAt(turns.Count - 1); } } }

    public static void Box(Rect r, Color color, float radius = 0, Color? bottom = null) => Box(r, color, new Vector4(radius), bottom);
    /// <summary>Corner radii go clockwise from the top left.</summary>
    public static void Box(Rect r, Color color, Vector4 radii, Color? bottom = null)
    {
        if (way < 0) radii = new(radii.Y, radii.X, radii.W, radii.Z);
        var q = new AraQuad { rect = Snap(r), color = color.Raw, color2 = (bottom ?? color).Raw, radius = radii * scale };
        Put(ref q);
    }
    /// <summary>A box that goes from one colour on the left to another on the right.</summary>
    public static void Shade(Rect r, Color left, Color right, float radius = 0) => Shade(r, left, right, new Vector4(radius));
    /// <summary>The same with a radius for each corner, clockwise from the upper left.</summary>
    public static void Shade(Rect r, Color left, Color right, Vector4 radius)
    {
        if (way < 0) (left, right) = (right, left);
        var s = Snap(r); var c = new Vector2(s.X + s.Z / 2, s.Y + s.W / 2);
        var q = new AraQuad { rect = new(c.X - s.W / 2, c.Y - s.Z / 2, s.W, s.Z), color = right.Raw, color2 = left.Raw, radius = new Vector4(radius.Y, radius.Z, radius.W, radius.X) * scale, angle = MathF.PI / 2 };
        Put(ref q);
    }
    public static void Outline(Rect r, Color color, float width = 1, float radius = 0)
    {
        var q = new AraQuad { rect = Snap(r), color = color.Raw, color2 = color.Raw, radius = new(radius * scale), border = MathF.Max(1, width * scale) };
        Put(ref q);
    }
    /// <summary>A soft shape, for shadows and glows.</summary>
    public static void Shadow(Rect r, Color color, float blur = 24, float radius = 0, bool glow = false)
    {
        var q = new AraQuad { rect = Px(r), color = color.Raw, color2 = color.Raw, radius = new(radius * scale), soft = blur * scale, additive = glow ? 1u : 0 };
        Put(ref q);
    }
    /// <summary>Frosted glass over the game behind.</summary>
    public static void Glass(Rect r, Color tint, float radius = 0)
    {
        var q = new AraQuad { rect = Snap(r), color = tint.Raw, color2 = tint.Raw, radius = new(radius * scale), kind = 5 };
        Put(ref q);
    }
    /// <summary>Outline of the objects given to ara_highlight.</summary>
    internal static void Highlight(Rect r, Color color, float width)
    {
        var q = new AraQuad { rect = Px(r), color = color.Raw, color2 = color.Raw, border = width * scale, kind = 6 };
        Put(ref q);
    }
    /// <summary>uv is the part of the image as x, y, width, height in 0..1. A negative width or height flips it. With bottom the tint changes from top to bottom.</summary>
    public static void Image(Rect r, Texture? texture, Color? tint = null, Rect? uv = null, float radius = 0, float angle = 0, bool add = false, Color? bottom = null)
    {
        if (texture == null) return;
        var c = (tint ?? Color.White).Raw; var u = uv ?? new(0, 0, 1, 1);
        var q = new AraQuad { rect = Px(r), color = c, color2 = bottom?.Raw ?? c, uv = new(u.X, u.Y, u.X + u.W, u.Y + u.H), radius = new(radius * scale), kind = 1, texture = texture.Id, angle = angle * Maths.Degrees, additive = add ? 1u : 0, border = texture.Filmed ? -2 : 0 };
        Put(ref q);
    }
    /// <summary>A frame of a sheet, see Sheet.Load. Pixel art stays sharp. A flip of the frame is a negative width.</summary>
    public static void Image(Rect r, Sheet? sheet, int frame, Color? tint = null, bool add = false)
    {
        if (sheet == null || sheet.Frames.Count == 0) return; var f = sheet.Frames[Math.Clamp(frame, 0, sheet.Frames.Count - 1)]; bool flip = r.W < 0; if (flip) r = new(r.X + r.W, r.Y, -r.W, r.H);
        float kx = r.W / sheet.Width, ky = r.H / sheet.Height, w = sheet.Image.Width, h = sheet.Image.Height; var c = (tint ?? Color.White).Raw; float x0 = f.X / w, x1 = (f.X + f.Width) / w;
        var q = new AraQuad
        {
            rect = Px(new Rect(r.X + (flip ? sheet.Width - f.Left - f.Width : f.Left) * kx, r.Y + f.Top * ky, f.Width * kx, f.Height * ky)), color = c, color2 = c, uv = new(flip ? x1 : x0, f.Y / h, flip ? x0 : x1, (f.Y + f.Height) / h), kind = 1, texture = sheet.Image.Id,
            border = Sheet.Crisp(sheet.PixelsPerMetre) ? -1 : 0, additive = add ? 1u : 0
        };
        Put(ref q);
    }
    /// <summary>Part of a ring. Angles in degrees, 0 is up, clockwise.</summary>
    public static void Arc(Vector2 center, float radius, float width, float from, float sweep, Color color, Color? end = null)
    {
        if (MathF.Abs(sweep) < .01f) return;
        if (sweep < 0) { from += sweep; sweep = -sweep; }
        var q = new AraQuad { rect = Px(new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2)), color = color.Raw, color2 = (end ?? color).Raw, uv = new(from * Maths.Degrees, MathF.Min(sweep, 360) * Maths.Degrees, width * scale, 0), kind = 3 };
        Put(ref q);
    }
    public static void Circle(Vector2 center, float radius, Color color) => Box(new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2), color, radius);
    public static void Line(Vector2 a, Vector2 b, Color color, float width = 1)
    {
        a = Px(a); b = Px(b);
        var q = new AraQuad { rect = new(a.X, a.Y, b.X, b.Y), color = color.Raw, color2 = color.Raw, border = width * scale, kind = 4 };
        Put(ref q);
    }
    public static void Lines(IReadOnlyList<Vector2> points, Color color, float width = 1) { for (int i = 1; i < points.Count; ++i) Line(points[i - 1], points[i], color, width); }

    // ---- text
    static readonly Dictionary<(uint, int, int, int), AraGlyph> glyphs = [];
    static readonly Dictionary<(uint, int), (float up, float down, float line)> metrics = [];
    static AraGlyph Glyph(Font font, float px, int rune, int phase = 0)
    {
        int key = (int)MathF.Round(px * 4);
        if (glyphs.TryGetValue((font.Id, key, rune, phase), out var g)) return g;
        AraGlyph n = default;
        Native.ara_glyph(font.For(rune), key / 4f, (uint)rune, phase, &n);
        return glyphs[(font.Id, key, rune, phase)] = n;
    }
    /// <summary>A shape by its number in the font, as joined letters have it.</summary>
    static AraGlyph Glyph(in AraLetter l, float px)
    {
        int key = (int)MathF.Round(px * 4), code = l.glyph | int.MinValue;
        if (glyphs.TryGetValue((l.font, key, code, 0), out var g)) return g;
        AraGlyph n = default;
        Native.ara_glyph(l.font, key / 4f, (uint)code, 0, &n);
        return glyphs[(l.font, key, code, 0)] = n;
    }
    internal static void Forget() { glyphs.Clear(); Writing.Forget(); wrapped.Clear(); cut.Clear(); }
    static (float up, float down, float line) Metrics(uint font, float px)
    {
        int key = (int)MathF.Round(px * 4);
        if (metrics.TryGetValue((font, key), out var m)) return m;
        float a, d, l; Native.ara_font_metrics(font, key / 4f, &a, &d, &l);
        return metrics[(font, key)] = (a, d, l);
    }
    /// <summary>Width of one line of text.</summary>
    public static float Measure(ReadOnlySpan<char> text, float size, Font? font = null, float spacing = 0)
    {
        var f = font ?? Theme.Font; float px = size * scale, w = 0; int before = 0;
        if (Writing.Needed(text)) return Writing.Of(text, f, px).Width / scale;
        foreach (var r in text.EnumerateRunes()) { if (before != 0) w += Native.ara_kerning(f.Id, px, (uint)before, (uint)r.Value); w += Glyph(f, px, r.Value).advance + spacing * scale; before = r.Value; }
        return w / scale;
    }
    /// <summary>One line of text. y is the top of the capital letters' line box. Returns the width.</summary>
    public static float Text(ReadOnlySpan<char> text, float x, float y, float size, Color? color = null, Align align = Align.Left, Font? font = null, float spacing = 0) => Text(text, x, y, size, color, align, font, spacing, 0);
    static float Text(ReadOnlySpan<char> text, float x, float y, float size, Color? color, Align align, Font? font, float spacing, int reading, float shown = float.MaxValue)
    {
        if (text.IsEmpty) return 0;
        var f = font ?? Theme.Font; float px = size * scale, slant = f.Slant;
        var line = Writing.Needed(text) ? Writing.Of(text, f, px, reading) : null;
        if (way < 0) align = align switch { Align.Left => Align.Right, Align.Right => Align.Left, _ => align };
        float width = line != null ? line.Width : align == Align.Left ? 0 : Measure(text, size, font, spacing) * scale;
        float pen = Px(new Vector2(x, y)).X - (align == Align.Center ? width / 2 : align == Align.Right ? width : 0), start = pen;
        var (up, down, _) = Metrics(f.Id, px);
        float baseline = MathF.Round(origin.Y + y * scale + (px * 1.25f + up - down) / 2);
        var c = (color ?? Theme.Text).Raw; var ink = color ?? Theme.Text; float drop = Math.Clamp(MathF.Round(px * .05f), 1, MathF.Max(1, MathF.Round(3 * scale))), halo = Math.Clamp(px * .2f, 2, MathF.Max(2, 9 * scale));
        var shade = ink.R + ink.G + ink.B > 1.2f ? (Theme.Shade with { A = Theme.Shade.A * ink.A }).Raw : default;
        int first = layers[layer].Count;
        void Letter(in AraGlyph g, float at, float rise, int number)
        {
            float there = shown == float.MaxValue ? 1 : Maths.Clamp01((shown - number) / 3); if (g.w <= 0 || there <= 0) return;
            var q = new AraQuad { rect = new(at - slant * (g.y + g.h * .5f), baseline + rise + g.y, g.w, g.h), color = c, color2 = c, uv = g.uv, kind = 2, texture = g.texture, border = slant };
            q.color.W = q.color2.W *= there;
            if (shade.W > 0) { var under = q; under.rect.Y += drop; under.soft = halo; under.color = under.color2 = shade with { W = shade.W * there }; Put(ref under); }
            letters.Add(q);
        }
        int before = 0, index = 0;
        if (line != null) foreach (var l in line.Letters) { var g = Glyph(l, px); Letter(g, pen + l.x + g.x, l.y, l.start); pen += l.advance; } // letters that join stand exactly where they meet
        else foreach (var r in text.EnumerateRunes())
        {
            if (before != 0) pen += Native.ara_kerning(f.Id, px, (uint)before, (uint)r.Value);
            before = r.Value;
            float left = MathF.Floor(pen * 4 + .5f) / 4, whole = MathF.Floor(left); // letters stand on quarters of a pixel, each drawn for its place
            var g = Glyph(f, px, r.Value, px < 48 ? (int)((left - whole) * 4) : 0); Letter(g, whole + g.x, 0, index); index += r.Utf16SequenceLength;
            pen += g.advance + spacing * scale;
        }
        foreach (var letter in letters) { var q = letter; Put(ref q); } // after every shade, so that none falls on the letter before it
        if (Inspection.Reading is { } words && !sketching && !onCanvas && opacity * ink.A > .35f && letters.Count > 0 && clip.Z > clip.X && clip.W > clip.Y)
            words.Add(new(text.ToString(), new(MathF.Max(start, clip.X), MathF.Max(baseline - up * .8f, clip.Y), MathF.Min(pen, clip.Z), MathF.Min(baseline + down * .5f, clip.W)), clip.X <= origin.X && clip.Z >= origin.X + Width * scale ? new(start, baseline - up * .8f, pen, baseline + down * .5f) : default, px, layer, first, layers[layer].Count));
        letters.Clear();
        return (pen - start) / scale;
    }
    static readonly List<AraQuad> letters = [];
    /// <summary>Between these two moments of a layer something was drawn that hides this point, such as a window over a text.</summary>
    internal static bool Covered(int layer, int from, int till, Vector2 at)
    {
        for (int i = from; i < till && i < layers[layer].Count; ++i) { var q = layers[layer][i]; if ((q.kind == 5 || q.kind == 0 && q.border == 0 && q.soft == 0 && q.color.W > .6f) && at.X >= q.rect.X && at.Y >= q.rect.Y && at.X <= q.rect.X + q.rect.Z && at.Y <= q.rect.Y + q.rect.W) return true; }
        return false;
    }
    static readonly HashSet<string> cuts = [];
    static readonly Dictionary<(uint font, int size, int width, float spacing), Dictionary<string, string>> cut = [];
    /// <summary>One line of text, centred vertically in a rectangle and cut with an ellipsis when it does not fit.</summary>
    public static float Text(ReadOnlySpan<char> text, Rect r, float size, Color? color = null, Align align = Align.Left, Font? font = null, float spacing = 0)
    {
        if (text.Length > 0 && Measure(text, size, font, spacing) > r.W + .5f)
        {
            var key = ((font ?? Theme.Font).Id, (int)(size * scale * 4), (int)(r.W * scale), spacing);
            if (cut.Count > 500) cut.Clear(); if (!cut.TryGetValue(key, out var done)) cut[key] = done = [];
            if (!done.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out var shorter))
            {
                int n = text.Length; if (App.Headless && !App.Editing && !App.Tested && Inspection.Over == null && cuts.Count < 40 && cuts.Add(text.ToString())) Log.Warn($"\"{text}\" is {Measure(text, size, font, spacing):0} wide and is cut to {r.W:0}. Ui.Paragraph breaks it into lines");
                while (n > 0 && (n < text.Length && char.IsLowSurrogate(text[n]) || Measure(string.Concat(text[..n], "…"), size, font, spacing) > r.W)) --n;
                if (done.Count > 200) done.Clear(); done[text.ToString()] = shorter = string.Concat(text[..n], "…");
            }
            text = shorter;
        }
        float x = align == Align.Left ? r.X : align == Align.Center ? r.X + r.W / 2 : r.Right;
        return Text(text, x, r.Y + (r.H - size * 1.25f) / 2, size, color, align, font, spacing);
    }
    static readonly Dictionary<(string, int, int, uint), (string text, int reading)[]> wrapped = [];
    static (string text, int reading)[] Wrap(string text, float width, float size, Font? font)
    {
        var key = (text, (int)(width * scale), (int)(size * scale * 4), (font ?? Theme.Font).Id);
        if (wrapped.TryGetValue(key, out var lines)) return lines;
        if (wrapped.Count > 2000) wrapped.Clear();
        var list = new List<(string, int)>();
        foreach (var paragraph in text.Split('\n'))
        {
            var line = ""; int reading = Writing.Reading(paragraph); // a line takes its direction from the whole paragraph
            if (paragraph.AsSpan().IndexOfAnyExceptInRange('\0', '\u02ff') >= 0 && (Writing.Needed(paragraph) || paragraph.AsSpan().IndexOfAnyInRange('\u2e80', '\uffef') >= 0))
            {
                // Writing without spaces has rules for where a line may end. A piece that is too long by itself is cut anywhere.
                int from = 0, last = 0; bool Fits(int to) => Measure(paragraph.AsSpan(from, to - from).TrimEnd(), size, font) <= width;
                foreach (int at in Writing.Breaks(paragraph).Append(paragraph.Length))
                {
                    if (!Fits(at) && last > from) { list.Add((paragraph[from..last].TrimEnd(), reading)); from = last; }
                    while (!Fits(at)) { int to = from + 1; while (to < at && Fits(to + 1)) ++to; if (to < at && char.IsLowSurrogate(paragraph[to])) ++to; if (to >= at) break; list.Add((paragraph[from..to], reading)); from = to; }
                    last = at;
                }
                list.Add((paragraph[from..].TrimEnd(), reading)); continue;
            }
            foreach (var word in paragraph.Split(' '))
            {
                var next = line == "" ? word : line + " " + word;
                if (line != "" && Measure(next, size, font) > width) { list.Add((line, reading)); line = word; } else line = next;
            }
            list.Add((line, reading));
        }
        return wrapped[key] = [.. list];
    }
    /// <summary>Text over several lines. Returns the height it used. shown is how many letters of it are there already, for text that types itself: each stands in its final place from the start.</summary>
    public static float Paragraph(string text, Rect r, float size, Color? color = null, Align align = Align.Left, Font? font = null, float leading = 1.45f, float shown = float.MaxValue)
    {
        float y = r.Y;
        foreach (var (line, reading) in Wrap(text, r.W, size, font))
        {
            Text(line, align == Align.Left ? r.X : align == Align.Center ? r.X + r.W / 2 : r.Right, y, size, color, align, font, 0, reading, shown);
            if (shown != float.MaxValue) shown -= line.Length + 1; y += size * leading;
        }
        return y - r.Y;
    }
    public static float ParagraphHeight(string text, float width, float size, Font? font = null, float leading = 1.45f) => Wrap(text, width, size, font).Length * size * leading;

    static Dictionary<string, int>? icons;
    /// <summary>One of the 1,900 Lucide icons by name, see lucide.dev.</summary>
    public static void Icon(string name, Rect r, float size, Color? color = null)
    {
        icons ??= File.ReadLines(Path.Combine(App.EngineRoot, "fonts", "lucide.txt")).Select(l => l.Split(' ')).ToDictionary(p => p[0], p => int.Parse(p[1], NumberStyles.HexNumber));
        if (way < 0 && (name.Contains("left") || name.Contains("right"))) { var other = name.Contains("left") ? name.Replace("left", "right") : name.Replace("right", "left"); if (icons.ContainsKey(other)) name = other; } // arrows point the way the layout runs
        if (!icons.TryGetValue(name, out int code)) code = icons["circle"];
        float px = size * scale;
        var g = Glyph(Font.Icons, px, code);
        var c = (color ?? Theme.Text).Raw;
        var at = Px(r); var (up, down, _) = Metrics(Font.Icons.Id, px); // every icon was drawn on the same square: that is what goes into the middle
        var q = new AraQuad { rect = new(MathF.Round(at.X + (at.Z - g.advance) / 2 + g.x), MathF.Round(at.Y + (at.W + up - down) / 2 + g.y), g.w, g.h), color = c, color2 = c, uv = g.uv, kind = 2, texture = g.texture };
        Put(ref q);
    }

    // ---- interaction
    static uint hot, hotNow, active, focus, editing; static bool byKeys;
    static Vector2 pressAt; static double pressTime; static uint pressId; static int clicks;
    static readonly List<uint> seeds = [17];
    static readonly List<Vector4> blockers = [], lastBlockers = [];
    static readonly List<Action> popups = [];
    static readonly Dictionary<uint, float> warmth = [];
    static int hotCursor, shownCursor;
    static bool inPopup;
    /// <summary>Pointer position in interface units.</summary>
    public static Vector2 Mouse { get { var p = (Hand - origin) / scale; return new((p.X - edge) * way, p.Y); } }
    static Vector2 Hand => onCanvas ? pointed ?? new(-1e6f) : Input.Mouse;
    public static Vector2 MouseDelta => new Vector2(Input.MouseDelta.X * way, Input.MouseDelta.Y) / scale;
    static uint Hash(uint seed, ReadOnlySpan<char> s) { foreach (char c in s) seed = (seed ^ c) * 16777619; return seed == 0 ? 1 : seed; }
    /// <summary>A stable number for a control. Text after ## is not shown but makes it unique.</summary>
    public static uint Id(ReadOnlySpan<char> label)
    {
        uint id = Hash(seeds[^1] ^ 2166136261, label);
        if (Sought != null) names[id] = Shown(label.ToString()).ToString();
        return id;
    }
    /// <summary>A script wants to click the control with this name, see Scripted. Where it is on the screen, and what else there is.</summary>
    internal static string? Sought { get; private set; }
    internal static Vector2? SoughtAt => exact ?? near ?? part; static Vector2? exact, near, part;
    static readonly Dictionary<uint, string> names = []; static readonly List<string> offered = [];
    /// <summary>What a script calls a control whose label is something else.</summary>
    internal static void Called(uint id, string name) { if (Sought != null) names[id] = name; }
    internal static IEnumerable<string> Offered => offered.Where(n => n != "").Distinct();
    internal static void Seek(string? name) { Sought = name; exact = near = part = null; names.Clear(); offered.Clear(); }
    /// <summary>Give the controls inside their own names, for repeated rows.</summary>
    public static Popper Group(object key) { seeds.Add(Hash(seeds[^1] ^ 2166136261, key.ToString())); return new(2, 0); }
    static ReadOnlySpan<char> Shown(string label) { int i = label.IndexOf("##", StringComparison.Ordinal); return i < 0 ? label : label.AsSpan(0, i); }
    /// <summary>What a control says: its label in the player's language, when the language has it.</summary>
    static ReadOnlySpan<char> Caption(string label) { var shown = Shown(label); return shown.IsEmpty ? shown : Language.Quiet(shown); }
    static bool Blocked(Vector2 p) { if (inPopup) return false; foreach (var b in lastBlockers) if (p.X >= b.X && p.Y >= b.Y && p.X < b.Z && p.Y < b.W) return true; return false; }
    /// <summary>Is the pointer over this, and nothing in front of it?</summary>
    public static bool Over(Rect r) { var p = Hand; return (onCanvas || !App.Captured) && r.Contains(Mouse) && p.X >= clip.X && p.Y >= clip.Y && p.X < clip.Z && p.Y < clip.W && (onCanvas || !Blocked(p)); }
    /// <summary>Smoothly follows a target value for a control. For hover effects and sliding panels.</summary>
    public static float Follow(uint id, float target, float rate = 16)
    {
        warmth.TryGetValue(id, out float v);
        v = Maths.Damp(v, target, rate, App.FrameStep);
        if (MathF.Abs(v - target) < .002f) v = target;
        warmth[id] = v;
        return v;
    }
    /// <summary>The base of every control: watches the pointer and keyboard for a rectangle.</summary>
    public static Act Press(uint id, Rect r, bool focusable = true)
    {
        if (Sought != null && !onCanvas && names.TryGetValue(id, out var name))
        {
            offered.Add(name); if (name.Equals(Sought, StringComparison.OrdinalIgnoreCase)) exact ??= Px(r.Center);
            else if (name.EndsWith(Sought, StringComparison.OrdinalIgnoreCase)) near ??= Px(r.Center); // an id such as "undo-2Undo" or "folder/name"
            else if (Sought.Length > 2 && name.Contains(Sought, StringComparison.OrdinalIgnoreCase)) part ??= Px(r.Center);
        }
        clickable |= focusable && !onCanvas; bool over = Over(r), free = active == 0 || active == id;
        if (over && free) hotNow = id;
        // Only one control lights up. For someone who uses keys that is not the one the pointer happens to rest on, until it moves.
        bool under = over && free && (hot == id || hot == 0); if (under && byKeys && Input.MouseDelta != default) { byKeys = false; if (focusable && Navigation && !onCanvas) focus = id; }
        bool hover = under && !byKeys;
        bool pressed = under && Input.Pressed(Key.Mouse1), clicked = false, twice = false;
        if (pressed)
        {
            active = id;
            clicks = pressId == id && time - pressTime < .35 && (Mouse - pressAt).Length() < 6 ? clicks + 1 : 1;
            pressAt = Mouse; pressTime = time; pressId = id;
            twice = clicks == 2; byKeys = false;
        }
        if (active == id && Input.Released(Key.Mouse1)) { clicked = over; active = 0; }
        if (focusable && !onCanvas) { if (Navigate(id, r)) clicked = true; }
        bool focused = focusable && focus == id && byKeys;
        float warm = Follow(id, hover || active == id || focused ? 1 : 0);
        return new() { Hover = hover, Held = active == id, Pressed = pressed, Clicked = clicked, Double = twice, RightClicked = under && Input.Pressed(Key.Mouse2), Focused = focused, Warm = warm };
    }
    public static bool Dragging(uint id) => active == id && (Mouse - pressAt).Length() > 4;
    /// <summary>There was something to click on the screen when it was last drawn.</summary>
    internal static bool Clickable { get; private set; } static bool clickable;
    internal static Vector2 PressedAt => pressAt;
    internal static uint Active => active;
    /// <summary>Pointer shape: 0 arrow, 1 text, 2 hand, 3 resize sideways, 4 resize up and down, 5 move, 6 crosshair.</summary>
    internal static void Cursor(int shape) => hotCursor = shape;

    // Arrow keys, Tab and gamepads walk through the controls drawn in this frame.
    static readonly List<(uint id, Rect r)> reachable = [], reachableLast = [];
    static bool confirm;
    /// <summary>Let the keyboard and gamepad move between controls. Turn on while a menu is open.</summary>
    public static bool Navigation { get; set; }
    static void BeginNavigation()
    {
        reachableLast.Clear(); reachableLast.AddRange(reachable); reachable.Clear();
        confirm = false;
        if (!Navigation || editing != 0) return;
        confirm = Input.Pressed(Key.Enter) || Input.Pressed(Key.Space) || Input.Pressed(Pad.A);
        Vector2 d = default;
        if (Input.Pressed(Key.Down) || Input.Pressed(Pad.Down) || Stick(0, -1)) d.Y = 1;
        else if (Input.Pressed(Key.Up) || Input.Pressed(Pad.Up) || Stick(0, 1)) d.Y = -1;
        else if (Input.Pressed(Key.Right) || Input.Pressed(Pad.Right)) d.X = 1;
        else if (Input.Pressed(Key.Left) || Input.Pressed(Pad.Left)) d.X = -1;
        if (d != default || confirm) { if (!byKeys && reachableLast.Count > 0 && !reachableLast.Exists(x => x.id == focus)) { focus = reachableLast[0].id; byKeys = true; if (!confirm) return; } byKeys = true; }
        d.X *= way; if (d == default || reachableLast.Count == 0) return;
        int now = reachableLast.FindIndex(x => x.id == focus);
        var from = now < 0 ? new Vector2(0, 0) : reachableLast[now].r.Center;
        float best = float.MaxValue; uint pick = focus;
        foreach (var (id, r) in reachableLast)
        {
            var to = r.Center - from; float ahead = Vector2.Dot(to, d);
            if (id == focus || ahead < 1) continue;
            float cost = ahead + (to - d * ahead).Length() * 3;
            if (cost < best) { best = cost; pick = id; }
        }
        focus = pick;
    }
    static bool stickUsed;
    static bool Stick(float x, float y) { var s = Input.LeftStick(); bool on = Vector2.Dot(s, new(x, y)) > .6f; if (s.Length() < .3f) stickUsed = false; if (!on || stickUsed) return false; stickUsed = true; return true; }
    // An open list keeps the keys to itself. The press that opened it does not choose from it.
    static bool Navigate(uint id, Rect r) { var whole = reach ?? r; reach = null; if (!Navigation || open != 0 && !inPopup) return false; reachable.Add((id, whole)); return focus == id && confirm && !(inPopup && time - openedAt < .02); }
    static Rect? reach;
    /// <summary>The next control answers for this whole row when keys and gamepads look for the nearest one.</summary>
    internal static void Reach(Rect row) => reach = row;
    /// <summary>Put the keyboard focus on a control, usually the first of a menu.</summary>
    public static void Focus(string label) { focus = Id(label); byKeys = true; }

    // ---- controls
    public static bool Button(Rect r, string label, bool strong = false, string? icon = null, bool enabled = true)
    {
        var id = Id(label); var t = Theme;
        var a = enabled ? Press(id, r) : default;
        var body = r.Shift(0, a.Held ? 1 : 0);
        if (strong) Box(body, enabled ? Color.Mix(t.Accent, Color.White, a.Warm * .18f) : t.Fill, t.Radius);
        else { Box(body, Color.Mix(t.Fill, t.Hover, a.Warm), t.Radius); }
        if (a.Focused) Outline(body.Shrink(-3), t.Accent, 2, t.Radius + 3);
        var c = !enabled ? t.Faint : strong ? t.OnAccent : t.Text;
        var text = Caption(label);
        var inner = body.Shrink(t.Pad * .6f, 0);
        if (icon != null)
        {
            float w = text.IsEmpty ? 0 : Measure(text, t.Size, t.Strong) + t.Size * .45f, x = inner.X + MathF.Max(0, (inner.W - w - t.Size) / 2);
            Icon(icon, new(x, body.Y, t.Size, body.H), t.Size * 1.05f, c);
            Text(text, new Rect(x + t.Size * 1.45f, body.Y, inner.Right - x - t.Size * 1.45f, body.H), t.Size, c, Align.Left, t.Strong);
        }
        else Text(text, inner, t.Size, c, Align.Center, t.Strong);
        return a.Clicked;
    }
    /// <summary>On or off.</summary>
    public static bool Toggle(Rect r, string label, ref bool value)
    {
        var t = Theme; var id = Id(label);
        var a = Press(id, r);
        if (a.Clicked) value = !value;
        float k = Follow(id + 1, value ? 1 : 0, 20), h = MathF.Min(r.H * .62f, t.Size * 1.25f);
        var s = new Rect(r.Right - h * 1.8f, r.Y + (r.H - h) / 2, h * 1.8f, h);
        Text(Caption(label), new Rect(r.X, r.Y, r.W - s.W - 8, r.H), t.Size, t.Text);
        Box(s, Color.Mix(Color.Mix(t.Track, t.Hover, a.Warm), t.Accent, k), h / 2);
        if (a.Focused) Outline(s.Shrink(-3), t.Accent, 2, h);
        Circle(new(s.X + h / 2 + (s.W - h) * k, s.Center.Y), h * .36f, Color.Mix(t.Text, t.OnAccent, k));
        return a.Clicked;
    }
    public static bool Slider(Rect r, string label, ref float value, float min, float max, string format = "0.##")
    {
        var t = Theme; var id = Id(label); float old = value;
        var text = Caption(label);
        if (!text.IsEmpty) { var head = r.CutTop(r.H * .5f); Text(text, head, t.Size * .9f, t.Text); Text(Plain(value, format), head, t.Size * .9f, t.Dim, Align.Right); }
        var a = Press(id, r);
        float bar = 6, y = r.Y + r.H / 2;
        if (a.Held) value = min + (max - min) * Maths.Clamp01((Mouse.X - r.X - 10) / (r.W - 20));
        if (a.Focused) value = Math.Clamp(value + (max - min) * .01f * way * ((Input.Down(Key.Right) || Input.Down(Pad.Right) ? 1 : 0) - (Input.Down(Key.Left) || Input.Down(Pad.Left) ? 1 : 0)), min, max);
        float k = Maths.Unlerp(min, max, value), x = r.X + 10 + (r.W - 20) * k;
        Box(new Rect(r.X, y - bar / 2, r.W, bar), t.Track, bar / 2);
        Box(new Rect(r.X, y - bar / 2, x - r.X, bar), t.Accent, bar / 2);
        Circle(new(x, y), 9 + a.Warm * 2.5f, Color.White);
        return value != old;
    }
    /// <summary>A list that opens on click.</summary>
    public static bool Choice(Rect r, string label, ref int index, IReadOnlyList<string> options)
    {
        var t = Theme; var id = Id(label); int chosen = index;
        var a = Press(id, r);
        Box(r, Color.Mix(t.Fill, t.Hover, a.Warm), t.Radius);
        if (a.Focused) Outline(r.Shrink(-3), t.Accent, 2, t.Radius + 3);
        Text(index >= 0 && index < options.Count ? Caption(options[index]) : "", new Rect(r.X + t.Pad * .6f, r.Y, r.W - t.Pad * .6f - t.Size * 1.4f, r.H), t.Size, t.Text);
        Icon("chevron-down", new(r.Right - t.Size * 1.4f, r.Y, t.Size, r.H), t.Size * .9f, t.Dim);
        uint Option(int i) => Hash(id, "option " + i);
        if (a.Clicked) { Open(id); if (IsOpen(id)) focus = Option(Math.Max(0, index)); }
        int result = -1;
        if (IsOpen(id))
        {
            float row = MathF.Max(t.Row * .8f, t.Size * 1.7f), h = MathF.Min(row * options.Count + 8, Height * .5f);
            var at = r.Bottom + 4 + h > Height ? r.Y - 4 - h : r.Bottom + 4;
            if (picked.TryGetValue(id, out int p)) { picked.Remove(id); result = p; }
            Popup(id, new(r.X, at, MathF.Max(r.W, 120), h), area =>
            {
                area = area.Shrink(4);
                using var scroll = Scroll(area, "options", row * options.Count, out var inside);
                for (int i = 0; i < options.Count; ++i)
                {
                    var line = inside.CutTop(row);
                    if ((line.Bottom < area.Y || line.Y > area.Bottom) && !Navigation) continue;
                    var o = Press(Option(i), line); if (o.Focused) Reveal("options", i * row, row, area.H);
                    if (o.Warm > 0 || i == chosen) Box(line, i == chosen ? t.Accent.Fade(.22f) : t.Hover.Fade(o.Warm), t.Radius * .6f);
                    Text(Caption(options[i]), line.Shrink(t.Pad * .5f, 0), t.Size, t.Text);
                    if (o.Clicked) { picked[id] = i; }
                }
            });
        }
        if (result >= 0) { Close(); bool changed = result != index; index = result; return changed; }
        return false;
    }
    static readonly Dictionary<uint, int> picked = [];

    // popups stay open until something else is clicked
    static uint open, focusBefore; static double openedAt; static bool shownOpen;
    public static void Open(uint id) { if (open == id) { Close(); return; } open = id; openedAt = time; focusBefore = focus; }
    public static bool IsOpen(uint id) => open == id;
    public static void Close() { if (open != 0) focus = focusBefore; open = 0; }
    public static bool AnyOpen => open != 0;
    /// <summary>Draw something above everything else while it is open.</summary>
    public static void Popup(uint id, Rect r, Action<Rect> content, bool frame = true)
    {
        if (open != id) return;
        shownOpen = true;
        r.X = Math.Clamp(r.X, 4, MathF.Max(4, Width - r.W - 4)); r.Y = Math.Clamp(r.Y, 4, MathF.Max(4, Height - r.H - 4));
        int above = Math.Max(layer, 2); // a list in a pause menu lies on the menu
        var turn = (way, edge); var (o, s, u, c) = (origin, size, scale, new Vector4(origin.X, origin.Y, origin.X + size.X * scale, origin.Y + size.Y * scale));
        uint seed = seeds[^1]; var theme = Theme;
        var px = Px(r);
        blockers.Add(new(px.X, px.Y, px.X + px.Z, px.Y + px.W));
        popups.Add(() =>
        {
            (origin, size, scale, clip) = (o, s, u, c); (way, edge) = turn;
            var old = Theme; Theme = theme;
            layer = above; seeds.Add(seed); inPopup = true;
            if (frame) { Shadow(r.Shift(0, 6), Color.Black.Fade(.5f), 24, Theme.Radius); Box(r, Theme.Panel with { A = 1 }, Theme.Radius); Outline(r, Theme.Line, 1, Theme.Radius); }
            content(r);
            if ((Input.Pressed(Key.Mouse1) || Input.Pressed(Key.Mouse2)) && !r.Contains(Mouse) && time - openedAt > .02 || Input.Pressed(Key.Escape) || Navigation && Input.Pressed(Pad.B)) if (open == id) Close();
            inPopup = false; seeds.RemoveAt(seeds.Count - 1); layer = 0; Theme = old;
        });
    }

    // ---- scrolling
    static readonly Dictionary<uint, (float at, float target)> scrolls = [];
    public readonly ref struct Scroller { public void Dispose() { if (clips.Count > 0) { clip = clips[^1]; clips.RemoveAt(clips.Count - 1); } } }
    /// <summary>A scrolling area. content is where to draw, already shifted. Dispose to end it.</summary>
    public static Scroller Scroll(Rect r, string name, float height, out Rect content)
    {
        var id = Id(name);
        scrolls.TryGetValue(id, out var s);
        float max = MathF.Max(0, height - r.H);
        if (Over(r) && Input.Wheel.Y != 0) s.target -= Input.Wheel.Y * MathF.Max(40, Theme.Size * 3.2f);
        float bar = 4;
        if (max > 0)
        {
            float h = MathF.Max(24, r.H * r.H / height), y = r.Y + (r.H - h) * (s.at / max);
            var thumb = new Rect(r.Right - bar - 2, y, bar, h);
            var a = Press(id + 7, new(r.Right - 12, r.Y, 12, r.H), false);
            if (a.Held) s.target = s.at = max * Maths.Clamp01((Mouse.Y - r.Y - h / 2) / MathF.Max(1, r.H - h));
            var keep = layer; if (layer < 1) layer = 1;
            Box(thumb, Theme.Text.Fade(.16f + a.Warm * .3f), 2);
            layer = keep;
        }
        s.target = Math.Clamp(s.target, 0, max);
        s.at = Maths.Damp(s.at, s.target, 28, App.FrameStep);
        if (MathF.Abs(s.at - s.target) < .3f) s.at = s.target;
        scrolls[id] = s;
        Clip(r);
        content = new(r.X, r.Y - MathF.Round(s.at), r.W - (max > 0 ? 10 : 0), height);
        return default;
    }
    /// <summary>Bring part of a scrolling area into view. y is measured from the top of its content.</summary>
    public static void Reveal(string name, float y, float rowHeight, float viewHeight)
    {
        var id = Id(name); scrolls.TryGetValue(id, out var s);
        if (y < s.target) s.target = y; else if (y + rowHeight > s.target + viewHeight) s.target = y + rowHeight - viewHeight;
        scrolls[id] = s;
    }

    // ---- text entry
    static string text = ""; static int caret, anchor; static float textScroll; static bool commit, cancel;
    static readonly Dictionary<Key, double> repeat = [];
    static bool Repeats(Key k)
    {
        if (Input.Pressed(k)) { repeat[k] = time + .4; return true; }
        if (Input.Down(k) && repeat.TryGetValue(k, out var next) && time >= next) { repeat[k] = time + .035; return true; }
        return false;
    }
    public static bool Editing => editing != 0;
    /// <summary>True while text is typed into a field that lies in here.</summary>
    internal static bool TypingIn(Rect r) => editing != 0 && r.Contains(typed.Center); static Rect typed;
    /// <summary>Stop typing without keeping it.</summary>
    internal static void Drop() { editing = 0; commit = cancel = false; }
    static void StopEditing() { if (editing != 0) commit = true; }
    internal static void Edit(uint id, string start) { editing = id; text = start; caret = start.Length; anchor = 0; commit = cancel = false; textScroll = 0; opened = true; unseen = 0; }
    static bool opened; static int unseen; // the key that opened a field is not text for it, and one that is no longer drawn lets go of the keyboard
    static bool Control => Input.Down(Key.LeftCtrl) || Input.Down(Key.RightCtrl) || Input.Down(Key.LeftSuper);
    /// <summary>A line of text to type in. Returns true when it was changed and confirmed, or on every key with live.</summary>
    public static bool Field(Rect r, string label, ref string value, string hint = "", bool live = false, Font? font = null, bool frame = true)
    {
        var t = Theme; var id = Id(label);
        var a = Press(id, r);
        if (a.Hover) Cursor(1);
        bool on = editing == id; if (on) { unseen = 0; typed = r; }
        if (!on && (a.Pressed || a.Clicked)) { Edit(id, value); on = true; }
        if (frame) { Box(r, on ? t.Fill.Fade(.6f) : Color.Mix(t.Fill, t.Hover, a.Warm), t.Radius); if (on) Outline(r, t.Accent, 1.5f, t.Radius); }
        var inner = r.Shrink(t.Pad * .5f, 0);
        using var straight = AsIs(inner); // from here on x runs from left to right, and the text itself says where it starts
        if (!on) { var shown = value == "" ? hint : value; Text(shown, inner, t.Size, value == "" ? t.Faint : t.Text, FromRight(shown) ? Align.Right : Align.Left, font); return false; }

        bool changed = Type(inner, a, t.Size, font);
        using var clipped = Clip(inner);
        // What an input method is still working on stands in the text with a line under it.
        var full = Input.Composing == "" ? text : text.Insert(caret, Input.Composing); int at = caret + Input.Composing.Length;
        var line = Lay(full, t.Size, font); float wide = line.Width / scale, here = line.Caret(at) / scale, from = FromRight(full) ? wide - here : here;
        if (from - textScroll > inner.W - 2) textScroll = from - inner.W + 2; else if (from < textScroll) textScroll = from;
        float x0 = Start(inner, line, full, textScroll), mid = r.Center.Y;
        if (Input.Composing != "") foreach (var (l, w) in line.Marked(caret, at)) Box(new Rect(x0 + l / scale, mid + t.Size * .6f, w / scale, 1.5f), t.Accent);
        else if (caret != anchor) foreach (var (l, w) in line.Marked(Math.Min(caret, anchor), Math.Max(caret, anchor))) Box(new Rect(x0 + l / scale, mid - t.Size * .68f, w / scale, t.Size * 1.36f), t.Accent.Fade(.35f), 2);
        if (full == "") Text(hint, inner, t.Size, t.Faint, FromRight(hint) ? Align.Right : Align.Left, font);
        Text(full, x0, r.Y + (r.H - t.Size * 1.25f) / 2, t.Size, t.Text, Align.Left, font);
        var bar = new Rect(x0 + here - (FromRight(full) ? 1.5f : 0), mid - t.Size * .62f, 1.5f, t.Size * 1.24f);
        if ((time - caretMoved) % 1.06 < .53) Box(bar, t.Text);
        if (!App.Headless) Native.ara_type_at(Px(bar));
        if (cancel) { editing = 0; cancel = false; return false; }
        if (commit) { editing = 0; commit = false; bool different = value != text; value = text; return different || live; }
        if (live && changed) { value = text; return true; }
        return false;
    }
    /// <summary>Several lines of text to type in. The value follows every key. Returns true when Enter is pressed: then it is sent. Shift+Enter begins a new line.</summary>
    public static bool Area(Rect r, string label, ref string value, string hint = "", Font? font = null)
    {
        var t = Theme; var id = Id(label); var a = Press(id, r); if (a.Hover) Cursor(1); bool on = editing == id; if (on) unseen = 0;
        if (!on && (a.Pressed || a.Clicked)) { Edit(id, value); anchor = caret; on = true; }
        float high = t.Size * 1.5f; var inner = r.Shrink(t.Pad * .6f, t.Pad * .5f); using var straight = AsIs(inner);
        void Whole(string s, Color c) => Paragraph(s, inner, t.Size, c, FromRight(s) ? Align.Right : Align.Left, font, 1.5f);
        if (!on) { using (Clip(inner)) Whole(value == "" ? hint : value, value == "" ? t.Faint : t.Text); return false; }
        if (value != text) { text = value; caret = anchor = text.Length; }
        Type(inner, a, t.Size, font, Rows(text, inner.W, t.Size, font), high); value = text;
        var full = Input.Composing == "" ? text : text.Insert(caret, Input.Composing); int at = caret + Input.Composing.Length; var rows = Rows(full, inner.W, t.Size, font);
        int own = rows.FindLastIndex(l => l.from <= at); textScroll = Math.Clamp(textScroll, MathF.Max(0, (own + 1) * high - inner.H), MathF.Max(0, own * high)); int lo = Math.Min(caret, anchor), hi = Math.Max(caret, anchor);
        using (Clip(inner))
        {
            if (full == "") Whole(hint, t.Faint);
            for (int i = 0; i < rows.Count; ++i)
            {
                float y = inner.Y + i * high - textScroll; if (y < inner.Y - high || y > inner.Bottom) continue;
                var (from, to) = rows[i]; var part = full[from..to]; var line = Lay(part, t.Size, font); float x0 = Start(inner, line, part);
                if (Input.Composing != "") foreach (var (l, w) in line.Marked(caret - from, at - from)) Box(new Rect(x0 + l / scale, y + t.Size * 1.3f, w / scale, 1.5f), t.Accent);
                else foreach (var (l, w) in line.Marked(lo - from, hi - from)) Box(new Rect(x0 + l / scale, y - 1, w / scale, high), t.Accent.Fade(.3f), 2);
                Text(part, x0, y, t.Size, t.Text, Align.Left, font); if (i != own) continue;
                var bar = new Rect(x0 + line.Caret(at - from) / scale, y - 1, 1.5f, high - 2); if ((time - caretMoved) % 1.06 < .53) Box(bar, t.Text); if (!App.Headless) Native.ara_type_at(Px(bar));
            }
        }
        if (cancel) { editing = 0; cancel = false; return false; }
        bool sent = commit; commit = false; return sent;
    }
    /// <summary>Where the lines of a text begin and end when it has to fit a width.</summary>
    static List<(int from, int to)> Rows(string s, float width, float size, Font? font)
    {
        var rows = new List<(int, int)>(); int from = 0, space = -1; float w = 0; bool joined = Writing.Needed(s); // letters that join are narrower together
        for (int i = 0; i < s.Length; ++i)
        {
            if (s[i] == '\n') { rows.Add((from, i)); from = i + 1; space = -1; w = 0; continue; }
            if (char.IsLowSurrogate(s[i])) continue; int n = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1;
            w = joined ? Measure(s.AsSpan(from, i + n - from), size, font) : w + Measure(s.AsSpan(i, n), size, font); if (s[i] == ' ') { space = i; continue; }
            if (w > width && i > from) { int cut = space > from ? space + 1 : i; rows.Add((from, cut)); from = cut; space = -1; w = Measure(s.AsSpan(from, i + n - from), size, font); }
        }
        rows.Add((from, s.Length)); return rows;
    }
    /// <summary>Does a text in a field start on the right? Its letters decide, and without any the layout does.</summary>
    static bool FromRight(string s) => Writing.Backwards(s) ? Writing.Reading(s) == 2 : (turns.Count > 0 ? turns[0].way : way) < 0 && !s.Any(char.IsLetter);
    static float Start(Rect inner, Writing line, string s, float scroll = 0) => FromRight(s) ? inner.Right - line.Width / scale + scroll : inner.X - scroll;
    /// <summary>Where every letter of a line stands.</summary>
    static Writing Lay(string s, float size, Font? font)
    {
        var f = font ?? Theme.Font; float px = size * scale;
        return Writing.Needed(s) ? Writing.Of(s, f, px) : Writing.Plain(s, (before, rune) => (before != 0 ? Native.ara_kerning(f.Id, px, (uint)before, (uint)rune) : 0, Glyph(f, px, rune).advance));
    }
    static double caretMoved;
    static bool Type(Rect inner, Act a, float size, Font? font, List<(int from, int to)>? rows = null, float high = 1)
    {
        bool changed = false; int before = caret;
        // The lines of a text of several, or the only one: where its letters stand, and what it is.
        int Line(int at) => rows?.FindLastIndex(l => l.from <= at) ?? 0;
        (Writing line, float x, int from) Own(int n) { var (from, to) = rows?[n] ?? (0, text.Length); var s = text[from..to]; var line = Lay(s, size, font); return (line, Start(inner, line, s, rows == null ? textScroll : 0), from); }
        int In(int n, float x) { var (line, x0, from) = Own(n); int at = from + line.Hit((x - x0) * scale); return rows != null && n + 1 < rows.Count && at == rows[n].to && at > from && text[at] != '\n' ? at - 1 : at; }
        int Under() => In(rows == null ? 0 : Math.Clamp((int)MathF.Floor((Mouse.Y - inner.Y + textScroll) / high), 0, rows.Count - 1), Mouse.X);
        if (a.Pressed) { caret = Under(); if (!Input.Down(Key.LeftShift)) anchor = caret; }
        else if (a.Held) caret = Under();
        if (a.Double) { anchor = 0; caret = text.Length; }
        caret = Math.Clamp(caret, 0, text.Length); anchor = Math.Clamp(anchor, 0, text.Length);
        bool shift = Input.Down(Key.LeftShift) || Input.Down(Key.RightShift);
        int Word(int from, int step) { int i = from; if (step < 0) { while (i > 0 && !char.IsLetterOrDigit(text[i - 1])) --i; while (i > 0 && char.IsLetterOrDigit(text[i - 1])) --i; } else { while (i < text.Length && char.IsLetterOrDigit(text[i])) ++i; while (i < text.Length && !char.IsLetterOrDigit(text[i])) ++i; } return i; }
        void Go(int to) { caret = Math.Clamp(to, 0, text.Length); if (!shift) anchor = caret; }
        void Cut() { int lo = Math.Min(caret, anchor), hi = Math.Max(caret, anchor); text = text.Remove(lo, hi - lo); caret = anchor = lo; changed = true; }
        void Insert(string s) { if (caret != anchor) Cut(); s = s.Replace("\r", ""); if (rows == null) s = s.Replace("\n", " "); text = text.Insert(caret, s); caret = anchor = caret + s.Length; changed = true; }
        int Next(int step) { if (changed) return caret + step; var (line, _, from) = Own(Line(caret)); int to = from + line.Step(caret - from, step); return to != caret ? to : caret + step; }
        // Forward in the text is to the left where it runs from right to left.
        void Arrow(int step) { if (Own(Line(caret)).line.Right) step = -step; Go(caret != anchor && !shift ? step < 0 ? Math.Min(caret, anchor) : Math.Max(caret, anchor) : Control ? Word(caret, step) : Next(step)); }
        if (Input.Composing != "") return false; // these keys belong to the input method
        if (Repeats(Key.Left)) Arrow(-1);
        if (Repeats(Key.Right)) Arrow(1);
        if (rows != null) foreach (var (key, step) in new[] { (Key.Up, -1), (Key.Down, 1) }) if (Repeats(key)) { int n = Line(caret); var (line, x0, from) = Own(n); Go(n + step < 0 ? 0 : n + step >= rows.Count ? text.Length : In(n + step, x0 + line.Caret(caret - from) / scale)); }
        if (Input.Pressed(Key.Home)) Go(rows != null ? rows[Line(caret)].from : 0);
        if (Input.Pressed(Key.End)) Go(rows != null ? rows[Line(caret)].to : text.Length);
        // Backspace takes a mark off its letter, Delete takes the letter with its marks.
        if (Repeats(Key.Backspace)) { if (caret == anchor) anchor = Control ? Word(caret, -1) : Math.Max(0, caret - (caret > 1 && char.IsLowSurrogate(text[caret - 1]) ? 2 : 1)); Cut(); }
        if (Repeats(Key.Delete)) { if (caret == anchor) anchor = Math.Clamp(Next(1), caret, text.Length); Cut(); }
        if (Control)
        {
            if (Input.Pressed(Key.A)) { anchor = 0; caret = text.Length; }
            if (Input.Pressed(Key.C) || Input.Pressed(Key.X)) { int lo = Math.Min(caret, anchor), hi = Math.Max(caret, anchor); if (hi > lo) Native.ara_clipboard_set(text[lo..hi]); if (Input.Pressed(Key.X) && hi > lo) Cut(); }
            if (Input.Pressed(Key.V)) Insert(Marshal.PtrToStringUTF8((nint)Native.ara_clipboard()) ?? "");
        }
        else if (Input.Typed != "" && !opened) Insert(Input.Typed);
        if (rows != null && Input.Pressed(Key.Enter) && shift) Insert("\n");
        else if (Input.Pressed(Key.Enter) || rows == null && Input.Pressed(Key.Tab)) commit = true; else if (Input.Pressed(Key.Tab)) cancel = true;
        if (Input.Pressed(Key.Escape)) cancel = true;
        if (caret != before || changed) caretMoved = time;
        return changed;
    }
    static string Plain(float value, string format) { var s = value.ToString(format); return s == "-0" ? "0" : s; }
    /// <summary>A number to drag sideways or click to type. Holding Shift is finer, Ctrl coarser.</summary>
    public static bool Number(Rect r, string label, ref float value, float speed = .05f, float min = float.MinValue, float max = float.MaxValue, string format = "0.###", Color? mark = null, bool bar = false)
    {
        var t = Theme; var id = Id(label);
        if (editing == id)
        {
            var typed = Plain(value, format);
            if (Field(r, label, ref typed, "", false)) { if (Evaluate(typed) is { } v) { value = Math.Clamp(v, min, max); return true; } }
            return false;
        }
        var a = Press(id, r);
        if (a.Hover || a.Held) Cursor(3);
        Box(r, Color.Mix(t.Fill, t.Hover, a.Warm), t.Radius);
        if (bar && max > min) { float k = Maths.Unlerp(min, max, value); if (k > 0) Box(new Rect(r.X, r.Y, MathF.Max(t.Radius * 2, r.W * k), r.H), t.Accent.Fade(.28f), t.Radius); }
        if (mark is { } m) Box(new Rect(r.X, r.Y, 3, r.H), m, new Vector4(t.Radius, 0, 0, t.Radius));
        var shown = Plain(value, format); var room = r.Shrink(t.Pad * .5f, 0); // fewer digits where there is little room
        for (int cut = format.Length; cut > 0 && format[cut - 1] == '#' && Measure(shown, t.Size) > room.W;) shown = Plain(value, format[..--cut].TrimEnd('.'));
        Text(shown, room, t.Size, t.Text);
        if (a.Clicked && !moved) { Edit(id, Plain(value, format)); return false; }
        if (a.Pressed) moved = false;
        if (a.Held && Dragging(id)) moved = true;
        if (a.Held && moved && MouseDelta.X != 0)
        {
            float k = Input.Down(Key.LeftShift) ? .1f : Input.Down(Key.LeftCtrl) ? 10 : 1;
            if (value == 0) value = 0;
            float next = bar ? min + (max - min) * Maths.Clamp01((Mouse.X - r.X) / r.W) : value + MouseDelta.X * speed * k;
            next = Math.Clamp(MathF.Round(next / (speed * .1f * k)) * (speed * .1f * k), min, max);
            if (next != value) { value = next; return true; }
        }
        return false;
    }
    static bool moved;
    /// <summary>Numbers and simple sums such as 2*(3+1).</summary>
    internal static float? Evaluate(string s)
    {
        int i = 0; s = s.Replace(" ", "").Replace(',', '.');
        float Sum() { float v = Product(); while (i < s.Length && s[i] is '+' or '-') { char o = s[i++]; float b = Product(); v = o == '+' ? v + b : v - b; } return v; }
        float Product() { float v = Unit(); while (i < s.Length && s[i] is '*' or '/') { char o = s[i++]; float b = Unit(); v = o == '*' ? v * b : v / b; } return v; }
        float Unit()
        {
            if (i < s.Length && s[i] == '-') { ++i; return -Unit(); }
            if (i < s.Length && s[i] == '(') { ++i; float v = Sum(); if (i >= s.Length || s[i++] != ')') throw new FormatException(); return v; }
            int from = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) ++i;
            return float.Parse(s.AsSpan(from, i - from));
        }
        try { float v = Sum(); return i == s.Length && float.IsFinite(v) ? v : null; } catch (Exception e) when (e is FormatException or IndexOutOfRangeException) { return null; }
    }
}
