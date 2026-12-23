namespace Ara;

/// <summary>
/// Lines, shapes and labels in the world, from any code, to see what it thinks: Sketch.Arrow(from, to), Sketch.Ball(at, 2, "red", seconds: 3).
/// Without seconds they stand until the code draws them again, one frame or one tick. They stay on top of everything, always equally thin.
/// Shipped games do not show them, and pictures only with --sketch.
/// </summary>
public static unsafe class Sketch
{
    struct Stroke { public Vector3 a, b; public Color color; public float width; public double until; }
    static readonly List<Stroke> strokes = [];
    static readonly List<(Vector3 at, string text, Color color, double until)> labels = [];
    /// <summary>Whether anything is drawn. The console switches it with "sketches".</summary>
    public static bool On { get; set; } = true;
    /// <summary>What a tick draws stays until the next one has run, however many frames lie between.</summary>
    static double Until(float seconds) => seconds > 0 ? Time.Now + seconds : World.phase == World.Phase.Tick ? Time.Now + Time.Step * 1.5 : 0;
    public static void Line(Vector3 a, Vector3 b, Color? color = null, float width = 1.5f, float seconds = 0) { if ((On || App.Editing) && strokes.Count < 200_000) strokes.Add(new() { a = a, b = b, color = color ?? Color.White, width = width, until = Until(seconds) }); }
    public static void Arrow(Vector3 a, Vector3 b, Color? color = null, float width = 1.5f, float seconds = 0)
    {
        Line(a, b, color, width, seconds);
        var d = b - a; float l = d.Length();
        if (l < 1e-4f) return;
        d /= l; var side = Vector3.Cross(d, MathF.Abs(d.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(); float h = MathF.Min(l * .3f, .4f);
        Line(b, b - d * h + side * h * .5f, color, width, seconds); Line(b, b - d * h - side * h * .5f, color, width, seconds);
    }
    public static void Path(IReadOnlyList<Vector3> points, Color? color = null, bool closed = false, float width = 1.5f, float seconds = 0)
    {
        for (int i = 1; i < points.Count; ++i) Line(points[i - 1], points[i], color, width, seconds);
        if (closed && points.Count > 2) Line(points[^1], points[0], color, width, seconds);
    }
    public static void Ring(Vector3 center, Vector3 axis, float radius, Color? color = null, float width = 1.5f, float seconds = 0)
    {
        axis = axis.Unit(Vector3.UnitY);
        var x = Vector3.Cross(axis, MathF.Abs(axis.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(); var y = Vector3.Cross(axis, x);
        const int steps = 48;
        var last = center + x * radius;
        for (int i = 1; i <= steps; ++i) { float a = i * MathF.Tau / steps; var next = center + (x * MathF.Cos(a) + y * MathF.Sin(a)) * radius; Line(last, next, color, width, seconds); last = next; }
    }
    public static void Ball(Vector3 center, float radius, Color? color = null, float width = 1.5f, float seconds = 0) { Ring(center, Vector3.UnitX, radius, color, width, seconds); Ring(center, Vector3.UnitY, radius, color, width, seconds); Ring(center, Vector3.UnitZ, radius, color, width, seconds); }
    /// <summary>The edges of a box, placed by a matrix.</summary>
    public static void Box(Vector3 center, Vector3 size, Matrix4x4? place = null, Color? color = null, float width = 1.5f, float seconds = 0)
    {
        var m = place ?? Matrix4x4.Identity; var h = size / 2;
        Vector3 P(int i) => Vector3.Transform(center + new Vector3((i & 1) != 0 ? h.X : -h.X, (i & 2) != 0 ? h.Y : -h.Y, (i & 4) != 0 ? h.Z : -h.Z), m);
        for (int i = 0; i < 8; ++i) for (int axis = 1; axis < 8; axis <<= 1) if ((i & axis) == 0) Line(P(i), P(i | axis), color, width, seconds);
    }
    public static void Box(Bounds b, Color? color = null, float width = 1.5f, float seconds = 0) => Box(b.Center, b.Size, null, color, width, seconds);
    public static void Solid(Shape shape, Matrix4x4 place, Color? color = null, float width = 1.5f, float seconds = 0)
    {
        var m = Matrix4x4.CreateFromQuaternion(shape.rotation) * Matrix4x4.CreateTranslation(shape.offset) * place;
        Vector3 P(float x, float y, float z) => Vector3.Transform(new(x, y, z), m);
        var (x, y, z) = (Vector3.TransformNormal(Vector3.UnitX, m), Vector3.TransformNormal(Vector3.UnitY, m), Vector3.TransformNormal(Vector3.UnitZ, m));
        float k = x.Length();
        switch (shape.kind)
        {
            case 0: Box(default, shape.size, m, color, width, seconds); break;
            case 1: Ring(m.Translation, x, shape.size.X * k, color, width, seconds); Ring(m.Translation, y, shape.size.X * k, color, width, seconds); Ring(m.Translation, z, shape.size.X * k, color, width, seconds); break;
            case 2 or 3:
                float r = shape.size.X, h = shape.size.Y / 2 - (shape.kind == 2 ? r : 0);
                Ring(P(0, h, 0), y, r * k, color, width, seconds); Ring(P(0, -h, 0), y, r * k, color, width, seconds);
                Line(P(r, h, 0), P(r, -h, 0), color, width, seconds); Line(P(-r, h, 0), P(-r, -h, 0), color, width, seconds); Line(P(0, h, r), P(0, -h, r), color, width, seconds); Line(P(0, h, -r), P(0, -h, -r), color, width, seconds);
                if (shape.kind == 2) { Ring(P(0, h, 0), x, r * k, color, width, seconds); Ring(P(0, h, 0), z, r * k, color, width, seconds); Ring(P(0, -h, 0), x, r * k, color, width, seconds); Ring(P(0, -h, 0), z, r * k, color, width, seconds); }
                break;
            default: if (shape.mesh is { } mesh) Box(mesh.Bounds.Center, mesh.Bounds.Size, m, color, width, seconds); break;
        }
    }
    /// <summary>A few words at a place in the world.</summary>
    public static void Text(Vector3 at, string text, Color? color = null, float seconds = 0) { if (On || App.Editing) labels.Add((at, text, color ?? Color.White, Until(seconds))); }

    sealed class Watched { public string text = ""; public double at; public float[]? past; public int next, count; }
    static readonly Dictionary<string, Watched> watched = [];
    /// <summary>A value to keep an eye on, in the corner of the screen. Numbers get a curve of their last seconds: Sketch.Watch("speed", body.Velocity.Length()).</summary>
    public static void Watch(string name, object? value)
    {
        if (!On) return; if (!watched.TryGetValue(name, out var w)) watched[name] = w = new(); w.at = App.Clock;
        float? n = value switch { float f => f, int i => i, double d => (float)d, bool b => b ? 1 : 0, _ => null }; w.text = value switch { float f => f.ToString("0.00"), double d => d.ToString("0.00"), Vector3 v => $"{v.X:0.00}  {v.Y:0.00}  {v.Z:0.00}", bool b => b ? "yes" : "no", _ => value?.ToString() ?? "null" };
        if (n is { } x) { w.past ??= new float[160]; w.past[w.next++ % w.past.Length] = x; w.count = Math.Min(w.count + 1, w.past.Length); }
    }
    internal static void Fresh() { strokes.Clear(); labels.Clear(); watched.Clear(); }
    internal static void Values()
    {
        if (!On || watched.Count == 0) return;
        foreach (var gone in watched.Where(w => App.Clock - w.Value.at > 3).Select(w => w.Key).ToList()) watched.Remove(gone);
        using var plain = Ui.AsIs(Ui.Screen); int layer = Ui.Layer; Ui.Layer = 3; var r = new Rect(14, 14, 400, watched.Count * 30 + 12); Ui.Box(r, "#0b0e12c8", 8); r = r.Shrink(12, 6);
        foreach (var (name, w) in watched)
        {
            var row = r.CutTop(30); Ui.Text(name, new Rect(row.X, row.Y, 130, row.H), 15, "#9aa4b0"); Ui.Text(w.text, new Rect(row.X + 132, row.Y, w.past != null ? 90 : 244, row.H), 15, Color.White, font: Font.Mono);
            if (w.past is not { } p || w.count < 2) continue; float low = float.MaxValue, high = float.MinValue; for (int i = 0; i < w.count; ++i) { low = MathF.Min(low, p[i]); high = MathF.Max(high, p[i]); }
            var g = new Rect(row.Right - 140, row.Y + 4, 140, row.H - 8); Vector2 last = default; for (int i = 0; i < w.count; ++i) { float v = p[(w.next - w.count + i + p.Length * 4) % p.Length]; var at = new Vector2(g.X + g.W * i / (p.Length - 1), g.Bottom - (high > low ? (v - low) / (high - low) : .5f) * g.H); if (i > 0) Ui.Line(last, at, "#ffb13d", 1.5f); last = at; }
        }
        Ui.Layer = layer;
    }

    static Vector3[] world = new Vector3[512], flat = new Vector3[512];
    /// <summary>Turn everything into flat lines in pixels. draw receives them, x and y in pixels and the distance ahead.</summary>
    internal static void Flush(Action<Vector2, Vector2, Color, float> line, Action<Vector2, string, Color> label)
    {
        double now = Time.Now; strokes.RemoveAll(s => s.until > 0 && s.until < now); labels.RemoveAll(l => l.until > 0 && l.until < now);
        int n = strokes.Count * 2 + labels.Count;
        if (n == 0) return;
        if (world.Length < n) { world = new Vector3[n * 2]; flat = new Vector3[n * 2]; }
        var (eye, turn) = Camera.Eye; var ahead = Vector3.Transform(Vector3.UnitZ, turn);
        const float near = .05f;
        int k = 0;
        foreach (var s in strokes)
        {
            // Cut what lies behind the eye, or it would come out mirrored.
            var (a, b) = (s.a, s.b); float da = Vector3.Dot(a - eye, ahead) - near, db = Vector3.Dot(b - eye, ahead) - near;
            if (da < 0 && db > 0) a = Vector3.Lerp(a, b, -da / (db - da)); else if (db < 0 && da > 0) b = Vector3.Lerp(b, a, -db / (da - db));
            world[k++] = a; world[k++] = b;
        }
        foreach (var l in labels) world[k++] = l.at;
        fixed (Vector3* w = world) fixed (Vector3* f = flat) Native.ara_project(k, w, f);
        k = 0;
        foreach (var s in strokes) { var a = flat[k++]; var b = flat[k++]; if (a.Z > 0 && b.Z > 0) line(new(a.X, a.Y), new(b.X, b.Y), s.color, s.width); }
        foreach (var l in labels) { var p = flat[k++]; if (p.Z > near) label(new(p.X, p.Y), l.text, l.color); }
        strokes.RemoveAll(static s => s.until == 0); labels.RemoveAll(static l => l.until == 0);
    }
}
