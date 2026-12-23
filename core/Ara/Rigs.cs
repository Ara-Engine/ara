namespace Ara;

/// <summary>Walk and look through the eyes of a Character: WASD or stick, Shift runs, Ctrl crouches, Space jumps.</summary>
[Menu("Gameplay", "eye"), OwnerOnly]
public sealed class FirstPerson : Component
{
    public float WalkSpeed { get; set; } = 4.2f;
    public float RunSpeed { get; set; } = 7;
    public float CrouchSpeed { get; set; } = 2.2f;
    /// <summary>Eyes above the feet.</summary>
    public float EyeHeight { get; set; } = 1.66f;
    public float Fov { get; set; } = 74;
    /// <summary>How much steps move the view, 0 for none.</summary>
    [Range(0, 2)] public float Bob { get; set; } = 1;
    [Range(0, 45)] public float Lean { get; set; } = 1.2f;
    /// <summary>Off while a menu or a cutscene is open.</summary>
    public bool Control { get; set; } = true;
    [Hide] public Camera Camera => field ??= Eyes();
    [Hide] public Character Body => Node.Need<Character>();
    /// <summary>Where it looks. Others in a network game know it too, to turn the figure they see.</summary>
    [Hide, Synced] public float Yaw { get; set { field = value; turned = true; } } bool turned;
    /// <summary>Degrees, positive looks down.</summary>
    [Hide, Synced] public float Pitch { get; set; }
    [Hide, Synced] public bool Crouching { get; private set; }
    [Hide] public bool Running { get; private set; }
    [Hide] public Vector3 Look => Vector3.Transform(Vector3.UnitZ, Maths.Angles(Pitch, Yaw));
    /// <summary>Footsteps by themselves. Add a Steps component to change them.</summary>
    public bool Sounds { get; set; } = true;
    /// <summary>The feet find the ground, stand still while they stand, and step around when it turns. Add a Feet component to change how.</summary>
    public bool Grounds { get; set; } = true;
    /// <summary>Raised at every footstep with the ground speed.</summary>
    public event Action<float>? Stepped;
    float eye, stride, dip, tilt; int steps; Vector2 kick;
    Camera Eyes() { var n = Node.Spawn("Eyes", new(0, EyeHeight, 0)); n.Helper = true; return n.Add<Camera>(c => { c.Fov = Fov; c.Near = .05f; c.Priority = 1; }); }
    public override void Start()
    {
        if (!turned) Yaw = Node.Angles.Y; eye = EyeHeight; Camera.Fov = Fov;
        Body.Landed += speed => dip = MathF.Min(.35f, speed * .025f);
        App.MouseLook = true;
        if (Sounds && Get<Steps>() == null) Node.Add<Steps>();
    }
    protected override void Toggled(bool on) { if (on || !Mine) Camera.Enabled = on; }
    // In the water you go where you look once you look well down or are below already. Jump rises, Crouch sinks.
    internal static Vector3 Dive(Character body, Vector2 move, float pitch, float yaw, bool control)
    {
        bool below = body.Deep > body.Height * 1.1f; float down = pitch > (below ? 15 : 32) || below && pitch < -15 ? pitch : 0;
        var way = Vector3.Transform(new(move.X, 0, move.Y), Maths.Angles(down, yaw)); if (!below) way.Y = MathF.Min(0, way.Y);
        return control ? way + Vector3.UnitY * ((Input.Down("Jump") ? 1 : 0) - (Input.Down("Crouch") ? 1 : 0)) : way;
    }
    /// <summary>Turn the view suddenly, for recoil. It settles back by itself.</summary>
    public void Kick(float up, float side = 0) => kick += new Vector2(side, -up);
    public override void Tick()
    {
        var move = Control ? Input.Move : default;
        Running = Control && !Crouching && move.Y > .3f && Input.Down("Run");
        bool crouch = Control && !Body.Swimming && Input.Down("Crouch");
        if (crouch != Crouching && Body.Resize(crouch ? Body.Height * .6f : Body.Height)) Crouching = crouch;
        Body.Speed = Crouching ? CrouchSpeed : Running ? RunSpeed : WalkSpeed;
        Body.Wish = Body.Swimming ? Dive(Body, move, Pitch, Yaw, Control) : Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(Yaw));
        if (Control && Input.Pressed("Jump")) Body.Jump();
        if (Body.Grounded)
        {
            stride += Body.Velocity.Flat().Length() * Time.Step / (Running ? 2.6f : 1.6f);
            if ((int)stride != steps) { steps = (int)stride; Stepped?.Invoke(Body.Velocity.Flat().Length()); }
        }
        if (Control) Usable.Offer(Node, Camera.Node.Position, Look);
    }
    public override void Draw() => Usable.Prompt(Control);
    public override void Frame()
    {
        float dt = Time.Delta;
        if (Control) { var look = Input.Look * (Camera.Fov / 74); Yaw += look.X; Pitch = Math.Clamp(Pitch + look.Y, -89, 89); }
        kick = Vector2.Lerp(kick, default, 1 - MathF.Exp(-9 * dt));
        dip = Maths.Damp(dip, 0, 9, dt); eye = Maths.Damp(eye, Crouching ? EyeHeight * .6f : EyeHeight, 14, dt);
        float speed = Body.Velocity.Flat().Length(), walk = Body.Grounded ? Maths.Clamp01(speed / 4) : 0, phase = stride * MathF.PI;
        tilt = Maths.Damp(tilt, -(Control ? Input.Move.X : 0) * Lean, 8, dt);
        var view = Camera.Node;
        view.Rotation = Maths.Angles(Pitch + kick.Y, Yaw + kick.X, tilt + MathF.Sin(phase) * .25f * walk * Bob);
        view.LocalPosition = new Vector3(0, eye - dip - MathF.Abs(MathF.Sin(phase)) * .045f * walk * Bob, 0) + Vector3.Transform(new(MathF.Sin(phase) * .025f * walk * Bob, 0, 0), Quaternion.Conjugate(Node.Rotation) * Maths.Yaw(Yaw));
        Camera.Fov = Maths.Damp(Camera.Fov, Fov + (Running ? 5 : 0), 8, dt);
    }
}

/// <summary>Moves a Character and looks at it from behind. The mouse or right stick turns the camera around it.</summary>
[Menu("Gameplay", "person-standing"), OwnerOnly]
public sealed class ThirdPerson : Component
{
    public float WalkSpeed { get; set; } = 3.4f;
    public float RunSpeed { get; set; } = 6.5f;
    public float Distance { get; set; } = 4.2f;
    /// <summary>What it looks at, above the feet.</summary>
    public float Height { get; set; } = 1.5f;
    /// <summary>Metres the camera sits to the right, for aiming past the shoulder.</summary>
    public float Shoulder { get; set; }
    public float Fov { get; set; } = 58;
    /// <summary>Faces the way the camera looks instead of the way it walks.</summary>
    public bool Strafe { get; set; }
    /// <summary>Runs unless Shift is held, instead of the other way round.</summary>
    public bool AlwaysRun { get; set; } = true;
    /// <summary>Off leaves the moving to you, for riding, swimming or flying: only the camera follows.</summary>
    public bool Moves { get; set; } = true;
    public bool Control { get; set; } = true;
    /// <summary>Multiplies both speeds: slower behind a shield, or through deep snow.</summary>
    [Hide] public float Pace { get; set; } = 1;
    /// <summary>Somebody to keep in view, such as an enemy: the camera turns by itself so that both are in the picture.</summary>
    [Hide] public Component? Watch { get; set; }
    [Hide] public Camera Camera => field ??= Eye();
    [Hide] public Character Body => Node.Need<Character>();
    [Hide] public float Yaw { get; set { field = value; turned = true; } } bool turned;
    [Hide] public float Pitch { get; set; } = 14;
    float heading, distance, watching, room; Vector3 focus;
    Camera Eye() { var n = World.Spawn("Camera"); n.Helper = true; return n.Add<Camera>(c => { c.Fov = Fov; c.Priority = 1; }); }
    public override void Start()
    {
        Camera.Node.Seat = Node.Seat; heading = Node.Angles.Y; if (!turned) Yaw = heading; distance = Distance; focus = Position + Vector3.UnitY * Height; Camera.Fov = Fov;
        App.MouseLook = true;
    }
    public override void Stop() { if (Camera.Alive) Camera.Node.Destroy(); }
    protected override void Toggled(bool on) { if (on || !Mine) Camera.Enabled = on; }
    /// <summary>Degrees it faces from +Z. Set it after moving the figure yourself.</summary>
    [Hide] public float Heading { get => heading; set => heading = value; }
    public override void Tick()
    {
        if (!Moves) return;
        var move = Control ? Input.Move : default; bool shift = Input.Down("Run");
        Body.Speed = (Input.UsingPad || shift != AlwaysRun ? RunSpeed : WalkSpeed) * Pace;
        Body.Wish = Body.Swimming ? FirstPerson.Dive(Body, move, Pitch - 10, Yaw, Control) : Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(Yaw));
        if (Control && Input.Pressed("Jump")) Body.Jump();
        float want = Strafe ? Watch is { Alive: true } w && w.Position - Position is var to ? MathF.Atan2(to.X, to.Z) / Maths.Degrees : Yaw : Body.Wish.Flat().LengthSquared() > .01f ? MathF.Atan2(Body.Wish.X, Body.Wish.Z) / Maths.Degrees : heading;
        heading += Maths.AngleDelta(heading * Maths.Degrees, want * Maths.Degrees) / Maths.Degrees * (1 - MathF.Exp(-14 * Time.Step));
        Node.Rotation = Maths.Yaw(heading);
        if (Control) Usable.Offer(Node, Position + Vector3.UnitY * 1.3f, Node.Forward, wide: true);
    }
    public override void Draw() => Usable.Prompt(Control);
    public override void LateFrame()
    {
        if (Control) { var look = Input.Look; Yaw += look.X; Pitch = Math.Clamp(Pitch + look.Y, -60, 80); }
        if (Control && Seats.Now == 2 && Seats.Together) Yaw += Input.Move.X * 100 * Time.Delta; // the second at one keyboard has nothing to turn it with
        bool pair = Watch is { Alive: true }; watching = Maths.Damp(watching, pair ? 1 : 0, 4, Time.Delta);
        if (pair)
        {
            // Over the right shoulder, so that the one in front does not hide the other. Tall ones and far ones need more room
            var to = Watch!.Position - Position; float far = to.Flat().Length(), tall = Watch.Get<Character>()?.Height ?? 1.8f, up = MathF.Atan2(to.Y + tall * .55f - Height, MathF.Max(2, far)) / Maths.Degrees, soft = 1 - MathF.Exp(-5 * Time.Delta);
            Yaw += Maths.AngleDelta(Yaw * Maths.Degrees, MathF.Atan2(to.X, to.Z) - .2f) / Maths.Degrees * soft; Pitch += (Math.Clamp(7 - up * .5f, -18, 30) - Pitch) * soft * .8f;
            room = Maths.Damp(room, Math.Clamp((tall - 1.9f) * .9f, 0, 3.4f) + Math.Clamp((far - 3) * .2f, 0, 1.8f), 3, Time.Delta);
        }
        var at = Position + Vector3.UnitY * Height;
        // Small steps and stairs must not shake the view
        focus = new(at.X, Maths.Damp(focus.Y, at.Y, 12, Time.Delta), at.Z);
        if (Vector3.Distance(focus, at) > 2) focus = at;
        var turn = Maths.Angles(Pitch, Yaw); var from = focus + Vector3.Transform(new(Shoulder + .6f * watching, 0, 0), turn); var back = Vector3.Transform(-Vector3.UnitZ, turn);
        float wish = Distance + room * watching, free = Physics.BallSweep(from, .2f, back * wish, out var hit, Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris)) ? hit.Distance : wish;
        distance = free < distance ? free : Maths.Damp(distance, free, 5, Time.Delta);
        Camera.Node.Position = from + back * distance; Camera.Node.Rotation = turn; Camera.Fov = Fov;
    }
}

/// <summary>Chooses the animation of a walking figure from what its Character does. Put it next to the Animator. Names that the model does not have are skipped.</summary>
[Menu("Gameplay", "footprints")]
public sealed class Gait : Component
{
    public string Idle { get; set; } = "Idle"; public string Walk { get; set; } = "Walk"; public string Trot { get; set; } = "Trot"; public string Run { get; set; } = "Run";
    public string Jump { get; set; } = "Jump"; public string Fall { get; set; } = "Fall"; public string Land { get; set; } = "Land";
    /// <summary>In deep water: moving, and staying in place.</summary>
    public string Swim { get; set; } = "Swim"; public string Tread { get; set; } = "Tread";
    /// <summary>Speeds in m/s at which walking and running look right. 0 measures it from the feet in the animation.</summary>
    public float WalkSpeed { get; set; } public float RunSpeed { get; set; }
    /// <summary>Footsteps by themselves. Add a Steps component to change them.</summary>
    public bool Sounds { get; set; } = true;
    /// <summary>The feet find the ground, stand still while they stand, and step around when it turns. Add a Feet component to change how.</summary>
    public bool Grounds { get; set; } = true;
    /// <summary>Off while something else plays, such as sitting or climbing.</summary>
    [Hide] public bool Control { get; set; } = true;
    float air, speed; bool jumped; (string, float)[] paces = []; Model? measured;
    (string, float)[] Paces(Model model)
    {
        if (measured == model) return paces;
        if (model.ClipIndex(Walk) < 0) model.Borrow(); measured = model; var list = new List<(string, float)>();
        void Add(string name, float set, float usual) { int i = model.ClipIndex(name); if (i >= 0) { float s = set > 0 ? set : model.Clips[i].Stride; list.Add((name, usual == 0 ? 0 : s > 0 ? s : usual)); } }
        Add(Idle, 0, 0); Add(Walk, WalkSpeed, 1.5f); Add(Trot, 0, 3.4f); Add(Run, RunSpeed, 5);
        return paces = [.. list.OrderBy(p => p.Item2)];
    }
    public override void Start() { if (Sounds && Get<Steps>() == null) Node.Add<Steps>(); if (Grounds && Get<Feet>() == null) Node.Add<Feet>(); if (Get<ModelView>()?.Model is not { } m) return; if (Get<Springs>() == null && Springs.Any(m)) Node.Add<Springs>(); if (Get<Face>() == null && Face.Any(m)) Node.Add<Face>(); }
    protected override void Apply() => measured = null;
    public override void Tick()
    {
        if (Node.Get<Animator>() is not { } figure || Node.Get<ModelView>()?.Model is not { } model) return; var feet = figure.feet; if (feet != null) feet.Off = !Control; if (!Control) return;
        float size = MathF.Max(.01f, new Vector3(Node.Matrix.M31, Node.Matrix.M32, Node.Matrix.M33).Length()); // a giant takes giant steps
        if (Node.Above<Character>() is not { Enabled: true } body)
        {
            // Something else moves it: a Traveller, a tween, code of the game
            var here = Node.Position; float went = last is { } l ? (here - l).Flat().Length() / Time.Step : 0; last = here; if (went > 60) return;
            speed = Maths.Damp(speed, went, 12, Time.Step); Step(figure, model, size); return;
        }
        bool Has(string name) => name != "" && figure.Has(name);
        if (body.Swimming && Has(Swim)) { if (feet != null) feet.Off = true; air = 0; jumped = false; float way = body.Velocity.Flat().Length(); figure.Play(way > .5f || !Has(Tread) ? Swim : Tread, .35f, speed: Math.Clamp(way / 2.3f, .8f, 1.4f)); return; }
        air = body.Grounded || body.Swimming ? 0 : air + Time.Step;
        if (air > .08f && (body.Velocity.Y > 1 || air > .3f)) { if (body.Velocity.Y < -3 && Has(Fall)) figure.Play(Fall, .35f); else if (!jumped && Has(Jump)) figure.Play(Jump, .1f, model.Clips[model.ClipIndex(Jump)].Seconds > .5f); jumped = true; return; }
        if (jumped && body.Grounded) { jumped = false; if (Has(Land) && speed < 2) figure.Overlay(Land); }
        figure.Walks = true; speed = new Vector2(figure.Going.X, figure.Going.Z).Length() * size;
        Step(figure, model, size);
    }
    Vector3? last;
    void Step(Animator figure, Model model, float size) { var ways = Paces(model); if (ways.Length > 1) figure.Blend(speed / size * (figure.feet?.Backwards(figure.Going) == true ? -1 : 1), ways); else if (ways.Length > 0) figure.Play(ways[0].Item1); }
}

/// <summary>Follows something that moves fast: cars, boats, planes, balls. Goes on the camera's node.</summary>
[Menu("Gameplay", "video")]
public sealed class Chase : Component
{
    public Node? Target { get; set; }
    public float Distance { get; set; } = 6;
    public float Height { get; set; } = 1.7f;
    /// <summary>What it looks at, above the target's origin.</summary>
    public float Aim { get; set; } = 1;
    /// <summary>How quickly it swings behind the target.</summary>
    public float Follow { get; set; } = 7;
    public float Fov { get; set; } = 55;
    /// <summary>Degrees the view widens at 300 km/h.</summary>
    public float Rush { get; set; } = 20;
    /// <summary>Also rolls and pitches with the target, for planes and spaceships.</summary>
    [Range(0, 1)] public float Bank { get; set; }
    Vector3 heading = Vector3.UnitZ, up = Vector3.UnitY, pull, velocity, last; bool placed;
    internal override void Teleported() => placed = false;
    /// <summary>Jump behind the target.</summary>
    public void Reset() => placed = false;
    public override void LateFrame()
    {
        if (Target is not { Alive: true } t) return;
        float dt = MathF.Max(1e-4f, Time.Delta); var at = t.Position;
        if (!placed) { heading = Bank > 0 ? t.Forward : t.Forward.Flat().Unit(Vector3.UnitZ); up = Vector3.UnitY; pull = velocity = default; last = at; placed = true; Get<Camera>()?.Cut(); }
        var v = (at - last) / dt; last = at; if (v.Length() > 400) v = velocity;
        pull = Maths.Damp(pull, Vector3.Transform((v - velocity) / dt, Quaternion.Conjugate(t.Rotation)).ClampLength(14), 3.5f, dt); velocity = Maths.Damp(velocity, v, 20, dt);
        float speed = velocity.Length();
        // Look where it goes, not only where it points
        var wish = speed > 6 ? Vector3.Lerp(t.Forward, velocity / speed, Bank > 0 ? .15f : .45f) : t.Forward;
        if (Bank <= 0) wish = wish.Flat();
        heading = Maths.Damp(heading, wish.Unit(heading), Follow, dt).Unit(Vector3.UnitZ); up = Maths.Damp(up, Vector3.Lerp(Vector3.UnitY, t.Up, Bank), Follow * .7f, dt).Unit(Vector3.UnitY);
        var look = at + up * Aim; var eye = look - heading * (Distance + pull.Z * .055f) + up * (Height - Aim);
        if (Physics.BallSweep(look, .3f, eye - look, out var hit, Layers.Only(Layers.World), t.Get<Body>())) eye = hit.Point + hit.Normal * .32f;
        Node.Position = eye; Node.Rotation = Maths.Look(look + heading * 3.2f - eye, up) * Maths.Angles(0, 0, -pull.X * .12f);
        if (Get<Camera>() is { } c) c.Fov = Fov + Rush * MathF.Pow(Maths.Clamp01(speed / 83), 1.3f);
    }
}

/// <summary>Looks down on a map: strategy, city builders, action seen from above. WASD, arrows or the screen edge move, the wheel zooms, the middle button or Q and E turn. Letters = false keeps the letters for the game.</summary>
[Menu("Gameplay", "map")]
public sealed class MapCamera : Component
{
    /// <summary>Followed when set, otherwise the player moves the view.</summary>
    public Node? Target { get; set; }
    public Vector3 Focus { get; set; }
    public float Distance { get; set; } = 30;
    public float Nearest { get; set; } = 8;
    public float Farthest { get; set; } = 120;
    /// <summary>Degrees it looks down, close up and far away.</summary>
    public Vector2 Tilt { get; set; } = new(38, 58);
    public float Yaw { get; set; }
    /// <summary>Moves at the edge of the screen.</summary>
    public bool Edges { get; set; }
    /// <summary>WASD, Q and E move and turn it too. Without them the arrows, the edges, the mouse and the gamepad do, and the letters are free for orders.</summary>
    public bool Letters { get; set; } = true;
    /// <summary>Half the size of the area the focus stays in. Zero is unlimited.</summary>
    public Vector2 Limit { get; set; }
    public bool Control { get; set; } = true;
    Vector3 at; float zoom, turn; bool placed;
    public override void LateFrame()
    {
        float dt = Time.Delta;
        if (Control && !Input.MouseTaken)
        {
            Distance = Math.Clamp(Distance * MathF.Exp(-Input.Wheel.Y * .16f), Nearest, Farthest);
            Yaw += (Letters ? Input.Axis(Key.Q, Key.E) * 90 * dt : 0) + (Input.Down(Key.Mouse3) ? Input.MouseDelta.X * .25f : 0) + Input.RightStick().X * 120 * dt;
        }
        if (Target is { Alive: true } t) Focus = t.Position;
        else if (Control)
        {
            var move = Letters ? Input.Move : new Vector2(Input.Axis(Key.Left, Key.Right), Input.Axis(Key.Down, Key.Up)) + Input.LeftStick();
            if (Edges && Input.Focused) { var m = Ui.Mouse; if (m.X < 6) move.X -= 1; if (m.X > Ui.Width - 6) move.X += 1; if (m.Y < 6) move.Y += 1; if (m.Y > Ui.Height - 6) move.Y -= 1; }
            Focus += Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(Yaw)) * Distance * 1.1f * dt;
            if (Limit != default) Focus = new(Math.Clamp(Focus.X, -Limit.X, Limit.X), Focus.Y, Math.Clamp(Focus.Z, -Limit.Y, Limit.Y));
            if (Terrain.Main is { } land) Focus = Focus.WithY(land.Height(Focus.X, Focus.Z));
        }
        if (!placed) { at = Focus; zoom = Distance; turn = Yaw; placed = true; }
        at = Maths.Damp(at, Focus, 9, dt); zoom = Maths.Damp(zoom, Distance, 9, dt); turn = Maths.Damp(turn, Yaw, 12, dt);
        var look = Maths.Angles(Maths.Lerp(Tilt.X, Tilt.Y, Maths.Unlerp(Nearest, Farthest, zoom)), turn);
        Node.Position = at - Vector3.Transform(Vector3.UnitZ, look) * zoom; Node.Rotation = look;
        if (Get<Camera>() is { } c) c.Ears = at - Vector3.Transform(Vector3.UnitZ, look) * MathF.Min(zoom, 6 + zoom * .12f); // hears the place it looks at, not the clouds
    }
}

/// <summary>Watches from the side: platformers, fighting games, 2.5D. The world runs along X.</summary>
[Menu("Gameplay", "gallery-horizontal")]
public sealed class SideCamera : Component
{
    public Node? Target { get; set; }
    public float Distance { get; set; } = 14;
    public float Height { get; set; } = 1.5f;
    /// <summary>Metres the target may move before the view follows.</summary>
    public Vector2 Slack { get; set; } = new(.8f, 1.2f);
    /// <summary>Metres it looks ahead at full speed.</summary>
    public float Ahead { get; set; } = 2.5f;
    Vector3 at, last; float lead; bool placed;
    public override void LateFrame()
    {
        if (Target is not { Alive: true } t) return;
        float dt = MathF.Max(1e-4f, Time.Delta); var p = t.Position + Vector3.UnitY * Height;
        if (!placed) { at = last = p; placed = true; }
        lead = Maths.Damp(lead, Math.Clamp((p.X - last.X) / dt / 6, -1, 1) * Ahead, 2, dt); last = p;
        float x = Math.Clamp(at.X, p.X - Slack.X, p.X + Slack.X), y = Math.Clamp(at.Y, p.Y - Slack.Y, p.Y + Slack.Y);
        at = new(Maths.Damp(at.X, x, 12, dt), Maths.Damp(at.Y, y, 7, dt), p.Z);
        Node.Position = at + new Vector3(lead, 0, -Distance); Node.Rotation = Quaternion.Identity;
    }
}

/// <summary>Turns around a thing while the mouse drags: product views, character screens, planets. Drifts slowly when left alone.</summary>
[Menu("Gameplay", "rotate-3d")]
public sealed class Orbit : Component
{
    public Node? Target { get; set; }
    public Vector3 Focus { get; set; }
    public float Distance { get; set; } = 5;
    public Vector2 Zoom { get; set; } = new(1.5f, 20);
    public float Yaw { get; set; }
    public float Pitch { get; set; } = 12;
    public Vector2 PitchLimit { get; set; } = new(-10, 80);
    /// <summary>Degrees per second while nobody touches it.</summary>
    public float Drift { get; set; } = 4;
    float idle = 9, yaw, pitch, distance; bool placed;
    public override void LateFrame()
    {
        float dt = Time.Delta; idle += dt;
        if (!Input.MouseTaken && Input.Down(Key.Mouse1)) { Yaw += Input.MouseDelta.X * .3f; Pitch += Input.MouseDelta.Y * .3f; idle = 0; }
        var stick = Input.RightStick(); if (stick != default) { Yaw += stick.X * 140 * dt; Pitch -= stick.Y * 90 * dt; idle = 0; }
        if (!Input.MouseTaken && Input.Wheel.Y != 0) { Distance = Math.Clamp(Distance * MathF.Exp(-Input.Wheel.Y * .12f), Zoom.X, Zoom.Y); idle = 0; }
        if (idle > 3) Yaw += Drift * dt * Maths.Clamp01(idle - 3);
        Pitch = Math.Clamp(Pitch, PitchLimit.X, PitchLimit.Y);
        if (!placed) { yaw = Yaw; pitch = Pitch; distance = Distance; placed = true; }
        yaw = Maths.Damp(yaw, Yaw, 14, dt); pitch = Maths.Damp(pitch, Pitch, 14, dt); distance = Maths.Damp(distance, Distance, 10, dt);
        var look = Maths.Angles(pitch, yaw); var at = (Target is { Alive: true } t ? t.Position : default) + Focus;
        Node.Position = at - Vector3.Transform(Vector3.UnitZ, look) * distance; Node.Rotation = look;
    }
}

/// <summary>Flies anywhere: WASD, Q and E for down and up, Shift is fast. For looking around while building.</summary>
[Menu("Gameplay", "plane")]
public sealed class FreeCamera : Component
{
    public float Speed { get; set; } = 8;
    float yaw, pitch; Vector3 velocity;
    public override void Start() { var a = Node.Angles; (pitch, yaw) = (a.X, a.Y); App.MouseLook = true; }
    public override void Frame()
    {
        var look = Input.Look; yaw += look.X; pitch = Math.Clamp(pitch + look.Y, -89, 89); Node.Rotation = Maths.Angles(pitch, yaw);
        Speed = Math.Clamp(Speed * MathF.Exp(Input.Wheel.Y * .15f), .5f, 400);
        var m = Input.Move; var wish = Vector3.Transform(new(m.X, Input.Axis(Key.Q, Key.E), m.Y), Node.Rotation) * Speed * (Input.Down(Key.LeftShift) ? 5 : 1);
        velocity = Maths.Damp(velocity, wish, 10, Time.Delta); Position += velocity * Time.Delta;
    }
}
