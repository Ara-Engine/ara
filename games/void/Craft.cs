/// <summary>Bolts of light, hundreds at a time. One list instead of a node each.</summary>
sealed class Bolts : Component
{
    record struct Bolt(Vector3 At, Vector3 Velocity, float Left, float Damage, int Team, Node? From);
    static Bolts? now; readonly List<Bolt> flying = []; readonly Swarm[] seen = new Swarm[2];
    public const float Speed = 950;
    public static int Count => now?.flying.Count ?? 0;
    public override void Start()
    {
        now = this;
        for (int t = 0; t < 2; ++t) { var glow = new Material(Color.Black, 1) { Glow = t == 0 ? new(.32f, .68f, 1) : new(1, .3f, .12f), GlowPower = 90 }; seen[t] = Node.Spawn("Bolts").Add<Swarm>(s => { s.Mesh = Mesh.Build(b => { b.Detail = false; b.Part(glow); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); b.Lathe(default, [new(0, 7), new(.09f, 5.5f), new(.13f, 0), new(.05f, -6), new(0, -7)], 6); }); s.Shadows = false; }); }
    }
    public override void Stop() { if (now == this) now = null; }
    /// <summary>Send one off. carried is the speed of whoever shoots.</summary>
    public static void Fire(Vector3 at, Vector3 way, Vector3 carried, float damage, int team, Node from, float reach = 1500)
    {
        if (now is not { } n) return;
        n.flying.Add(new(at, way.Unit() * Speed + carried, reach / Speed, damage, team, from));
    }
    public override void Tick()
    {
        for (int i = flying.Count - 1; i >= 0; --i)
        {
            var b = flying[i]; var step = b.Velocity * Time.Step;
            if (Physics.Ray(b.At, step, out var hit, step.Length()) && hit.Node != b.From)
            {
                var life = Health.Of(hit.Node); bool friend = life?.Team == b.Team;
                if (!friend) { Hit(b, hit, life); flying.RemoveAt(i); continue; } if (hit.Node?.Get<Craft>() == null) { flying.RemoveAt(i); continue; } // through friends, but not through the ship behind them
            }
            if ((b.Left -= Time.Step) <= 0) { flying.RemoveAt(i); continue; } b.At += step; flying[i] = b;
        }
        int[] counts = new int[2]; foreach (var b in flying) ++counts[b.Team - 1]; seen[0].Count = counts[0]; seen[1].Count = counts[1]; counts[0] = counts[1] = 0;
        foreach (var b in flying) { var s = seen[b.Team - 1]; int k = counts[b.Team - 1]++; var place = Matrix4x4.CreateFromQuaternion(Maths.Look(b.Velocity)); s.Move(k, place * Matrix4x4.CreateTranslation(b.At - b.Velocity * Time.Step), place * Matrix4x4.CreateTranslation(b.At)); }
    }
    static void Hit(Bolt b, Hit hit, Health? life)
    {
        life?.Take(new(b.Damage, hit.Point, b.Velocity * .002f, b.From)); var c = b.Team == 1 ? Yard.Blue : Yard.Red;
        if (hit.Node?.Get<Craft>() is { } craft && craft.Shield > 0) { craft.Flare(hit.Point); return; }
        if (hit.Node?.Above<Dreadnought>() is { Shielded: true } big && life?.Node == big.Node) { big.Flare(hit.Point); return; }
        Fx.Sparks(hit.Point, hit.Normal, 12, new(1, .7f, .4f), 6); Fx.Flash(hit.Point + hit.Normal * 1.5f, c, 500, 26, 0, .12f);
        if (Vector3.DistanceSquared(hit.Point, Audio.Ears) < 160 * 160) Foley.Hit(hit.Point, Stuff.Metal, 6, 60);
    }
}

public enum Model { Kestrel, Viper, Maul }

/// <summary>A small ship: hull, shield, guns, engines and how it ends. A Pilot or the player flies it.</summary>
sealed class Craft : Component
{
    public static readonly List<Craft> All = [];
    public Model Model { get; set; }
    public int Team { get; set; } = 1;
    public string Name { get; set; } = "";
    public Flyer Fly { get; private set; } = null!; public Body Body { get; private set; } = null!; public Health Life { get; private set; } = null!;
    public float Shield { get; private set; } public float MaxShield { get; private set; } public float Heat { get; private set; }
    [Hide] public bool Trigger { get; set; } [Hide] public Vector3 Aim { get; set; }
    [Hide] public int Missiles { get; set; } = 8;
    public Vector3 Velocity => Body.Velocity;
    public new bool Alive => Life is { Dead: false } && Node.Alive; public float Hurt => 1 - Life.Share;
    public event Action<Damage>? Lost;
    readonly List<Jet> jets = []; Vector3[] guns = []; MeshView bubble = null!; Material shell = null!; double next, struck = -9, flared = -9; int barrel; bool hot; float size;

    public override void Start()
    {
        var (mesh, box, speed, thrust, agile, hull, shield, muzzles, fires, fire) = Model switch
        {
            Model.Kestrel => (Yard.Kestrel, new Vector3(10, 2.6f, 13), 560, 95, new Vector3(88, 66, 170), 100, 100, Yard.KestrelGuns, Yard.KestrelJets, (Color)"#5fb2ff"),
            Model.Viper => (Yard.Viper, new Vector3(7, 7, 11), 500, 80, new Vector3(76, 60, 150), 62, 0, Yard.ViperGuns, Yard.ViperJets, "#ff6a2c"),
            _ => (Yard.Maul, new Vector3(15, 4.5f, 20), 300, 40, new Vector3(32, 28, 50), 330, 60, [], Yard.MaulJets, "#ff6a2c")
        };
        size = box.Z; guns = muzzles; MaxShield = Shield = shield; All.Add(this); Node.Add<MeshView>(v => v.Mesh = mesh);
        Body = Node.Add<Body>(b => { b.Kind = BodyKind.Dynamic; b.Size = box; b.Mass = Model == Model.Maul ? 60000 : 12000; b.Layer = Layers.Vehicles; b.Bounce = .2f; });
        Fly = Node.Add<Flyer>(f => { f.Style = Flyer.Kind.Ship; f.TopSpeed = speed; f.Thrust = thrust; f.Agility = agile; f.Assist = .75f; });
        Life = Node.Add<Health>(h => { h.Max = hull; h.Team = Team; h.Armour = Absorb; }); Life.Died += End; World.Ready(Body); World.Ready(Fly); World.Ready(Life);
        foreach (var at in fires) { var n = Node.Spawn("Engine", at); n.Rotation = Node.Rotation * Maths.Yaw(180); float r = Model == Model.Maul ? 1 : Model == Model.Viper ? .62f : .42f; jets.Add(n.Add<Jet>(j => { j.Length = r * 12; j.Radius = r; j.Color = fire; j.Brightness = 30; j.Turbulence = .25f; j.Speed = 60; j.Diamonds = .6f; j.Light = Model != Model.Maul; })); }
        foreach (float s in fires.Length > 1 ? (float[])[1, -1] : [0]) Node.Spawn("Trail", new(fires[0].X * s, fires[0].Y, fires[0].Z)).Add<Trail>(t => { t.Width = Model == Model.Maul ? 1 : .4f; t.Life = 1.1f; t.Color = fire.Fade(.2f); });
        shell = Surfaces.Shield(Team == 1 ? Yard.Blue : Yard.Red, 9, .9f); var b = Node.Spawn("Shield"); b.LocalScale = box * .72f + new Vector3(1); bubble = b.Add<MeshView>(v => { v.Mesh = Mesh.Ball(1, 32); v.Material = shell; v.Shadows = false; v.Enabled = false; });
    }
    public override void Stop() => All.Remove(this);

    float Absorb(Damage d) { struck = Time.Now; float held = MathF.Min(Shield, d.Amount); Shield -= held; if (held > 0 && Shield <= 0) Sound.Play("engine/sounds/zap", Position, .8f, .8f, 300, 12); return d.Amount - held; }
    public void Flare(Vector3 at) { flared = Time.Now; Surfaces.Strike(shell, at); if (Vector3.DistanceSquared(at, Audio.Ears) < 150 * 150) Sound.Play("engine/sounds/zap", at, .35f, Rng.Game.Range(1.2f, 1.6f), 160, 8); }

    public override void Tick()
    {
        if (Time.Now - struck > 4) Shield = MathF.Min(MaxShield, Shield + MaxShield * .22f * Time.Step);
        Heat = MathF.Max(0, Heat - Time.Step * .34f); if (Heat < .35f) hot = false;
        bool glow = Time.Now - flared < .55f; if (bubble.Enabled != glow) bubble.Enabled = glow;
        foreach (var j in jets) j.Power = Maths.Damp(j.Power, Maths.Clamp01(.16f + Fly.Throttle * .62f), 7, Time.Step);
        if (!Trigger || guns.Length == 0 || hot || Time.Now < next) return;
        next = Time.Now + (Team == 1 ? .085 : .13); Heat += .045f; if (Heat >= 1) hot = true; var from = Node.ToWorld(guns[barrel++ % guns.Length]);
        var way = Aim == default ? Node.Forward : (Aim - from).Unit(Node.Forward); if (Vector3.Dot(way, Node.Forward) < .97f) way = Node.Forward;
        Bolts.Fire(from + Node.Forward * 5, way, Velocity, Team == 1 ? 13 : 8, Team, Node); Sound.Pick("engine/sounds/laser")?.Play(from, Team == 1 ? .5f : .42f, Rng.Game.Range(.92f, 1.06f) * (Team == 1 ? 1 : .72f), 420, Bus.Effects, 9);
        Fx.Flash(from + Node.Forward, Team == 1 ? Yard.Blue : Yard.Red, 260, 18, 0, .06f);
    }
    public bool Overheated => hot;
    public void Launch(Health at) { if (Missiles <= 0) return; --Missiles; Missile.Fire(Node.ToWorld(new(Missiles % 2 == 0 ? 2.6f : -2.6f, -1.2f, 2)), Node.Rotation, Velocity, at, Team, Node); }
    public void Refit() { Missiles = 8; Life.Revive(); Shield = MaxShield; Heat = 0; }

    /// <summary>Touching something at speed costs hull; the ship is thrown off it.</summary>
    public override void Touch(Contact c) { if (c.Speed < 14 || Time.Now - bumped < .25) return; bumped = Time.Now; Life.Take(new(c.Speed * .55f, c.Point, c.Normal, c.Node)); Fx.Sparks(c.Point, c.Normal, 30); Sound.Pick("engine/sounds/hit_metal")?.Play(c.Point, .9f, .8f, 300, Bus.Effects, 12); Body.Velocity += c.Normal * MathF.Min(30, c.Speed * .4f); }
    double bumped = -9;

    void End(Damage by)
    {
        var at = Position; var v = Velocity; Fx.Explosion(at, size * (Model == Model.Maul ? 1.5f : 1.1f)); if (Model == Model.Maul) World.After(.25f, () => Fx.Explosion(at + v * .25f + Rng.Game.Direction * 9, 16));
        // What is left of it tumbles on
        var hull = new Material("#1a1817", .7f, .7f) { Glow = new(1, .3f, .08f), GlowPower = .7f };
        for (int i = 0; i < 7; ++i)
        {
            var piece = World.Show(Shards[i % Shards.Length], hull, at + Rng.Game.Direction * size * .25f, Rng.Game.Rotation); piece.LocalScale = new(size * Rng.Game.Range(.05f, .13f)); var drift = v * .6f + Rng.Game.Direction * Rng.Game.Range(14f, 46f); var spin = Rng.Game.Direction * Rng.Game.Range(1f, 5f); var start = piece.LocalScale;
            World.Tween(Rng.Game.Range(4f, 8f), k => { if (!piece.Alive) return; piece.Position += drift * Time.Step; piece.Rotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(spin.Unit(), spin.Length() * Time.Step) * piece.Rotation); if (k > .85f) piece.LocalScale = start * (1 - (k - .85f) / .15f * .98f); }, Ease.Linear, piece.Destroy);
        }
        Lost?.Invoke(by); Mission.Down(this, by); Node.Destroy();
    }
    internal static Mesh[] Shards => field ??= [.. Enumerable.Range(0, 4).Select(i => Mesh.Rock(2, 70 + i, 1))];
}

/// <summary>Follows its target until it hits, runs dry or is shot down. Raiders carry heavy, slow ones for the carrier.</summary>
sealed class Missile : Component
{
    public static readonly List<Missile> All = [];
    public Health? Target { get; set; } public int Team { get; set; } public Node? From { get; set; } public bool Heavy { get; set; } Vector3 velocity; float left;
    static Mesh Shape => field ??= Mesh.Build(b => { b.Detail = false; b.Part(new("#d8dadd", .4f, .3f)); b.Place = Matrix4x4.CreateRotationX(MathF.PI / 2); b.Lathe(default, [new(0, 1.3f), new(.1f, 1.05f), new(.14f, .7f), new(.14f, -1.1f), new(0, -1.15f)], 12); b.Place = Matrix4x4.Identity; foreach (float a in (float[])[45, 135]) { b.Place = Matrix4x4.CreateRotationZ(a * Maths.Degrees); b.Box(new(0, 0, -.85f), new(.75f, .03f, .4f)); } });
    public static Missile Fire(Vector3 at, Quaternion turn, Vector3 carried, Health target, int team, Node from, bool heavy = false)
    {
        var m = World.Spawn<Missile>(at, m => { m.Target = target; m.Team = team; m.From = from; m.Heavy = heavy; m.Node.Rotation = turn; m.velocity = carried; }); Sound.Play("engine/sounds/whoosh", at, 1, heavy ? .6f : 1, 400, 14); return m;
    }
    public override void Start()
    {
        All.Add(this); left = Heavy ? 24 : 9; float s = Heavy ? 3.4f : 1.25f; Node.Spawn("Body").Add<MeshView>(v => v.Mesh = Shape).Node.LocalScale = new(s); var c = Team == 1 ? Yard.Blue : (Color)"#ff8a3a";
        var tail = Node.Spawn("Fire", new(0, 0, -1.2f * s)); tail.LocalRotation = Maths.Yaw(180); tail.Add<Jet>(j => { j.Length = 4.5f * s; j.Radius = .2f * s; j.Color = c; j.Brightness = 40; }); tail.Add<Trail>(t => { t.Width = .5f * s; t.Life = 1.6f; t.Color = c.Fade(.45f); });
        if (Heavy) { Node.Add<Body>(b => { b.Kind = BodyKind.Kinematic; b.Fit = Fit.Ball; b.Size = new(9); b.Layer = Layers.Projectiles; }); Node.Add<Health>(h => { h.Max = 20; h.Team = Team; }).Died += _ => Explode(false); }
    }
    public override void Stop() => All.Remove(this);
    public override void Tick()
    {
        float top = Heavy ? 95 : 420, dt = Time.Step; var way = Node.Forward;
        if (Target is { Alive: true, Dead: false } t)
        {
            var speed = t.Get<Body>()?.Velocity ?? default; way = (Maths.Lead(Position, t.Position, speed, top) - Position).Unit(way); float near = Heavy ? 0 : 9;
            if (near > 0 && Vector3.Distance(Position, t.Position) < near + velocity.Length() * dt) { Explode(true); return; }
        }
        Node.Rotation = Maths.Look(Maths.Toward(Node.Forward, way, (Heavy ? .6f : 2.4f) * dt), Node.Up); velocity = Maths.Damp(velocity, Node.Forward * top, 3, dt);
        if (Physics.Ray(Position, velocity, out var hit, velocity.Length() * dt + 2, Layers.Solid, Get<Body>()) && hit.Node != From) { Node.Position = hit.Point; Explode(true); return; }
        Node.Position += velocity * dt; if ((left -= dt) <= 0) Explode(false);
    }
    void Explode(bool harm)
    {
        if (!Node.Alive) return; float reach = Heavy ? 26 : 9; Fx.Explosion(Position, reach, false);
        if (harm) foreach (var h in Health.Living.ToArray()) if (h.Team != Team && h.Get<Body>() is { } b) { float far = h == Target || h.Node.Get<Craft>() == null ? Physics.Ray(Position - velocity * .03f, velocity, out var on, 40, Layers.Solid, Get<Body>()) && Health.Of(on.Node) == h ? 0 : Vector3.Distance(h.Position, Position) : Vector3.Distance(h.Position, Position); if (far < reach * 1.4f) h.Take(new((Heavy ? 420 : 170) * (1 - far / (reach * 2)), Position, default, From)); }
        Node.Destroy();
    }
}

/// <summary>Flies a ship: finds someone to fight, gets behind them, breaks off before a collision, and stays with the leader when nothing is left.</summary>
sealed class Pilot : Component
{
    /// <summary>0 misses a lot, 1 hardly ever.</summary>
    public float Skill { get; set; } = .5f;
    /// <summary>Goes for the flagship first and leaves the small ships to others.</summary>
    public bool Strike { get; set; }
    public Craft? Leader { get; set; } public Vector3 Slot { get; set; }
    public Health? Target { get; private set; } public Craft Me { get; private set; } = null!;
    Vector3 away, dodge, wander; float breaking, dodging, burst, rest; int turn; float loaded = 6, stuck;
    public override void Start() { Me = Get<Craft>()!; turn = Rng.Game.Range(0, 30); wander = Rng.Game.Direction; Me.Life.Hurt += d => { if (breaking <= 0 && Rng.Game.Chance(.25f)) Break(Rng.Game.Range(1.2f, 2.4f)); }; }
    public override void Touch(Contact c) { dodging = 1.4f; dodge = (c.Normal + Node.Forward * .3f).Unit(Node.Up); }
    void Break(float time) { breaking = time; away = (Node.Forward + Rng.Game.Direction.Across(Node.Forward).Unit(Node.Up) * 1.3f).Unit(); }

    public override void Tick()
    {
        float dt = Time.Step; Me.Trigger = false; breaking -= dt; dodging -= dt; rest -= dt; loaded += dt; if (++turn % 30 == 0 || Target is not { Alive: true, Dead: false }) Choose();
        if (Me.Model == Model.Maul) { Bomb(); return; }
        var fly = Me.Fly; var way = Node.Forward; float speed = Me.Velocity.Length(); fly.Move = default;
        if (Target is { Alive: true, Dead: false } t)
        {
            var body = t.Get<Craft>(); var v = body?.Velocity ?? default; var to = t.Position - Position; float far = to.Length();
            var aim = Maths.Lead(Position, t.Position, v - Me.Velocity, Bolts.Speed) + wander * (far * .05f * (1 - Skill)); way = aim - Position;
            // Parts of a big ship are hit from outside: first over the part, then down on it, then away again
            bool part = body == null; var up = t.Node.Up; if (part && breaking <= 0 && Vector3.Dot(up, -to / far) < .3f) { way = t.Position + up * 520 + Position.Across(up).Unit() * 120 - Position; aim = default; }
            if (breaking > 0) { way = away; fly.Throttle = 1.15f; } else if (far < 90 + MathF.Max(0, Vector3.Dot(Me.Velocity - v, to / far)) * .9f) { Break(Rng.Game.Range(1.6f, 3.2f)); if (part) (away, breaking) = ((up + Node.Forward * .7f + wander * .3f).Unit(), 4); }
            else fly.Throttle = far > 700 ? 1.2f : Maths.Clamp01(.45f + (far - 160) / 500 + v.Length() / 400);
            float off = fly.Steer(way, breaking > 0 ? .8f : 1);
            if (part && Me.Missiles > 0 && breaking <= 0 && aim != default && off < 9 && far is > 350 and < 1300 && loaded > 4) { loaded = 0; Me.Launch(t); }
            if (breaking <= 0 && aim != default && off < 3.2f && far < 950 && rest <= 0) { Me.Trigger = true; Me.Aim = aim; if ((burst += dt) > .9f) { burst = 0; rest = Rng.Game.Range(.4f, 1.6f - Skill); wander = Rng.Game.Direction; } }
        }
        else
        {
            var goal = Leader is { Alive: true } l ? l.Node.ToWorld(Slot) + l.Velocity * .4f : Mission.Home + wander * 700; way = goal - Position; float far = way.Length();
            if (Leader is { Alive: true } lead && far < 60) { way = lead.Node.Forward * 200 + way; fly.Throttle = Maths.Clamp01(lead.Velocity.Length() * 3.6f / fly.TopSpeed + Vector3.Dot(goal - Position, Node.Forward) * .012f); } else fly.Throttle = Maths.Clamp01(far / 300) * 1.1f; if (far < 120 && Leader == null) wander = Rng.Game.Direction;
            fly.Steer(way, .7f);
        }
        // Whatever is in the way comes first
        if (turn % 6 == 0 && Physics.BallSweep(Position + Node.Forward * 12, 11, (speed > 20 ? Me.Velocity.Unit() : Node.Forward) * MathF.Max(120, speed * 1.9f), out var hit, Layers.Only(Layers.World, Layers.Props), Me.Body)) { dodging = .55f; dodge = (Me.Velocity.Unit(Node.Forward) * .45f + hit.Normal + Node.Up * .1f).Unit(Node.Up); }
        // Wedged between the towers of a large ship: straight out, away from its spine
        stuck = speed < 28 ? stuck + dt : 0; if (stuck > .6f && ((Component?)Dreadnought.Now, Carrier.Now) is var (foe, home) && (foe == null || home != null && Vector3.Distance(home.Position, Position) < Vector3.Distance(foe.Position, Position) ? home : foe) is { } big) { dodge = (Position - big.Position).Across(big.Node.Forward).Unit(Node.Up); dodging = 1.6f; }
        if (dodging > 0) { fly.Steer(dodge, 1.6f); fly.Throttle = Vector3.Dot(Node.Forward, dodge) < .3f ? 0 : MathF.Min(fly.Throttle, .8f); fly.Move = Vector3.Transform(dodge, Quaternion.Conjugate(Node.Rotation)); Me.Trigger = false; }
        if ((Position - Mission.Home).Length() > 5200) fly.Steer(Mission.Home - Position);
    }
    void Choose()
    {
        Health? best = null; float top = float.MaxValue;
        foreach (var c in Craft.All)
        {
            if (c.Team == Me.Team || !c.Alive) continue; float far = Vector3.Distance(c.Position, Position) * (Vector3.Dot((c.Position - Position).Unit(), Node.Forward) > 0 ? 1 : 1.5f);
            foreach (var p in World.All<Pilot>()) if (p != this && p.Target == c.Life && p.Me.Team == Me.Team) far += c.Get<Ace>() != null ? 700 : 350; if (c.Life == Target) far *= .7f; if (Me.Team == 1 && c.Model == Model.Maul) far *= .6f;
            if (far < top) (best, top) = (c.Life, far);
        }
        if (Me.Team == 1 && (Strike || top > 1500) && Dreadnought.Now is { } big && big.Weakest() is { } part) best = part; if (Me.Team == 2 && top > 2600 && Carrier.Now is { } home) best = home.Life; Target = best;
    }
    // Bombers fly straight at the carrier, let go of two torpedoes at a time and come round again
    void Bomb()
    {
        var fly = Me.Fly; if (Carrier.Now is not { } c) { fly.Steer(away == default ? Node.Forward : away, .5f); return; } var to = c.Position - Position; float far = to.Length();
        if (breaking > 0) { fly.Throttle = 1; fly.Steer(away, .8f); return; } fly.Throttle = 1; float off = fly.Steer(to);
        if (far < 1500 && off < 6 && loaded > 5) { loaded = 0; foreach (float s in (float[])[1.3f, -1.3f]) Missile.Fire(Node.ToWorld(new(s, -2.6f, 4)), Node.Rotation, Me.Velocity, c.Life, 2, Node, true); Mission.Torpedoes(); } if (far < 520) { breaking = 9; away = (-to.Unit() + Rng.Game.Direction * .6f).Unit(); }
    }
}
