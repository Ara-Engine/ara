namespace Ara;

public enum Air { Dust, Fireflies, Embers, Snow, Rain, Leaves }

/// <summary>Small things in the air of a 2D game, all over the picture, however far the camera goes. What glows lights what is near.</summary>
[Menu("2D", "sparkles")]
public sealed class Motes : FlatPart
{
    public Air Kind { get; set; } = Air.Dust;
    /// <summary>1 is usual, 2 twice as many.</summary>
    [Range(0, 5)] public float Amount { get; set; } = 1;
    /// <summary>Clear keeps the colour of its kind.</summary>
    public Color Color { get; set; } = Color.Clear;
    /// <summary>Metres per second, on top of what its kind does.</summary>
    public Vector2 Wind { get; set; }
    /// <summary>Only inside this area around the node. Zero fills the picture.</summary>
    public Vector2 Area { get; set; }
    /// <summary>Those at another distance move with the camera, like a Parallax.</summary>
    [Range(-1, 1)] public float Distance { get; set; }
    public Motes() => Order = -1; // right behind the ground, so nothing flies through earth

    // Nothing is stored: where each one is follows from its number and the time, so the picture is the same however it was reached.
    static float Hash(int i, int k) { uint h = (uint)(i * 374761393 + k * 668265263); h = (h ^ h >> 13) * 1274126177; return ((h ^ h >> 16) & 0xffffff) / 16777216f; }
    protected internal override void Show()
    {
        var area = Area != default ? Area : Flat.Size + new Vector2(2); var home = Area != default ? new Vector2(Position.X, Position.Y) + Shift : Flat.Eye; var slide = Area != default ? default : Flat.Eye * Distance;
        var (each, fall, sway, size, color, glow) = Kind switch
        {
            Air.Fireflies => (.10f, new Vector2(0, .05f), 1.6f, 1f, new Color(.85f, 1, .45f), 5f), Air.Embers => (.22f, new Vector2(.25f, 1.1f), .7f, 1f, new Color(1, .5f, .16f), 4f),
            Air.Snow => (.9f, new Vector2(-.5f, -1.3f), .5f, 1f, new Color(.95f, .97f, 1), 0f), Air.Rain => (1.6f, new Vector2(-2.5f, -17), 0f, 1f, new Color(.65f, .78f, .95f, .55f), 0f),
            Air.Leaves => (.08f, new Vector2(-1.4f, -.7f), 1.4f, 2f, new Color(.75f, .45f, .18f), 0f), _ => (.35f, new Vector2(.06f, .04f), .5f, 1f, new Color(1, .95f, .8f, .5f), 0f)
        };
        if (Color.A > 0) color = Color; fall += Wind; int n = Math.Min(3000, (int)(area.X * area.Y * each * Amount)); float one = 1 / Flat.PixelsPerMetre, t = Flat.Clock; int depth = (int)Depth + Order;
        for (int i = 0; i < n; ++i)
        {
            float a = Hash(i, 1), b = Hash(i, 2), c = Hash(i, 3), d = Hash(i, 4), pace = .6f + c * .8f, u = t * (.5f + d) + a * 40;
            var at = new Vector2(a * area.X, b * area.Y) + fall * (t * pace) + new Vector2(Noise.At(u * .5f, i * 1.7f), Noise.At(u * .5f, i * 1.7f + 50)) * sway + slide; var from = home - area / 2;
            at.X = from.X + Wrap(at.X - from.X, area.X); at.Y = from.Y + Wrap(at.Y - from.Y, area.Y); float life = 1, turn = 0; var box = new Vector2(one * size * (d > .8f ? 2 : 1));
            if (Kind == Air.Fireflies) { life = Maths.Clamp01(MathF.Sin(t * (.6f + c) + b * 30) * 2.2f); if (life <= 0) continue; Flat.Disc(at, .3f, color.Fade(.25f * life), Depth, Order - 1, .0001f, 3); }
            else if (Kind == Air.Embers) { life = .4f + .6f * MathF.Abs(MathF.Sin(u * 3)); if (Area != default) life *= Maths.Clamp01((from.Y + area.Y - at.Y) / area.Y * 1.6f); }
            else if (Kind == Air.Dust) life = .3f + .7f * Maths.Clamp01(.5f + Noise.At(u * .3f, i));
            else if (Kind == Air.Rain) { box = new(one * .7f, .5f * pace); turn = -MathF.Atan2(fall.X, -fall.Y) / Maths.Degrees * -1; }
            else if (Kind == Air.Leaves) box = new(one * size * MathF.Max(.4f, MathF.Abs(MathF.Cos(u * 2))), one * MathF.Max(1, size * MathF.Abs(MathF.Sin(u * 1.4f))));
            if (Area != default) life *= Maths.Clamp01((.5f - MathF.Abs((at.X - home.X) / area.X)) * 5) * Maths.Clamp01((.5f - MathF.Abs((at.Y - home.Y) / area.Y)) * 5);
            Flat.Box(at, box, color.Fade(life), (Depth)depth, 0, glow * life, glow > 0 ? 0 : 1, turn: turn);
        }
    }
    static float Wrap(float v, float size) => v - MathF.Floor(v / size) * size;
}

/// <summary>The short-lived bits of bursts: sparks, dust, splinters.</summary>
static class Flecks
{
    struct Fleck { public Vector2 at, speed; public float age, life, size, glow, gravity, drag; public Color color, end; public int depth; public bool soft; }
    static Fleck[] flecks = new Fleck[512]; static int count; static float last; static readonly Rng rng = new(77);
    public static void Clear() => count = 0;
    public static void Add(Vector2 at, Vector2 speed, float life, float size, Color color, Color end, float glow, float gravity, float drag, int depth, bool soft)
    {
        if (count == flecks.Length) { if (count >= 8192) return; Array.Resize(ref flecks, count * 2); }
        flecks[count++] = new() { at = at, speed = speed, life = life, size = size, color = color, end = end, glow = glow, gravity = gravity, drag = drag, depth = depth, soft = soft };
    }
    public static void Spray(Vector2 at, Color color, int n, float speed, float life, float glow, float size, Vector2 way, float spread, float gravity, float drag, Depth depth, bool soft, Color? end)
    {
        if (!Flat.Sees(at, 6)) return; float middle = way == default ? 0 : MathF.Atan2(way.Y, way.X), wide = way == default ? MathF.PI : spread * Maths.Degrees;
        for (int i = 0; i < n; ++i)
        {
            float a = middle + rng.Range(-wide, wide), v = speed * MathF.Sqrt(rng.Range(.08f, 1)); var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            Add(at + d * rng.Range(0, .15f), d * v, life * rng.Range(.5f, 1.2f), size * rng.Range(.7f, 1.3f), color, end ?? color.Fade(0), glow, gravity, drag, (int)depth, soft);
        }
    }
    public static void Show()
    {
        float dt = Math.Clamp(Flat.Clock - last, 0, .1f); last = Flat.Clock; float one = 1 / Flat.PixelsPerMetre;
        for (int i = 0; i < count; ++i)
        {
            ref var f = ref flecks[i]; f.age += dt; if (f.age >= f.life) { f = flecks[--count]; --i; continue; }
            f.speed.Y -= f.gravity * dt; f.speed *= MathF.Exp(-f.drag * dt); f.at += f.speed * dt; float t = f.age / f.life, k = 1 - t; var color = Color.Mix(f.color, f.end, t);
            if (f.soft) { Flat.Disc(f.at, f.size * one * (.6f + t), color.Fade(k), (Depth)f.depth, 0, f.glow * k, .8f, false); continue; }
            float side = MathF.Max(1, MathF.Round(f.size * MathF.Sqrt(k))) * one; Flat.Box(f.at, new(side), color, (Depth)f.depth, 0, f.glow * k, f.glow > 0 ? 0 : 1);
        }
    }
}
