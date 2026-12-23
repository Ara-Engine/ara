/// <summary>You: a pick in both hands, a lamp on the cap and a sack for what the ground gives.</summary>
sealed class Digger : Component
{
    public static Digger? Me { get; private set; }
    public FirstPerson View = null!; public Light Lantern = null!; Light glow = null!; float gleam = 3;
    /// <summary>0 is frozen, 100 is warm to the bone.</summary>
    public float Warmth = 100; public bool Sheltered { get; private set; }
    /// <summary>What pressing Use would do now. Without an act it only tells.</summary>
    public (string text, Action? act)? Offer { get; private set; }
    /// <summary>Seconds left of listening into the ground.</summary>
    public float Listening { get; private set; }
    public readonly List<(string text, Color color, double at)> Found = [];
    static Journey Now => Game.Now;
    ModelView body = null!; Animator figure = null!, shade = null!; Grip grip = null!, hold = null!; Node pick = null!; MeshView head = null!;
    float swing = -1, length = .5f, away, sprint, nextStep, thrown, look; bool struck; Vector2 lag; Vector3 bend, jolt, joltSpeed; double nextFill, nextLook, heard = -99;

    /// <summary>Metres a blow reaches into the ground, and how much faster than bare iron it goes.</summary>
    public static readonly (string name, float size, float speed)[] Picks = [("Old pick", .95f, 1), ("Copper pick", 1.12f, 1.35f), ("Iron pick", 1.32f, 1.8f)];
    public const float LampCoal = 1, ChargeCoal = 2, ChargeCopper = 1;
    static readonly uint Ground = Layers.Only(Layers.World, Layers.Props);

    public override void Start()
    {
        Me = this; Node.Name = "Digger";
        Input.Bind("Dig", Pad.RightTrigger, Key.Mouse1); Input.Bind("Fill", Pad.LeftTrigger, Key.Mouse2); Input.Bind("Use", Pad.X, Key.E); Input.Bind("Lamp", Pad.RightShoulder, Key.F); Input.Bind("Charge", Pad.LeftShoulder, Key.G); Input.Bind("Listen", Pad.Y, Key.Q);
        var c = Node.Need<Character>(); c.Height = 1.6f; c.Radius = .3f; c.MaxSlope = 57; c.StepHeight = .5f; c.JumpHeight = 1.25f;
        View = Node.Add<FirstPerson>(v => { v.WalkSpeed = 3.5f; v.RunSpeed = 6; v.EyeHeight = 1.5f; v.Fov = 76; v.Bob = .8f; });
        Node.Add<Health>(h => { h.Max = 1e6f; h.Hurt += Hurt; }); c.Landed += hit => { if (hit > 13) { Hurt(new((hit - 12) * 7, Position)); } };
        (body, figure) = Figure(); body.Hide("Bip01 Head"); body.Shadows = false; (var shadow, shade) = Figure(); shadow.OnlyShadow = true; grip = body.Node.Add<Grip>(); hold = shade.Node.Add<Grip>();
        var eyes = View.Camera.Node; pick = eyes.Spawn("Pick", new(.2f, -.3f, .4f)); head = pick.Add<MeshView>(v => { v.Mesh = Kit.Pick(Now.Pick); v.Shadows = false; });
        Lantern = eyes.Spawn("Lantern", new(-.14f, .15f, -.15f)).Add<Light>(l => { l.Color = new(1, .88f, .72f); l.Range = 18; l.Power = 0; l.Radius = 1.2f; l.Shadows = true; }); // as wide as this, so that a wall before the eyes is not burnt out
        glow = eyes.Spawn("Glow").Add<Light>(l => { l.Color = new(1, .84f, .66f); l.Range = 7; l.Power = 0; l.Radius = .5f; });
        Node.Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/fire.ogg"); s.Gain = .05f; s.Spatial = false; });
    }
    (ModelView, Animator) Figure() { var n = World.Spawn("Body", Position); n.Helper = true; var v = n.Add<ModelView>(m => m.Model = Model.Load("engine/models/scout.glb")); foreach (var m in v.Model!.Materials) m.Weathering = .15f; var a = n.Add<Animator>(); a.Play("idle", 0); a.Overlay("aim", "Bip01 Spine", 0, hold: true); return (v, a); }
    public override void Stop() { if (Me == this) Me = null; foreach (var v in (Animator[])[figure, shade]) if (v is { Alive: true }) v.Node.Destroy(); }

    // ---- the ground
    public static bool Hard(Vector3 at) => new Bounds(new(-5.2f, -1.2f, 10.8f), new(5.2f, 4.4f, 24.4f)).Contains(at) || Vector3.Distance(at, Land.Furnace) < 4.6f || at.Y < -62;
    bool Facing(out Hit hit, float reach) => Physics.Ray(View.Camera.Node.Position, View.Camera.Node.Forward, out hit, reach, Ground);
    void Strike()
    {
        var way = View.Camera.Node.Forward; if (!Facing(out var hit, 2.7f)) { Sound.Play("engine/sounds/whoosh", .22f, 1.3f); return; }
        joltSpeed += new Vector3(Rng.Game.Range(-.2f, .2f), .25f, -.9f); Camera.Shake(.045f); View.Kick(-.5f, Rng.Game.Range(-.3f, .3f)); Input.Rumble(.3f, .5f, .07f);
        if (hit.Node?.Above<Terrain>() is not { } land || Hard(hit.Point)) { Fx.Sparks(hit.Point, hit.Normal, 10); Foley.Hit(hit.Point, Foley.Of(hit.Node, hit.Point), 5, 4); if (hit.Node?.Above<Gnawer>() is { } worm) worm.Beaten(); return; }
        float size = Picks[Now.Pick].size; 
        // Not only where the point goes in but on the way there too, so that nobody gets stuck between lumps
        var haul = land.Dig(Form.Capsule(View.Camera.Node.Position + way * MathF.Max(.55f, hit.Distance - 1.2f), hit.Point + way * (size * .32f), size).Rough(.12f, 1.1f, (int)(Time.Tick & 255))); var most = haul.Most; Fx.Crumbs(hit.Point, hit.Normal, most.Color, 1, most.Stuff); Now.Dug += haul.Total;
        Now.Soil = MathF.Min(99, Now.Soil + haul[Earth.Soil] + haul[Earth.Rock] * .5f); Take("coal", ref Now.Coal, haul[Land.Coal] * .5f, "#e8e2d6"); Take("copper", ref Now.Copper, haul[Land.Copper] * .5f, "#f0a06a"); Take("iron", ref Now.Iron, haul[Land.Iron] * .5f, "#cfd6dc");
        if (Rng.Game.Chance(.12f) && Physics.Ray(hit.Point, Vector3.UnitY, out var roof, 6, Layers.Only(Layers.World))) Fx.Crumbs(roof.Point, -Vector3.UnitY, most.Color, .5f, Stuff.Dirt);
    }
    void Take(string what, ref float sack, float more, Color color)
    {
        int before = (int)sack; sack += more; int got = (int)sack - before; if (got <= 0) return; Sound.Play("engine/sounds/pickup", .45f, .9f + Rng.Game.Range(0, .2f));
        int i = Found.FindIndex(f => f.text.EndsWith(what) && Time.Now - f.at < 1.6); if (i >= 0) { got += int.Parse(Found[i].text[1..Found[i].text.IndexOf(' ')]); Found.RemoveAt(i); } Found.Add(($"+{got} {what}", color, Time.Now)); if (Found.Count > 4) Found.RemoveAt(0);
    }
    /// <summary>Put soil back: steps to climb, a wall against the wind, a hole closed behind you. Never into yourself.</summary>
    void Fill()
    {
        if (Now.Soil < .8f) { if (Input.Pressed("Fill")) Sound.Play("engine/sounds/ui_error", .3f); return; }
        if (!Facing(out var hit, 3.4f) || hit.Node?.Above<Terrain>() is not { } land || Hard(hit.Point)) return; const float size = .8f; var at = hit.Point + hit.Normal * .12f;
        var feet = Position + Vector3.UnitY * .3f; var up = feet + Vector3.UnitY * Math.Clamp(at.Y - feet.Y, 0, 1.1f); if (Vector3.Distance(up, at) < size + .24f) return;
        float put = land.Fill(at, size, Earth.Soil).Total; if (put < .02f) return; Now.Soil = MathF.Max(0, Now.Soil - put); Foley.Break(at, Stuff.Dirt, .5f); Fx.Dust(at, .4f, Earth.Soil.Color); thrown = .6f;
    }
    void SetLamp()
    {
        if (Now.Coal < LampCoal) { Hud.Tip("A lamp needs coal"); return; } var eye = View.Camera.Node; bool wall = Facing(out var hit, 2.6f); var at = wall ? hit.Point + hit.Normal * .24f : eye.Position + eye.Forward * 1.7f;
        // On the ground it stands on a stake, on a wall it hangs as high as it was put
        if (Physics.Ray(at, -Vector3.UnitY, out var floor, 3, Ground)) { if (floor.Distance < 1.15f && !(wall && MathF.Abs(hit.Normal.Y) < .4f && floor.Distance > .6f)) { float free = Physics.Ray(at, Vector3.UnitY, out var roof, 2, Ground) ? floor.Distance + roof.Distance : 9; at = floor.Point + Vector3.UnitY * Math.Clamp(free - .3f, .3f, 1.15f); } else if (!wall) at = floor.Point + Vector3.UnitY * 1.15f; } else if (!wall) return;
        Now.Coal -= LampCoal; Lamp.Set(at); Foley.Hit(at, Stuff.Metal, 3, 1); Sound.Play("engine/sounds/hit_wood", at, .5f); thrown = .8f; Game.Did("lamp");
    }
    void Throw()
    {
        if (Now.Coal < ChargeCoal || Now.Copper < ChargeCopper) { Hud.Tip("A charge needs 2 coal and 1 copper"); return; }
        Now.Coal -= ChargeCoal; Now.Copper -= ChargeCopper; thrown = 1; Sound.Play("engine/sounds/whoosh", .5f); var eye = View.Camera.Node; var way = eye.Forward; Game.Did("charge");
        var n = World.Show(Kit.Charge.Value, null, eye.Position + way * .35f - eye.Right * .15f, eye.Rotation, BodyKind.Dynamic); n.Name = "Charge"; var b = n.Get<Body>()!; b.Mass = .5f; b.Fast = true; b.Bounce = .15f; b.Velocity = way * 9 + Vector3.UnitY * 1.5f + View.Body.Velocity; b.Spin = Rng.Game.Direction * 6; b.Mask = Layers.Except(Layers.Characters);
        var spark = n.Spawn("Fuse", new(.03f, .16f, 0)); spark.Add<Light>(l => { l.Color = new(1, .6f, .25f); l.Power = 5; l.Range = 5; }); spark.Add<SoundSource>(s => { s.Sound = Sound.Load("engine/sounds/spray.ogg"); s.Gain = .5f; s.Pitch = 1.6f; }); void Spit() { if (!spark.Alive) return; Fx.Sparks(spark.Position, Vector3.UnitY, 3, null, .35f); World.After(.07f, Spit, spark); } Spit();
        n.Add<Explosive>(e => { e.Radius = 6; e.Damage = 45; e.Force = 11; e.Fuse = 2.4f; e.Crater = 2.7f; e.From = Node; });
    }
    void Listen() { Listening = 6; heard = Time.Now; Sound.Play("engine/sounds/hum", .5f, 1.4f); Game.Did("listen"); if (Hud.Nearest(Position) is { } e) World.After(.5f, () => Sound.Play("engine/sounds/hit_metal", .25f, 2.2f - Maths.Clamp01(Vector3.Distance(e, Position) / 90) * 1.5f), Node); }
    /// <summary>How far the ring of listening has run, in seconds.</summary>
    public float Heard => (float)(Time.Now - heard);
    public void Reforge() => head.Mesh = Kit.Pick(Now.Pick);

    void Hurt(Damage d)
    {
        if (d.Amount <= 0 || Game.Busy) return; Warmth -= d.Amount; Hud.Struck = Time.Now; if (d.From is { } f && f != Node) Ara.Hud.Hurt(f.Position, d.Amount);
        Camera.Shake(.15f + d.Amount * .008f); View.Kick(Rng.Game.Range(-2f, 3), Rng.Game.Range(-3f, 3)); Sound.Play("engine/sounds/hit_soft", .7f); Input.Rumble(.7f, .4f, .2f); if (Warmth <= 0) Game.Faint();
    }

    public override void Tick()
    {
        float dt = Time.Step; Offer = null; View.Control = !Game.Busy && !PauseMenu.Showing; if (Get<Health>() is { } life) life.Life = life.Max;
        if (Time.Now >= nextLook) { nextLook = Time.Now + .2; Sheltered = Land.Sheltered(Position + Vector3.UnitY * 1.4f); }
        if (Game.Busy) { swing = -1; return; } Keep(dt); if (Game.Busy) return;
        if (Position.Y < -75) { Node.Teleport(Land.Furnace + new Vector3(0, 1.2f, 5)); return; }
        Offer = Game.Near(this); if (Input.Pressed("Use") && Offer is { } o) { if (o.act != null) o.act(); else Sound.Play("engine/sounds/ui_error", .3f); }
        // One blow after the other for as long as the button is held. The point goes in half-way through
        if (swing < 0 && Input.Down("Dig") && away < .3f) { bool soft = !Facing(out var at, 2.7f) || at.Node?.Above<Terrain>()?.KindAt(at.Point + View.Camera.Node.Forward * .35f) == Earth.Soil; length = (soft ? .36f : .56f) / Picks[Now.Pick].speed; swing = 0; struck = false; }
        if (swing >= 0) { swing += dt / length; if (!struck && swing > .52f) { struck = true; Strike(); Game.Did("dig"); } if (swing >= 1) swing = -1; }
        if (Input.Down("Fill") && Time.Now >= nextFill) { nextFill = Time.Now + .2; float before = Now.Soil; Fill(); if (Now.Soil < before) Game.Did("fill"); }
        if (Input.Pressed("Lamp")) SetLamp(); if (Input.Pressed("Charge") && thrown < .1f) Throw(); if (Input.Pressed("Listen") && Listening < 4.5f) Listen(); Listening = MathF.Max(0, Listening - dt);
    }
    /// <summary>Cold takes, fire gives. Under a roof the wind cannot reach, and an ember in the sack keeps a little warm.</summary>
    void Keep(float dt)
    {
        float night = 1 - Game.Sky.Day, cold = Sheltered ? 0 : Maths.Lerp(.75f, 3.1f, night) * (1 - .11f * Now.Carried.Count), heat = 0;
        if (Vector3.Distance(Position, Home.Room) < 5) heat = 14; else if (Lamp.Near(Position)) heat = Sheltered ? 3.5f : 2.2f; else if (Sheltered) heat = .35f * Now.Carried.Count;
        Chill = Maths.Damp(Chill, cold > heat ? 1 : 0, 2, dt); Warmth = Math.Clamp(Warmth + (heat - cold) * dt, 0, 100); if (Warmth <= 0) Game.Faint();
    }
    /// <summary>1 while the cold is winning.</summary>
    public float Chill { get; private set; }

    public override void LateFrame()
    {
        if (body is not { Alive: true }) return; float dt = Time.Delta, clock = (float)Time.Now; var eyes = View.Camera.Node; var move = View.Body.Velocity.Flat(); float speed = move.Length();
        float dark = MathF.Max(1 - Game.Sky.Day, Maths.Smooth(.5f, 5, Land.Below(Position))); Lantern.Power = Maths.Damp(Lantern.Power, dark * 5.5f * (1 + .06f * MathF.Sin(clock * 11) * MathF.Sin(clock * 6.1f)), 5, dt);
        // What the lamp shines on throws some of it back, into the folds of the walls that turn away from the lamp
        gleam = Maths.Damp(gleam, Facing(out var end, 6) ? end.Distance : 6, 6, dt); glow.Node.LocalPosition = new(0, .1f, MathF.Max(.2f, gleam * .75f)); glow.Power = dark * 1.1f;
        for (int i = 0; i < 2; ++i) { float h = dt / 2; joltSpeed += (-jolt * 520 - joltSpeed * 24) * h; jolt += joltSpeed * h; }
        var turned = View.Control ? Input.Look : default; lag = Vector2.Lerp(lag, new Vector2(Math.Clamp(turned.X / MathF.Max(dt, .001f), -300, 300), Math.Clamp(turned.Y / MathF.Max(dt, .001f), -300, 300)) * .014f, 1 - MathF.Exp(-10 * dt));
        sprint = Maths.Damp(sprint, View.Running && speed > 4 && swing < 0 ? 1 : 0, 9, dt); thrown = Maths.Toward(thrown, 0, dt * 2.2f); away = Maths.Damp(away, Game.Busy ? 1 : 0, 8, dt); float walk = Maths.Clamp01(speed / 4) * (View.Body.Grounded ? 1 : 0); nextStep += speed * dt * (View.Running ? 2.3f : 3.4f);
        // Up over the shoulder, down in front, and back to rest
        float k = MathF.Max(0, swing), up = Maths.Smooth(0, .36f, k) * (1 - Maths.Smooth(.38f, .52f, k)), down = Maths.Smooth(.38f, .52f, k) * (1 - Maths.Smooth(.62f, 1, k));
        var at = new Vector3(.24f, -.36f, .55f) + jolt * .05f + up * new Vector3(.03f, .17f, -.10f) + down * new Vector3(-.13f, .02f, .17f) + new Vector3(-lag.X * .004f, lag.Y * .004f, 0) + new Vector3(MathF.Sin(clock * 1.1f) * .002f + MathF.Sin(nextStep) * .009f * walk, MathF.Sin(clock * 1.7f) * .003f - MathF.Abs(MathF.Cos(nextStep)) * .011f * walk, 0)
            + sprint * new Vector3(-.02f, -.05f, -.03f) + away * new Vector3(.03f, -.45f, -.1f) + thrown * new Vector3(.06f, -.1f, -.08f);
        var angles = new Vector3(8, -14, 10) + up * new Vector3(-62, 6, -10) + down * new Vector3(66, -4, 12) + new Vector3(lag.Y * .5f, -lag.X * .5f, -lag.X * .4f) + sprint * new Vector3(-10, -10, 26) + thrown * new Vector3(16, 0, -14) + new Vector3(jolt.Z * 9, jolt.X * 9, MathF.Sin(nextStep) * 1.3f * walk);
        pick.LocalPosition = at; pick.LocalRotation = Maths.Angles(angles); body.Node.Active = pick.Active = !Game.Watched; shade.Node.Active = !Game.Watched && dark < .6f; // one does not stand in the light of the own lamp
        var near = Color.White * Maths.Lerp(1, .42f, dark); body.Tint = head.Tint = near; // and what is close to it does not blind
        float slide = up * .16f; Hold right = new(new(0, .13f + slide, 0), new(0, 1, 0), new(1, 0, -.25f), .0175f), left = new(new(0, -.23f, 0), new(0, 1, 0), new(-1, 0, -.35f), .019f); var facing = Maths.Yaw(View.Yaw); bend = Maths.Damp(bend, new Vector3(0, 0, -.03f - Maths.Clamp01(View.Pitch / 80) * .24f), 12, dt);
        foreach (var g in (Grip[])[grip, hold]) { g.Item = pick; g.Right = right; g.Left = left; g.LeftWeight = 1 - Maths.Smooth(0, 1, MathF.Min(1, thrown * 2)); g.RightWeight = 1; }
        foreach (var a in (Animator[])[figure, shade]) { a.Node.Rotation = facing; a.Node.Position = Position + Vector3.Transform(bend, facing); if (View.Crouching && speed < .4f) a.Play("crouch", .2f); else a.Blend(speed, ("idle", 0), ("walk", 1.5f), ("run", 4.4f)); }
    }
}
