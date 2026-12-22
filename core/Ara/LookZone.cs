namespace Ara;

/// <summary>A place that looks different: the picture changes as the camera comes in and changes back as it leaves. What is left empty stays as it is outside.
/// <code>World.Spawn&lt;LookZone&gt;(cellar, z => { z.Size = new(12, 4, 9); z.Exposure = 1.6f; z.Warmth = -.3f; z.Fog = .03f; });</code></summary>
[Menu("World", "eye")]
public sealed class LookZone : Area
{
    /// <summary>Instead of World.Picture.Exposure.</summary>
    [Section("Exposure and colour")] [Range(.1f, 8)] public float? Exposure { get; set; }
    /// <summary>How bright the eye wants the picture to be when it adapts.</summary>
    [Range(.02f, .5f)] public float? AutoKey { get; set; }
    [Range(-.3f, .3f)] public float? Brightness { get; set; }
    [Range(.5f, 1.6f)] public float? Contrast { get; set; }
    [Range(0, 2)] public float? Saturation { get; set; }
    /// <summary>Colder below 0, warmer above.</summary>
    [Range(-1, 1)] public float? Warmth { get; set; }
    /// <summary>Multiplies the picture, white for none.</summary>
    public Color? Tint { get; set; }
    /// <summary>Moves the dark parts towards a colour, grey for none.</summary>
    public Color? DarkTint { get; set; }
    /// <summary>Moves the bright parts towards a colour, grey for none.</summary>
    public Color? LightTint { get; set; }
    /// <summary>256 x 16 colour lookup strip.</summary>
    public Texture? Grade { get; set; }
    [Section("Lens")] [Range(0, 3)] public float? Bloom { get; set; }
    [Range(0, 1)] public float? Sharpen { get; set; }
    [Range(0, 10)] public float? Aberration { get; set; }
    [Range(0, 1)] public float? MotionBlur { get; set; }
    [Range(0, 1)] public float? ShaftStrength { get; set; }
    /// <summary>How thick it is, .02 for a misty morning.</summary>
    [Section("Fog and haze")] [Range(0, .3f)] public float? Fog { get; set; }
    public float? FogStart { get; set; }
    public Color? FogColor { get; set; }
    [Range(0, 10)] public float? Haze { get; set; }
    /// <summary>Light from everywhere, for places that are too dark to play in.</summary>
    public Color? Ambient { get; set; }

    static readonly List<LookZone> all = []; float share;
    protected internal override bool InEditor => true;
    public override void Start() => all.Add(this);
    public override void Stop() => all.Remove(this);
    /// <summary>How much of it one sees right now.</summary>
    [Hide] public float Share => share;

    static bool any;
    internal static void Look(Vector3 eye)
    {
        any = false; if (all.Count == 0) return;
        all.Sort(static (a, b) => a.Priority.CompareTo(b.Priority)); // the highest has the last word
        foreach (var z in all) { z.share = z.Enabled ? z.At(eye) : 0; any |= z.share > 0; }
    }
    static void To(ref float v, float? to, float w) { if (to is { } t) v = Maths.Lerp(v, t, w); }
    static void To(ref Vector3 v, Color? to, float w) { if (to is { } t) v = Vector3.Lerp(v, t.Linear3, w); }
    internal static void Alter(ref AraPicture p)
    {
        if (any) foreach (var z in all)
        {
            float w = z.share; if (w <= 0) continue;
            if (z.Exposure is { } e) p.exposure = MathF.Exp(Maths.Lerp(MathF.Log(MathF.Max(.001f, p.exposure)), MathF.Log(MathF.Max(.001f, e * World.DayExposure)), w));
            To(ref p.exposure_key, z.AutoKey, w); To(ref p.brightness, z.Brightness, w); To(ref p.contrast, z.Contrast, w); To(ref p.saturation, z.Saturation, w);
            To(ref p.bloom, z.Bloom, w); To(ref p.sharpen, z.Sharpen, w); To(ref p.aberration, z.Aberration, w); To(ref p.motion_blur, z.MotionBlur, w); To(ref p.shafts_strength, z.ShaftStrength, w);
        }
    }
    internal static void Alter(ref AraWeather a)
    {
        if (any) foreach (var z in all)
        {
            float w = z.share; if (w <= 0) continue;
            To(ref a.ambient, z.Ambient, w); To(ref a.haze, z.Haze, w); To(ref a.fog_start, z.FogStart, w); To(ref a.fog_density, z.Fog, w);
            if (z.FogColor == null) continue;
            if (a.fog_tinted <= 0) a.fog_color = z.FogColor.Value.Linear3; else To(ref a.fog_color, z.FogColor, w);
            a.fog_tinted = Maths.Lerp(a.fog_tinted, 1, w);
        }
    }

    // ---- colours: everything that turns one colour into another is baked into a small cube
    const int Side = 32; static readonly uint[] cube = new uint[Side * Side * Side]; static readonly Dictionary<Texture, byte[]?> strips = []; static readonly List<(byte[] strip, float w)> stack = []; static int sent;
    static byte[]? Strip(Texture? t)
    {
        if (t?.Source is not { } path) return null; if (strips.TryGetValue(t, out var known)) return known;
        var data = new byte[256 * 16 * 4]; int wide, high; bool fits;
        unsafe { fixed (byte* d = data) fits = Native.ara_image(Assets.Full(path), null, &wide, &high) != 0 && wide == 256 && high == 16 && Native.ara_image(Assets.Full(path), d, &wide, &high) != 0; }
        if (!fits) Log.Error($"{path} is no colour strip of 256 x 16"); return strips[t] = fits ? data : null;
    }
    internal static unsafe void Colours(Texture? grade)
    {
        var p = World.Picture; float warm = p.Warmth; Vector3 tint = p.Tint.Linear3, dark = Raw(p.DarkTint), light = Raw(p.LightTint); stack.Clear(); if (Strip(grade) is { } own) stack.Add((own, 1));
        if (any) foreach (var z in all)
        {
            float w = MathF.Round(z.share * 64) / 64; if (w <= 0) continue;
            To(ref warm, z.Warmth, w); To(ref tint, z.Tint, w); if (z.DarkTint is { } s) dark = Vector3.Lerp(dark, Raw(s), w); if (z.LightTint is { } l) light = Vector3.Lerp(light, Raw(l), w); if (Strip(z.Grade) is { } strip) stack.Add((strip, w));
        }
        bool plain = stack.Count == 0 && warm == 0 && tint == Vector3.One && dark == default && light == default; int key = 0;
        if (!plain) { var h = new HashCode(); h.Add(warm); h.Add(tint); h.Add(dark); h.Add(light); foreach (var (s, w) in stack) { h.Add(s); h.Add(w); } key = h.ToHashCode(); if (key == 0) key = 1; }
        if (key == sent) return; sent = key;
        if (plain) { Native.ara_grade(null, 0); return; }
        var gain = new Vector3(1 + .32f * warm, 1 + .02f * warm, 1 - .34f * warm); gain /= Vector3.Dot(gain, Eye); gain *= tint;
        for (int b = 0, n = 0; b < Side; ++b) for (int g = 0; g < Side; ++g) for (int r = 0; r < Side; ++r, ++n)
        {
            var c = new Vector3(r, g, b) / (Side - 1); foreach (var (s, w) in stack) c = Vector3.Lerp(c, From(s, c), w);
            c = Display(Vector3.Min(Linear(c) * gain, Vector3.One)); float k = Vector3.Dot(c, Eye); c += dark * ((1 - k) * (1 - k) * .3f) + light * (k * k * .3f);
            c = Vector3.Clamp(c, default, Vector3.One) * 1023; cube[n] = (uint)(c.X + .5f) | (uint)(c.Y + .5f) << 10 | (uint)(c.Z + .5f) << 20 | 3u << 30;
        }
        fixed (uint* d = cube) Native.ara_grade(d, Side);
    }
    static readonly Vector3 Eye = new(.2126f, .7152f, .0722f);
    static Vector3 Raw(Color c) => (new Vector3(c.R, c.G, c.B) - new Vector3(.5f)) * 2;
    static Vector3 Linear(Vector3 c) => new(MathF.Pow(c.X, 2.2f), MathF.Pow(c.Y, 2.2f), MathF.Pow(c.Z, 2.2f));
    static Vector3 Display(Vector3 c) => new(MathF.Pow(c.X, 1 / 2.2f), MathF.Pow(c.Y, 1 / 2.2f), MathF.Pow(c.Z, 1 / 2.2f));
    // Sixteen squares side by side, one for each blue, red to the right and green down
    static Vector3 From(byte[] s, Vector3 c)
    {
        float r = c.X * 15, g = c.Y * 15, b = c.Z * 15; int r0 = Math.Min(14, (int)r), g0 = Math.Min(14, (int)g), b0 = Math.Min(14, (int)b); r -= r0; g -= g0; b -= b0; Vector3 sum = default;
        for (int i = 0; i < 8; ++i)
        {
            int x = r0 + (i & 1), y = g0 + (i >> 1 & 1), z = b0 + (i >> 2), at = (y * 256 + z * 16 + x) * 4; float w = ((i & 1) != 0 ? r : 1 - r) * ((i & 2) != 0 ? g : 1 - g) * ((i & 4) != 0 ? b : 1 - b);
            sum += new Vector3(s[at], s[at + 1], s[at + 2]) * (w / 255);
        }
        return sum;
    }
}
