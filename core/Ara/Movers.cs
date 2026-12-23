namespace Ara;

/// <summary>All the water there is: the sea of World.Weather, every River, Lake and Liquid.</summary>
public static unsafe class Water
{
    public static bool Any => World.Weather.Ocean || River.All.Count > 0 || Lake.All.Count > 0 || Liquid.All.Count > 0;
    /// <summary>Which way and how fast the water moves at a place, in m/s. Zero in still water.</summary>
    public static Vector3 Flow(float x, float z) { foreach (var r in River.All) if (r.At(x, z) is { } w) return w.flow; foreach (var l in Liquid.All) if (l.At(x, z) is { } w) return w.flow; return default; }
    // Rivers and lakes lie above the sea or run into it.
    static float Fresh(float x, float z, float y = float.NaN)
    {
        float top = -1e9f;
        foreach (var r in River.All) if (r.At(x, z) is { } w) top = MathF.Max(top, w.height);
        foreach (var l in Lake.All) if (l.At(x, z) is { } h) top = MathF.Max(top, h);
        foreach (var l in Liquid.All) if (l.At(x, z) is { } w && !(w.bottom > y + .5f)) top = MathF.Max(top, w.height); // not what is in a tank above one's head
        return top > -1e9f && World.Weather.Ocean ? MathF.Max(top, World.Weather.SeaLevel) : top;
    }
    /// <summary>Height of the water at a place, waves included. Below everything where there is none.</summary>
    public static float Height(float x, float z)
    {
        float fresh = Fresh(x, z); if (fresh > -1e9f || !World.Weather.Ocean) return fresh;
        Vector3 at = new(x, World.Weather.SeaLevel, z), top; return Native.ara_ocean_height(1, &at, &top) != 0 ? top.Y : World.Weather.SeaLevel;
    }
    /// <summary>Metres of water above a point, 0 when it is dry. Cheap for points high above the sea.</summary>
    public static float Over(Vector3 at)
    {
        if (!Any) return 0;
        bool sea = World.Weather.Ocean && at.Y < World.Weather.SeaLevel + World.Weather.WaveHeight * 1.5f;
        return MathF.Max(0, (sea ? Height(at.X, at.Z) : Fresh(at.X, at.Z, at.Y)) - at.Y);
    }
    // The ground at the edge of the nearest water is wet, and light dances on its bed.
    internal static void Send()
    {
        var eye = Ara.Camera.Eye.at; Lake? near = null; float best = World.Weather.Ocean ? 60 : 400;
        foreach (var l in Lake.All) if (-l.Inside(eye.X, eye.Z) is var far && far < best) { best = far; near = l; }
        if (near == null && !World.Weather.Ocean) { Native.ara_shallows(null); return; }
        float turn = near?.Node.Angles.Y * Maths.Degrees ?? 0; var row = stackalloc Vector4[2];
        row[0] = near != null ? new(near.Position.Y, near.Waves, MathF.Sin(turn), MathF.Cos(turn)) : new(World.Weather.SeaLevel, World.Weather.WaveHeight, 0, 1);
        row[1] = near != null ? new(near.Position.X, near.Position.Z, near.Size.X * .62f, near.Size.Y * .62f) : new(0, 0, 1e9f, 1e9f);
        Native.ara_shallows(row);
    }
    /// <summary>Heights at many places at once, which costs about as much as one.</summary>
    public static void Heights(ReadOnlySpan<Vector3> at, Span<float> height)
    {
        height.Fill(-1e9f);
        if (World.Weather.Ocean)
        {
            Span<Vector3> top = at.Length <= 128 ? stackalloc Vector3[at.Length] : new Vector3[at.Length];
            int ok; fixed (Vector3* a = at) fixed (Vector3* t = top) ok = Native.ara_ocean_height(at.Length, a, t);
            for (int i = 0; i < at.Length; ++i) height[i] = ok != 0 ? top[i].Y : World.Weather.SeaLevel;
        }
        if (River.All.Count + Lake.All.Count + Liquid.All.Count > 0) for (int i = 0; i < at.Length; ++i) if (Fresh(at[i].X, at[i].Z, at[i].Y) is > -1e9f and var h) height[i] = h;
    }
}

/// <summary>Makes the Body on this node float and roll on the waves.</summary>
[Menu("Physics", "waves")]
public sealed class Floats : Component
{
    /// <summary>Size of the hull in metres. Zero takes it from the mesh.</summary>
    public Vector3 Size { get; set; }
    public Vector3 Offset { get; set; }
    /// <summary>Share of the hull under water at rest: .2 cork, .5 boat, .9 iceberg.</summary>
    [Range(.05f, 1)] public float Depth { get; set; } = .4f;
    /// <summary>How strongly water slows it, sideways more than forwards.</summary>
    public float Drag { get; set; } = 1;
    /// <summary>0 in the air, 1 as deep as Depth or deeper.</summary>
    [Hide] public float Wet { get; private set; }
    public override void Tick()
    {
        if (Get<Body>() is not { Kind: BodyKind.Dynamic } b || !Water.Any) { Wet = 0; return; }
        if (Size == default)
        {
            Bounds box = Get<ModelView>()?.Model?.Bounds ?? Node.Below<MeshView>().FirstOrDefault(v => v.Mesh != null)?.Mesh!.Bounds ?? new(-Vector3.One / 2, Vector3.One / 2);
            Size = box.Size; Offset = box.Center;
        }
        const int nx = 3, nz = 5;
        Span<Vector3> at = stackalloc Vector3[nx * nz]; Span<float> water = stackalloc float[nx * nz];
        for (int i = 0; i < at.Length; ++i) at[i] = Node.ToWorld(Offset + Size * new Vector3((i % nx) / (nx - 1f) - .5f, -.5f, (i / nx) / (nz - 1f) - .5f) * new Vector3(.86f, 1, .9f));
        Water.Heights(at, water);
        float mass = b.ActualMass, each = mass / at.Length, full = Size.Y * Depth; Wet = 0;
        var right = Node.Right; var forward = Node.Forward; var flow = Water.Flow(Node.Position.X, Node.Position.Z); float glide = Get<Boat>() != null ? .12f : 1.2f;
        for (int i = 0; i < at.Length; ++i)
        {
            float under = water[i] - at[i].Y; if (under <= 0) continue;
            float k = MathF.Min(under / full, 1 / Depth); Wet += MathF.Min(1, k) / at.Length;
            var v = b.VelocityAt(at[i]) - flow; float wet = MathF.Min(1, k);
            // Lift, damped so it does not bob for ever, and drag that lets the keel of a boat glide
            b.Force(new Vector3(0, each * (9.81f * k - v.Y * 2.2f * wet * Drag), 0) - (right * Vector3.Dot(v, right) * 1.6f + forward * Vector3.Dot(v, forward) * glide) * (each * wet * Drag), at[i]);
        }
    }
}

/// <summary>A space the sea stays out of: the inside of a boat, a dock, a diving bell. Put it on the node of the hull.</summary>
[Menu("World", "sailboat")]
public sealed unsafe class Dry : Component
{
    public Vector3 Size { get; set; } = new(1.8f, 1.6f, 5);
    public Vector3 Offset { get; set; }
    /// <summary>How much it narrows towards the front: 0 a box, 1 a point.</summary>
    [Range(0, 1)] public float Bow { get; set; } = 1;
    /// <summary>The same towards the back.</summary>
    [Range(0, 1)] public float Stern { get; set; } = .3f;
    protected internal override bool InEditor => true;
    public override void Guide() => Sketch.Box(Offset, Size, Node.Matrix, new(.3f, .8f, 1));

    static readonly List<Dry> all = [];
    public override void Start() => all.Add(this);
    public override void Stop() => all.Remove(this);
    internal static void Send()
    {
        const int max = 12; var rows = stackalloc Vector4[max * 4]; int n = 0; var eye = Ara.Camera.Eye.at;
        foreach (var d in all.Count > max ? all.OrderBy(d => Vector3.DistanceSquared(d.Position, eye)).Take(max) : all)
        {
            var box = Matrix4x4.CreateScale(d.Size / 2) * Matrix4x4.CreateTranslation(d.Offset) * d.Node.Matrix; if (!Matrix4x4.Invert(box, out var m)) continue;
            rows[n * 4] = new(m.M11, m.M21, m.M31, m.M41); rows[n * 4 + 1] = new(m.M12, m.M22, m.M32, m.M42); rows[n * 4 + 2] = new(m.M13, m.M23, m.M33, m.M43); rows[n * 4 + 3] = new(d.Bow, d.Stern, 0, 0); ++n;
        }
        Native.ara_dry(rows, n);
    }
}

/// <summary>An engine with a rudder at the stern. Needs a Body and Floats.</summary>
[Menu("Gameplay", "ship")]
public sealed class Boat : Component
{
    /// <summary>Kilometres per hour at full throttle.</summary>
    public float TopSpeed { get; set; } = 70;
    /// <summary>Acceleration from standstill in m/s².</summary>
    public float Thrust { get; set; } = 6;
    /// <summary>Degrees per second it turns at speed.</summary>
    public float Turn { get; set; } = 50;
    /// <summary>Where the propeller is.</summary>
    public Vector3 Stern { get; set; } = new(0, -.3f, -2);
    /// <summary>-1 reverse to 1.</summary>
    [Hide, Synced] public float Throttle { get; set; }
    [Hide, Synced] public float Steer { get; set; }
    /// <summary>Keyboard and gamepad set Throttle and Steer.</summary>
    public bool Player { get; set; }
    [Hide] public float Speed => Get<Body>() is { } b ? Vector3.Dot(b.Velocity, Node.Forward) : 0;
    public override void Tick()
    {
        if (Get<Body>() is not { } b) return;
        if (Player && Mine) { var m = Input.Move; var t = Input.Triggers(); Throttle = Math.Clamp(m.Y + t.Y - t.X, -1, 1); Steer = Maths.Toward(Steer, m.X, 3 * Time.Step); }
        if (Get<Floats>() is { Wet: < .05f }) return;
        float mass = b.ActualMass, speed = Speed, top = TopSpeed / 3.6f, push = Throttle * Thrust * MathF.Max(0, 1 - MathF.Abs(speed) / top * (MathF.Sign(speed) == MathF.Sign(Throttle) ? 1 : 0)) * (Throttle < 0 ? .4f : 1);
        b.Force(Node.Forward.Flat().Unit() * push * mass, Node.ToWorld(Stern));
        float want = Steer * Turn * Maths.Degrees * Maths.Clamp01(MathF.Abs(speed) / 4 + MathF.Abs(Throttle) * .4f) * (speed < -.5f ? -1 : 1), yaw = b.Spin.Y;
        b.Spin += new Vector3(0, (want - yaw) * MathF.Min(1, 2.5f * Time.Step), 0) - Node.Forward * (Steer * Maths.Clamp01(speed / top) * .5f * Time.Step);
    }
}

/// <summary>A plane, a drone or helicopter that hovers, or a spaceship that moves every way. Assist holds it steady; with less of it momentum takes over.</summary>
[Menu("Gameplay", "rocket")]
public sealed class Flyer : Component
{
    public enum Kind { Plane, Hover, Ship }
    public Kind Style { get; set; }
    /// <summary>Kilometres per hour.</summary>
    public float TopSpeed { get; set; } = 420;
    /// <summary>Acceleration in m/s².</summary>
    public float Thrust { get; set; } = 18;
    /// <summary>Degrees per second for pitch, yaw and roll.</summary>
    public Vector3 Agility { get; set; } = new(70, 25, 150);
    /// <summary>Speed in km/h below which a plane falls.</summary>
    public float StallSpeed { get; set; } = 110;
    /// <summary>1 flies where it points, 0 drifts like in space.</summary>
    [Range(0, 1)] public float Assist { get; set; } = .9f;
    /// <summary>Pitch (positive pulls up), yaw and roll, -1 to 1.</summary>
    [Hide, Synced] public Vector3 Stick { get; set; }
    /// <summary>0 to 1 for planes and ships. A ship goes beyond its top speed with more.</summary>
    [Hide, Synced] public float Throttle { get; set; }
    /// <summary>Wished motion right, up and forward for hovering craft, -1 to 1. Ships slide sideways with it.</summary>
    [Hide, Synced] public Vector3 Move { get; set; }
    /// <summary>Keyboard, mouse and gamepad fly it.</summary>
    public bool Player { get; set; }
    /// <summary>Where the player holds the stick of a ship: -1 to 1 right and up. Draw a mark there.</summary>
    [Hide] public Vector2 Pointer { get; set; }
    [Hide] public float Speed => Get<Body>() is { } b ? Vector3.Dot(b.Velocity, Node.Forward) : 0;
    Vector3 stick;
    public override void Start() { if (Get<Body>() is { } b) { b.Drag = 0; b.SpinDrag = 0; } }
    public override void Tick()
    {
        if (Get<Body>() is not { Kind: BodyKind.Dynamic } b) return;
        float dt = Time.Step, top = TopSpeed / 3.6f; if (Player && Mine) Read(dt);
        stick = Maths.Damp(stick, Vector3.Clamp(Stick, -Vector3.One, Vector3.One), 9, dt);
        var turn = Node.Rotation; var v = b.Velocity; float speed = v.Length(), ahead = Speed;
        float bite = Style == Kind.Plane ? Maths.Clamp01(ahead / (StallSpeed / 3.6f)) : 1; bite *= bite;
        var want = Vector3.Transform(new Vector3(-stick.X * Agility.X, stick.Y * Agility.Y, -stick.Z * Agility.Z) * Maths.Degrees * bite, turn);
        if (Style == Kind.Hover)
        {
            // Lean into the motion and come level again by itself
            var lean = Maths.Angles(Move.Z * 22 * Assist, 0, -Move.X * 22 * Assist); var level = Maths.Yaw(Node.Angles.Y) * lean;
            var d = level * Quaternion.Conjugate(turn); if (d.W < 0) d = -d;
            want = new Vector3(d.X, d.Y, d.Z) * (2 * 4 * Assist) + new Vector3(0, stick.Y * Agility.Y * Maths.Degrees, 0);
        }
        b.Spin = Maths.Damp(b.Spin, want, Maths.Lerp(1, 7, Assist), dt);
        Vector3 a = -Physics.Gravity * b.Gravity;
        if (Style == Kind.Hover)
        {
            var wish = Vector3.Transform(new(Move.X, 0, Move.Z), Maths.Yaw(Node.Angles.Y)) * top + new Vector3(0, Move.Y * top * .5f, 0);
            a += ((wish - v) * (Assist * 1.6f)).ClampLength(Thrust);
        }
        else if (Style == Kind.Ship)
        {
            // The engines work towards the wished speed on every axis. Without assist nothing else brakes.
            var push = Vector3.Transform(new(Move.X * .45f, Move.Y * .45f, Throttle), turn);
            if (Assist < .01f) a += push * Thrust;
            else { var away = push * top - v; var along = Node.Forward * Vector3.Dot(away, Node.Forward); a += along.ClampLength(Thrust * MathF.Max(1, Throttle)) + (away - along).ClampLength(Thrust * 1.8f * Assist); }
        }
        else
        {
            // Lift carries the weight above stall speed and bends the path towards the nose
            float carry = MathF.Min(1, bite); a = -Physics.Gravity * b.Gravity * carry * MathF.Max(0, Maths.Lerp(1, Node.Up.Y, .5f));
            a += Node.Forward * (Throttle * Thrust) - v * (speed * Thrust / (top * top));
            a += (Node.Forward * speed - v).Across(Node.Forward).ClampLength(60) * (carry * Maths.Lerp(.2f, 2.6f, Assist));
        }
        b.Force(a * b.ActualMass);
    }
    /// <summary>For pilots made of code: turn the nose this way, leaning into the curve. Call it every tick. Returns the degrees still to go.</summary>
    public float Steer(Vector3 way, float eager = 1)
    {
        var d = Vector3.Transform(way.Unit(Node.Forward), Quaternion.Conjugate(Node.Rotation)); float off = MathF.Atan2(new Vector2(d.X, d.Y).Length(), d.Z) / Maths.Degrees, gain = 4.5f * eager; var turn = new Vector2(d.X, d.Y) is { } t && t.Length() > 1e-4f ? Vector2.Normalize(t) * MathF.Min(1, off / 57 * gain) : default;
        // Pulling up is the quickest way round, so roll until the goal lies overhead. Level off when there is little to turn.
        float lean = off > 4 ? MathF.Atan2(d.X, MathF.Abs(d.Y) < .02f && d.X == 0 ? 1 : d.Y) : Style == Kind.Plane ? Node.Angles.Z * -Maths.Degrees : 0;
        Stick = new(turn.Y, turn.X, Math.Clamp(lean * 1.2f, -1, 1) * Maths.Smooth(3, 25, off)); return off;
    }
    void Read(float dt)
    {
        var m = Input.Move; var r = Input.RightStick(); var t = Input.Triggers();
        if (Style == Kind.Plane)
        {
            Throttle = Maths.Clamp01(Throttle + (Input.Axis(Key.LeftCtrl, Key.LeftShift) + t.Y - t.X) * .7f * dt);
            Stick = new(Math.Clamp(-m.Y, -1, 1), Input.Axis(Key.Q, Key.E) + r.X, m.X);
        }
        else if (Style == Kind.Ship)
        {
            // The mouse moves a mark away from the middle and the ship turns after it
            if (Input.UsingPad) Pointer = r; else { var p = Pointer + Input.MouseDelta * new Vector2(1, -1) * (.0022f * Input.LookSpeed); Pointer = p.Length() > 1 ? Vector2.Normalize(p) : p; }
            var bent = Pointer * MathF.Min(1, Pointer.Length() * 1.4f); Stick = new(bent.Y * (Input.InvertY ? -1 : 1), bent.X, Input.Axis(Key.Q, Key.E) + (Input.Down(Pad.RightShoulder) ? 1 : 0) - (Input.Down(Pad.LeftShoulder) ? 1 : 0));
            Throttle = Input.UsingPad ? Maths.Clamp01(.4f + t.Y * .6f - t.X * .4f) : Maths.Clamp01(Throttle + m.Y * .8f * dt);
            Move = new(Input.UsingPad ? 0 : m.X, Input.Axis(Key.LeftCtrl, Key.Space), 0);
        }
        else { Move = new(m.X, Input.Axis(Key.LeftCtrl, Key.Space) + t.Y - t.X, m.Y); Stick = new(0, Math.Clamp(Input.Look.X * .4f, -1, 1), 0); }
    }
}
