namespace Ara;

/// <summary>Moves a box through the solid things of a flat game, close along their surfaces. What the movers below have in common.</summary>
sealed unsafe class Glider(Component owner)
{
    public const float Skin = .012f;
    const uint Walls = Layers.Solid & ~(1u << Layers.Ledges) & ~(1u << Layers.Characters), Ledges = 1u << Layers.Ledges;
    public Body Body = null!; public Vector2 At, Size;
    public struct Met { public float Far; public Vector2 Normal; public Component? Other; }

    /// <summary>A body of its own, so that zones, bullets and enemies find it.</summary>
    public void Begin(Vector2 size, Vector2 middle)
    {
        Size = size; At = new(owner.Position.X, owner.Position.Y); if (owner.Get<Body>() is { } b) { Body = b; return; }
        Body = owner.Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Flat = true; b.Layer = Layers.Characters; b.Shapes = [Shape.Box(new(size, .6f)).At(new(middle, 0))]; });
        if (owner.Get<Sprite>() is { } s && middle.Y > 0 && s.Pivot == new Vector2(.5f, .5f)) s.Pivot = new(.5f, 0); // a hero stands on its feet
    }
    public bool Cast(Vector2 middle, Vector2 size, Vector2 way, bool ledges, out Met met)
    {
        AraHit h; var s = new AraShape { kind = 0, size = new(size, .5f), rotation = Quaternion.Identity, scale = Vector3.One }; met = default;
        if (Native.ara_sweep(&s, new(middle, 0), Quaternion.Identity, new(way, 0), ledges ? Ledges : Walls, Body.id, &h) == 0) return false;
        met = new() { Far = h.distance, Normal = new Vector2(h.normal.X, h.normal.Y).Unit(Vector2.UnitY), Other = Physics.Make(h).Other }; return true;
    }
    public bool Ray(Vector2 from, Vector2 way, bool ledges, out Met met)
    {
        AraHit h; met = default; float far = way.Length(); if (Native.ara_ray(new(from, 0), new(way / far, 0), far, ledges ? Ledges : Walls, Body.id, &h) == 0) return false;
        met = new() { Far = h.distance, Normal = new(h.normal.X, h.normal.Y), Other = Physics.Make(h).Other }; return true;
    }
    /// <summary>Get out of what moved into it. Returns false when there is no way out.</summary>
    public bool Free(Vector2 middle, Vector2 size)
    {
        const int most = 6; var hits = stackalloc AraHit[most]; var s = new AraShape { kind = 0, size = new(size, .5f), rotation = Quaternion.Identity, scale = Vector3.One }; var from = At;
        for (int round = 0; round < 4; ++round)
        {
            int n = Native.ara_overlap(&s, new(middle + At - from, 0), Quaternion.Identity, Walls, Body.id, hits, most), worst = -1;
            for (int i = 0; i < n; ++i) if (hits[i].distance > .02f && Physics.Make(hits[i]).Other is Body { Kind: not BodyKind.Dynamic } && (worst < 0 || hits[i].distance > hits[worst].distance)) worst = i;
            if (worst < 0) return true; var normal = new Vector2(hits[worst].normal.X, hits[worst].normal.Y); if (normal.LengthSquared() < .01f) return true; At += normal * (hits[worst].distance + Skin);
        }
        At = from; return false;
    }
    public void Done(bool teleport = false) { var to = new Vector3(At, owner.Position.Z); if (teleport) owner.Node.Teleport(to); else owner.Node.Position = to; }
}

/// <summary>A hero for games seen from the side: runs, jumps and stands on slopes, ledges and moving platforms. It feels right as it is. Its node is where the feet are.
/// A Sprite on the same node plays idle, run, jump, fall, land, wall and dash by itself when its sheet has them.</summary>
[Menu("2D", "person-standing")]
public sealed class Platformer : Component
{
    /// <summary>Width and height in metres.</summary>
    public Vector2 Size { get; set; } = new(.7f, 1.5f);
    /// <summary>Metres per second.</summary>
    [Range(1, 20)] public float Speed { get; set; } = 7;
    /// <summary>Seconds to full speed on the ground. In the air it takes longer.</summary>
    [Range(0, .6f)] public float Pickup { get; set; } = .09f;
    /// <summary>Listens to the player. Off for enemies, which set Wish.</summary>
    public bool Player { get; set; } = true;
    /// <summary>Metres that a full jump rises. Letting go early makes it lower.</summary>
    [Section("Jump")] [Range(.5f, 10)] public float JumpHeight { get; set; } = 3.3f;
    /// <summary>Seconds from the ground to the top.</summary>
    [Range(.1f, 1)] public float JumpTime { get; set; } = .38f;
    /// <summary>More jumps in the air.</summary>
    [Range(0, 3)] public int AirJumps { get; set; }
    /// <summary>How much harder it falls than it rises.</summary>
    [Range(1, 3)] public float FallPull { get; set; } = 1.55f;
    [Range(5, 40)] public float MostFall { get; set; } = 17;
    /// <summary>Seconds in which a jump still works after walking off an edge.</summary>
    [Range(0, .3f)] public float Coyote { get; set; } = .1f;
    /// <summary>Seconds that a jump pressed too early waits for the ground.</summary>
    [Range(0, .3f)] public float Early { get; set; } = .12f;
    /// <summary>Slides down walls slowly and jumps off them.</summary>
    [Section("More moves")] public bool Walls { get; set; }
    /// <summary>Dashes in the air before it has to land, 0 for none.</summary>
    [Range(0, 3)] public int Dashes { get; set; }
    public float DashSpeed { get; set; } = 17;
    public float DashTime { get; set; } = .17f;
    /// <summary>Steepest slope it can stand on, in degrees.</summary>
    [Section("Ground")] [Range(0, 80)] public float Steepest { get; set; } = 52;
    /// <summary>Pushes loose bodies up to this many kilograms.</summary>
    public float Pushes { get; set; } = 60;
    /// <summary>Dust at the feet, and the picture squeezes a little when it lands.</summary>
    public bool Lively { get; set; } = true;

    /// <summary>Where it wants to go: X from -1 to 1, Y below -.5 to drop through a ledge with a jump.</summary>
    [Hide] public Vector2 Wish { get; set; }
    /// <summary>The jump button is held, which makes a jump go all the way up.</summary>
    [Hide] public bool Holding { get; set; }
    [Hide] public Vector2 Velocity { get; set; }
    [Hide] public bool Grounded { get; private set; }
    /// <summary>What it stands on.</summary>
    [Hide] public Node? Ground { get; private set; }
    /// <summary>The wall it slides on: -1 left, 1 right, 0 none.</summary>
    [Hide] public int Wall { get; private set; }
    /// <summary>1 looks right, -1 left.</summary>
    [Hide] public int Facing { get; set; } = 1;
    [Hide] public bool Dashing => dash > 0;
    public event Action? Jumped, Dashed, Crushed;
    /// <summary>It came down, with this speed.</summary>
    public event Action<float>? Landed;

    readonly Glider g; float air, early = 9, drop, dash, stunned, wallAgo = 9, landing; int jumpsLeft, dashesLeft, wallSide; Vector2 dashWay, platform, stood, ridden, ahead; bool rising; string mine = ""; Sprite? sprite; Body? on;
    public Platformer() => g = new(this);
    static float Step => .36f;
    float V0 => 2 * JumpHeight / JumpTime;
    float Pull => 2 * JumpHeight / (JumpTime * JumpTime);
    float Floor => MathF.Cos(Steepest * Maths.Degrees);

    public override void Start()
    {
        g.Begin(Size, new(0, Size.Y / 2)); sprite = Node.Get<Sprite>() ?? Node.Below<Sprite>().FirstOrDefault(); if (Dashes > 0) Input.Bind("Dash", Pad.X, Key.LeftShift, Key.K);
        if (Probe(.05f, .3f, out float y, out var met)) { g.At.Y = y; Stand(met); g.Done(true); }
    }
    internal override void Teleported() { g.At = new(Position.X, Position.Y); on = null; Ground = null; }

    /// <summary>Jump as soon as that is possible, for enemies and for scripts.</summary>
    public void Jump() => early = 0;
    /// <summary>Dash that way, or ahead.</summary>
    public void Dash(Vector2 way = default)
    {
        if (dashesLeft <= 0 || dash > 0) return; dashWay = way.LengthSquared() > .05f ? way.Unit(Vector2.UnitX) : new(Facing, 0); dash = DashTime; --dashesLeft; Grounded = false; if (dashWay.X != 0) Facing = MathF.Sign(dashWay.X);
        if (Lively) { sprite?.Squash(-.25f * (dashWay.X != 0 ? -1 : 1)); Flat.Puff(g.At + new Vector2(0, .4f), "#ffffff66", 6, 3, .3f, 4, -dashWay); } Dashed?.Invoke();
    }
    /// <summary>Thrown by a hit or a spring. For some seconds the player cannot steer against it.</summary>
    public void Throw(Vector2 velocity, float seconds = .18f) { Velocity = velocity; stunned = seconds; dash = 0; rising = false; if (velocity.Y > 0) { Grounded = false; air = 9; on = null; } }

    void Stand(in Glider.Met met) { Grounded = true; Ground = met.Other?.Node; if (met.Other as Body != on) { on = met.Other as Body; if (on != null) stood = new(on.Position.X, on.Position.Y); } air = 0; jumpsLeft = AirJumps; dashesLeft = Dashes; }
    /// <summary>The height of the ground under the feet, between lift above and down below them.</summary>
    bool Probe(float lift, float down, out float y, out Glider.Met met)
    {
        y = 0; bool any = Under(lift, down, false, out float a, out met); if (any) y = a;
        if (drop <= 0 && Velocity.Y <= platform.Y + .5f && Under(MathF.Min(lift, .09f), down, true, out float b, out var other) && (!any || b > y)) { any = true; y = b; met = other; }
        return any;
    }
    bool Under(float lift, float down, bool ledges, out float y, out Glider.Met met)
    {
        const float thin = .1f; y = 0; bool box = g.Cast(g.At + new Vector2(0, lift + thin / 2), new(Size.X - Glider.Skin * 4, thin), new(0, -lift - down), ledges, out met), ray = g.Ray(g.At + new Vector2(0, lift), new(0, -lift - down), ledges, out var middle);
        // On a slope the middle of the feet counts, on level ground whatever part of them has a hold.
        if (ray && middle.Normal.Y < .995f && middle.Normal.Y >= Floor || ray && (!box || met.Normal.Y < .995f)) { met = middle; y = g.At.Y + lift - middle.Far; return middle.Normal.Y >= Floor; }
        y = g.At.Y + lift - met.Far; return box && met.Normal.Y >= Floor;
    }

    void Sideways(float dx)
    {
        if (dx == 0) return; int way = MathF.Sign(dx); float far = MathF.Abs(dx);
        bool Blocked(float lift, out Glider.Met met) { float h = Size.Y - lift - Glider.Skin * 2; return g.Cast(g.At + new Vector2(0, lift + h / 2), new(Size.X - Glider.Skin * 2, h), new(way * (far + Glider.Skin), 0), false, out met) && met.Normal.X * way < -.05f; }
        bool stop = Blocked(Grounded ? Step : Glider.Skin * 2, out var hit); if (stop && Grounded && hit.Normal.Y >= Floor) stop = Blocked(Size.X / 2 * MathF.Tan(Steepest * Maths.Degrees) + far * 1.5f + .05f, out hit); // the slope itself is no wall
        if (stop)
        {
            if (!Grounded && !Blocked(Step, out _) && Velocity.Y < 5)
            {
                // Only the toes hit an edge, so it gets up onto it.
                var was = g.At; g.At.X += way * far; if (Under(Step, 0, false, out float y, out var top) && y > was.Y && y - was.Y <= Step) { g.At.Y = y; return; }
                g.At = was; if (hit.Normal.Y >= Floor) { g.At.X += way * far; return; }
            }
            else if (!Grounded && hit.Normal.Y >= Floor && Blocked(Step, out var high)) hit = high;
            if (hit.Other is Body { Kind: BodyKind.Dynamic } loose && loose.ActualMass <= Pushes) { float v = way * Speed * .55f; if (loose.Velocity.X * way < v * way) loose.Velocity = loose.Velocity with { X = v }; }
            far = MathF.Min(far, MathF.Max(0, hit.Far - Glider.Skin)); Velocity = Velocity with { X = 0 }; wallSide = way; wallAgo = 0;
        }
        g.At.X += way * far;
    }
    void Upwards(float dy)
    {
        var size = new Vector2(Size.X - Glider.Skin * 4, Size.Y - .1f); var middle = new Vector2(0, .1f + size.Y / 2); if (!g.Cast(g.At + middle, size, new(0, dy + Glider.Skin), false, out var hit)) { g.At.Y += dy; return; }
        // Around the corner of a ceiling that is only just in the way
        for (int i = 1; i <= 4; ++i) foreach (int way in stackalloc[] { Facing, -Facing }) { var aside = new Vector2(way * i * .09f, 0); if (!g.Cast(g.At + aside + middle, size, new(0, dy + Glider.Skin), false, out _) && !g.Cast(g.At + middle, size, aside, false, out _)) { g.At += aside + new Vector2(0, dy); return; } }
        g.At.Y += MathF.Max(0, hit.Far - Glider.Skin); Velocity = Velocity with { Y = 0 }; rising = false;
    }

    public override void Tick()
    {
        if (!Mine) { g.At = new(Position.X, Position.Y); return; } // comes from the machine of its owner
        float dt = Time.Delta; bool cut = false; stunned -= dt; drop -= dt; air += dt; early += dt; wallAgo += dt; landing -= dt;
        ridden = default; Ride(); ahead = ridden; // physics does not know yet that the platform has moved
        if (Player)
        {
            var m = Input.Move; Wish = new(MathF.Abs(m.X) < .25f ? 0 : MathF.Abs(m.X) > .7f ? MathF.Sign(m.X) : m.X, m.Y); if (Input.Pressed("Jump")) early = 0; cut = Holding; Holding = Input.Down("Jump"); cut &= !Holding;
            if (Dashes > 0 && Input.Pressed("Dash") && stunned <= 0) Dash(Wish);
        }
        float wish = stunned > 0 ? 0 : Wish.X; if (wish != 0 && dash <= 0) { int way = MathF.Sign(wish); if (way != Facing && Grounded && Lively && MathF.Abs(Velocity.X) > Speed * .7f) Flat.Puff(g.At, "#d8cdbb55", 3, 1.6f, .35f, 4, new(way * -1, .4f)); Facing = way; }
        var v = Velocity;
        if (dash > 0) { dash -= dt; v = dashWay * DashSpeed; if (dash <= 0) v = new(dashWay.X * Speed, dashWay.Y * V0 * .45f); }
        else
        {
            // Quick to start, quicker to stop and to turn. In the air there is less to push against.
            float rate = Speed / MathF.Max(.01f, Pickup) * (Grounded ? wish == 0 || v.X * wish < 0 ? 1.5f : 1 : wish == 0 ? .45f : .62f); if (stunned > 0) rate = Speed * 1.5f; if (!Grounded && MathF.Abs(v.X) > Speed && v.X * wish > 0) rate *= .15f;
            float to = wish * Speed; v.X = v.X < to ? MathF.Min(to, v.X + rate * dt) : MathF.Max(to, v.X - rate * dt);
            float pull = Pull; if (v.Y <= 0) pull *= FallPull; if (MathF.Abs(v.Y) < 1.6f && Holding && !Grounded) pull *= .5f; // a moment longer at the top, to look where to land
            if (cut && rising && v.Y > 0) { v.Y *= .45f; rising = false; }
            v.Y = Grounded ? 0 : MathF.Max(-MostFall, v.Y - pull * dt);
        }
        Wall = 0;
        if (Walls && !Grounded && dash <= 0)
        {
            for (int way = -1; way <= 1; way += 2) if (g.Cast(g.At + new Vector2(0, Size.Y * .55f), new(Size.X - .04f, Size.Y * .5f), new(way * .09f, 0), false, out var side) && MathF.Abs(side.Normal.X) > .9f) { wallSide = way; wallAgo = 0; if (wish * way > 0 && v.Y < 0) Wall = way; }
            if (Wall != 0) { v.Y = MathF.Max(v.Y, -2.4f); if (Lively && Time.Tick % 8 == 0) Flat.Puff(g.At + new Vector2(Wall * Size.X / 2, .5f), "#d8cdbb44", 1, .4f, .4f, 3); }
        }
        if (early <= Early && dash <= 0 && stunned <= 0)
        {
            bool ledge = Grounded && Wish.Y < -.5f && on is { Ledge: true };
            if (ledge) { drop = .2f; early = 9; Grounded = false; air = 9; g.At.Y -= .1f; on = null; }
            else if (Grounded || air < Coyote) { Leap(ref v, V0); }
            else if (Walls && wallAgo < .1f) { Leap(ref v, V0 * .94f); v.X = -wallSide * Speed * 1.15f; stunned = .11f; Facing = -wallSide; Wall = 0; }
            else if (jumpsLeft > 0) { --jumpsLeft; v.X = MathF.Abs(wish) > 0 ? wish * Speed : v.X; Leap(ref v, V0 * .92f); }
        }
        Velocity = v; Sideways(v.X * dt); v = Velocity; bool was = Grounded; float fall = -v.Y;
        if (v.Y > 0) { Grounded = false; Upwards(v.Y * dt); }
        else
        {
            float down = -v.Y * dt + (was ? Step * .7f + MathF.Abs(v.X) * dt : 0); if (Probe(was ? Step : .06f, down, out float y, out var met)) { g.At.Y = y + (met.Other == on ? ahead.Y : 0); Stand(met); Velocity = v with { Y = 0 }; if (!was) Land(fall); }
            else { Grounded = false; on = null; Ground = null; if (was) { air = dt; Velocity = v + platform; } g.At.Y += v.Y * dt; }
        }
        g.Done();
    }
    void Leap(ref Vector2 v, float speed)
    {
        v.Y = speed + MathF.Max(0, platform.Y); v.X += platform.X; Grounded = false; on = null; Ground = null; air = 9; early = 9; rising = true; if (Lively) { sprite?.Squash(-.22f); Flat.Puff(g.At, "#d8cdbb66", 5, 1.8f, .4f, 5, new(0, 1), 80); }
        if (Player && !Holding) { v.Y *= .6f; rising = false; } Jumped?.Invoke();
    }
    void Land(float speed) { if (Lively && speed > 3) { sprite?.Squash(Math.Clamp(speed * .016f, .05f, .3f)); Flat.Puff(g.At, "#d8cdbb66", (int)(3 + speed * .3f), speed * .16f, .45f, 5, new(0, 1), 88); } landing = .1f; Landed?.Invoke(speed); }

    /// <summary>Goes along with what it stands on. Before its own step for platforms that have moved in this tick already, and after it for the others.</summary>
    void Ride()
    {
        if (on is not { Alive: true, Kind: not BodyKind.Static } b) return;
        var now = new Vector2(b.Position.X, b.Position.Y); var by = now - stood; stood = now; if (by.LengthSquared() is < 1e-12f or > 4) return;
        ridden += by; var keep = Velocity; if (by.X != 0) Sideways(by.X); Velocity = keep; g.At.Y += by.Y;
    }
    public override void LateTick()
    {
        if (!Mine) return; Ride(); platform = on != null ? ridden / Time.Delta : default;
        if (!g.Free(g.At + new Vector2(0, (Step + Size.Y) / 2), new(Size.X - .06f, Size.Y - Step - .06f))) Crushed?.Invoke();
        if (new Vector2(Position.X, Position.Y) != g.At) g.Done();
        Pose();
    }
    void Pose()
    {
        if (sprite == null) return; sprite.Flip = Facing < 0; bool Own(string s) => s is "idle" or "run" or "walk" or "jump" or "fall" or "land" or "wall" or "dash";
        // Something else plays, such as an attack. It may finish.
        if (sprite.Move != "" && sprite.Move != mine && !Own(sprite.Move) && !sprite.Done) return;
        string Has(string a, string b) => sprite.Has(a) ? a : b; var idle = Has("idle", ""); float pace = MathF.Abs(Velocity.X); var run = Has("run", Has("walk", idle));
        var move = Dashing ? Has("dash", run) : Wall != 0 ? Has("wall", Has("fall", idle)) : !Grounded ? Velocity.Y > 0 ? Has("jump", idle) : Has("fall", Has("jump", idle)) : pace > .4f && Wish.X != 0 ? run : landing > 0 ? Has("land", idle) : idle;
        if (move != "" && move != mine | sprite.Move != move) { sprite.Play(move); } mine = move; sprite.Speed = move == run && move != idle ? Math.Clamp(pace / Speed, .4f, 1.4f) : 1;
    }
    public override void Guide() => Sketch.Box(new(Position.X, Position.Y + Size.Y / 2, 0), new(Size, 0), null, "#7dff9a");
}

/// <summary>A hero for games seen from above. A Sprite on the same node plays idle and walk, or walk-up, walk-down and walk-side when its sheet has them.</summary>
[Menu("2D", "person-standing")]
public sealed class TopDown : Component
{
    /// <summary>Size of what stops at walls, in metres. Less than the picture, so that a head can be in front of a wall.</summary>
    public Vector2 Size { get; set; } = new(.7f, .5f);
    [Range(1, 20)] public float Speed { get; set; } = 5;
    [Range(0, .6f)] public float Pickup { get; set; } = .08f;
    public bool Player { get; set; } = true;
    /// <summary>Metres that a dash goes, 0 for none.</summary>
    public float Dash { get; set; }
    [Hide] public Vector2 Wish { get; set; }
    [Hide] public Vector2 Velocity { get; set; }
    /// <summary>Where it looks.</summary>
    [Hide] public Vector2 Facing { get; set; } = new(0, -1);
    [Hide] public bool Dashing => dash > 0;
    public event Action? Dashed;
    readonly Glider g; float dash, wait, stunned; Vector2 way; Sprite? sprite; string mine = "";
    public TopDown() => g = new(this);
    public override void Start() { g.Begin(Size, new(0, Size.Y / 2)); sprite = Node.Get<Sprite>() ?? Node.Below<Sprite>().FirstOrDefault(); if (sprite != null) sprite.ByHeight = true; if (Dash > 0) Input.Bind("Dash", Pad.X, Key.Space, Key.LeftShift); }
    internal override void Teleported() => g.At = new(Position.X, Position.Y);
    /// <summary>Thrown by a hit.</summary>
    public void Throw(Vector2 velocity, float seconds = .15f) { Velocity = velocity; stunned = seconds; dash = 0; }
    public override void Tick()
    {
        if (!Mine) { g.At = new(Position.X, Position.Y); return; }
        float dt = Time.Delta; wait -= dt; stunned -= dt; if (Player) Wish = Input.Move; if (Wish.LengthSquared() > 1) Wish = Wish.Unit(Vector2.UnitX); if (Wish.LengthSquared() > .05f && dash <= 0) Facing = Wish.Unit(Vector2.UnitX);
        const float quick = .16f; if (Player && Dash > 0 && wait <= 0 && Input.Pressed("Dash")) { dash = quick; wait = .45f; way = Facing; Flat.Puff(g.At, "#d8cdbb55", 5, 2, .35f, 4, -way); Dashed?.Invoke(); }
        if (dash > 0) { dash -= dt; Velocity = way * (Dash / quick); if (dash <= 0) Velocity = way * Speed; }
        else { var to = stunned > 0 ? default : Wish * Speed; var off = to - Velocity; float most = Speed / MathF.Max(.01f, Pickup) * dt * (stunned > 0 ? .3f : 1); Velocity = off.Length() <= most ? to : Velocity + off.Unit(default) * most; }
        // Along the walls instead of stopping at them
        var left = Velocity * dt; var middle = new Vector2(0, Size.Y / 2);
        for (int i = 0; i < 3 && left.LengthSquared() > 1e-9f; ++i)
        {
            float far = left.Length(); var d = left / far; if (!g.Cast(g.At + middle, Size - new Vector2(.02f), d * (far + Glider.Skin), false, out var hit)) { g.At += left; break; }
            float go = MathF.Max(0, hit.Far - Glider.Skin); g.At += d * go; left -= d * go; left -= hit.Normal * MathF.Min(0, Vector2.Dot(left, hit.Normal)); if (hit.Other is Body { Kind: BodyKind.Dynamic } b) b.Velocity += new Vector3(Velocity * .1f, 0);
        }
        g.Done();
    }
    public override void LateTick()
    {
        if (!Mine) return; g.Free(g.At + new Vector2(0, Size.Y / 2), Size - new Vector2(.06f)); if (new Vector2(Position.X, Position.Y) != g.At) g.Done(); if (sprite == null) return;
        bool Own(string s) => s.StartsWith("walk") || s.StartsWith("idle") || s == "dash"; if (sprite.Move != "" && sprite.Move != mine && !Own(sprite.Move) && !sprite.Done) return;
        var side = MathF.Abs(Facing.X) > MathF.Abs(Facing.Y) + .01f ? "-side" : Facing.Y > 0 ? "-up" : "-down"; var what = Dashing && sprite.Has("dash") ? "dash" : Velocity.Length() > .4f ? "walk" : "idle"; var move = sprite.Has(what + side) ? what + side : what;
        if (sprite.Has(move)) { sprite.Play(move); mine = move; } if (MathF.Abs(Facing.X) > .1f) sprite.Flip = Facing.X < 0;
    }
    public override void Guide() => Sketch.Box(new(Position.X, Position.Y + Size.Y / 2, 0), new(Size, 0), null, "#7dff9a");
}

/// <summary>Moves its node there and back, or around through several places, and carries what stands on it. For platforms, lifts, saws and doors.</summary>
[Menu("2D", "move-horizontal")]
public sealed class Shuttle : Component
{
    /// <summary>Places to go to, in metres from where it starts.</summary>
    public List<Vector3> Stops { get; set; } = [new(4, 0, 0)];
    public float Speed { get; set; } = 2.5f;
    /// <summary>Seconds at every place.</summary>
    public float Wait { get; set; } = .4f;
    /// <summary>Goes on from the last place to the first instead of turning back.</summary>
    public bool Around { get; set; }
    /// <summary>Slows down before it stops.</summary>
    public bool Soft { get; set; } = true;
    /// <summary>Share of the way at which it starts, so that several do not move as one.</summary>
    [Range(0, 1)] public float Phase { get; set; }
    /// <summary>Stands still until this is on.</summary>
    public bool Running { get; set; } = true;
    Vector3 home; double time; bool begun;
    public override void Start() { home = Position; begun = true; time = Phase * Whole(); if (Phase > 0) Node.Position = Where(time); }
    Vector3 Stop(int i) => i <= 0 ? home : home + Stops[Math.Min(i, Stops.Count) - 1];
    int Legs => Around ? Stops.Count + 1 : Stops.Count * 2;
    (Vector3 a, Vector3 b) Leg(int i) => Around ? (Stop(i), Stop((i + 1) % (Stops.Count + 1))) : i < Stops.Count ? (Stop(i), Stop(i + 1)) : (Stop(2 * Stops.Count - i), Stop(2 * Stops.Count - i - 1));
    float Long(int i) { var (a, b) = Leg(i); return Vector3.Distance(a, b) / MathF.Max(.01f, Speed) * (Soft ? 1.35f : 1); }
    double Whole() { double t = 0; for (int i = 0; i < Legs; ++i) t += Wait + Long(i); return t; }
    Vector3 Where(double t)
    {
        if (Stops.Count == 0) return home; t %= Whole(); for (int i = 0; i < Legs; ++i) { t -= Wait; var (a, b) = Leg(i); if (t < 0) return a; float l = Long(i); if (t < l) { float k = (float)t / l; return Vector3.Lerp(a, b, Soft ? k * k * (3 - 2 * k) : k); } t -= l; }
        return home;
    }
    public override void Tick() { if (Running) { time += Time.Delta; Node.Position = Where(time); } }
    public override void Guide() { var from = begun ? home : Position; Vector3 last = from; foreach (var s in Stops) { Sketch.Arrow(last, from + s, "#ffd27a"); last = from + s; } if (Around) Sketch.Arrow(last, from, "#ffd27a"); }
}
