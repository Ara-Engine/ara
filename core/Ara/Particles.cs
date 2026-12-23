namespace Ara;

/// <summary>Gas is for the baked sheets in engine/effects: smoke and fire that any light can shade.</summary>
public enum ParticleLook { Soft, Distort, Simple, Lit, Gas }

/// <summary>Thousands of small pictures simulated on the graphics card.</summary>
[Menu("Effects", "sparkles")]
public sealed unsafe class Particles : Component
{
    ulong id;
    public Material? Material { get; set { field = value; Changed(); } }
    public ParticleLook Look { get; set { field = value; Changed(); } }
    public int Max { get; set { field = value; Changed(); } } = 1000;
    /// <summary>Per second. 0 only emits with Burst.</summary>
    public float Rate { get; set { field = value; Changed(); } }
    public float Life { get; set { field = value; Changed(); } } = 1;
    [Range(0, 1)] public float LifeRandom { get; set { field = value; Changed(); } } = .4f;
    public float Size { get; set { field = value; Changed(); } } = .2f;
    /// <summary>Size at the end compared to the start.</summary>
    public float Grow { get; set { field = value; Changed(); } } = 1;
    /// <summary>Variation of size and direction.</summary>
    [Range(0, 1)] public float Random { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Speed along each axis of the node.</summary>
    public Vector3 Velocity { get; set { field = value; Changed(); } }
    /// <summary>Speed in every direction.</summary>
    public float Spread { get; set { field = value; Changed(); } }
    /// <summary>Angle at birth. 1 is any angle, 0 keeps every picture upright.</summary>
    [Range(0, 1)] public float Turn { get; set { field = value; Changed(); } } = 1;
    public float Spin { get; set { field = value; Changed(); } }
    /// <summary>Stretches along the movement, for sparks and rain.</summary>
    public float Streak { get; set { field = value; Changed(); } }
    public Vector3 Gravity { get; set { field = value; Changed(); } }
    /// <summary>1 never slows down, .9 stops quickly.</summary>
    [Range(.8f, 1)] public float Drag { get; set { field = value; Changed(); } } = 1;
    /// <summary>Fraction of life to fade in and to begin fading out.</summary>
    [Range(0, 1)] public float FadeIn { get; set { field = value; Changed(); } } = .05f;
    [Range(0, 1)] public float FadeOut { get; set { field = value; Changed(); } } = .5f;
    /// <summary>Bounce off what the camera sees.</summary>
    public bool Collide { get; set { field = value; Changed(); } }
    [Range(0, 1)] public float Bounce { get; set { field = value; Changed(); } } = .4f;
    public bool Sorted { get; set { field = value; Changed(); } }
    /// <summary>Emit anywhere inside the node's box (its scale is half the size) instead of from its centre.</summary>
    public bool Volume { get; set { field = value; Changed(); } }
    /// <summary>Frames of the picture as columns and rows, played once over the life unless Fps is set.</summary>
    public Vector2 Sheet { get; set { field = value; Changed(); } } = Vector2.One;
    /// <summary>Repeat the frames at this speed, every particle from another start.</summary>
    public float Fps { get; set { field = value; Changed(); } }
    protected internal override bool InEditor => true;

    public override void Start() { Make(); }
    AraEmitter Data => new()
    {
        max = Max, rate = running ? Rate : 0, life = Life, life_random = LifeRandom, size = Size, random = Random, stretch_x = Grow, stretch_y = 1, spin = Spin, motion_blur = Streak, mass = 1, drag = Drag, bounce = Bounce,
        fade_in = FadeIn, fade_out = FadeOut, velocity = Velocity, gravity = Gravity, normal_speed = Spread, shader = Math.Min(3, (int)Look), turn = Turn, frame_rate = Fps,
        flags = (Collide ? 1u : 0) | (Sorted ? 2u : 0) | (Volume ? 8u : 0) | (Sheet != Vector2.One ? 16u : 0) | (Look == ParticleLook.Gas ? 192u : 0), columns = (int)Sheet.X, rows = (int)Sheet.Y, frames = (int)(Sheet.X * Sheet.Y), material = Material?.Id ?? 0
    };
    // Hot air bends light, fire and sparks add their own: neither stands in anybody else's
    void Ready() { if (Material is not { } m) return; if (Look == ParticleLook.Distort || m.Blend == Blend.Add) m.NoShadow = true; _ = m.Ready; }
    void Make() { if (id != 0) return; Ready(); var d = Data; id = Native.ara_emitter_create(&d); Node.Follow(id); }
    protected override void Apply() { Make(); Ready(); var d = Data; Native.ara_emitter_set(id, &d); }
    protected override void Toggled(bool on) => Apply();
    public override void Stop() { if (id == 0) return; Node.Unfollow(id); Native.ara_remove(id); id = 0; }
    /// <summary>Emit some at once, here or somewhere else.</summary>
    public void Burst(int count, Vector3? at = null, Vector3? direction = null, Color? color = null, float size = 1)
    {
        if (id == 0) { Make(); started = true; }
        var m = Matrix4x4.CreateScale(size) * Matrix4x4.CreateFromQuaternion(direction is { } d ? Maths.Look(d) : Node.Rotation) * Matrix4x4.CreateTranslation(at ?? Position);
        Native.ara_emitter_burst(id, count, &m, (color ?? Color.White).Raw);
    }
}

/// <summary>A ribbon left behind by a moving node: sword swings, tyre smoke, light trails.</summary>
[Menu("Effects", "spline")]
public sealed unsafe class Trail : Component
{
    public float Width { get; set; } = .3f;
    public float Life { get; set; } = .6f;
    public Color Color { get; set; } = Color.White;
    public Color End { get; set; } = Color.Clear;
    public Texture? Map { get; set; }
    public bool Add { get; set; } = true;
    public bool Emitting { get; set; } = true;
    readonly List<(Vector3 at, double time)> points = [];
    /// <summary>Bright in the middle, nothing at the edges.</summary>
    static Texture Soft => field ??= Texture.Paint(4, 32, (_, v) => new(1, 1, 1, MathF.Pow(MathF.Sin(MathF.PI * v), 1.5f)));
    internal override void Teleported() => points.Clear();
    public override void LateFrame()
    {
        var p = Position;
        points.RemoveAll(x => Time.Now - x.time > Life);
        if (Emitting && (points.Count == 0 || Vector3.Distance(points[^1].at, p) > MathF.Max(.02f, Width * .2f))) points.Add((p, Time.Now));
        if (points.Count < 2) return;
        int n = Math.Min(points.Count, 500);
        var r = stackalloc AraRibbonPoint[n + 1]; var eye = Camera.Eye.at;
        Color Seen(Color c, Vector3 at) => c.Fade(Maths.Smooth(Width * 6, Width * 50, Vector3.Distance(at, eye))); // one that crosses the camera would fill the picture
        for (int i = 0; i < n; ++i)
        {
            var (at, time) = points[points.Count - n + i];
            float k = 1 - (float)(Time.Now - time) / Life;
            r[i] = new() { position = at, width = Width * k, color = Seen(Color.Mix(End, Color, k), at).Linear };
        }
        if (Emitting) r[n++] = new() { position = p, width = Width, color = Seen(Color, p).Linear };
        Native.ara_ribbon(r, n, (Map ?? Soft).Id, Add ? 1 : 0, .3f, new(1, 1, 0, 0));
    }
}

/// <summary>Falling snow around the camera, driven by the weather.</summary>
static class Snowfall
{
    static readonly Particles?[] all = new Particles?[Seats.Most];
    public static void Update() { for (int i = 0; i < Seats.Most; ++i) Update(ref all[i], i < Camera.Eyes.Count ? World.Weather.Snowfall : 0, i + 1); }
    static void Update(ref Particles? flakes, float amount, int seat)
    {
        if (flakes is { Alive: false }) flakes = null;
        if (amount <= 0 || !Camera.Seeing) { if (flakes != null) flakes.Rate = 0; return; }
        if (flakes == null)
        {
            var dot = Texture.Paint(32, 32, (u, v) => new(1, 1, 1, Maths.Smooth(.5f, .1f, new Vector2(u - .5f, v - .5f).Length())));
            var n = new Node("Snowfall");
            flakes = n.Add<Particles>(p =>
            {
                p.Material = new Material(Color.White) { Map = dot, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 16000; p.Volume = true; p.Life = 5; p.Size = .018f; p.Random = .8f; p.Spread = .5f;
                p.FadeIn = .1f; p.FadeOut = .85f; p.Collide = true; p.Bounce = 0;
            });
            n.LocalScale = new(16, 8, 16);
        }
        flakes.Rate = amount * 2800;
        flakes.Velocity = World.Weather.Wind * .5f - Vector3.UnitY * 1.6f;
        using var turn = Seats.As(Seats.Divided ? seat : 0); flakes.Node.LocalPosition = Camera.Eye.at + Vector3.UnitY * 4 + Vector3.Transform(Vector3.UnitZ, Camera.Eye.turn) * 6;
    }
}
