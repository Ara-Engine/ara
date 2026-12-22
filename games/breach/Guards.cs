/// <summary>Someone who keeps watch. Walks a round, looks into noises, and fights from behind cover with others.</summary>
sealed class Guard : Component
{
    enum Mood { Calm, Curious, Fight, Search }
    enum Act { Move, Hide, Peek, Fire, Throw }

    /// <summary>Stays where it stands, looking along Yaw. Perch: also never leaves for cover, as on a tower.</summary>
    public bool Post, Perch; public float Yaw;
    /// <summary>A round to walk, corner by corner.</summary>
    public Vector3[] Route = [];

    public static readonly List<Guard> All = [];
    public static int Living => All.Count(g => !g.life.Dead);
    public static bool Fighting => All.Any(g => !g.life.Dead && g.mood == Mood.Fight);
    /// <summary>Where it saw someone, while it is after them.</summary>
    public Vector3? Spotted => !life.Dead && mood is Mood.Fight or Mood.Search && !life.Dead ? eyes.LastSeen : null;
    /// <summary>0 to 1: how close the most suspicious one is to noticing the player, and where it stands.</summary>
    public static (float share, Vector3 at) Suspicion => All.Where(g => !g.life.Dead && g.mood is Mood.Calm or Mood.Curious or Mood.Search && !g.life.Dead).Select(g => (g.eyes.Alarm, g.Position)).DefaultIfEmpty().MaxBy(g => g.Item1);
    static double grenadeAt;

    Character feet = null!; Walker walk = null!; Senses eyes = null!; Health life = null!; Animator figure = null!; ModelView body = null!; Gun gun = null!; Node arm = null!;
    Mood mood; Act act; float until, ready, crouch, facing; int stop, bursts, rounds; Vector3 goal, spot, aimed; readonly Rng dice = new((ulong)(All.Count * 7919 + 13));

    /// <summary>The legs follow the ground, the arms stay with the weapon whatever the legs do.</summary>
    static readonly Moves Drill = Learn();
    static Moves Learn()
    {
        var m = new Moves();
        m.Any("stand", ("idle", 3), ("look", 1)); m.Blend("go", "speed", ("idle", 0), ("walk", 1.5f), ("run", 4.6f)); m.State("duck", "crouch");
        m.Go("stand", "go", "speed > .15 or not calm", .25f); m.Go("go", "stand", "speed < .1 and calm", .4f);
        m.Go("stand, go", "duck", "low and speed < .5", .22f); m.Go("duck", "go", "not low or speed > .6", .22f);
        var arms = m.Layer("arms", "Bip01 Spine1"); arms.State("aim", "aim"); arms.Once("throw", "strike", "aim", 1.3f); arms.Once("hurt", "hurt", "aim", 1.4f);
        arms.Go("*", "throw", "throw", .1f); arms.Go("*", "hurt", "hurt", .08f); return m;
    }

    public override void Start()
    {
        All.Add(this); Node.Name = "Guard"; facing = Yaw = Post ? Yaw : dice.Range(0, 360f); Node.Rotation = Maths.Yaw(facing); goal = Position;
        feet = Node.Add<Character>(c => { c.Height = 1.78f; c.Radius = .3f; c.Speed = 1.5f; c.Grip = 18; }); feet.Landed += v => { if (v > 7) life.Take(new((v - 6) * 22, Position) { Whole = true }); };
        walk = Node.Add<Walker>(w => w.Turn = 0); life = Node.Add<Health>(h => { h.Max = 80; h.Team = 2; h.Head = 4; }); life.Hurt += Hurt; life.Died += _ => Die();
        body = Node.Add<ModelView>(v => v.Model = Model.Load("engine/models/guard.glb")); figure = Node.Add<Animator>(a => a.Moves = Drill); Node.Add<Feet>(); Node.Add<Ragdoll>(); Node.Add<Steps>(s => s.Weight = .8f);
        eyes = Node.Add<Senses>(s => { s.Sight = Perch ? 95 : 62; s.Angle = Perch ? 100 : 130; s.Doubt = .9f; s.Memory = 12; }); eyes.Noticed += Notice; eyes.Lost += () => { if (mood == Mood.Fight) Seek(eyes.LastSeen); }; eyes.Heard += Hear;
        arm = Node.Spawn("Carbine"); arm.Add<MeshView>(v => v.Mesh = Arms.Carbine.Value); arm.Spawn("Magazine").Add<MeshView>(v => v.Mesh = Arms.Magazine.Value);
        gun = arm.Add<Gun>(g => { g.Muzzle = Arms.CarbineEnd; g.Owner = Node; g.Damage = 9; g.Rate = 560; g.Spread = 1.7f; g.Magazine = 30; g.ReloadTime = 2.6f; g.Punch = 6; g.Loudness = .8f; g.Flash = 1.7f; }); gun.Fired += () => Reveal(3.5f);
        Node.Add<Grip>(g => { g.Item = arm; g.Right = Arms.PistolGrip; g.Left = Arms.CarbineHand; });
        arm.LocalPosition = Low; arm.LocalRotation = Slung;
    }
    public override void Stop() => All.Remove(this);

    static readonly Vector3 Low = new(.10f, 1.12f, .27f), Shoulder = new(.13f, 1.43f, .30f); static readonly Quaternion Slung = Maths.Angles(28, -52, 8);
    float Rest(float low, float high) => (float)Time.Now + dice.Range(low, high);

    // ---- being noticed: whoever shoots gives himself away, and a sight held on a guard marks him for a while
    double known; float held, shown; int look; static readonly Color Calm = "#f3efe6", Doubts = "#ffb347", Angry = "#ff5b45";
    void Reveal(float seconds) => known = Math.Max(known, Time.Now + seconds);
    void Watched()
    {
        if (++look % 4 != 0 || Soldier.Me is not { Life.Dead: false } me) return;
        var eye = me.View.Camera.Node; var to = Position + Vector3.UnitY * 1.2f - eye.Position; float far = to.Length(), aside = Vector3.Cross(eye.Forward, to).Length();
        bool near = me.Aiming > .6f && far < 170 && Vector3.Dot(eye.Forward, to) > 0 && aside < 1 + far * .035f && Physics.Clear(eye.Position, eye.Position + to, 1u << Layers.World | 1u << Layers.Doors);
        held = near ? held + 4 * Time.Step : 0; if (held < .3f) return; if (known < Time.Now) Sound.Play("engine/sounds/tick", .5f); Reveal(14);
    }
    public override void Draw()
    {
        shown = Maths.Damp(shown, Time.Now < known && !life.Dead && !Mission.Over ? 1 : 0, 9, App.FrameStep); bool lit = shown > .03f; if (body.Rim != lit) body.Rim = lit; if (!lit) return;
        var c = mood switch { Mood.Fight => Angry, Mood.Calm => Calm, _ => Doubts }; body.Flash = Color.Mix(Color.Black, c, shown * .3f); if (PauseMenu.Showing || Camera.ToScreen(Position + Vector3.UnitY * (2.1f - crouch * .5f)) is not { Z: > 0 } s) return;
        float w = 11, y = s.Y - 12 - 10 * (1 - shown); foreach (var (wide, ink) in ((float, Color)[])[(7, Color.Black.Fade(.5f * shown)), (3.5f, c.Fade(shown))]) { Ui.Line(new(s.X - w, y - w * .8f), new(s.X, y), ink, wide); Ui.Line(new(s.X + w, y - w * .8f), new(s.X, y), ink, wide); }
    }

    // ---- what it notices
    void Notice(Health who)
    {
        if (mood == Mood.Fight) return;
        mood = Mood.Fight; act = Act.Peek; until = Rest(.25f, .7f); bursts = 0; spot = Position; aimed = who.Position + Vector3.UnitY * 1.2f; Mission.Alarm(this);
        // A shout reaches the others after a moment
        World.After(1.1f, () => { if (!life.Dead && who.Alive) foreach (var g in All.ToArray()) if (g != this && !g.life.Dead && Vector3.Distance(g.Position, Position) < 38) g.eyes.Tell(who); }, Node);
    }
    void Hear(Vector3 at, Node? from)
    {
        if (life.Dead || mood == Mood.Fight || from?.Get<Guard>() != null) return;
        if (from?.Get<Health>() is { Team: 1 } who && Vector3.Distance(at, Position) < 30) { eyes.Tell(who); return; }
        if (mood != Mood.Curious) { mood = Mood.Curious; until = Rest(.5f, 1.4f); act = Act.Hide; } goal = at + new Vector3(dice.Range(-4f, 4f), 0, dice.Range(-4f, 4f));
    }
    void Seek(Vector3 at) { mood = Mood.Search; act = Act.Move; goal = at; until = Rest(10, 16); if (!Perch) Run(at, 2.6f); }
    void Hurt(Damage d)
    {
        if (life.Dead) return; figure.Fire("hurt");
        if (d.From?.Get<Health>() is { Team: 1 } who) { eyes.Tell(who); Reveal(8); } if (act == Act.Fire) { act = Act.Peek; until = Rest(.2f, .5f); }
    }
    void Die()
    {
        gun.Trigger = false; walk.Halt(); Mission.Fell(this); foreach (var c in new Component[] { walk, eyes, Get<Grip>()!, Get<Steps>()! }) c.Remove();
        arm.SetParent(null); arm.Add<Body>(b => { b.Mass = 3.4f; b.Shapes = [Shape.Box(new(.05f, .16f, .85f)).At(new(0, .03f, .15f))]; b.Velocity = feet.Velocity + dice.Direction * .8f; b.Spin = dice.Direction * 3; b.Layer = Layers.Debris; }); gun.Remove();
    }

    // ---- moving
    void Run(Vector3 to, float speed) { feet.Speed = speed; walk.Go(to); }
    void Face(Vector3 at, float rate = 7) { var d = (at - Position).Flat(); if (d.LengthSquared() > .01f) Turn(MathF.Atan2(d.X, d.Z) / Maths.Degrees, rate); }
    void Turn(float to, float rate = 5) => facing += Maths.AngleDelta(facing * Maths.Degrees, to * Maths.Degrees) / Maths.Degrees * (1 - MathF.Exp(-rate * Time.Step));

    public override void Tick()
    {
        if (life.Dead) return;
        Watched(); gun.Trigger = false; bool low = false; float now = (float)Time.Now; var going = feet.Velocity.Flat();
        switch (mood)
        {
            case Mood.Calm:
                ready = 0;
                if (Post) { if (!Perch && Vector3.Distance(Position.Flat(), spot == default ? Position.Flat() : spot.Flat()) > 1.5f) { if (walk.Arrived) Run(spot, 1.5f); } else { spot = Position; Turn(Yaw + MathF.Sin(now * .23f + Yaw) * (Perch ? 40 : 28), 2); } }
                else if (Route.Length > 0) { if (walk.Arrived) { if (until == 0) until = Rest(1.5f, 5); else if (now > until) { until = 0; stop = (stop + 1) % Route.Length; Run(Route[stop], 1.45f); } } }
                if (eyes.Alarm > .35f && Mission.Player is { } p) { Face(p.Position, 4); walk.Halt(); ready = .5f; } // Who is there?
                break;
            case Mood.Curious:
                ready = .5f; if (now < until) { Face(goal); break; }
                if (act == Act.Hide) { act = Act.Move; if (!Perch) Run(goal, 2); until = Rest(9, 14); if (Perch) until = Rest(3, 5); } else if (walk.Arrived) Turn(facing + MathF.Sin(now * 1.2f) * 40, 1.5f);
                if (act == Act.Move && now > until - .05f || act == Act.Move && walk.Arrived && until - now > 4) { if (walk.Arrived && until - now > 4) until = Rest(2.5f, 4); else { mood = Mood.Calm; until = 0; } }
                break;
            case Mood.Search:
                ready = .8f; if (walk.Arrived) { Turn(facing + MathF.Sin(now * 1.4f + Yaw) * 60, 1.8f); if (now > until) { mood = Mood.Calm; until = 0; if (!Post) Run(Route.Length > 0 ? Route[stop] : spot, 1.5f); } else if (!Perch && dice.Chance(.006f) && Nav.Stand(goal + dice.Direction.Flat() * 9, out var next)) Run(next, 2.2f); }
                break;
            case Mood.Fight: Fight(ref low, now); break;
        }
        if (going.Length() > .4f && (mood != Mood.Fight || act == Act.Move)) Turn(MathF.Atan2(going.X, going.Z) / Maths.Degrees, 9);
        Node.Rotation = Maths.Yaw(facing); crouch = Maths.Toward(crouch, low ? 1 : 0, Time.Step * 4.5f); feet.Resize(low ? 1.15f : 1.78f);
        figure["low"] = crouch > .5f; figure["calm"] = mood == Mood.Calm;
    }

    /// <summary>Run to cover, duck, come up, fire a few bursts, duck again. Whoever hides too long gets a grenade.</summary>
    void Fight(ref bool low, float now)
    {
        if (eyes.Target is not { } foe) { Seek(eyes.LastSeen); return; }
        float far = Vector3.Distance(foe.Position, Position), blind = (float)(Time.Now - eyes.SeenAt); ready = 1; bool open = eyes.Sees;
        var want = open ? foe.Position + Vector3.UnitY * (foe.Get<Character>() is { } c ? c.Height * .62f : 1) : eyes.LastSeen + Vector3.UnitY * 1.1f; aimed = Maths.Damp(aimed, want, open ? 5.5f : 2.5f, Time.Step);
        switch (act)
        {
            case Act.Move:
                ready = .7f; if (walk.Arrived || now > until) { walk.Halt(); act = Act.Hide; until = Rest(.3f, .9f); }
                break;
            case Act.Hide:
                low = !Perch; Face(aimed); if (gun.Loaded < 8) gun.Reload(); if (now < until || gun.Reloading) break;
                if (!open && blind > 2.2f && far is > 8 and < 34 && Time.Now > grenadeAt) { grenadeAt = Time.Now + 7; act = Act.Throw; until = now + .5f; break; }
                if (!Perch && (bursts > 2 || blind > 4) && Cover(foe)) break;
                act = Act.Peek; until = Rest(.2f, .55f);
                break;
            case Act.Peek:
                Face(aimed, 10); if (now < until) break;
                if (bursts == 0 && !Perch && Vector3.Distance(Position, spot) < .5f && Cover(foe)) break;
                if (blind > .8f && bursts > 0) { act = Act.Hide; until = Rest(.4f, 1.2f); ++bursts; break; }
                act = Act.Fire; rounds = dice.Range(3, 7); until = now + .8f;
                break;
            case Act.Fire:
                Face(aimed, 10); var way = aimed - gun.End; bool sure = Vector3.Dot(way.Unit(), arm.Forward) > .994f && Free(way);
                int before = gun.Loaded; gun.Trigger = sure && rounds > 0; if (gun.Trigger && before != fired) { --rounds; fired = before; }
                if (rounds <= 0 || now > until || gun.Reloading || gun.Loaded == 0) { ++bursts; act = dice.Chance(.55f) && gun.Loaded > 8 ? Act.Peek : Act.Hide; until = act == Act.Peek ? Rest(.35f, .8f) : Rest(.9f, 2.4f); }
                break;
            case Act.Throw:
                Face(aimed, 10); if (now < until) break;
                Toss(eyes.LastSeen); act = Act.Hide; until = Rest(1.5f, 2.5f);
                break;
        }
    }
    int fired = -1;
    /// <summary>No comrade in the line of fire.</summary>
    bool Free(Vector3 way) => !Physics.BallSweep(gun.End, .25f, way.ClampLength(40), out var hit, Layers.Only(Layers.Characters)) || hit.Node?.Get<Guard>() == null;
    bool Cover(Health foe)
    {
        if (!Nav.Cover(Vector3.Lerp(Position, foe.Position, bursts > 2 ? .3f : 0), foe.Position, out var at, 16, p => !All.Any(g => g != this && !g.life.Dead && Vector3.Distance(g.spot, p) < 1.8f))) { spot = default; return false; }
        bursts = 0; spot = at; act = Act.Move; until = Rest(5, 7); Run(at, 5.2f); return true;
    }
    /// <summary>A high throw that lands where the target was seen.</summary>
    void Toss(Vector3 at)
    {
        figure.Fire("throw"); Sound.Play("engine/sounds/whoosh", Position, .6f);
        var from = Position + Vector3.UnitY * 1.8f + Node.Forward * .5f; var d = (at - from).Flat() + dice.Direction.Flat() * 1.5f; float g = -Physics.Gravity.Y, t = .55f + d.Length() * .045f; var v = d / t + Vector3.UnitY * ((at.Y - from.Y) / t + g * t / 2);
        var n = World.Show(Arms.Grenade.Value, null, from, null, BodyKind.Dynamic); n.Name = "Grenade"; var b = n.Get<Body>()!; b.Mass = .4f; b.Bounce = .25f; b.Fast = true; b.Drag = 0; b.Velocity = v; b.Spin = dice.Direction * 8;
        n.Add<Explosive>(e => { e.Radius = 5; e.Damage = 90; e.Force = 14; e.Fuse = t + 1.5f; e.From = Node; }); n.Add<Trail>(r => { r.Width = .03f; r.Life = .3f; r.Add = false; r.Color = new(.8f, .8f, .8f, .3f); });
    }

    public override void Frame()
    {
        if (life.Dead) return;
        float dt = Time.Delta;
        var at = Vector3.Lerp(Low, Shoulder, Maths.Smooth(.4f, 1, ready)) - Vector3.UnitY * crouch * .55f; bool aims = mood == Mood.Fight && act is Act.Peek or Act.Fire; var to = Slung;
        if (ready > .4f) to = Quaternion.Slerp(Slung, Maths.Angles(12, -8), Maths.Unlerp(.4f, .8f, ready));
        if (aims) { var local = Vector3.Transform(aimed - Node.ToWorld(Shoulder), Quaternion.Conjugate(Node.Rotation)); to = Maths.Look(local.Z > .1f ? local : Vector3.UnitZ); figure.LookAt("Bip01 Head", aimed, 1, 50); } else figure.LookAt("Bip01 Head", aimed, 0);
        arm.LocalPosition = Maths.Damp(arm.LocalPosition, at, 9, dt); arm.LocalRotation = Maths.Damp(arm.LocalRotation, to, aims ? 12 : 7, dt);
    }
}
