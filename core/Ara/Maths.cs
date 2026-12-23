using System.Globalization;
namespace Ara;

/// <summary>Curves for tweens and films. Step waits and jumps at the end. Smooth is InOut in a tween, and in a film it runs through its points without stopping. Custom is a curve drawn in a film.</summary>
public enum Ease { Linear, In, Out, InOut, Back, Elastic, Bounce, Step, Smooth, Custom }

public static class Maths
{
    public const float Degrees = MathF.PI / 180;
    public static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float Unlerp(float a, float b, float v) => a == b ? 0 : Clamp01((v - a) / (b - a));
    public static float Smooth(float a, float b, float v) { float t = Unlerp(a, b, v); return t * t * (3 - 2 * t); }
    public static float Remap(float v, float a, float b, float x, float y) => Lerp(x, y, Unlerp(a, b, v));
    /// <summary>Approach a target at a rate per second that does not depend on the frame rate.</summary>
    public static float Damp(float from, float to, float rate, float dt) => Lerp(from, to, 1 - MathF.Exp(-rate * dt));
    public static Vector3 Damp(Vector3 from, Vector3 to, float rate, float dt) => Vector3.Lerp(from, to, 1 - MathF.Exp(-rate * dt));
    public static Quaternion Damp(Quaternion from, Quaternion to, float rate, float dt) => Quaternion.Slerp(from, to, 1 - MathF.Exp(-rate * dt));
    public static float Toward(float from, float to, float step) => from < to ? MathF.Min(to, from + step) : MathF.Max(to, from - step);
    public static Vector3 Toward(Vector3 from, Vector3 to, float step) { var d = to - from; float l = d.Length(); return l <= step || l < 1e-9f ? to : from + d * (step / l); }
    /// <summary>The shortest signed difference between two angles in radians.</summary>
    public static float AngleDelta(float from, float to) { float d = (to - from) % MathF.Tau; return d > MathF.PI ? d - MathF.Tau : d < -MathF.PI ? d + MathF.Tau : d; }

    public static Vector3 Unit(this Vector3 v, Vector3 fallback = default) { float l = v.Length(); return l > 1e-7f ? v / l : fallback; }
    public static Vector2 Unit(this Vector2 v, Vector2 fallback = default) { float l = v.Length(); return l > 1e-7f ? v / l : fallback; }
    public static Vector3 Flat(this Vector3 v) => new(v.X, 0, v.Z);
    public static Vector3 WithY(this Vector3 v, float y) => new(v.X, y, v.Z);
    public static Vector2 XZ(this Vector3 v) => new(v.X, v.Z);
    public static Vector3 XYZ(this Vector4 v) => new(v.X, v.Y, v.Z);
    public static Vector3 ClampLength(this Vector3 v, float max) { float l = v.Length(); return l > max ? v * (max / l) : v; }
    public static Vector3 Across(this Vector3 v, Vector3 normal) => v - normal * Vector3.Dot(v, normal);

    /// <summary>Left-handed rotation that points +Z along a direction.</summary>
    public static Quaternion Look(Vector3 forward, Vector3? up = null)
    {
        var z = forward.Unit(Vector3.UnitZ);
        var x = Vector3.Cross(up ?? Vector3.UnitY, z);
        x = x.LengthSquared() < 1e-8f ? Vector3.Cross(MathF.Abs(z.Y) > .9f ? Vector3.UnitZ : Vector3.UnitY, z).Unit() : x.Unit();
        var y = Vector3.Cross(z, x);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }
    /// <summary>Rotation from pitch, yaw and roll in degrees. Positive pitch looks down, positive yaw turns right.</summary>
    public static Quaternion Angles(Vector3 degrees) => Quaternion.CreateFromYawPitchRoll(degrees.Y * Degrees, degrees.X * Degrees, degrees.Z * Degrees);
    public static Quaternion Angles(float pitch, float yaw, float roll = 0) => Angles(new Vector3(pitch, yaw, roll));
    /// <summary>The level direction at this many degrees from +Z towards +X.</summary>
    public static Vector3 Around(float degrees) => new(MathF.Sin(degrees * Degrees), 0, MathF.Cos(degrees * Degrees));
    public static Quaternion Yaw(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * Degrees);
    /// <summary>Where to aim so that a shot of this speed meets something that moves on as it does now. Give the target's velocity minus the shooter's when shots carry it along.</summary>
    public static Vector3 Lead(Vector3 from, Vector3 target, Vector3 velocity, float speed)
    {
        var d = target - from; float a = speed * speed - velocity.LengthSquared(), b = Vector3.Dot(d, velocity), c = d.LengthSquared(), t = a > 1e-3f ? (b + MathF.Sqrt(MathF.Max(0, b * b + a * c))) / a : MathF.Sqrt(c) / MathF.Max(1, speed);
        return target + velocity * t;
    }
    public static Quaternion Arc(Vector3 from, Vector3 to)
    {
        from = from.Unit(Vector3.UnitZ); to = to.Unit(Vector3.UnitZ);
        float d = Vector3.Dot(from, to);
        if (d < -.99999f) return Quaternion.CreateFromAxisAngle(MathF.Abs(from.Y) < .9f ? Vector3.UnitY : Vector3.UnitX, MathF.PI);
        var c = Vector3.Cross(from, to);
        return Quaternion.Normalize(new(c.X, c.Y, c.Z, 1 + d));
    }
    public static Vector3 ToAngles(this Quaternion q)
    {
        var m = Matrix4x4.CreateFromQuaternion(q);
        float pitch = MathF.Asin(Math.Clamp(-m.M32, -1, 1)), yaw, roll;
        if (MathF.Abs(m.M32) < .99999f) { yaw = MathF.Atan2(m.M31, m.M33); roll = MathF.Atan2(m.M12, m.M22); }
        else { yaw = MathF.Atan2(-m.M13, m.M11); roll = 0; }
        return new(pitch / Degrees, yaw / Degrees, roll / Degrees);
    }
    public static float At(this Ease e, float t) => e switch
    {
        Ease.In => t * t * t,
        Ease.Out => 1 - MathF.Pow(1 - t, 3),
        Ease.InOut or Ease.Smooth => t * t * (3 - 2 * t),
        Ease.Step => t >= 1 ? 1 : 0,
        Ease.Back => 1 + 2.70158f * MathF.Pow(t - 1, 3) + 1.70158f * MathF.Pow(t - 1, 2),
        Ease.Elastic => t is <= 0 or >= 1 ? t : MathF.Pow(2, -10 * t) * MathF.Sin((t * 10 - .75f) * MathF.Tau / 3) + 1,
        Ease.Bounce => 1 - MathF.Abs(MathF.Cos(t * MathF.PI * 2.5f)) * MathF.Pow(1 - t, 2),
        _ => t
    };
}

/// <summary>An sRGB colour with opacity, as designers and web tools write them. Values above 1 are allowed for light.</summary>
public readonly record struct Color(float R, float G, float B, float A = 1)
{
    public static readonly Color White = new(1, 1, 1), Black = new(0, 0, 0), Clear = new(0, 0, 0, 0), Gray = new(.5f, .5f, .5f);
    public static implicit operator Color(string hex) => Parse(hex);
    /// <summary>From "#rgb", "#rrggbb" or "#rrggbbaa". The text alone does the same wherever a colour is wanted.</summary>
    public Color(string hex) : this(0, 0, 0) => this = Parse(hex);
    /// <summary>Read "#rgb", "#rrggbb" or "#rrggbbaa".</summary>
    public static Color Parse(string text)
    {
        scoped var s = text.AsSpan().TrimStart('#'); Span<char> twice = stackalloc char[8];
        if (s.Length is 3 or 4) { for (int i = 0; i < s.Length; ++i) twice[i * 2] = twice[i * 2 + 1] = s[i]; s = twice[..(s.Length * 2)]; }
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.HexNumber, null, out uint v)) throw new FormatException($"'{text}' is not a colour like #ff8800");
        if (s.Length == 6) v = v << 8 | 255;
        return new((v >> 24) / 255f, (v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f);
    }
    /// <summary>A colour from its hue, 0 to 1 around the rainbow, its saturation and its brightness.</summary>
    public static Color Hsv(float hue, float saturation, float value, float alpha = 1)
    {
        float Channel(float n) { float k = (n + hue * 6) % 6; return value - value * saturation * Math.Clamp(MathF.Min(k, 4 - k), 0, 1); }
        return new(Channel(5), Channel(3), Channel(1), alpha);
    }
    public Color Fade(float a) => this with { A = A * a };
    public static Color operator *(Color c, float k) => new(c.R * k, c.G * k, c.B * k, c.A);
    public static Color Mix(Color a, Color b, float t) => new(Maths.Lerp(a.R, b.R, t), Maths.Lerp(a.G, b.G, t), Maths.Lerp(a.B, b.B, t), Maths.Lerp(a.A, b.A, t));
    static float Lin(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
    static float Gam(float c) => c <= .0031308f ? c * 12.92f : 1.055f * MathF.Pow(c, 1 / 2.4f) - .055f;
    public Vector4 Linear => new(Lin(R), Lin(G), Lin(B), A);
    public Vector3 Linear3 => new(Lin(R), Lin(G), Lin(B));
    public static Color FromLinear(Vector4 v) => new(Gam(v.X), Gam(v.Y), Gam(v.Z), v.W);
    internal Vector4 Raw => new(R, G, B, A);
    public uint Bytes { get { static uint B8(float v) => (uint)(Math.Clamp(v, 0, 1) * 255 + .5f); return B8(R) | B8(G) << 8 | B8(B) << 16 | B8(A) << 24; } }
    public override string ToString() => $"#{(int)(Math.Clamp(R, 0, 1) * 255 + .5f):x2}{(int)(Math.Clamp(G, 0, 1) * 255 + .5f):x2}{(int)(Math.Clamp(B, 0, 1) * 255 + .5f):x2}" + (A < 1 ? $"{(int)(Math.Clamp(A, 0, 1) * 255 + .5f):x2}" : "");
}

/// <summary>Random numbers that repeat exactly for the same seed. Use World-independent instances for generation.</summary>
public sealed class Rng(ulong seed)
{
    ulong state = seed * 0x9E3779B97F4A7C15 + 0x1234567;
    /// <summary>Shared game randomness. Pictures, films and tests get the same numbers every time, and so does the code that builds a world: use this and not System.Random.</summary>
    public static Rng Game { get; internal set; } = new(1);
    /// <summary>For what changes nothing in the game, such as which of three step sounds is heard.</summary>
    internal static readonly Rng Aside = new(2);
    public ulong Next()
    {
        ulong z = state += 0x9E3779B97F4A7C15;
        z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9;
        z = (z ^ z >> 27) * 0x94D049BB133111EB;
        return z ^ z >> 31;
    }
    public float Value => (Next() >> 40) / 16777216f;
    public float Range(float a, float b) => a + (b - a) * Value;
    /// <summary>A whole number from a up to but not including b.</summary>
    public int Range(int a, int b) => b <= a ? a : a + (int)(Next() % (ulong)(b - a));
    public bool Chance(float p) => Value < p;
    public T Pick<T>(IReadOnlyList<T> list) => list[Range(0, list.Count)];
    public Vector3 Direction { get { float y = Range(-1f, 1f), a = Range(0, MathF.Tau), r = MathF.Sqrt(1 - y * y); return new(r * MathF.Cos(a), y, r * MathF.Sin(a)); } }
    public Vector3 InSphere => Direction * MathF.Cbrt(Value);
    public Vector2 InCircle { get { float a = Range(0, MathF.Tau), r = MathF.Sqrt(Value); return new(r * MathF.Cos(a), r * MathF.Sin(a)); } }
    public Quaternion Rotation => Quaternion.Normalize(new(Direction * MathF.Sqrt(Value), Range(-1f, 1f)));
    public Quaternion Turn => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Range(0, MathF.Tau));
}

/// <summary>Smooth noise for terrain, placement and motion. All results are in -1..1.</summary>
public static class Noise
{
    static float Hash(int x, int y, int z, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 1274126177);
        h = (h ^ h >> 13) * 1274126177;
        return ((h ^ h >> 16) & 0xffffff) / 8388607.5f - 1;
    }
    static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);
    static float Grad(int x, int y, int seed, float dx, float dy)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
        h = (h ^ h >> 13) * 1274126177; h ^= h >> 16;
        float a = (h & 1023) * (MathF.Tau / 1024);
        return MathF.Cos(a) * dx + MathF.Sin(a) * dy;
    }
    public static float At(float x, float y, int seed = 0)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy, u = Fade(fx), v = Fade(fy);
        return 1.5f * Maths.Lerp(Maths.Lerp(Grad(ix, iy, seed, fx, fy), Grad(ix + 1, iy, seed, fx - 1, fy), u),
            Maths.Lerp(Grad(ix, iy + 1, seed, fx, fy - 1), Grad(ix + 1, iy + 1, seed, fx - 1, fy - 1), u), v);
    }
    public static float At(Vector3 p, int seed = 0)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z);
        float u = Fade(p.X - x), v = Fade(p.Y - y), w = Fade(p.Z - z);
        float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(Hash(x, y, z, seed), Hash(x + 1, y, z, seed), u), L(Hash(x, y + 1, z, seed), Hash(x + 1, y + 1, z, seed), u), v),
            L(L(Hash(x, y, z + 1, seed), Hash(x + 1, y, z + 1, seed), u), L(Hash(x, y + 1, z + 1, seed), Hash(x + 1, y + 1, z + 1, seed), u), v), w);
    }
    /// <summary>Several octaves on top of each other.</summary>
    public static float Fbm(float x, float y, int octaves = 5, float gain = .5f, int seed = 0)
    {
        float sum = 0, size = 1, total = 0;
        for (int i = 0; i < octaves; ++i) { sum += At(x, y, seed + i) * size; total += size; size *= gain; (x, y) = (x * 1.6f - y * 1.2f + 5.3f, x * 1.2f + y * 1.6f - 9.1f); }
        return sum / total;
    }
    /// <summary>Sharp crests and wide valleys, 0..1. For mountains.</summary>
    public static float Ridged(float x, float y, int octaves = 6, int seed = 0)
    {
        float sum = 0, size = .5f, weight = 1;
        for (int i = 0; i < octaves; ++i)
        {
            float n = 1 - MathF.Abs(At(x, y, seed + i)); n *= n * weight;
            weight = Math.Clamp(n * 2, 0, 1); sum += n * size; size *= .5f;
            (x, y) = (x * 1.6f - y * 1.2f + 5.3f, x * 1.2f + y * 1.6f - 9.1f);
        }
        return Math.Clamp(sum, 0, 1);
    }
}
