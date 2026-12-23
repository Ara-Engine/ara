/// <summary>You: walks, runs, swims, glides, rides and sails. The camera is a ThirdPerson that stays on you through all of it.</summary>
public sealed class Explorer : Component
{
    public enum Way { Foot, Swim, Glide, Ride, Sail }
    public static Explorer? Me;
    public Way Now { get; private set; }
    /// <summary>Off in menus and scenes.</summary>
    public bool Control { get; set; } = true;
    public Character Body = null!; public ThirdPerson View = null!; public Animator Figure = null!; public Gait Gait = null!;
    public Horse? Mount; public Skiff? Boat;
    Node figure = null!, wing = null!; ModelView model = null!; ModelView.Handle left = null!, right = null!, hip = null!; Light lamp = null!; Vector2 swing, swung;
    float air, yaw, pitch, bank, speed, falling; Vector3 safe; double nextSafe, busy;
    public float Airspeed => speed;

    public override void Start()
    {
        Me = this;
        Body = Node.Add<Character>(c => { c.JumpHeight = 1.35f; c.StepHeight = .4f; c.MaxSlope = 52; });
        View = Node.Add<ThirdPerson>(t => { t.WalkSpeed = 1.7f; t.RunSpeed = 6.2f; t.Distance = 4.6f; t.Height = 1.45f; t.Shoulder = .35f; t.Fov = 60; t.Pitch = 9; });
        model = World.Model("engine/models/scout.glb"); figure = model.Node.SetParent(Node, false);
        Figure = figure.Add<Animator>(); Gait = figure.Add<Gait>();
        left = model.Part("Bip01 L Hand")!; right = model.Part("Bip01 R Hand")!;
        wing = World.Show(Kit.Wing.Value); wing.Active = false;
        hip = model.Part("Bip01 Pelvis")!; var n = Node.Spawn("Lantern"); n.Add<MeshView>(v => { v.Mesh = Kit.BeltLamp.Value; v.Shadows = false; }); lamp = n.Spawn("Light", new(-.05f, -.09f, .03f)).Add<Light>(l => { l.Color = new(1, .68f, .36f); l.Power = 0; l.Range = 16; l.Radius = .2f; l.Shadows = true; });
        Body.Landed += Hurt; safe = Position; View.Heading = View.Yaw = Node.Angles.Y;
    }
    void Hurt(float hit)
    {
        if (hit > 7) { Fx.Dust(Position, .7f); Ara.Camera.Shake(.2f); }
        if (hit > 19) Wake("You wake up where you last stood safely.");
    }
    /// <summary>Fade out and stand up again at the last safe place.</summary>
    public void Wake(string words)
    {
        Control = false; Hud.Black(1.2f, 1.6f, () => { Leave(); Node.Teleport(safe); Body.Velocity = default; Control = true; }); Subtitles.Show("", words, 5);
    }

    public override void Tick()
    {
        var at = Position; float water = Water.Height(at.X, at.Z), deep = water - at.Y, ground = Land.Ground.Height(at.X, at.Z);
        air = Body.Grounded ? 0 : air + Time.Step; View.Control = Control; Body.Speed = View.RunSpeed;
        if (at.Length() > 6000 || at.Y < -60) { Node.Teleport(safe); return; }
        if (Now == Way.Foot && Body.Grounded && deep < .4f && Time.Now > nextSafe) { nextSafe = Time.Now + 2; safe = at; }
        bool free = Control && Dialogue.Now == null, jump = free && (Input.Pressed(Key.Space) || Input.Pressed(Pad.A)), use = free && (Input.Pressed(Key.E) || Input.Pressed(Pad.X));
        switch (Now)
        {
            case Way.Foot:
                if (Body.Swimming) { Enter(Way.Swim); break; }
                if (jump && air > .22f && at.Y - MathF.Max(ground, water) > 2.2f) { Enter(Way.Glide); break; }
                if (use && Time.Now > busy) Hud.Use();
                if (free && (Input.Pressed(Key.H) || Input.Pressed(Pad.Down))) Horse.Whistle();
                break;
            case Way.Swim: if (!Body.Swimming) Enter(Way.Foot); break;
            case Way.Glide: Glide(jump, at.Y - MathF.Max(ground, water)); break;
            case Way.Ride: if (use || Mount is not { Alive: true }) Leave(); break;
            case Way.Sail: if (use || Boat is not { Alive: true }) Leave(); break;
        }
    }
    void Enter(Way way)
    {
        Now = way; Body.Auto = way != Way.Glide; View.Moves = Gait.Control = way is Way.Foot or Way.Swim; wing.Active = way == Way.Glide;
        (View.Distance, View.Height) = way switch { Way.Glide => (7.5f, 1.2f), Way.Ride => (6.2f, 1.1f), Way.Sail => (8.5f, 1.6f), Way.Swim => (5, 1.1f), _ => (4.6f, 1.45f) };
        if (way == Way.Glide) { yaw = View.Heading; speed = MathF.Max(8, Body.Velocity.Flat().Length() + 3); pitch = 6; bank = 0; Figure.Play("glide", .15f); Sound.Pick("engine/sounds/whoosh")?.Play(Position, .8f, .7f); }
        if (way == Way.Foot) figure.LocalRotation = Quaternion.Identity;
    }


    /// <summary>A wing: nose down makes speed, nose up turns speed into height, and warm or rising air carries.</summary>
    void Glide(bool drop, float height)
    {
        if (Body.Grounded || drop) { if (Body.Grounded) Body.Velocity = Node.Forward * MathF.Min(speed, 6); Enter(Way.Foot); return; }
        if (Water.Over(Position) > .6f) { Enter(Way.Foot); return; }
        var move = Control ? Input.Move : default; float dt = Time.Step;
        bank = Maths.Damp(bank, move.X * 34, 3, dt); pitch = Maths.Damp(pitch, move.Y > 0 ? Maths.Lerp(6, 34, move.Y) : Maths.Lerp(6, -13, -move.Y), 2.2f, dt);
        yaw += bank * 1.35f * dt; float down = pitch * Maths.Degrees;
        speed += (9.8f * MathF.Sin(down) - speed * speed * .0088f) * dt; speed = Math.Clamp(speed, 3, 32);
        var v = Vector3.Transform(Vector3.UnitZ, Maths.Angles(pitch, yaw)) * speed; v.Y -= MathF.Pow(Maths.Clamp01((9.5f - speed) / 6), 1.5f) * 6;
        // Wind that meets a slope rises, and fire warms the air above it.
        var wind = World.Weather.Wind.Flat(); var n = Land.Ground.Normal(Position.X + v.X * .5f, Position.Z + v.Z * .5f);
        float lift = MathF.Max(0, -Vector3.Dot(wind, n)) * 3.2f * Maths.Smooth(90, 15, height);
        foreach (var b in Beacon.All) if (b.Lit && Vector3.Distance(b.Position.Flat(), Position.Flat()) is < 26 and var far && Position.Y > b.Position.Y) lift += 9 * Maths.Smooth(26, 8, far) * Maths.Smooth(b.Position.Y + 220, b.Position.Y + 90, Position.Y);
        falling = Maths.Damp(falling, lift, 2, dt); v.Y += falling;
        Body.Velocity = v + wind * .25f; View.Heading = yaw; Node.Rotation = Maths.Yaw(yaw); figure.LocalRotation = Maths.Angles(Math.Clamp(pitch * .5f, -8, 16), 0, -bank * .8f);
        Figure.Play("glide", .2f);
        if (Control && Input.Look.LengthSquared() < .01f) View.Yaw += Maths.AngleDelta(View.Yaw * Maths.Degrees, yaw * Maths.Degrees) / Maths.Degrees * (1 - MathF.Exp(-1.6f * dt));
    }

    public void Ride(Horse h)
    {
        Mount = h; h.Rider = this; Enter(Way.Ride); Body.Enabled = false; Node.SetParent(h.Node, false); Node.LocalPosition = Horse.Seat; Node.LocalRotation = Quaternion.Identity; Figure.Play("ride", .2f); Sound.Pick("engine/sounds/hit_soft")?.Play(Position, .5f);
    }
    public void Sail(Skiff s)
    {
        Boat = s; s.Player = true; Enter(Way.Sail); Body.Enabled = false; Node.SetParent(s.Node, false); Node.LocalPosition = Skiff.Seat; Node.LocalRotation = Quaternion.Identity; Figure.Play("sit", .2f);
    }
    /// <summary>Get off whatever carries you.</summary>
    public void Leave()
    {
        busy = Time.Now + .4;
        if (Now is Way.Ride or Way.Sail)
        {
            var from = Now == Way.Ride ? Mount!.Node : Boat!.Node; bool sail = Now == Way.Sail; if (Mount != null) Mount.Rider = null; if (Boat != null) Boat.Player = false;
            float turn = MathF.Atan2(from.Forward.X, from.Forward.Z) / Maths.Degrees; var beside = from.Position - from.Right.Flat().Unit() * 1.1f;
            // From a boat onto the land or the landing stage, whichever is near
            if (sail) for (int i = 0; i < 24; ++i) { var p = from.Position + Maths.Around(i * 45) * (1.6f + i / 8); if (Physics.Ray(p + Vector3.UnitY * 3, -Vector3.UnitY, out var hit, 6, Layers.Only(Layers.World)) && hit.Point.Y > .2f) { beside = hit.Point; break; } }
            else beside.Y = from.Position.Y + .1f;
            Node.SetParent(null); Node.Teleport(beside + Vector3.UnitY * .1f, Maths.Yaw(turn)); View.Heading = turn; Body.Enabled = true; Mount = null; Boat = null;
        }
        Enter(Way.Foot);
    }
    /// <summary>Do something with the hands for a moment.</summary>
    public void Act(string clip, float seconds, Action done)
    {
        busy = Time.Now + seconds; Control = false; Gait.Control = false; Body.Wish = default; Figure.Play(clip, .2f, restart: true); After(seconds, () => { Control = true; Gait.Control = Now == Way.Foot; done(); });
    }

    public override void Frame()
    {
        Game.Journey.Intensity = Now switch { Way.Glide => 1, Way.Ride when Mount?.Speed > 3 => .7f, Way.Sail => .66f, Way.Swim => 0, _ => .4f };
        float night = 1 - (Game.Sky?.Day ?? 1); lamp.Power = Maths.Damp(lamp.Power, Now is Way.Swim or Way.Glide ? 0 : night * 6.5f, 2, Time.Delta); Kit.Wick.GlowPower = lamp.Power * .8f;
        if (Now == Way.Ride && Mount is { } h) { Figure.Play(h.Speed > 6.5f ? "gallop" : "ride", .3f); Node.LocalPosition = Vector3.Lerp(Node.LocalPosition, h.SeatNow, 1 - MathF.Exp(-30 * Time.Delta)); Node.LocalRotation = h.Tilt; }
    }
    public override void LateFrame()
    {
        // The lamp hangs from the belt and swings behind what the hip does
        var lantern = lamp.Node.Parent!; Vector3 belt = hip.World.Translation + Node.Right * -.2f + Node.Forward * .05f + Vector3.UnitY * .02f, push = Vector3.Transform(belt - lantern.Position, Quaternion.Inverse(Node.Rotation)); float dt = Time.Delta;
        if (push.Length() > 1) push = default; swung += (new Vector2(push.Z, -push.X) * 260 - swing * 90 - swung * 5) * dt; swing = Vector2.Clamp(swing + swung * dt, new(-.7f), new(.7f));
        lantern.Position = belt; lantern.Rotation = Node.Rotation * Quaternion.CreateFromYawPitchRoll(0, swing.X, swing.Y);
        if (Now != Way.Glide) return;
        // The grip is where the hands are.
        Vector3 a = left.World.Translation, b = right.World.Translation; wing.Position = (a + b) / 2; wing.Rotation = Node.Rotation * figure.LocalRotation;
    }
    public override void Stop() { if (Me == this) Me = null; }
}
