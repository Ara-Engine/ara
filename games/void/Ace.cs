/// <summary>The player's hands on a ship: stick, guns, missiles and the camera.</summary>
sealed class Ace : Component
{
    public static Ace? Now { get; private set; }
    public Craft Me { get; private set; } = null!; public Health? Target { get; private set; } public float Lock { get; private set; } public Vector3 Lead { get; private set; } public bool Cockpit { get; private set; }
    /// <summary>A pilot made of code flies instead, for pictures and tests.</summary>
    public bool Demo { get; set; }
    /// <summary>The camera stands beside the hangar for a moment and watches the ship leave.</summary>
    public float Watch { get; set; }
    Camera eye = null!; Chase chase = null!; SoundSource roar = null!; float hum; bool warned; Vector3 post;
    static void Controls()
    {
        Input.Bind("Fire", Pad.A, Key.Mouse1); Input.Bind("Missile", Pad.B, Key.Mouse2); Input.Bind("Boost", Pad.LeftStick, Key.LeftShift); Input.Bind("Next target", Pad.X, Key.Tab, Key.T); Input.Bind("Nearest target", Pad.Y, Key.R, Key.F); Input.Bind("Drift", Pad.RightStick, Key.C); Input.Bind("Camera", Pad.Back, Key.V);
    }
    public override void Start()
    {
        Now = this; Controls(); Me = Get<Craft>()!; Me.Fly.Player = !Demo; Me.Fly.Throttle = .7f; if (Demo) Node.Add<Pilot>(p => (p.Skill, p.Strike) = (.9f, true)); App.MouseLook = true;
        eye = Ara.Camera.Main ?? World.Camera(Position, Position + Node.Forward); eye.Far = 60000; chase = eye.Get<Chase>() ?? eye.Node.Add<Chase>(); chase.Target = Node; chase.Bank = 1; chase.Distance = 21; chase.Height = 5.6f; chase.Aim = 2.2f; chase.Follow = 6; chase.Fov = 62; chase.Rush = 22; chase.Enabled = Watch <= 0; if (Watch <= 0) chase.Reset(); else post = Position + Vector3.Transform(new(34, 5, 125), Node.Rotation);
        roar = Node.Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/thruster.ogg"); s.Spatial = false; s.Gain = 0; s.Bus = Bus.Engine; });
        Me.Life.Hurt += d => { if (d.From is { Alive: true } f) Hud.Hurt(f.Position, d.Amount / 40); Ara.Camera.Shake(.22f); }; Me.Lost += _ => { chase.Enabled = false; Ara.Camera.Shake(1); Now = null; };
    }
    public override void Stop() { if (Now == this) Now = null; }
    public override void Tick()
    {
        var fly = Me.Fly; if (Target is not { Alive: true, Dead: false }) Target = Nearest(); if (Target is not { } t) { Lock = 0; Lead = default; } else Lead = Maths.Lead(Position, t.Position, (t.Get<Craft>()?.Velocity ?? default) - Me.Velocity, Bolts.Speed);
        bool seen = Target != null && Vector3.Distance(Target.Position, Position) < 1700 && Vector3.Dot((Target.Position - Position).Unit(), Node.Forward) > .93f; Lock = seen && Me.Missiles > 0 ? MathF.Min(1, Lock + Time.Step / 1.1f) : 0;
        if (Demo) { if (Lock >= 1 && Rng.Game.Chance(.006f)) Me.Launch(Target!); return; }
        if (Mission.Over) { fly.Player = false; fly.Throttle = .2f; fly.Stick = default; Me.Trigger = false; return; }
        if (Input.Pressed("Next target")) Target = Next(); if (Input.Pressed("Nearest target")) Target = Ahead() ?? Nearest(); if (Input.Pressed("Camera")) { Cockpit = !Cockpit; chase.Enabled = !Cockpit; Get<MeshView>()!.Enabled = !Cockpit; if (!Cockpit) chase.Reset(); eye.Cut(); }
        bool boost = Input.Down("Boost"); if (boost) fly.Throttle = 1.65f; else if (fly.Throttle > 1) fly.Throttle = 1; fly.Assist = Input.Down("Drift") ? 0 : .75f;
        Me.Trigger = Input.Down("Fire"); Me.Aim = Lead != default && Vector3.Dot((Lead - Position).Unit(), Node.Forward) > .9993f ? Lead : default; // helps a little when the aim is nearly right
        if (Input.Pressed("Missile")) { if (Lock >= 1) { Me.Launch(Target!); Lock = 0; } else Sound.Play("engine/sounds/ui_error", .5f); } if (Me.Overheated != warned) { warned = Me.Overheated; if (warned) Sound.Play("engine/sounds/beep", .5f, .7f); }
        // Coming home fills the racks and mends the hull
        if (Carrier.Now is { } c && (Me.Missiles < 8 || Me.Hurt > .02f) && Vector3.Distance(c.Node.ToLocal(Position) with { Y = 0 }, new(MathF.Sign(c.Node.ToLocal(Position).X) * 52, 0, 170)) < 75) { Me.Refit(); Sound.Play("engine/sounds/pickup", .8f); Mission.Say("Halcyon", "Racks full, plates mended. Go."); }
    }
    static IEnumerable<Health> Foes() => Craft.All.Where(c => c.Team == 2 && c.Alive).Select(c => c.Life).Concat(Dreadnought.Now is { Dying: false } d ? d.Shielded ? d.Generators.Where(g => !g.Dead) : [d.Core] : []);
    Health? Nearest() => Foes().MinBy(h => Vector3.Distance(h.Position, Position));
    Health? Ahead() => Foes().Where(h => Vector3.Dot((h.Position - Position).Unit(), Node.Forward) > .5f).MaxBy(h => Vector3.Dot((h.Position - Position).Unit(), Node.Forward));
    Health? Next() { var all = Foes().OrderBy(h => h.Node.Id).ToList(); return all.Count == 0 ? null : all[(all.IndexOf(Target!) + 1) % all.Count]; }
    public override void Frame()
    {
        float push = Me.Velocity.Length() / 190; hum = Maths.Damp(hum, Me.Fly.Throttle, 4, Time.Delta); roar.Gain = Mission.Over ? 0 : .16f + .3f * MathF.Min(1.6f, hum); roar.Pitch = .55f + .35f * MathF.Min(1.6f, hum) + push * .12f;
    }
    public override void LateFrame()
    {
        if (Watch > 0) { eye.Position = post; eye.Node.Rotation = Maths.Look(Position + Me.Velocity * .06f - post); eye.Fov = 34; if ((Watch -= Time.Delta) <= 0) { chase.Enabled = true; chase.Reset(); eye.Cut(); } return; }
        if (!Cockpit) return; eye.Position = Node.ToWorld(new(0, 1.35f, 2.2f)); eye.Node.Rotation = Node.Rotation; eye.Fov = 72;
    }
}
