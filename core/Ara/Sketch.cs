namespace Ara;

/// <summary>
/// Lines and labels in the world for one frame: to see what your code thinks, and as guides in the editor.
/// They stay on top of everything, always equally thin.
/// </summary>
public static unsafe class Sketch
{
    struct Stroke { public Vector3 a, b; public Color color; public float width; }
    static readonly List<Stroke> strokes = [];
    static readonly List<(Vector3 at, string text, Color color)> labels = [];
    public static void Line(Vector3 a, Vector3 b, Color? color = null, float width = 1.5f) => strokes.Add(new() { a = a, b = b, color = color ?? Color.White, width = width });
    public static void Arrow(Vector3 a, Vector3 b, Color? color = null, float width = 1.5f)
    {
        Line(a, b, color, width);
        var d = b - a; float l = d.Length();
        if (l < 1e-4f) return;
        d /= l; var side = Vector3.Cross(d, MathF.Abs(d.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(); float h = MathF.Min(l * .3f, .4f);
        Line(b, b - d * h + side * h * .5f, color, width); Line(b, b - d * h - side * h * .5f, color, width);
    }
    public static void Path(IReadOnlyList<Vector3> points, Color? color = null, bool closed = false, float width = 1.5f)
    {
        for (int i = 1; i < points.Count; ++i) Line(points[i - 1], points[i], color, width);
        if (closed && points.Count > 2) Line(points[^1], points[0], color, width);
    }
    public static void Ring(Vector3 center, Vector3 axis, float radius, Color? color = null, float width = 1.5f)
    {
        axis = axis.Unit(Vector3.UnitY);
        var x = Vector3.Cross(axis, MathF.Abs(axis.Y) > .9f ? Vector3.UnitX : Vector3.UnitY).Unit(); var y = Vector3.Cross(axis, x);
        const int steps = 48;
        var last = center + x * radius;
        for (int i = 1; i <= steps; ++i) { float a = i * MathF.Tau / steps; var next = center + (x * MathF.Cos(a) + y * MathF.Sin(a)) * radius; Line(last, next, color, width); last = next; }
    }
    public static void Ball(Vector3 center, float radius, Color? color = null, float width = 1.5f) { Ring(center, Vector3.UnitX, radius, color, width); Ring(center, Vector3.UnitY, radius, color, width); Ring(center, Vector3.UnitZ, radius, color, width); }
    /// <summary>The edges of a box, placed by a matrix.</summary>
    public static void Box(Vector3 center, Vector3 size, Matrix4x4? place = null, Color? color = null, float width = 1.5f)
    {
        var m = place ?? Matrix4x4.Identity; var h = size / 2;
        Vector3 P(int i) => Vector3.Transform(center + new Vector3((i & 1) != 0 ? h.X : -h.X, (i & 2) != 0 ? h.Y : -h.Y, (i & 4) != 0 ? h.Z : -h.Z), m);
        for (int i = 0; i < 8; ++i) for (int axis = 1; axis < 8; axis <<= 1) if ((i & axis) == 0) Line(P(i), P(i | axis), color, width);
    }
    public static void Box(Bounds b, Color? color = null, float width = 1.5f) => Box(b.Center, b.Size, null, color, width);
    public static void Solid(Shape shape, Matrix4x4 place, Color? color = null, float width = 1.5f)
    {
        var m = Matrix4x4.CreateFromQuaternion(shape.rotation) * Matrix4x4.CreateTranslation(shape.offset) * place;
        Vector3 P(float x, float y, float z) => Vector3.Transform(new(x, y, z), m);
        var (x, y, z) = (Vector3.TransformNormal(Vector3.UnitX, m), Vector3.TransformNormal(Vector3.UnitY, m), Vector3.TransformNormal(Vector3.UnitZ, m));
        float k = x.Length();
        switch (shape.kind)
        {
            case 0: Box(default, shape.size, m, color, width); break;
            case 1: Ring(m.Translation, x, shape.size.X * k, color, width); Ring(m.Translation, y, shape.size.X * k, color, width); Ring(m.Translation, z, shape.size.X * k, color, width); break;
            case 2 or 3:
                float r = shape.size.X, h = shape.size.Y / 2 - (shape.kind == 2 ? r : 0);
                Ring(P(0, h, 0), y, r * k, color, width); Ring(P(0, -h, 0), y, r * k, color, width);
                Line(P(r, h, 0), P(r, -h, 0), color, width); Line(P(-r, h, 0), P(-r, -h, 0), color, width); Line(P(0, h, r), P(0, -h, r), color, width); Line(P(0, h, -r), P(0, -h, -r), color, width);
                if (shape.kind == 2) { Ring(P(0, h, 0), x, r * k, color, width); Ring(P(0, h, 0), z, r * k, color, width); Ring(P(0, -h, 0), x, r * k, color, width); Ring(P(0, -h, 0), z, r * k, color, width); }
                break;
            default: if (shape.mesh is { } mesh) Box(mesh.Bounds.Center, mesh.Bounds.Size, m, color, width); break;
        }
    }
    public static void Text(Vector3 at, string text, Color? color = null) => labels.Add((at, text, color ?? Color.White));

    static Vector3[] world = new Vector3[512], flat = new Vector3[512];
    /// <summary>Turn everything into flat lines in pixels. draw receives them, x and y in pixels and the distance ahead.</summary>
    internal static void Flush(Action<Vector2, Vector2, Color, float> line, Action<Vector2, string, Color> label)
    {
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
        strokes.Clear(); labels.Clear();
    }
}
