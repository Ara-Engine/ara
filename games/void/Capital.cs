/// <summary>A gun on a big ship. It turns on its own towards whatever comes close, and can be shot off.</summary>
sealed class Turret : Component
{
    public int Team { get; set; } = 1; public float Range { get; set; } = 1250;
    public Health Life { get; private set; } = null!; Node head = null!; Craft? target; float next; int barrel, turn; Vector3 error;
    public static Turret Add(Node ship, Vector3 at, int team) { var n = ship.Spawn("Turret", at); if (at.Y < 0) n.LocalRotation = Maths.Angles(0, 0, 180); return n.Add<Turret>(t => t.Team = team); }
    public override void Start()
    {
        head = Node.Spawn("Head"); head.Add<MeshView>(v => v.Mesh = Yard.Turret(Team == 1)); turn = Rng.Game.Range(0, 40); if (Team == 2) head.LocalScale = new(1.35f);
        Life = Node.Add<Health>(h => { h.Max = 170; h.Team = Team; }); Life.Died += _ => { Fx.Explosion(Position, 14); var stump = Node.Parent!; var at = Node.LocalPosition; Node.Destroy(); Wound(stump, at, 1.6f); }; Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Size = new(6, 5, 8); b.Offset = new(0, 2, 0); });
    }
    /// <summary>Gas burning out of a hole in a hull.</summary>
    public static void Wound(Node hull, Vector3 at, float size) { var n = hull.Spawn("Wound", at); n.LocalRotation = Maths.Look(new Vector3(Rng.Game.Range(-.4f, .4f), MathF.Sign(at.Y), Rng.Game.Range(-.8f, .1f))); n.Add<Jet>(j => { j.Length = 9 * size; j.Radius = size; j.Color = new(1, .5f, .2f); j.Turbulence = 1; j.Speed = 26; j.Brightness = 14; }); }
    public override void Tick()
    {
        if (++turn % 40 == 0 || target is not { Alive: true }) { target = null; float best = Range; foreach (var c in Craft.All) { float d = Vector3.Distance(c.Position, Position); if (c.Team != Team && c.Alive && d < best && Vector3.Dot(c.Position - Position, Node.Up) > -.12f * d) (target, best) = (c, d); } error = Rng.Game.InSphere; }
        if (target is not { Alive: true } t) return;
        float far = Vector3.Distance(t.Position, Position); var aim = Maths.Lead(Position, t.Position, t.Velocity, Bolts.Speed) + error * far * .035f; var way = (aim - head.Position).Unit(); if (Vector3.Dot(way, Node.Up) < -.15f || far > Range * 1.15f) { target = null; return; }
        head.Rotation = Maths.Look(Maths.Toward(head.Forward, way, 1.5f * Time.Step), Node.Up); if ((next -= Time.Step) > 0 || Vector3.Dot(head.Forward, way) < .998f) return;
        next = barrel % 6 == 5 ? 1.5f : .16f; float s = barrel++ % 2 == 0 ? .95f : -.95f; var from = head.ToWorld(new(s, 1.7f, 9.6f)); Bolts.Fire(from, head.Forward, default, Team == 1 ? 16 : 4, Team, Node, Range * 1.2f); Fx.Flash(from, Team == 1 ? Yard.Blue : Yard.Red, 900, 40, 0, .08f);
        Sound.Pick("engine/sounds/laser")?.Play(from, .7f, .5f, 700, Bus.Effects, 20); if (barrel % 6 == 0) error = Rng.Game.InSphere;
    }
}

/// <summary>The ship to protect.</summary>
sealed class Carrier : Component
{
    public static Carrier? Now { get; private set; }
    public Health Life { get; private set; } = null!; bool gone;
    protected override bool InEditor => true;
    public override void Start()
    {
        Now = this; Node.Add<MeshView>(v => v.Mesh = Yard.Halcyon); Node.Add<Body>(b => { b.Kind = BodyKind.Static; b.Fit = Fit.Exact; }); Life = Node.Add<Health>(h => { h.Max = 5000; h.Team = 1; }); Life.Died += _ => End(); float worst = 1;
        Life.Hurt += d => { if (Life.Share < worst - .17f) { worst = Life.Share; Turret.Wound(Node, new Vector3(Rng.Game.Range(-16f, 16f), 30, Rng.Game.Range(-140f, 110f)), 3); } };
        foreach (var g in Yard.HalcyonGuns) Turret.Add(Node, g, 1);
        foreach (var at in Yard.HalcyonJets) { var n = Node.Spawn("Engine", at); n.LocalRotation = Maths.Yaw(180); n.Add<Jet>(j => { j.Length = 60; j.Radius = 6.4f; j.Color = "#5fb2ff"; j.Brightness = 22; j.Turbulence = .3f; j.Speed = 90; j.Diamonds = .4f; j.Light = at.Y > 0; }); }
        foreach (float s in (float[])[1, -1]) Node.Spawn("Hangar", new(s * 52, 5.5f, 124)).Add<Light>(l => { l.Color = "#cfe4ff"; l.Power = 900; l.Range = 60; l.Radius = 3; l.Shadows = false; });
        Node.Spawn("Hum").Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/hum.ogg"); s.Range = 700; s.Near = 90; s.Gain = .5f; s.Pitch = .5f; });
    }
    public override void Stop() { if (Now == this) Now = null; }
    void End()
    {
        if (gone) return; gone = true; Mission.End(false, "The Halcyon is lost"); for (int i = 0; i < 16; ++i) { int k = i; World.After(i * .32f, () => { if (Node.Alive) Fx.Explosion(Node.ToWorld(new(Rng.Game.Range(-30f, 30f), Rng.Game.Range(-15f, 30f), 200 - k * 26)), Rng.Game.Range(18f, 42f)); }, Node); }
        World.After(5.4f, () => { Fx.Explosion(Position, 170); Fx.Flash(Position, new(1, .8f, .6f), 1e6f, 3000, .1f, 2); Now = null; Node.Destroy(); }, Node);
    }
}

/// <summary>The enemy flagship. Four generators hold its shield; without them the reactor on its back lies open. Its main gun hits the carrier while anyone waits.</summary>
sealed class Dreadnought : Component
{
    public static Dreadnought? Now { get; private set; }
    public readonly List<Health> Generators = []; public Health Core { get; private set; } = null!; public bool Shielded => Generators.Any(g => g.Alive && !g.Dead); public bool Dying { get; private set; }
    public float Charge { get; private set; } readonly Node[] parts = new Node[3]; Material shell = null!; MeshView bubble = null!; MeshView? beam; Material? ray; double flared = -9, arrived; float speed; Node heart = null!; bool open;
    static Material Light(Color c, float power) => new(Color.Black, 1) { Glow = c, GlowPower = power };
    public static Mesh Foot => field ??= Mesh.Build(b => { b.Part(new("#2b2d31", .45f, .85f)); b.Lathe(default, [new(0, -2), new(6, -2.5f), new(8.6f, -5), new(9.4f, -9), new(7, -13), new(0, -13)], 24); b.Part(Light("#ff5a2a", 7)); b.Ball(new(0, 1.5f, 0), 4.6f, 24); });

    public override void Start()
    {
        Now = this; arrived = Time.Now; Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Fit = Fit.Exact; }); Node.Add<Health>(h => { h.Max = 1e6f; h.Team = 2; h.Immune = true; });
        for (int i = 0; i < 3; ++i) { parts[i] = Node.Spawn("Hull"); parts[i].Add<MeshView>(v => v.Mesh = Yard.Scourge[i]); }
        foreach (var g in Yard.ScourgeGuns) Turret.Add(Node, g, 2);
        foreach (var at in Yard.ScourgeJets) { var n = Node.Spawn("Engine", at); n.LocalRotation = Maths.Yaw(180); n.Add<Jet>(j => { j.Length = 95; j.Radius = 12; j.Color = "#ff6a2c"; j.Brightness = 20; j.Turbulence = .35f; j.Speed = 110; j.Diamonds = .3f; j.Light = at.X == 0; }); }
        var glass = Surfaces.Shield(Yard.Red, 6, 1.6f);
        foreach (var at in Yard.ScourgeShields)
        {
            var n = Node.Spawn("Generator", at);
            if (at.Y < 0) n.LocalRotation = Maths.Angles(0, 0, 180); n.Add<MeshView>(v => v.Mesh = Foot); var dome = n.Spawn("Dome", new(0, 0, 0)); dome.LocalScale = new(8.4f); dome.Add<MeshView>(v => { v.Mesh = Mesh.Ball(1, 32); v.Material = glass; v.Shadows = false; }); n.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Fit = Fit.Ball; b.Size = new(18); });
            var h = n.Add<Health>(h => { h.Max = 520; h.Team = 2; }); Generators.Add(h); h.Died += d => { Fx.Explosion(n.Position, 34); Turret.Wound(Node, at, 3.4f); Generators.Remove(h); n.Destroy(); Mission.Generator(Generators.Count); if (Generators.Count == 0) Fall(); };
        }
        heart = Node.Spawn("Reactor", Yard.Reactor); heart.Add<MeshView>(v => { v.Mesh = Mesh.Ball(15, 32); v.Material = Light("#ff3a16", 9); }); heart.Add<Light>(l => { l.Color = "#ff5a2a"; l.Power = 40000; l.Range = 160; l.Shadows = false; }); heart.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Fit = Fit.Ball; b.Size = new(31); }); Core = heart.Add<Health>(h => { h.Max = 2600; h.Team = 2; h.Immune = true; }); Core.Died += _ => End();
        shell = Surfaces.Shield("#ff6a3a", 2.2f, 12); var s = Node.Spawn("Shield", new(0, 0, 0)); s.LocalScale = new(150, 86, 390); bubble = s.Add<MeshView>(v => { v.Mesh = Mesh.Ball(1, 64); v.Material = shell; v.Shadows = false; v.Enabled = false; });
        // It falls out of nowhere: a flash, and it is still braking
        speed = 2600; Fx.Flash(Position, new(1, .6f, .4f), 7e5f, 4000, .1f, 1.2f); Sound.Play("engine/sounds/boom_far", Position, 2, .5f, 9000, 900); Node.Spawn("Hum").Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/hum.ogg"); s.Range = 900; s.Near = 120; s.Gain = .8f; s.Pitch = .32f; });
    }
    public override void Stop() { if (Now == this) Now = null; }
    public Health? Weakest() => Shielded ? Generators.Where(g => !g.Dead).MinBy(g => g.Life) : Core is { Dead: false } ? Core : null;
    public void Flare(Vector3 at) { if (Time.Now - flared > .25) Surfaces.Strike(shell, at); flared = Time.Now; }
    void Fall() { open = true; Core.Immune = false; bubble.Enabled = true; World.Tween(1.6f, k => { if (!bubble.Alive) return; bubble.Glow = Color.White * (MathF.Abs(MathF.Sin(k * 40)) * (1 - k) * 2); if (k >= 1) bubble.Enabled = false; }); Sound.Play("engine/sounds/shield", Position, 2, .4f, 3000, 400); }

    public override void Tick()
    {
        float dt = Time.Step; if (Dying) return; speed = Maths.Damp(speed, 7, 2.6f, dt); Node.Position += Node.Forward * speed * dt; if (!open) { bool lit = Time.Now - flared < 1.2; if (bubble.Enabled != lit) bubble.Enabled = lit; }
        heart.LocalScale = new(1 + .03f * MathF.Sin((float)Time.Now * (open ? 9 : 3))); if (Carrier.Now is not { Life.Dead: false } home || Time.Now - arrived < 6) return;
        // The main gun: 20 seconds to load and longer without its generators, then a beam from between the prongs
        Charge += dt / (20 + 3 * (4 - Generators.Count)); var from = Node.ToWorld(new(0, 0, 300)); var to = home.Node.ToWorld(new(0, 8, -20)); var way = (to - from).Unit(); Node.Rotation = Maths.Look(Maths.Toward(Node.Forward, (to - Position).Unit(), .02f * dt), Node.Up); if (Charge < 1) return;
        Charge = 0; Physics.Ray(from, way, out var hit, 9000, Layers.Only(Layers.World)); if (hit.Node == null) hit = default; float far = hit.Node != null ? Vector3.Distance(from, hit.Point) : Vector3.Distance(from, to); var end = from + way * far; ray ??= Light("#ff4a20", 60); var n = World.Spawn("Beam", (from + end) / 2, Maths.Look(way)); beam = n.Add<MeshView>(v => { v.Mesh = Mesh.Build(b => { b.Detail = false; b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); b.Cylinder(default, 1, 1, 1, 20); }); v.Material = ray; v.Shadows = false; });
        Sound.Play("engine/sounds/zap", from, 2.4f, .3f, 6000, 700); Ara.Camera.Shake(.35f); Fx.Flash(from, Yard.Red, 1.6e5f, 900, .3f, 1); World.Tween(1.5f, k => { if (n.Alive) n.LocalScale = new(new Vector2(MathF.Sin(MathF.PI * MathF.Pow(k, .45f)) * 5 + .01f), far); }, Ease.Linear, n.Destroy);
        for (int i = 0; i < 6; ++i) World.After(.1f + i * .22f, () => { Fx.Explosion(end + Rng.Game.InSphere * 14 - way * 4, 16, false); if (home.Alive) home.Life.Take(new(45, end, way, Node)); }, Node); Mission.Struck();
    }
    // Everything goes, from the engines forward, until the reactor breaks its back
    void End()
    {
        if (Dying) return; Dying = true; Mission.Broken(); foreach (var t in Node.Below<Turret>().ToArray()) World.After(Rng.Game.Range(.2f, 4f), () => { if (t.Alive) t.Life.Take(new(9999)); }, Node);
        for (int i = 0; i < 26; ++i) { int k = i; World.After(MathF.Pow(i / 26f, .8f) * 6.2f, () => { if (!Node.Alive) return; var at = Node.ToWorld(new(Rng.Game.Range(-70f, 70f), Rng.Game.Range(-34f, 40f), Maths.Lerp(-280, 250, k / 25f) + Rng.Game.Range(-30f, 30f))); Fx.Explosion(at, Rng.Game.Range(16f, 44f)); }, Node); }
        World.After(6.6f, () =>
        {
            var at = heart.Position; heart.Destroy(); Fx.Explosion(at, 130); Fx.Explosion(Node.ToWorld(new(0, 0, 60)), 95); Fx.Explosion(Node.ToWorld(new(0, 0, -130)), 105); Fx.Flash(at, new(1, .75f, .5f), 1.2e6f, 5000, .2f, 2.4f); Ara.Camera.Shake(1.4f); Get<Body>()!.Enabled = false; foreach (var j in Node.Below<Jet>()) j.Enabled = false; var turn = Node.Rotation;
            (Vector3 drift, Vector3 spin)[] ways = [(new(-6, 7, 24), new(-.05f, .02f, .07f)), (new(9, -13, -2), new(.03f, .05f, -.05f)), (new(-4, 5, -22), new(.06f, -.03f, .03f))]; foreach (var (p, w) in parts.Zip(ways)) { for (int i = 0; i < 3; ++i) { var burn = p.Spawn("Burn", new(Rng.Game.Range(-40f, 40f), Rng.Game.Range(-20f, 20f), p == parts[0] ? 76 : p == parts[1] ? (i % 2 == 0 ? 90 : -108) : -100)); burn.LocalRotation = Maths.Look(new(0, 0, burn.LocalPosition.Z > 0 && p != parts[0] ? 1 : -1)); burn.Add<Jet>(j => { j.Length = 60; j.Radius = 11; j.Turbulence = 1; j.Speed = 40; j.Brightness = 12; }); } }
            World.Tween(60, k => { if (!Node.Alive) return; foreach (var (p, w) in parts.Zip(ways)) { p.Position += Vector3.Transform(w.drift, turn) * Time.Step; p.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(w.spin.Unit(), w.spin.Length() * Time.Step) * p.Rotation); } }, Ease.Linear);
            World.After(2.5f, () => Mission.End(true, "The Scourge is broken"));
        }, Node);
    }
}
