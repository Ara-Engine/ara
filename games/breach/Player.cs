/// <summary>The one who came to bring the mast down. Sees through their eyes, with a real body below and both hands on the weapon.</summary>
sealed class Soldier : Component
{
    /// <summary>Something held in both hands. Offsets are from the camera to its grip.</summary>
    sealed class Weapon
    {
        public required string Name; public required Node Node; public required Gun Gun; public Node? Magazine;
        public required Vector3 Hip, Aim; public required Hold Left; public float Zoom, Kick, Back;
    }

    public static Soldier? Me { get; private set; }
    public FirstPerson View = null!; public Health Life = null!;
    public int Grenades = 3, Charges = 3, Shots, Hits;
    readonly List<Weapon> weapons = []; readonly List<Node> placed = [];
    Weapon held = null!; Weapon? next; ModelView body = null!; Animator figure = null!, shade = null!; Grip grip = null!, hold = null!;
    float aim, sprint, near, draw = 1, throwing, nextStep; Vector2 lag; Vector3 kick, kickSpeed, turn, turnSpeed; Vector3 bend;

    public Gun Gun => held.Gun; public string Holding => held.Name; public float Aiming => aim; public int Placed => placed.Count(n => n.Alive);
    /// <summary>What pressing "Use" would do now.</summary>
    public (string text, Action act)? Offer { get; private set; }
    /// <summary>Something worth a charge is within reach.</summary>
    public bool CanPlace { get; private set; }
    public float Spread => Gun.Spread * (1 - aim * .85f) + View.Body.Velocity.Flat().Length() * .22f * (1 - aim * .6f) + (View.Body.Grounded ? 0 : 2);

    public override void Start()
    {
        Me = this; Hud.Clear();
        Input.Bind("Fire", Pad.RightTrigger, Key.Mouse1); Input.Bind("Aim", Pad.LeftTrigger, Key.Mouse2); Input.Bind("Reload", Pad.X, Key.R); Input.Bind("Switch weapon", Pad.Y, Key.Q);
        Input.Bind("Use", Pad.X, Key.E); Input.Bind("Grenade", Pad.RightShoulder, Key.G); Input.Bind("Place charge", Pad.LeftShoulder, Key.F); Input.Bind("Detonate", Pad.Down, Key.T);
        var c = Node.Need<Character>(); c.Height = 1.78f; c.Radius = .32f;
        View = Node.Add<FirstPerson>(v => { v.WalkSpeed = 3.6f; v.RunSpeed = 6.6f; v.EyeHeight = 1.68f; v.Bob = .7f; });
        Life = Node.Add<Health>(h => { h.Max = 100; h.Regain = 22; h.Rest = 4.5f; h.Team = 1; }); Life.Hurt += Hurt; Life.Died += _ => Fall();
        Node.Name = "Soldier";

        // One figure without a head for the eyes, one with it for the shadow
        (body, figure) = Figure(); body.Hide("Bip01 Head"); body.Shadows = false; (var shadow, shade) = Figure(); shadow.OnlyShadow = true;
        grip = body.Node.Add<Grip>(); hold = shade.Node.Add<Grip>();

        var eyes = View.Camera.Node;
        void Add(string name, Mesh mesh, Vector3 hip, Vector3 aimed, Hold left, Vector3 end, float zoom, float up, float back, Action<Gun> setup)
        {
            var n = eyes.Spawn(name, hip); n.Add<MeshView>(v => { v.Mesh = mesh; v.Shadows = false; });
            var gun = n.Add<Gun>(g => { g.Muzzle = end; g.Owner = Node; g.Reserve = 0; setup(g); });
            gun.Aim = () => (eyes.Position, eyes.Forward);
            gun.Fired += Fired; gun.Struck += (hit, life) => { if (life is { Team: 2 }) { ++Hits; Hud.Hit(life.Dead); } }; gun.Emptied += () => { Sound.Play("engine/sounds/tick", .5f); Reload(); };
            weapons.Add(new() { Name = name, Node = n, Gun = gun, Hip = hip, Aim = aimed, Left = left, Zoom = zoom, Kick = up, Back = back }); n.Active = false;
        }
        Add("Carbine", Arms.Carbine.Value, new(.145f, -.205f, .35f), new(0, -Arms.SightLine, .15f), Arms.CarbineHand, Arms.CarbineEnd, 52, .55f, .032f,
            g => { g.Damage = 34; g.Rate = 720; g.Spread = .55f; g.Punch = 7; g.Magazine = 30; g.Reserve = 180; g.ReloadTime = 2.1f; g.Loudness = .7f; });
        weapons[0].Magazine = weapons[0].Node.Spawn("Magazine"); weapons[0].Magazine!.Add<MeshView>(v => { v.Mesh = Arms.Magazine.Value; v.Shadows = false; });
        Add("Launcher", Arms.Launcher.Value, new(.15f, -.21f, .31f), new(0, -Arms.LauncherSight, .17f), Arms.LauncherHand, Arms.LauncherEnd, 58, 2.6f, .07f,
            g => { g.Auto = false; g.Rate = 95; g.Spread = .3f; g.Magazine = 6; g.Reserve = 12; g.ReloadTime = 3.2f; g.Flash = 1.4f; g.Loudness = .8f; g.Sound = "engine/sounds/boom_small"; g.Pellets = 0; });
        weapons[1].Gun.Fired += Shell; held = weapons[0]; held.Node.Active = true; Refill();
    }
    (ModelView, Animator) Figure()
    {
        var n = World.Spawn("Body", Position); n.Helper = true; var v = n.Add<ModelView>(m => m.Model = Model.Load("engine/models/soldier.glb")); var a = n.Add<Animator>();
        a.Play("idle", 0); a.Overlay("aim", "Bip01 Spine", 0, hold: true); return (v, a);
    }
    public override void Stop() { if (Me == this) Me = null; foreach (var v in (Animator[])[figure, shade]) if (v is { Alive: true }) v.Node.Destroy(); }

    [Command("Fills guns, grenades and charges, and heals", Cheat = true)] public void Refill() { weapons[0].Gun.Reserve = 180; weapons[1].Gun.Reserve = 12; Grenades = 3; Charges = 3; Life.Heal(100); Sound.Play("engine/sounds/pickup", .6f); }
    void Reload() { if (Gun.Reloading || Gun.Loaded >= Gun.Magazine || Gun.Reserve <= 0) return; Gun.Reload(); Sound.Play("engine/sounds/reload", .8f); }

    // ---- what the hands do
    void Fired()
    {
        ++Shots; float steady = 1 - aim * .35f; View.Kick(held.Kick * steady, Rng.Game.Range(-.28f, .28f) * held.Kick * steady);
        kickSpeed += new Vector3(Rng.Game.Range(-.1f, .1f), .12f, -held.Back * 46) * steady; turnSpeed += new Vector3(-held.Kick * 95, Rng.Game.Range(-40, 40) * held.Kick, Rng.Game.Range(-60, 60) * held.Kick) * steady;
        Camera.Shake(.03f + held.Back * .8f); Input.Rumble(.2f, .5f, .07f);
        if (held.Magazine != null) Casing();
    }
    void Casing()
    {
        var at = held.Node.ToWorld(new(.03f, .07f, .035f)); var n = World.Show(Case.Value, null, at, held.Node.Rotation, BodyKind.Dynamic); n.Helper = true; World.After(6, n.Destroy, n);
        var b = n.Get<Body>()!; b.Layer = Layers.Debris; b.Mass = .02f; b.Velocity = View.Body.Velocity + Vector3.Transform(new(Rng.Game.Range(1.6f, 2.6f), Rng.Game.Range(1, 2), Rng.Game.Range(-.6f, .2f)), held.Node.Rotation); b.Spin = Rng.Game.Direction * 25;
    }
    static readonly Lazy<Mesh> Case = new(() => Mesh.Build(b => { b.Detail = false; b.Part(new(new Color(.72f, .53f, .25f), .3f, 1)).Capsule(default, .0048f, .036f, 8); }));
    /// <summary>The launcher's round is a thing of its own: it flies, bounces off nothing and goes off.</summary>
    void Shell()
    {
        var eye = View.Camera.Node; var way = eye.Forward; var from = eye.Position + way * .5f;
        var n = World.Show(Arms.Shell.Value, null, Vector3.Lerp(Gun.End, from, .5f), Maths.Look(way), BodyKind.Dynamic); n.Name = "Shell"; var b = n.Get<Body>()!; b.Shapes = [Shape.Ball(.03f)]; b.Fast = true; b.Mass = .3f; b.Drag = 0; b.Layer = Layers.Projectiles; b.Velocity = way * 62 + Vector3.UnitY * 1.2f;
        n.Add<Explosive>(e => { e.Radius = 5.2f; e.Damage = 130; e.Force = 21; e.Impact = 2; e.From = Node; }); n.Add<Trail>(t => { t.Width = .05f; t.Life = .35f; t.Add = false; t.Color = new(.8f, .8f, .8f, .4f); }); World.After(9, n.Destroy, n);
    }
    void Throw()
    {
        --Grenades; throwing = 1; Sound.Play("engine/sounds/whoosh", .5f); var eye = View.Camera.Node; var way = eye.Forward;
        World.After(.22f, () =>
        {
            var n = World.Show(Arms.Grenade.Value, null, eye.Position + way * .45f - eye.Right * .2f, eye.Rotation, BodyKind.Dynamic); n.Name = "Grenade"; var b = n.Get<Body>()!; b.Mass = .4f; b.Fast = true; b.Bounce = .3f; b.Velocity = way * 16 + Vector3.UnitY * 3.4f + View.Body.Velocity; b.Spin = Rng.Game.Direction * 8;
            n.Add<Explosive>(e => { e.Radius = 6; e.Damage = 170; e.Force = 21; e.Fuse = 2.6f; e.From = Node; });
        }, Node);
    }
    /// <summary>Where a charge would stick, if something solid is within reach.</summary>
    bool Spot(out Hit hit) { var e = View.Camera.Node; return Physics.Ray(e.Position, e.Forward, out hit, 2.4f, Layers.Only(Layers.World, Layers.Doors, Layers.Vehicles, Layers.Props)); }
    void Place(Hit hit)
    {
        --Charges; throwing = 1; var up = MathF.Abs(hit.Normal.Y) > .8f ? Node.Forward : Vector3.UnitY; var n = World.Spawn("Charge", hit.Point, Maths.Look(hit.Normal, up)); n.Add<MeshView>(v => v.Mesh = Arms.Charge.Value);
        if (hit.Node is { } on && on.Get<Breakable>() != null | on.Get<Body>()?.Kind == BodyKind.Dynamic) n.SetParent(on);
        var led = n.Spawn("Led", new(.034f, .024f, .093f)); led.Add<MeshView>(v => { v.Mesh = Mesh.Ball(.006f); v.Material = Arms.Led; }); led.Add<Light>(l => { l.Color = new(1, .08f, .04f); l.Power = 1.5f; l.Range = 2; }); led.Add<Led>();
        n.Add<Explosive>(e => { e.Radius = 6.5f; e.Damage = 170; e.Force = 27; e.From = Node; }); placed.Add(n); Sound.Play("engine/sounds/ui_ok", .5f); Foley.Hit(hit.Point, Foley.Of(hit.Node, hit.Point), 3, 2);
    }
    void Detonate()
    {
        float wait = 0; Sound.Play("engine/sounds/beep", .6f);
        foreach (var n in placed.Where(n => n.Alive)) { World.After(.12f + wait, () => n.Get<Explosive>()?.Explode(Node), n); wait += .13f; } placed.Clear();
    }

    public override void Tick()
    {
        if (Life.Dead || Mission.Over) return; Offer = null;
        foreach (var hit in Physics.Overlap(Shape.Ball(2.1f), Position + Vector3.UnitY * .8f, Quaternion.Identity, Layers.Only(Layers.World, Layers.Props))) if (hit.Node?.Above<Supplies>() is { Empty: false } s) Offer = ("Take ammunition", () => s.Take(this));
        if (Input.Pressed("Use") && Offer is { } o) o.act();
        bool busy = Gun.Reloading || draw < .8f || throwing > .2f; aim = Maths.Toward(aim, Input.Down("Aim") && !busy ? 1 : 0, Time.Step * 6);
        Gun.Trigger = Input.Down("Fire") && !busy && sprint < .3f && near < .6f; View.WalkSpeed = Maths.Lerp(3.6f, 2.1f, aim);
        if (Input.Pressed("Reload") && Offer == null) Reload(); if (Input.Pressed("Grenade") && Grenades > 0 && !busy) Throw(); if (Input.Pressed("Detonate") && Placed > 0) Detonate();
        bool wall = Spot(out var at); CanPlace = wall && Charges > 0 && (at.Node?.Get<Breakable>() != null || at.Node?.Get<Health>() != null); if (Input.Pressed("Place charge") && Charges > 0 && !busy && wall) Place(at);
        if (next == null && !Gun.Reloading) { var want = Input.Pressed("Switch weapon") || Input.Wheel.Y != 0 ? weapons[(weapons.IndexOf(held) + 1) % weapons.Count] : Input.Pressed(Key.D1) ? weapons[0] : Input.Pressed(Key.D2) ? weapons[1] : held; if (want != held) next = want; }
        if (next != null) { draw = Maths.Toward(draw, 0, Time.Step * 5); if (draw <= 0) { held.Node.Active = false; held = next; next = null; held.Node.Active = true; Sound.Play("engine/sounds/slide", .4f); } } else draw = Maths.Toward(draw, 1, Time.Step * 4);
        if (Position.Y < -40) Life.Take(new(999));
    }

    public override void LateFrame()
    {
        if (body is not { Alive: true } || Life.Dead) return;
        float dt = Time.Delta; var eyes = View.Camera.Node; var move = View.Body.Velocity.Flat(); float speed = move.Length(); View.Fov = Maths.Lerp(74, held.Zoom, Maths.Smooth(0, 1, aim)); if (aim > 0) View.Camera.Fov = Maths.Damp(View.Camera.Fov, View.Fov, 18, dt);

        // Springs: the kick of a shot, and a weapon that trails behind quick turns
        for (int i = 0; i < 2; ++i) { float h = dt / 2; kickSpeed += (-kick * 420 - kickSpeed * 26) * h; kick += kickSpeed * h; turnSpeed += (-turn * 340 - turnSpeed * 24) * h; turn += turnSpeed * h; }
        var look = View.Control ? Input.Look : default; lag = Vector2.Lerp(lag, new Vector2(Math.Clamp(look.X / MathF.Max(dt, .001f), -300, 300), Math.Clamp(look.Y / MathF.Max(dt, .001f), -300, 300)) * .014f, 1 - MathF.Exp(-10 * dt));
        sprint = Maths.Damp(sprint, View.Running && speed > 4.5f ? 1 : 0, 9, dt); throwing = Maths.Toward(throwing, 0, dt * 2.2f);
        var ahead = Vector3.Transform(Vector3.UnitZ, eyes.Rotation); near = Maths.Damp(near, Physics.BallSweep(eyes.Position, .06f, ahead * .95f, out var wall, Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris, Layers.Projectiles)) ? Maths.Clamp01((.95f - wall.Distance) / .55f) : 0, 14, dt);

        float t = (float)Time.Now, still = 1 - aim * .85f, walk = Maths.Clamp01(speed / 4) * (View.Body.Grounded ? 1 : 0), away = MathF.Max(1 - Maths.Smooth(0, 1, draw), Maths.Smooth(0, 1, MathF.Min(1, throwing * 1.6f)) * .55f); nextStep += speed * dt * (View.Running ? 2.4f : 3.6f);
        var at = Vector3.Lerp(held.Hip, held.Aim, Maths.Smooth(0, 1, aim)) + kick
            + new Vector3(MathF.Sin(t * 1.1f) * .0022f + MathF.Sin(nextStep) * .008f * walk, MathF.Sin(t * 1.7f) * .0026f - MathF.Abs(MathF.Cos(nextStep)) * .009f * walk, 0) * still + new Vector3(-lag.X * .004f, lag.Y * .004f, 0) * still
            + sprint * new Vector3(-.03f, -.05f, -.05f) + near * new Vector3(-.02f, -.05f, -.2f) + away * new Vector3(.02f, -.34f, -.06f) + new Vector3(0, -Maths.Clamp01(-View.Body.Velocity.Y * .05f) * .04f, 0);
        var angles = turn + new Vector3(lag.Y * .55f, -lag.X * .55f, -lag.X * .5f) * still + sprint * new Vector3(14, -48, 12) + near * new Vector3(-38, -14, 8) + away * new Vector3(38, -10, 0) + new Vector3(MathF.Sin(t * 1.3f) * .35f, MathF.Sin(t * .9f) * .35f, MathF.Sin(nextStep) * 1.2f * walk) * still;
        var left = held.Left; float hand = 1;
        if (Gun.Reloading) Loading(Gun.Progress, ref at, ref angles, ref left); else if (held.Magazine is { } m) { m.Active = true; m.LocalPosition = default; }
        if (throwing > 0) hand = 1 - Maths.Smooth(0, 1, MathF.Min(1, throwing * 2));
        held.Node.LocalPosition = at; held.Node.LocalRotation = Maths.Angles(angles);

        // The body stands so that its neck is under the eyes
        foreach (var g in (Grip[])[grip, hold]) { g.Item = held.Node; g.Right = Arms.PistolGrip; g.Left = left; g.LeftWeight = hand; } var facing = Maths.Yaw(View.Yaw); bend = Maths.Damp(bend, new Vector3(0, 0, -.02f - Maths.Clamp01(View.Pitch / 80) * .24f), 12, dt);
        foreach (var a in (Animator[])[figure, shade]) { a.Node.Rotation = facing; a.Node.Position = Position + Vector3.Transform(bend, facing) - Vector3.UnitY * (View.Crouching ? .0f : 0); if (View.Crouching && speed < .4f) a.Play("crouch", .2f); else a.Blend(speed, ("idle", 0), ("walk", 1.5f), ("run", 4.4f)); }
    }
    /// <summary>The weapon tips over, the left hand takes the empty magazine away and brings a full one.</summary>
    void Loading(float k, ref Vector3 at, ref Vector3 angles, ref Hold left)
    {
        float tip = Maths.Smooth(0, .14f, k) * (1 - Maths.Smooth(.86f, 1, k)); at += tip * new Vector3(-.02f, .035f, -.07f); angles += tip * new Vector3(-16, 6, -34); angles.X += MathF.Sin(Maths.Unlerp(.7f, .8f, k) * MathF.PI) * -5;
        var well = Arms.MagazineHand; var pouch = new Vector3(-.09f, -.32f, -.13f); float down = Maths.Smooth(.24f, .42f, k) * (1 - Maths.Smooth(.5f, .7f, k));
        left = Hold.Mix(left, well, Maths.Smooth(.05f, .2f, k) * (1 - Maths.Smooth(.8f, .95f, k))); left = left with { At = left.At + pouch * down };
        if (held.Magazine is not { } m) return; m.Active = k is < .42f or > .5f; m.LocalPosition = pouch * down;
    }

    void Hurt(Damage d) { Hud.Hurt(d.From?.Position ?? d.Point, d.Amount); Camera.Shake(.12f + d.Amount * .008f); View.Kick(Rng.Game.Range(-1f, 1.6f), Rng.Game.Range(-1.6f, 1.6f)); Sound.Play("engine/sounds/hit_soft", .7f); Input.Rumble(.6f, .4f, .15f); }
    void Fall()
    {
        View.Control = false; View.Body.Wish = default; Gun.Trigger = false; held.Node.Active = false; body.Node.Destroy(); shade.Node.Destroy(); 
        World.Tween(1.1f, k => View.EyeHeight = Maths.Lerp(1.68f, .22f, k), Ease.InOut);
        World.After(1.4f, () => Mission.End(false), Node);
    }
}
/// <summary>The red light of a charge.</summary>
sealed class Led : Component { public override void Frame() { bool on = Time.Now % .8 < .12; Get<MeshView>()!.Glow = on ? Color.White : Color.Black; Get<Light>()!.Power = on ? 1.5f : 0; } }
