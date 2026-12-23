namespace Ara;

/// <summary>The camera of a 2D game. It follows something softly, stays inside the Room or the map, and keeps pixel art free of shimmer. What the world looks like as a whole is set here too.</summary>
[Menu("2D", "video")]
public sealed class FlatCamera : Component
{
    /// <summary>Metres to see from top to bottom. With PixelPerfect it takes the nearest size at which the pixels come out even.</summary>
    [Range(3, 60)] public float Height { get; set; } = 11.25f;
    /// <summary>Pixels of the art per metre. Up to 48 is pixel art, more is smooth art.</summary>
    public float PixelsPerMetre { get; set; } = Flat.PixelsPerMetre;
    /// <summary>Every pixel of the art covers a whole number of screen pixels. Things still move by single screen pixels, so motion stays smooth.</summary>
    public bool PixelPerfect { get; set; } = true;
    /// <summary>Draw at the size of the art and enlarge that, so turned pictures and light have big pixels too, as on an old console.</summary>
    public bool Retro { get; set; }

    [Section("Follow")] public Node? Target { get; set; }
    /// <summary>Metres from the target to the middle of the picture.</summary>
    public Vector2 Offset { get; set; } = new(0, 1.2f);
    /// <summary>The target can move this far within the picture before the camera moves.</summary>
    public Vector2 DeadZone { get; set; } = new(1, 2);
    /// <summary>Metres that the camera looks ahead of a moving target.</summary>
    public float LookAhead { get; set; } = 1.8f;
    /// <summary>Seconds that the camera is behind.</summary>
    [Range(0, 1)] public float Lag { get; set; } = .16f;
    /// <summary>Show nothing outside of the Room that the target is in, or of the map when there are no rooms.</summary>
    public bool Inside { get; set; } = true;

    /// <summary>Light that is everywhere. Null is full daylight as long as there are no lamps, and a blue dusk with them.</summary>
    [Section("Light")] public Color? Ambient { get; set; }
    /// <summary>Metres that light gets into solid ground. Its edges are lit and its inside is dark.</summary>
    [Range(.02f, 4)] public float Skin { get; set; } = .45f;
    /// <summary>How much light lit ground gives back, and glowing things give at all.</summary>
    [Range(0, 2)] public float Bounce { get; set; } = .7f;
    /// <summary>How much the relief of pictures shows in the light.</summary>
    [Range(0, 2)] public float Relief { get; set; } = 1;
    /// <summary>Light in this many steps, for an older look. 0 is smooth.</summary>
    [Range(0, 16)] public int Bands { get; set; }

    /// <summary>Colours behind everything, at the top and at the bottom of the picture.</summary>
    [Section("Backdrop")] public Color Top { get; set; } = "#1b2036";
    public Color Bottom { get; set; } = "#3a3350";
    /// <summary>Darker corners.</summary>
    [Range(0, 1)] public float Vignette { get; set; } = .25f;

    Vector2 at, speed, aim; float ahead, run; bool placed; Room? room; Vector2 lastTarget; float grounded;
    /// <summary>The room that the target is in.</summary>
    [Hide] public Room? Room => room;
    protected internal override bool InEditor => true;
    public override void Start() { Need<Camera>(); at = new(Position.X, Position.Y); if (Target != null) Jump(); }
    internal override void Teleported() { at = new(Position.X, Position.Y); speed = default; }
    /// <summary>Be at the target at once, for a new level or after a door.</summary>
    public void Jump() { if (Target is not { Alive: true } t) return; aim = new(t.Position.X, t.Position.Y); lastTarget = aim; ahead = run = 0; room = Room.Around(aim, room); at = Limit(aim + Offset); speed = default; Get<Camera>()?.Cut(); placed = true; Node.Teleport(new(at, -10)); }

    Vector2 Limit(Vector2 want)
    {
        if (!Inside) return want; Vector2 low, high;
        if (room != null) (low, high) = room.Span; else if (Tilemap.Span is { } map) (low, high) = map; else return want;
        var half = Flat.Shape(Height, PixelPerfect ? PixelsPerMetre : 0) / 2;
        float Axis(float v, float a, float b, float h) => b - a <= h * 2 ? (a + b) / 2 : Math.Clamp(v, a + h, b - h);
        // Seen from the side, a low place has its ground at the bottom of the picture and sky above.
        return new(Axis(want.X, low.X, high.X, half.X), high.Y - low.Y < half.Y * 2 && Target?.Get<Platformer>() != null ? low.Y + half.Y : Axis(want.Y, low.Y, high.Y, half.Y));
    }
    // Between ticks the node is blended like everything that moves, so the camera and what it follows never jitter against each other.
    public override void LateTick()
    {
        if (Target is not { Alive: true } t) return; if (!placed) { Jump(); return; }
        var to = new Vector2(t.Position.X, t.Position.Y); var walk = t.Get<Platformer>();
        if ((to - lastTarget).Length() > 6) { lastTarget = to; if (Room.Around(to, room) == room) { Jump(); return; } }
        float move = (to.X - lastTarget.X) / Time.Delta; lastTarget = to; var free = DeadZone / 2; float up = walk != null ? MathF.Max(free.Y, walk.JumpHeight + .2f) : free.Y;
        aim.X = Math.Clamp(aim.X, to.X - free.X, to.X + free.X);
        // Jumping on the spot does not move the picture. Landing somewhere else does, softly.
        grounded = walk == null ? 1 : walk.Grounded || walk.Wall != 0 ? MathF.Min(1, grounded + Time.Delta * 5) : 0;
        aim.Y = Math.Clamp(aim.Y, to.Y - up, to.Y + (walk is { Velocity.Y: < -6 } ? 0 : free.Y)); if (grounded > 0) aim.Y = Maths.Lerp(aim.Y, to.Y, grounded * .12f);
        // What the free space and the lag take away comes on top, so that it is really that far ahead.
        ahead = Maths.Damp(ahead, LookAhead <= 0 ? 0 : MathF.Abs(move) > .8f ? MathF.Sign(move) * (LookAhead + free.X) : ahead * .98f, 2.2f, Time.Delta); run = Maths.Damp(run, LookAhead <= 0 ? 0 : move * Lag, 4, Time.Delta);
        room = Room.Around(to, room); var goal = Limit(aim + Offset + new Vector2(ahead + run, 0));
        if (Lag <= 0) at = goal;
        else
        {
            // A spring without overshoot
            float w = 2 / Lag, dt = Time.Delta, x = w * dt, k = 1 / (1 + x + .48f * x * x + .235f * x * x * x); var off = at - goal; var pull = (speed + off * w) * dt; speed = (speed - pull * w) * k; at = goal + (off + pull) * k;
        }
        Node.Position = new(at, Position.Z);
    }
    internal void Send(float shake, float dt, bool cut)
    {
        var eye = new Vector2(Position.X, Position.Y);
        if (shake > .001f) { float t = (float)Time.Now * 22, k = shake * shake * .55f; eye += new Vector2(Noise.At(t, 0, 4), Noise.At(t, 0, 5)) * k; }
        Flat.Send(eye, Height, this, PixelPerfect, cut);
    }
    public override void Guide() => Sketch.Box(new(Position.X, Position.Y, 0), new(Height * 16 / 9, Height, 0), null, "#ffd27a");
}

/// <summary>An area that the camera stays in while its target is there. Its node is the middle.</summary>
[Menu("2D", "square-dashed")]
public sealed class Room : Component
{
    static readonly List<Room> all = [];
    public Vector2 Size { get; set; } = new(20, 11.25f);
    /// <summary>The target of the camera came in.</summary>
    public event Action? Entered;
    protected internal override bool InEditor => true;
    public override void Start() => all.Add(this);
    public override void Stop() => all.Remove(this);
    internal (Vector2 low, Vector2 high) Span { get { var c = new Vector2(Position.X, Position.Y); return (c - Size / 2, c + Size / 2); } }
    public bool Holds(Vector2 at) { var (a, b) = Span; return at.X >= a.X && at.Y >= a.Y && at.X <= b.X && at.Y <= b.Y; }
    /// <summary>The room around a point. Where rooms overlap, and just outside of all, the last one stays.</summary>
    internal static Room? Around(Vector2 at, Room? now)
    {
        if (now is { running: true } && now.Holds(at)) return now; foreach (var r in all) if (r.running && r.Holds(at)) { r.Entered?.Invoke(); return r; }
        return now is { running: true } ? now : null;
    }
    public override void Guide() => Sketch.Box(new(Position.X, Position.Y, 0), new(Size, 0), null, "#7ad0ff");
}
