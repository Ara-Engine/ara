/// <summary>Everything that the flare of the lantern does something to.</summary>
interface IMindsLight { void Flared(Vector2 at, float reach); }
/// <summary>Everything that is as it was again when the keeper comes back at a post.</summary>
interface IComesBack { void Again(); }

/// <summary>The keeper of the lantern. Platformer does the walking; here are the light, the flare, the hits and the scarf.</summary>
sealed class Keeper : Component
{
    public const int Most = 3; public const float Reach = 3.1f;
    public static Keeper Now { get; private set; } = null!;
    /// <summary>What is left of the light. Every hit takes one, and the circle of light grows smaller.</summary>
    public int Flames = Most;
    public Platformer Walk = null!; public Sprite Look = null!; FlatLight lamp = null!;
    float safe, since = 9, pulse, shown = 8.5f, firmFor; Vector2 firm; bool gone, wet; readonly Vector2[] scarf = new Vector2[8], before = new Vector2[8]; readonly (Vector2 at, float age, bool flip)[] ghosts = new (Vector2, float, bool)[5]; int ghost;

    public static Keeper Make(Vector2 at) => World.Spawn("Keeper", new(at, 0)).Add<Keeper>().Ready();
    public Vector2 Middle => new(Position.X, Position.Y + .6f);
    /// <summary>The player steers. Off on the title, while the picture is dark and at the end.</summary>
    public bool Free { get => Walk.Player; set { Walk.Player = value; if (!value) { Walk.Wish = default; Walk.Holding = false; } } }
    public bool Claws { get => Walk.Walls; set => Walk.Walls = value; }
    public bool Wings { get => Walk.Dashes > 0; set => Walk.Dashes = value ? 1 : 0; }
    public bool Alive_ => !gone;

    public override void Start()
    {
        Now = this; Input.Bind("Flare", Pad.B, Key.J, Key.X, Key.Mouse1); Input.Bind("Dash", Pad.X, Key.LeftShift, Key.K);
        Look = Node.Add<Sprite>(s => s.Sheet = Sheet.Load("keeper.aseprite")); Walk = Node.Add<Platformer>(p => p.Size = new(.6f, 1.15f)); firm = new(Position.X, Position.Y);
        lamp = Flat.Lamp(Middle, "#ffb35c", 8.5f, 1.35f, l => { l.Node.Parent = Node; l.Flicker = .3f; l.Halo = .22f; }); Look.On("step", Step).On("flare", Flare);
        Walk.Jumped += () => Sound.Play("engine/sounds/whoosh_1", .07f, 1.5f); Walk.Landed += speed => { if (speed > 4) Step(); if (speed > 12) Camera.Shake(.12f); };
        Walk.Dashed += () => { Sound.Play("engine/sounds/whoosh_2", .3f, 1.25f); Input.Rumble(.2f, .4f, .1f); }; Walk.Crushed += () => Pricked(); Loose();
    }
    /// <summary>Somewhere else at once.</summary>
    public void Put(Vector2 at) { Node.Teleport(new(at, 0)); Walk.Velocity = default; firm = at; Loose(); }
    void Loose() { for (int i = 0; i < scarf.Length; ++i) scarf[i] = before[i] = Middle + new Vector2(0, .3f); }
    void Step() { var under = Level.Map.Get(new Vector2(Position.X, Position.Y - .2f)); Sound.Play(wet ? "engine/sounds/step_water" : under == null || under.Name == "planks" ? "engine/sounds/step_wood" : under.Name.StartsWith("earth") ? "engine/sounds/step_grass" : "engine/sounds/step_stone", .16f, 1.15f); }

    public override void Tick()
    {
        float dt = Time.Delta; safe -= dt; since += dt; var at = new Vector2(Position.X, Position.Y); if (gone) return;
        if (Free && Input.Pressed("Flare") && since > .38f) { since = 0; Look.Play("flare"); }
        if (Walk.Dashing && Time.Tick % 2 == 0) { ghosts[ghost] = (at, 0, Look.Flip); ghost = (ghost + 1) % ghosts.Length; }
        bool water = false; foreach (var w in Level.Water) water |= w.Covers(at + new Vector2(0, .3f)); if (water != wet) { wet = water; Walk.Speed = wet ? 4.6f : 7; Flat.Burst(at + new Vector2(0, .5f), "#bfe6ffcc", 14, 5, .5f, .2f, 1.5f, new(0, 1), 50); Sound.Play("engine/sounds/splash", .3f, 1.2f); }
        // Back to where it stood well, after thorns
        firmFor = Walk.Grounded && Walk.Ground == Level.Map.Node && Level.Map.IsSolid(at + new Vector2(-.9f, -.4f)) && Level.Map.IsSolid(at + new Vector2(.9f, -.4f)) ? firmFor + dt : 0; if (firmFor > .1f) firm = at;
        if (Free && (at.Y < Level.Bottom(at.X) || Level.Map.Get(at + new Vector2(.2f, .15f)) is { Name: "thorns" } || Level.Map.Get(at + new Vector2(-.2f, .15f)) is { Name: "thorns" })) Pricked();
    }
    void Flare()
    {
        pulse = 1; var at = Look.Spot("lamp"); Sound.Play("engine/sounds/whoosh_3", .3f, .8f); Sound.Play("engine/sounds/zap_1", .05f, .5f); Flat.Burst(at, "#ffd98a", 22, 9, .38f, 4, 1.4f, default, 180, 0, end: "#ff5a1a"); Camera.Shake(.1f);
        foreach (var m in World.All<IMindsLight>().ToArray()) m.Flared(Middle, Reach);
    }

    /// <summary>Something bad reaches this place.</summary>
    public bool Touches(Vector2 middle, Vector2 size) => !gone && MathF.Abs(middle.X - Position.X) < (size.X + .5f) / 2 && MathF.Abs(middle.Y - Middle.Y) < (size.Y + 1) / 2;
    public void Hurt(Vector2 from)
    {
        if (safe > 0 || gone || !Free || Walk.Dashing) return; safe = 1.3f; Blow(); if (Flames <= 0) { End(); return; }
        Walk.Throw(new((Position.X >= from.X ? 1 : -1) * 7.5f, 9), .24f); Look.Play("hurt");
    }
    void Blow() { --Flames; Look.Flash("#ffffff", .16f); Flat.Burst(Middle, "#ffb35c", 26, 8, .6f, 3, end: "#7a1a08"); Sound.Play("engine/sounds/hit_soft", .6f, .8f); Sound.Play("engine/sounds/whoosh_0", .3f, .6f); Camera.Shake(.45f); Input.Rumble(.6f, .4f, .2f); }
    void Pricked() { if (gone || !Free) return; Blow(); if (Flames <= 0) { End(); return; } safe = 1.5f; Free = false; Look.Play("hurt"); Story.Now.Wink(() => { Put(firm); }, () => Free = true); }
    void End()
    {
        gone = true; Free = false; Look.Play("rest"); Walk.Throw(new(-Walk.Facing * 3, 6), .5f); Sound.Play("engine/sounds/fail", .4f, .7f);
        World.After(1.1f, () => Story.Now.Wink(() => { gone = false; Flames = Most; Story.Now.Back(); }, () => Free = true));
    }

    public override void Frame()
    {
        float dt = Time.Delta; pulse = MathF.Max(0, pulse - dt * 2.6f); float want = gone ? 2 : Flames switch { 3 => 10, 2 => 8, _ => 6 }; shown = Maths.Damp(shown, want, 3, dt); float k = pulse * pulse;
        lamp.Node.Position = new(Look.Spot("lamp"), 0); lamp.Range = shown + k * 4.5f; lamp.Power = (gone ? .4f : 2.3f) + k * 3; lamp.Halo = .22f + k * .5f;
        if (pulse > 0) { float r = Reach * (1 - k) + .3f; Flat.Disc(Middle, r * 1.5f, Color.Mix("#ff7a2a", "#ffe0a0", pulse).Fade(k * .4f), Depth.Front, 5, 1, 2.6f); }
        Look.Tint = safe > 0 && !gone && Free && (int)(safe * 14) % 2 == 0 ? new(1, 1, 1, .35f) : Color.White;
        for (int i = 0; i < ghosts.Length; ++i) { ref var g = ref ghosts[i]; g.age += dt; if (g.age < .24f && g.at != default) Flat.Draw(Look.Sheet!, Look.Sheet!.Moves["dash"].Frames[0], g.at + new Vector2((22 - 20) / 16f * (g.flip ? -1 : 1), (34 - 18) / 16f), Depth.Main, -1, 0, 1, new Color(1, .55f, .2f, .5f * (1 - g.age / .24f)), 0, .3f, g.flip); }
        Scarf(MathF.Min(dt, .04f));
    }
    /// <summary>A chain of points that trails behind the neck, drawn as pixels of the art.</summary>
    void Scarf(float dt)
    {
        if (dt <= 0) return; const float each = .13f; var neck = Look.Spot("neck"); if (Vector2.Distance(neck, scarf[0]) > 3) Loose(); scarf[0] = neck; float t = (float)Time.Now; var air = new Vector2(-Walk.Facing * 3.4f + MathF.Sin(t * 5.1f) * 1.2f, -5 + MathF.Sin(t * 7.7f) * 3);
        for (int i = 1; i < scarf.Length; ++i)
        {
            var go = (scarf[i] - before[i]) * .9f; before[i] = scarf[i]; scarf[i] += go + air * (1 + i * .35f) * dt * dt * 2.2f; var d = scarf[i] - scarf[i - 1]; float l = d.Length(); if (l > each) scarf[i] = scarf[i - 1] + d * (each / l); if (Walk.Grounded) scarf[i].Y = MathF.Max(scarf[i].Y, Position.Y + .08f);
        }
        const float px = 1 / 16f;
        for (int i = 1; i < scarf.Length; ++i) for (int s = 0; s < 3; ++s)
        {
            var p = Vector2.Lerp(scarf[i - 1], scarf[i], s / 3f) - neck; p = neck + new Vector2(MathF.Round(p.X / px), MathF.Round(p.Y / px)) * px; float thick = i < 3 ? 3 : i < 6 ? 2 : 1;
            Flat.Box(p, new(px, thick * px), Color.Mix("#ffc95a", "#c8602a", i / 8f), Depth.Main, gone ? 0 : 1);
        }
    }
}
