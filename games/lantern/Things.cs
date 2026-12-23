/// <summary>A lamp post. The keeper lights it, gets the flames back and returns here after a fall.</summary>
sealed class Post : Component
{
    public int Number; public bool Lit; Sprite look = null!; FlatLight lamp = null!;
    public override void Start() { look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("post.png@24x48"); s.Pivot = new(.5f, 0); s.Depth = Depth.Behind; s.Order = 5; s.Glow = 3; }); lamp = Flat.Lamp(new(Position.X, Position.Y + 2.45f), "#ffb35c", 7, 0, l => { l.Flicker = .25f; l.Halo = .35f; }); if (Lit) Light(false); }
    public void Light(bool loud = true)
    {
        Lit = true; look.Index = 1; World.Tween(.5f, t => lamp.Power = 1.5f * t); if (!loud) return; Flat.Burst(new(Position.X, Position.Y + 2.45f), "#ffd27a", 24, 5, .8f, 4, gravity: 3, end: "#ff5a1a"); Sound.Play("engine/sounds/success", .3f, .8f); Sound.Play("engine/sounds/whoosh_3", .3f, .6f);
    }
    public override void Tick()
    {
        var k = Keeper.Now; if (!k.Free || !k.Touches(new(Position.X, Position.Y + 1), new(1, 2))) return; if (k.Flames < Keeper.Most) { k.Flames = Keeper.Most; Flat.Burst(k.Middle, "#ffb35c", 14, 3, .8f, 3, gravity: -4, end: "#ff5a1a"); Sound.Play("engine/sounds/pickup", .4f, .8f); }
        if (!Lit) Light(); Story.Now.Reach(this);
    }
}

/// <summary>A seed of light. There are many, and the last scene counts them.</summary>
sealed class Seed : Component
{
    public int Number; Sprite look = null!; Vector2 home; static float row; static double last;
    public override void Start() { home = new(Position.X, Position.Y + .5f); look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("seed.png@12x12"); s.Glow = 2.6f; s.Lit = 0; s.Order = 1; }); Node.Position = new(home, 0); }
    public override void Tick()
    {
        var k = Keeper.Now; if (!k.Free || !k.Touches(home, new(.7f, .7f))) return; row = Time.Now - last < 1.2 ? MathF.Min(row + 1, 7) : 0; last = Time.Now;
        Sound.Play("engine/sounds/coin", .22f, MathF.Pow(2, row / 12 * 1.7f)); Flat.Burst(home, "#ffe39a", 12, 4, .5f, 4, gravity: 0, end: "#ff8a2a"); Story.Now.Take(Number); Node.Destroy();
    }
    public override void Frame() { if (!Flat.Sees(home, 1)) return; float t = (float)Time.Now + home.X * .37f; look.Index = (int)(t * 9) % 6; Node.Position = new(home.X, home.Y + MathF.Sin(t * 2.4f) * .12f, 0); }
}

/// <summary>A bowl of coals. The flare sets it on fire.</summary>
sealed class Brazier : Component, IMindsLight
{
    /// <summary>Seconds that it burns.</summary>
    public float Most = 99; public bool Lit; float left; Sprite look = null!; FlatLight lamp = null!;
    public override void Start() { look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("brazier.png@32x48"); s.Pivot = new(.5f, 0); s.Depth = Depth.Behind; s.Order = 9; s.Glow = 2.2f; }); lamp = Flat.Lamp(new(Position.X, Position.Y + 1.8f), "#ff9a45", 9, 0, l => { l.Flicker = .4f; l.Halo = .35f; }); }
    public void Flared(Vector2 at, float reach) { if (!Gloom.Now.Down && !Gloom.Now.Over && Vector2.Distance(at, new(Position.X, Position.Y + 1.2f)) < reach + .6f) { if (!Lit) { Flat.Burst(new(Position.X, Position.Y + 1.6f), "#ffb35c", 34, 7, .9f, 4, 1.6f, new(0, 1), 50, 4, end: "#ff3a10"); Sound.Play("engine/sounds/whoosh_3", .5f, .5f); Sound.Play("engine/sounds/boom_small_1", .25f, 1.4f); } Burn(Most); } }
    public void Burn(float seconds) { Lit = true; left = seconds; }
    public void Out() { if (!Lit) return; Lit = false; Flat.Puff(new(Position.X, Position.Y + 1.7f), "#6a6a88aa", 12, 1.6f, 1.4f, 8, new(0, 1), 40); Sound.Play("engine/sounds/spray", Position, .25f, .8f, 30)?.Stop(.7f); }
    public override void Tick() { if (Lit && (left -= Time.Delta) <= 0) Out(); }
    public override void Frame() { bool weak = left < 4; look.Index = !Lit ? 0 : 1 + (int)(Time.Now * 11 + Position.X) % 6; lamp.Power = Maths.Damp(lamp.Power, Lit ? weak ? .8f + .5f * MathF.Sin((float)Time.Now * 14) : 1.7f : 0, 8, Time.Delta); }
}

/// <summary>The lamp of the tower, and the reason to climb it.</summary>
sealed class GreatLamp : Component
{
    public bool Lit; Sprite look = null!; FlatLight lamp = null!; float grown;
    public override void Start() { look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("greatlamp.png@80x112"); s.Pivot = new(.5f, 0); s.Depth = Depth.Behind; s.Order = 2; s.Glow = 0; }); lamp = Flat.Lamp(new(Position.X, Position.Y + 3.4f), "#ffbe6a", 30, 0, l => { l.Radius = 1.4f; l.Flicker = .12f; l.Halo = .5f; }); }
    public void Light() { Lit = true; Sound.Play("engine/sounds/boom_far_0", .6f, .6f); Sound.Play("engine/sounds/whoosh_0", .7f, .4f); Camera.Shake(.7f); Flat.Burst(new(Position.X, Position.Y + 3), "#ffe0a0", 120, 14, 1.6f, 5, 2, gravity: 2, end: "#ff7a2a"); }
    public override void Frame() { if (!Lit) return; grown = MathF.Min(1, grown + Time.Delta / 2.5f); look.Index = 1 + (int)(Time.Now * 10) % 6; look.Glow = 2.4f * grown; lamp.Power = 2.3f * Ease.Out.At(grown); }
}

/// <summary>An old stone that gives the keeper something of the moths: claws for walls or wings for a dash.</summary>
sealed class Shrine : Component
{
    public bool Wings, Taken; Sprite look = null!; FlatLight lamp = null!;
    public override void Start() { look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("shrine.png@40x56"); s.Pivot = new(.5f, 0); s.Depth = Depth.Behind; s.Order = 4; s.Glow = 2.5f; }); lamp = Flat.Lamp(new(Position.X, Position.Y + 2), "#5ff0e0", 6, .9f, l => { l.Halo = .3f; l.Shadows = false; }); if (Taken) Close(); }
    void Close() { Taken = true; look.Index = 1; World.Tween(1.2f, t => lamp.Power = .9f * (1 - t)); }
    public override void Tick()
    {
        var k = Keeper.Now; if (Taken || !k.Free || !k.Walk.Grounded || !k.Touches(new(Position.X, Position.Y + 1), new(.6f, 2))) return; Close(); if (Wings) k.Wings = true; else k.Claws = true; k.Free = false; k.Look.Play("rest"); Sound.Play("engine/sounds/teleport", .35f, .7f); Sound.Play("engine/sounds/success", .4f, .6f);
        World.Tween(1.4f, t => { if (Time.Frame % 3 == 0) Flat.Burst(Vector2.Lerp(new(Position.X, Position.Y + 2), k.Middle, t), "#8ffff0", 3, 2, .7f, 4, gravity: -1, end: "#2a6aff"); }, done: () => { k.Look.Play("idle"); k.Free = true; k.Look.Flash("#aafff4", .5f); Flat.Burst(k.Middle, "#8ffff0", 40, 8, .8f, 4, gravity: 0, end: "#2a6aff"); });
        Story.Now.Say(Wings ? "WINGS OF THE MOTH" : "CLAWS OF THE MOTH", Wings ? "{Dash}: dash, once in every jump" : "Hold against a wall and jump, again and again", 6); Story.Now.Remember();
    }
}

/// <summary>Mushrooms that throw up whoever lands on them.</summary>
sealed class Spring : Component
{
    Sprite look = null!; float since = 9;
    public override void Start() => look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("spring.png@32x24"); s.Pivot = new(.5f, 0); s.Order = 1; });
    public override void Tick() { since += Time.Delta; var k = Keeper.Now; if (since < .25f || k.Walk.Velocity.Y > 1 || !k.Touches(new(Position.X, Position.Y + .4f), new(1.5f, .5f))) return; since = 0; k.Walk.Throw(new(k.Walk.Velocity.X, 27), 0); k.Look.Squash(-.35f); Sound.Play("engine/sounds/whoosh_2", .3f, .8f); Sound.Play("engine/sounds/hit_soft_1", .5f, 1.7f); Flat.Burst(new(Position.X, Position.Y + .8f), "#ff9af0", 18, 6, .7f, 3, way: new(0, 1), spread: 60, end: "#5a1a8a"); }
    public override void Frame() { look.Index = since < .1f ? 1 : since < .3f ? 2 : 0; look.Glow = 1.2f + 3 * MathF.Max(0, 1 - since * 2); }
}

/// <summary>An old plank that holds for a moment and comes back later.</summary>
sealed class Plank : Component, IComesBack
{
    Vector3 home; float stood, speed; Sprite look = null!; Body body = null!;
    public override void Start() { home = Position; look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("oldplank.png@32x12"); s.Pivot = new(.5f, 1); }); body = Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Box(new(1.9f, .5f, 2)).At(new(0, -.25f, 0))]; }); }
    public void Again() { stood = speed = 0; body.Enabled = look.Enabled = true; Node.Teleport(home); }
    public override void Tick()
    {
        if (stood == 0 && Keeper.Now.Walk.Ground != Node) return; if (stood == 0) Sound.Play("engine/sounds/hit_wood", Position, .4f, .8f, 25); stood += Time.Delta; if (stood < .42f) return;
        if (speed == 0) { Sound.Play("engine/sounds/break_wood", Position, .4f, 1, 25); Flat.Burst(new(Position.X, Position.Y - .3f), "#8a5a3a", 14, 3, .8f); } speed += 30 * Time.Delta; if (stood < 1.5f) Node.Position -= new Vector3(0, speed * Time.Delta, 0); else if (stood < 3) body.Enabled = look.Enabled = false; else Again();
    }
    public override void Frame() => look.Index = stood == 0 ? 0 : stood < .42f ? 1 + (int)(stood * 24) % 2 : 2;
}

/// <summary>Bars that fall behind the keeper.</summary>
sealed class Gate : Component, IComesBack
{
    public static Gate Now { get; private set; } = null!; Vector3 home; bool shut;
    public override void Start() { Now = this; home = Position; Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("gate.png"); s.Pivot = new(.5f, 0); s.Order = -1; s.Shadow = true; }); Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Shapes = [Shape.Box(new(.6f, 4, 2)).At(new(0, 2, 0))]; }); Node.Teleport(home + new Vector3(0, 9, 0)); }
    public void Again() => Move(false);
    public void Move(bool shut)
    {
        if (this.shut == shut) return; this.shut = shut; if (!shut) { Node.Teleport(home + new Vector3(0, 9, 0)); return; }
        var from = Position; World.Tween(.35f, t => Node.Position = Vector3.Lerp(from, home, t), Ease.In, () => { Camera.Shake(.7f); Sound.Play("engine/sounds/hit_metal", .8f, .5f); Flat.Puff(new(home.X, home.Y), "#8a88a0cc", 16, 4, .8f, 9, new(0, 1), 85); });
    }
}

/// <summary>A board with a few words that appear when somebody stands before it.</summary>
sealed class Sign : Component
{
    public string Text = ""; float shown;
    public override void Start() => Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("sign.png"); s.Pivot = new(.5f, 0); s.Depth = Depth.Behind; s.Order = 6; });
    public override void Draw()
    {
        bool near = Keeper.Now.Free && MathF.Abs(Keeper.Now.Position.X - Position.X) < 2.2f && MathF.Abs(Keeper.Now.Position.Y - Position.Y) < 2.5f; shown = Maths.Damp(shown, near ? 1 : 0, 9, App.FrameStep); if (shown < .02f) return;
        var at = Camera.ToScreen(Position + new Vector3(0, 3.4f + .2f * shown, 0)); Story.Lines(Text, at.X, at.Y, new Color(1, .93f, .8f, shown));
    }
}
