/// <summary>A lump of darkness on many small feet. It walks up and down, comes for the keeper, and burns in the flare.</summary>
sealed class Shade : Component, IMindsLight, IComesBack
{
    Sprite look = null!; Vector2 home; int way = -1; float dying = -1, wait;
    public bool Dead => dying >= 0;
    public override void Start() { home = new(Position.X, Position.Y); look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("shade.png@24x20"); s.Pivot = new(.5f, 0); s.Order = -2; s.Glow = 2.2f; }); }
    public void Again() { dying = -1; look.Enabled = true; Node.Teleport(new(home, 0)); }
    public void Flared(Vector2 at, float reach)
    {
        var me = new Vector2(Position.X, Position.Y + .5f); if (Dead || Vector2.Distance(me, at) > reach + .5f) return; dying = 0; Flat.Burst(me, "#b98aff", 20, 6, .6f, 2.5f, end: "#30104a"); Flat.Puff(me, "#2a1c48cc", 9, 2.6f, .8f, 7, new(0, 1), 70); Sound.Play("engine/sounds/hit_soft", Position, .7f, 1.4f, 20); Sound.Play("engine/sounds/zap_0", Position, .12f, .5f, 20);
    }
    public override void Tick()
    {
        if (Dead) { dying += Time.Delta; if (dying > .35f) look.Enabled = false; return; }
        var at = new Vector2(Position.X, Position.Y); var k = Keeper.Now; var to = k.Middle - at; bool hunts = MathF.Abs(to.X) < 5.5f && MathF.Abs(to.Y) < 2.5f && k.Free; wait -= Time.Delta;
        if (hunts && MathF.Abs(to.X) > .3f) way = MathF.Sign(to.X); var next = at + new Vector2(way * .75f, 0);
        if (Level.Map.IsSolid(next + new Vector2(0, .4f)) || !Level.Map.IsSolid(next + new Vector2(0, -.3f))) { if (!hunts && wait <= 0) { way = -way; wait = .5f; } } else Node.Position += new Vector3(way * (hunts ? 2.5f : 1.1f) * Time.Delta, 0, 0);
        if (k.Touches(at + new Vector2(0, .4f), new(.9f, .7f))) k.Hurt(at);
    }
    public override void Frame() { look.Flip = way > 0; look.Index = Dead ? dying < .17f ? 6 : 7 : (int)(Time.Now * (Keeper.Now.Free ? 11 : 7) + home.X) % 6; }
}

/// <summary>It hangs in the dark until light comes near, and then flies into it.</summary>
sealed class Moth : Component, IMindsLight, IComesBack
{
    /// <summary>Called by Gloom: it does not come back.</summary>
    public bool Called; Sprite look = null!; Vector2 home, speed; float dying = -1, seed;
    public bool Dead => dying >= 0;
    public override void Start() { home = new(Position.X, Position.Y); seed = home.X * 1.7f; look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("moth.png@28x24"); s.Glow = 2.4f; s.Order = 2; }); }
    public void Again() { if (Called) { Node.Destroy(); return; } dying = -1; look.Enabled = true; speed = default; Node.Teleport(new(home, 0)); }
    public void Flared(Vector2 at, float reach)
    {
        var me = new Vector2(Position.X, Position.Y); if (Dead || Vector2.Distance(me, at) > reach + .5f) return; dying = 0; Flat.Burst(me, "#ffb070", 18, 6, .6f, 3, end: "#5a1a50"); Flat.Puff(me, "#3a2458cc", 7, 2, .8f, 6); Sound.Play("engine/sounds/wings", Position, .5f, 1.5f, 20);
    }
    public override void Tick()
    {
        if (Dead) { dying += Time.Delta; look.Enabled = false; if (Called && dying > .5f) Node.Destroy(); return; }
        var at = new Vector2(Position.X, Position.Y); var k = Keeper.Now; var to = k.Middle + new Vector2(0, .3f) - at; bool drawn = (to.Length() < 7.5f || Called) && k.Free; var goal = drawn ? to.Unit() * 3.3f : (home - at) * 1.2f; if (goal.Length() > 3.3f) goal = goal.Unit() * 3.3f;
        float t = (float)Time.Now + seed; goal += new Vector2(MathF.Sin(t * 2.3f), MathF.Cos(t * 3.1f)) * 1.3f; speed += (goal - speed) * MathF.Min(1, Time.Delta * 2.2f); Node.Position += new Vector3(speed * Time.Delta, 0);
        if (k.Touches(at, new(.8f, .6f))) { k.Hurt(at); speed = -to.Unit() * 5; }
    }
    public override void Frame() { look.Index = (int)(Time.Now * 14 + seed) % 4; look.Flip = speed.X > 0; Node.Rotation = Maths.Angles(0, 0, -speed.X * 3); }
}

/// <summary>The great moth that put the lamp out. Light all braziers and it falls burning to the ground, where the flare can hurt it. Three times.</summary>
sealed class Gloom : Component, IMindsLight, IComesBack
{
    enum Do { Sleeps, Comes, Hovers, Aims, Swoops, Rains, Calls, Falls, Lies, Rises, Burns, Gone }
    public static Gloom Now { get; private set; } = null!;
    public int Wounds; public bool Awake => now is not (Do.Sleeps or Do.Gone); public bool Down => now == Do.Lies; public bool Over => now is Do.Burns or Do.Gone;
    Do now; float left, time, fall; int turn; Vector2 from, to; Sprite look = null!; FlatLight fire = null!; Brazier[] fires = []; readonly List<Feather> feathers = []; Voice? hum;
    const float Middle = 249.5f, Floor = 34, High = 42.3f;
    static readonly Do[] order = [Do.Aims, Do.Rains, Do.Aims, Do.Calls, Do.Rains];

    public override void Start()
    {
        Now = this; look = Node.Add<Sprite>(s => { s.Sheet = Sheet.Load("gloom.png@168x128"); s.Order = -4; s.Glow = 2; s.Outline = "#8f6ad0"; }); fire = Flat.Lamp(default, "#ff6a2a", 9, 0, l => { l.Node.Parent = Node; l.Flicker = .6f; l.Shadows = false; }); fires = [.. World.All<Brazier>().Where(b => b.Position.X > 236)]; look.Enabled = false;
    }
    public void Again() { if (Over) return; now = Do.Sleeps; Wounds = 0; look.Enabled = false; fire.Power = 0; foreach (var b in fires) b.Out(); foreach (var f in feathers) f.Node.Destroy(); feathers.Clear(); }
    public void Wake() { if (now != Do.Sleeps) return; Set(Do.Comes, 3.2f); look.Enabled = true; Node.Teleport(new(Middle, High + 9, 0)); Sound.Play("engine/sounds/thunder_1", .5f, .7f); Story.Now.Say("GLOOM", "The moth that ate the light"); }
    void Set(Do what, float seconds) { now = what; left = seconds; time = 0; from = At; }
    Vector2 At { get => new(Position.X, Position.Y); set => Node.Position = new(value, 0); }
    void Cry(float pitch, float gain = .6f) { Sound.Play("engine/sounds/wings", gain, .5f * pitch); Sound.Play("engine/sounds/thunder_0", gain * .4f, 1.6f * pitch); Sound.Play("engine/sounds/owl_0", gain * .7f, .45f * pitch); Camera.Shake(.4f); }

    public void Flared(Vector2 at, float reach)
    {
        if (now != Do.Lies || Vector2.Distance(at, At + new Vector2(0, -2)) > reach + 3.2f) return; ++Wounds; look.Flash("#fff2d0", .3f); Flat.Burst(At + new Vector2(0, -2), "#ffb35c", 60, 12, 1, 4, 2, end: "#5a1030"); Camera.Shake(.8f); Input.Rumble(1, .8f, .4f); Sound.Play("engine/sounds/boom_small", .7f, .7f);
        if (Wounds < 3) { Set(Do.Rises, 1.6f); Cry(.9f); } else { Set(Do.Burns, 3.6f); Cry(.6f, .9f); Story.Now.Won(); }
    }

    public override void Tick()
    {
        if (now is Do.Sleeps or Do.Gone) return; float dt = Time.Delta; time += dt; left -= dt; var k = Keeper.Now; float t = (float)Time.Now, p = 1 - Maths.Clamp01(left / MathF.Max(.01f, time + left)); var sway = new Vector2(Middle + MathF.Sin(t * .8f) * 6, High + MathF.Sin(t * 1.7f) * .5f);
        // All of them burn: the light is too much for it
        if (now is Do.Hovers or Do.Aims or Do.Rains or Do.Calls or Do.Swoops && fires.All(b => b.Lit)) { Set(Do.Falls, 9); fall = 0; Cry(1.3f, .8f); Flat.Burst(At, "#ffb35c", 50, 11, 1, 4, end: "#5a1030"); foreach (var b in fires) b.Burn(99); }
        switch (now)
        {
            case Do.Comes: At = Vector2.Lerp(from, new(Middle, High), Ease.Out.At(p)); if (time - dt < 2 && time >= 2) Cry(.8f, .9f); if (left <= 0) Set(Do.Hovers, 1.2f); break;
            case Do.Hovers: At += (sway - At) * MathF.Min(1, dt * 2.4f); if (left <= 0) { var next = order[turn++ % order.Length]; Set(next, next == Do.Aims ? .95f : next == Do.Rains ? 1.6f : 1); if (next == Do.Rains) Rain(); if (next != Do.Rains) Cry(1.2f, .4f); if (next == Do.Aims) to = new(k.Position.X < Middle ? Middle - 9.5f : Middle + 9.5f, High - .5f); } break;
            case Do.Aims: At = Vector2.Lerp(from, to, Ease.InOut.At(MathF.Min(1, p * 1.5f))) + new Vector2(0, MathF.Sin(t * 50) * .05f); if (left <= 0) { Set(Do.Swoops, 1.55f - Wounds * .16f); Sound.Play("engine/sounds/whoosh_0", .7f, .5f); } break;
            case Do.Swoops: { float x = Maths.Lerp(from.X, Middle * 2 - from.X, p), low = MathF.Sin(p * MathF.PI); At = new(x, from.Y - (from.Y - Floor - 2.3f) * low * low * (2 - low)); if (Time.Tick % 3 == 0 && At.Y < Floor + 4) Flat.Puff(new(At.X, Floor + .1f), "#4a3a68aa", 3, 3, .7f, 7, new(0, 1), 80); if (left <= 0) Set(Do.Hovers, 1.5f - Wounds * .35f); break; }
            case Do.Rains: At += (new Vector2(Middle + MathF.Sin(t * .8f) * 2, High + .6f) - At) * MathF.Min(1, dt * 3); if (left <= 0) Set(Do.Hovers, 1.3f - Wounds * .3f); break;
            case Do.Calls: At += (sway - At) * MathF.Min(1, dt * 2); if (time - dt < .5f && time >= .5f) for (int i = 0; i <= Wounds && World.All<Moth>().Count(m => m.Called && !m.Dead) < 3; ++i) World.Spawn("Moth", new(At + new Vector2(i * 2 - 1, -1), 0)).Add<Moth>(m => m.Called = true); if (left <= 0) Set(Do.Hovers, 1.6f - Wounds * .3f); break;
            case Do.Falls: fall += 34 * dt; At = new(At.X + (Middle - At.X) * MathF.Min(1, dt * 2.5f), MathF.Max(Floor + 4, At.Y - fall * dt)); if (Time.Tick % 4 == 0) Flat.Burst(At, "#ff8a3a", 4, 4, .8f, 3, gravity: -4, end: "#5a1030");
                if (At.Y <= Floor + 4) { Set(Do.Lies, 5.5f); Camera.Shake(1); Sound.Play("engine/sounds/boom_1", .6f, .9f); Flat.Puff(new(At.X, Floor + .2f), "#6a5a88cc", 30, 6, 1.1f, 12, new(0, 1), 88); } break;
            case Do.Lies: if (Time.Tick % 6 == 0) Flat.Burst(At + new Vector2(MathF.Sin(t * 31) * 3, -2.4f), "#ff8a3a", 2, 2, 1, 3, gravity: -5, end: "#5a1030"); if (left <= 0) { Set(Do.Rises, 1.6f); Cry(1); } break;
            case Do.Rises: At = Vector2.Lerp(from, new(Middle, High), Ease.InOut.At(p)); if (time - dt < .7f && time >= .7f) { foreach (var b in fires) { b.Out(); b.Most = Wounds switch { 0 => 99, 1 => 17, _ => 13 }; } Camera.Shake(.6f); Sound.Play("engine/sounds/wind", .5f, 1.6f)?.Stop(1.6f); } if (left <= 0) { turn = Wounds; Set(Do.Hovers, .8f); } break;
            case Do.Burns: Node.Position += new Vector3(MathF.Sin(t * 60) * .03f, dt * .5f, 0); if (Time.Tick % 2 == 0) Flat.Burst(At + new Vector2(Rng.Game.Range(-4f, 4f), Rng.Game.Range(-3f, 2f)), "#ffd27a", 5, 5, 1.4f, 5, 2, new(0, 1), 60, -3, end: "#ff5a1a"); if (left <= 0) { now = Do.Gone; look.Enabled = false; fire.Power = 0; Flat.Burst(At, "#fff0c0", 160, 16, 2, 5, 2, gravity: -1, end: "#ff7a2a"); Camera.Shake(1.2f); Sound.Play("engine/sounds/boom_2", .8f, .7f); } break;
        }
        if (now is Do.Swoops or Do.Hovers or Do.Aims && k.Touches(At + new Vector2(0, -.6f), new(2, 2.6f))) k.Hurt(At);
        for (int i = feathers.Count - 1; i >= 0; --i) if (!feathers[i].Alive) feathers.RemoveAt(i);
    }
    /// <summary>Feathers fall where a thin line shows it before. One is always meant for the keeper.</summary>
    void Rain()
    {
        int n = 5 + Wounds * 2; Sound.Play("engine/sounds/wings", .5f, .8f); float mine = Keeper.Now.Position.X;
        for (int i = 0; i < n; ++i) { float x = i == 0 ? mine : Middle - 11 + (i - 1 + Rng.Game.Value) * 22 / (n - 1), after = .15f * i; feathers.Add(World.Spawn("Feather", new(x, Floor + 13, 0)).Add<Feather>(f => f.Wait = .75f + after)); }
    }
    public override void Frame()
    {
        if (!look.Enabled) return; float speed = now switch { Do.Comes => 7, Do.Swoops => 5, Do.Falls => 16, Do.Rises => 13, _ => 8 }; look.Index = now switch { Do.Aims or Do.Calls or Do.Rains => (int)(time * 12) % 3 == 0 ? 4 : (int)(time * 9) % 4, Do.Lies => 5, Do.Burns => 4, _ => (int)(Time.Now * speed) % 4 };
        look.Glow = now == Do.Aims ? 3.5f : 2; look.Tint = now is Do.Falls or Do.Lies ? Color.Mix("#ffffff", "#ffb080", .5f + .5f * MathF.Sin((float)Time.Now * 9)) : now == Do.Burns ? Color.Mix("#ffd0a0", "#ff6a2a", Maths.Clamp01(time / 3)).Fade(Maths.Clamp01(left / 1.2f)) : Color.White;
        fire.Power = Maths.Damp(fire.Power, now is Do.Falls or Do.Lies ? 1.8f : now == Do.Burns ? 4 : 0, 5, Time.Delta); fire.Color = now == Do.Burns ? "#ffb870" : "#ff6a2a"; fire.Range = now == Do.Burns ? 16 : 9; if (now == Do.Burns) look.Glow = 3 + time;
    }
}

/// <summary>Falls from the wings of Gloom. A line shows where.</summary>
sealed class Feather : Component
{
    public float Wait = .8f; float speed, age;
    public override void Tick()
    {
        Wait -= Time.Delta; age += Time.Delta; if (Wait > 0) return; if (speed == 0) { speed = 9; Sound.Play("engine/sounds/whoosh_3", Position, .2f, 1.7f, 25); } speed = MathF.Min(24, speed + 40 * Time.Delta); Node.Position -= new Vector3(0, speed * Time.Delta, 0); var at = new Vector2(Position.X, Position.Y);
        if (Keeper.Now.Touches(at, new(.35f, 1.1f))) { Keeper.Now.Hurt(at); Node.Destroy(); return; }
        if (Level.Map.IsSolid(at - new Vector2(0, .7f))) { Flat.Burst(at - new Vector2(0, .6f), "#b98aff", 10, 5, .4f, 2, way: new(0, 1), end: "#2a1040"); Sound.Play("engine/sounds/hit_wood", Position, .3f, 1.6f, 25); Node.Destroy(); }
    }
    public override void Frame()
    {
        var at = new Vector2(Position.X, Position.Y); if (Wait > 0) { if (age > .1f) Flat.Box(new(at.X, 41), new(1 / 16f, 14), new Color(.75f, .5f, 1, .10f + .25f * Maths.Clamp01(1 - Wait)), Depth.Main, -3, .5f, 0, Color.Clear); return; }
        const float px = 1 / 16f; for (int i = 0; i < 9; ++i) Flat.Box(at + new Vector2((i % 2 - .5f) * px, (4 - i) * 2 * px), new((i is 0 or 8 ? 1 : i < 6 ? 5 : 3) * px, 2 * px), i < 2 ? "#e8b8ff" : i % 3 == 0 ? "#6a3f9a" : "#3a2260", Depth.Main, 4, i < 2 ? 2 : .4f);
    }
}
