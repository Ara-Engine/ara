namespace Ara;

/// <summary>A solid shape for digging and filling: ball, box, capsule, tunnel along a path, or any function that gives distances.</summary>
public sealed partial class Form
{
    internal enum Is : byte { Ball, Box, Capsule, Tunnel, Cone, Own }
    internal Is kind; internal Vector3[] points = []; internal float radius; internal Vector3 size; internal Quaternion turn = Quaternion.Identity;
    internal float rough, grain = 3; internal int seed;
    Func<Vector3, float>? own;
    /// <summary>The box around it.</summary>
    public Bounds Bounds { get; internal set; }

    /// <summary>A ball.</summary>
    public static Form Ball(Vector3 at, float radius) => new Form { kind = Is.Ball, points = [at], radius = radius }.Measured();
    /// <summary>size is the whole box, round softens its edges.</summary>
    public static Form Box(Vector3 at, Vector3 size, Quaternion? turn = null, float round = 0) => new Form { kind = Is.Box, points = [at], size = size, turn = turn ?? Quaternion.Identity, radius = round }.Measured();
    /// <summary>Everything within the radius of a straight line.</summary>
    public static Form Capsule(Vector3 from, Vector3 to, float radius) => new Form { kind = Is.Capsule, points = [from, to], radius = radius }.Measured();
    /// <summary>A round pillar that is as thick as a at one end and as b at the other: a stalagmite, a heap.</summary>
    public static Form Cone(Vector3 from, Vector3 to, float a, float b) => new Form { kind = Is.Cone, points = [from, to], radius = MathF.Max(a, b), size = new(a, b, 0) }.Measured();
    /// <summary>Everything within the radius of a path. floor cuts it off this far below the path, so that one can walk in it: 0 leaves it round.</summary>
    public static Form Tunnel(IReadOnlyList<Vector3> path, float radius, float floor = 0) => new Form { kind = Is.Tunnel, points = [.. path], radius = radius, size = new(floor, 0, 0) }.Measured();
    /// <summary>Any shape: your function gets a point and returns how far outside it lies in metres, less than 0 inside. bounds must hold all of it.</summary>
    public static Form Of(Bounds bounds, Func<Vector3, float> distance) => new() { kind = Is.Own, own = distance, Bounds = bounds };
    /// <summary>The same with an uneven surface: metres is how far it goes in and out, size how wide its bumps are.</summary>
    public Form Rough(float metres, float size = 3, int seed = 1)
    {
        var f = (Form)MemberwiseClone(); f.rough = metres; f.grain = MathF.Max(.01f, size); f.seed = seed;
        f.Bounds = new(Bounds.Min - new Vector3(metres), Bounds.Max + new Vector3(metres)); return f;
    }
    /// <summary>The same shape somewhere else.</summary>
    public Form Moved(Vector3 by)
    {
        if (by == default) return this; var f = (Form)MemberwiseClone(); f.points = [.. points.Select(p => p + by)]; f.shift = shift + by;
        if (own is { } d) f.own = p => d(p - by); f.Bounds = new(Bounds.Min + by, Bounds.Max + by); return f;
    }
    /// <summary>The same shape seen from another space, for ground that is turned or moves.</summary>
    internal Form Seen(Matrix4x4 inward)
    {
        if (inward.IsIdentity) return this; Matrix4x4.Decompose(inward, out var by, out var back, out _); var f = (Form)MemberwiseClone(); f.points = [.. points.Select(p => Vector3.Transform(p, inward))];
        f.radius *= by.X; f.size *= by.X; f.rough *= by.X; f.grain *= by.X; f.turn = Quaternion.Normalize(back * turn); f.shift = default; if (kind != Is.Own) return f.Measured();
        Matrix4x4.Invert(inward, out var outward); var d = own!; f.own = p => d(Vector3.Transform(p, outward)) * by.X; f.Bounds = Bounds.Moved(inward); return f;
    }
    Vector3 shift; // the bumps stay with the shape
    internal Form Measured()
    {
        Vector3 a = points[0], b = a; foreach (var p in points) { a = Vector3.Min(a, p); b = Vector3.Max(b, p); }
        var wide = new Vector3(radius);
        if (kind == Is.Box) { var m = Matrix4x4.CreateFromQuaternion(turn); wide = (Vector3.Abs(new(m.M11, m.M12, m.M13)) * size.X + Vector3.Abs(new(m.M21, m.M22, m.M23)) * size.Y + Vector3.Abs(new(m.M31, m.M32, m.M33)) * size.Z) / 2; }
        wide += new Vector3(rough); Bounds = new(a - wide, b + wide); return this;
    }
    /// <summary>Metres from the surface, less than 0 inside.</summary>
    public float Distance(Vector3 p)
    {
        float d;
        switch (kind)
        {
            case Is.Ball: d = Vector3.Distance(p, points[0]) - radius; break;
            case Is.Box:
                var q = Vector3.Abs(Vector3.Transform(p - points[0], Quaternion.Conjugate(turn))) - size / 2 + new Vector3(radius);
                d = Vector3.Max(q, Vector3.Zero).Length() + MathF.Min(0, MathF.Max(q.X, MathF.Max(q.Y, q.Z))) - radius; break;
            case Is.Cone:
                Vector3 axis = points[1] - points[0]; float along = Maths.Clamp01(Vector3.Dot(p - points[0], axis) / MathF.Max(axis.LengthSquared(), 1e-9f));
                d = Vector3.Distance(p, points[0] + axis * along) - Maths.Lerp(size.X, size.Y, along); break;
            case Is.Own: d = own!(p); break;
            default:
                float best = float.MaxValue, level = 0;
                for (int i = 0; i + 1 < points.Length || i == 0; ++i)
                {
                    Vector3 a = points[i], ab = points[Math.Min(i + 1, points.Length - 1)] - a; float t = Maths.Clamp01(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-9f));
                    float far = Vector3.DistanceSquared(p, a + ab * t); if (far < best) { best = far; level = a.Y + ab.Y * t; }
                }
                d = MathF.Sqrt(best) - radius; if (size.X > 0) d = MathF.Max(d, level - size.X - p.Y); break;
        }
        // Two sizes of bumps, and only where it matters
        if (rough > 0 && d < rough + 4) d += (Noise.At((p - shift) / grain, seed) + Noise.At((p - shift) / (grain * .37f), seed + 7) * .4f) * rough * .75f;
        return d;
    }
}

/// <summary>What ground is made of. Soil and rock come by themselves, your own kinds run through them as veins: give a Terrain or a Volume some in Ores.</summary>
public sealed class Earth
{
    public string Name { get; set; } = "";
    public Color Color { get; set; } = "#8a8a8a";
    /// <summary>The part of the ground between From and To that it fills, 0 to 1. 0 keeps it out of the ground, for what only Fill puts there.</summary>
    [Range(0, 1)] public float Share { get; set; } = .04f;
    /// <summary>Metres below the untouched surface where it begins.</summary>
    public float From { get; set; } = 2;
    /// <summary>Metres below the untouched surface where it ends.</summary>
    public float To { get; set; } = 1000;
    /// <summary>Metres from one vein to the next.</summary>
    public float Size { get; set; } = 7;
    /// <summary>How metallic it shines.</summary>
    [Range(0, 1)] public float Metal { get; set; }
    /// <summary>Brightness of its own light.</summary>
    [Range(0, 20)] public float Glow { get; set; }
    /// <summary>What it sounds like.</summary>
    public Stuff Stuff { get; set; } = Stuff.Stone;
    public static readonly Earth Soil = new() { Name = "Soil", Color = "#6b5138", Stuff = Stuff.Dirt };
    public static readonly Earth Rock = new() { Name = "Rock", Color = "#77736c" };
}

/// <summary>What digging brought out, or filling used up, in cubic metres.</summary>
public readonly struct Haul
{
    internal readonly float[]? parts; internal readonly List<Earth>? own;
    internal Haul(float[] parts, List<Earth> own) { this.parts = parts; this.own = own; }
    /// <summary>All of it together.</summary>
    public float Total => parts?.Sum() ?? 0;
    /// <summary>How much of one kind.</summary>
    public float this[Earth of] { get { if (parts == null) return 0; int i = of == Earth.Soil ? 0 : of == Earth.Rock ? 1 : 2; if (i == 2) { int at = own!.IndexOf(of); if (at < 0) return 0; i += at; } return i < parts.Length ? parts[i] : 0; } }
    /// <summary>The kind there is most of.</summary>
    public Earth Most { get { int best = 0; if (parts != null) for (int i = 1; i < parts.Length; ++i) if (parts[i] > parts[best]) best = i; return best == 0 ? Earth.Soil : best == 1 ? Earth.Rock : own![best - 2]; } }
}
