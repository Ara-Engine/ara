namespace Ara;

/// <summary>One blow: how much, where, and the push it gives in newton seconds.</summary>
public readonly record struct Damage(float Amount, Vector3 Point = default, Vector3 Push = default, Node? From = null)
{
    /// <summary>Name of the bone it hit, "" when it does not matter.</summary>
    public string Limb { get; init; } = "";
    /// <summary>It hits all over, like a blast or a fall, instead of in one place.</summary>
    public bool Whole { get; init; }
}

/// <summary>What machines in a network game tell each other about fights, without the game having to.</summary>
static class Combat
{
    public readonly record struct Harm(Health? Who, Damage Blow);
    public readonly record struct Blow(Health? Who, Damage Damage, float Life);
    public readonly record struct Shot(Gun? Gun, Vector3 From, Vector3 Way, uint Chance);
    public readonly record struct Boom(Vector3 At, float Radius, float Damage, float Force, Node? By, float Crater);
    public readonly record struct Crack(Breakable? What, Vector3 At, Vector3 Push, float Reach);
    internal static void Listen()
    {
        Fighter.Listening();
        Net.Own<Harm>((m, _) => { Net.Echo = false; if (m.Who is { Mine: true } h) h.Take(m.Blow); });
        Net.Own<Blow>((m, _) => { if (m.Who is { Mine: false, Dead: false } h) { h.Life = m.Life; h.Suffer(m.Damage); } });
        Net.Own<Shot>((m, _) => { if (m.Gun is { Mine: false } g) g.Fire(m.From, m.Way, m.Chance); });
        Net.Own<Boom>((m, _) => Explosive.Blast(m.At, m.Radius, m.Damage, m.Force, m.By, m.Crater));
        Net.Own<Crack>((m, _) => { if (m.What is not { } b) return; if (b.Mine) { Net.Echo = false; b.Break(m.At, m.Push, m.Reach); } else b.Shatter(m.At, m.Push, m.Reach); });
    }
}

/// <summary>Life that can run out. For people, monsters, vehicles, doors and barrels alike.
/// When it does, a Ragdoll on the same node goes limp, a Breakable breaks and an Explosive goes off.</summary>
[Menu("Gameplay", "heart")]
public sealed class Health : Component
{
    public float Max { get; set; } = 100;
    [Hide, Synced] public float Life { get; set; } = float.NaN;
    [Hide] public float Share => Maths.Clamp01(Life / Max);
    /// <summary>Life that comes back every second, once nothing has hurt it for Rest seconds.</summary>
    public float Regain { get; set; }
    public float Rest { get; set; } = 4;
    /// <summary>What a hit on the head counts for.</summary>
    public float Head { get; set; } = 3;
    /// <summary>What a hit on an arm or a leg counts for.</summary>
    public float Arms { get; set; } = .7f;
    /// <summary>Which side it is on. Senses look for others. 0 for things that take no side.</summary>
    public int Team { get; set; }
    public bool Immune { get; set; }
    /// <summary>Nobody looks for it or aims at it: somebody who gave up, or who waits for their scene.</summary>
    public bool Ignored { get; set; }
    /// <summary>Changes every blow before it lands: armour, shields, weak spots.</summary>
    [Hide] public Func<Damage, float>? Armour { get; set; }
    [Hide] public bool Dead { get; private set; }
    [Hide] public Damage Last { get; private set; }
    [Hide] public double HurtAt { get; private set; } = -1e9;
    public event Action<Damage>? Hurt, Died;
    internal static readonly List<Health> all = [];
    /// <summary>Everyone alive.</summary>
    public static IEnumerable<Health> Living => all.Where(h => h.Alive && !h.Dead);

    public override void Start() { if (float.IsNaN(Life)) Life = Max; all.Add(this); }
    public override void Stop() => all.Remove(this);
    /// <summary>Whose life something belongs to, limbs of the fallen included.</summary>
    public static Health? Of(Node? n) => (n?.Get<Fallen>() is { Of.Alive: true } f ? f.Of.Node : n)?.Above<Health>();

    /// <summary>Take a blow. Returns what it cost. In a network game the owner of the node decides, so for others' things that is only a guess.</summary>
    public float Take(Damage d)
    {
        if (Net.On && Node.Above<Shared>() is { } shared)
        {
            if (Net.Echo) return 0; // whoever did it tells the owner
            if (!shared.Mine) { Net.Send(new Combat.Harm(this, d), shared.Owner); return Dead || Immune ? 0 : d.Amount; }
        }
        if (float.IsNaN(Life)) Life = Max;
        if (Dead) { if (!d.Whole) Get<Ragdoll>()?.Kick(d.Point, d.Push); return 0; }
        float amount = Immune ? 0 : Armour?.Invoke(d) ?? d.Amount;
        if (d.Limb.Contains("head", StringComparison.OrdinalIgnoreCase)) amount *= Head;
        else if (d.Limb.Contains("arm", StringComparison.OrdinalIgnoreCase) || d.Limb.Contains("hand", StringComparison.OrdinalIgnoreCase) || d.Limb.Contains("calf", StringComparison.OrdinalIgnoreCase) || d.Limb.Contains("foot", StringComparison.OrdinalIgnoreCase)) amount *= Arms;
        if (amount <= 0) return 0;
        Life = MathF.Max(0, Life - amount); if (Net.On && Node.Above<Shared>() != null) Net.Others(new Combat.Blow(this, d, Life));
        Suffer(d); return amount;
    }
    /// <summary>What a blow looks like, on every machine.</summary>
    internal void Suffer(Damage d)
    {
        Last = d; HurtAt = Time.Now;
        if (Life > 0) { Hurt?.Invoke(d); return; }
        Dead = true;
        if (Get<Ragdoll>() is { } r)
        {
            // A blast throws the whole body, a bullet only turns the limb it meets
            float kilos = MathF.Max(1, r.Mass);
            if (d.Whole) r.Fall(d.Push / kilos); else { r.Fall(default, d.Push.Flat().Length() > .5f ? d.Push.Flat().Unit() * 1.5f : null); r.Kick(d.Point, d.Push * 2.5f); }
        }
        Hurt?.Invoke(d); Died?.Invoke(d);
        if (Get<Explosive>() is { } e) e.Explode(d.From);
        else if (Get<Breakable>() is { } b) b.Break(d.Point == default ? Position : d.Point, d.Push.ClampLength(4));
    }
    public void Heal(float amount) { if (!Dead) Life = MathF.Min(Max, Life + amount); }
    /// <summary>Back to full life, and on its feet if it had fallen.</summary>
    public void Revive() { Dead = false; Life = Max; Get<Ragdoll>()?.Rise(); }
    public override void Tick()
    {
        // Somebody who joined later, or whose owner put them back on their feet
        if (!Mine) { if (Dead && Life > 0) { Dead = false; Get<Ragdoll>()?.Rise(); } else if (!Dead && Life <= 0) { Dead = true; Get<Ragdoll>()?.Fall(); } return; }
        if (Regain > 0 && !Dead && Life < Max && Time.Now - HurtAt > Rest) Life = MathF.Min(Max, Life + Regain * Time.Step);
    }
}

/// <summary>Goes off: on a timer, when it hits something, when its Health runs out, or when told to.</summary>
[Menu("Gameplay", "bomb")]
public sealed class Explosive : Component
{
    /// <summary>Metres it reaches.</summary>
    public float Radius { get; set; } = 5;
    /// <summary>Harm at the centre. It fades towards Radius, and walls protect.</summary>
    public float Damage { get; set; } = 140;
    /// <summary>Speed of what it throws, in m/s. It breaks what is weaker.</summary>
    public float Force { get; set; } = 16;
    /// <summary>Metres of ground around it that it blows away, of a Terrain, Blocks or a Volume. 0 leaves the ground as it is.</summary>
    public float Crater { get; set; }
    /// <summary>Seconds after it starts. 0 waits.</summary>
    public float Fuse { get; set; }
    /// <summary>Goes off when it hits something faster than this, 0 never.</summary>
    public float Impact { get; set; }
    /// <summary>Who gets the blame.</summary>
    [Hide] public Node? From { get; set; }
    public event Action? Exploded;
    bool gone;
    public override void Start() { if (Fuse > 0) World.After(Fuse, () => Explode(), Node); }
    public override void Touch(Contact c) { if (Impact > 0 && !c.Zone && c.Speed > Impact && (From == null || c.Node != From)) World.After(0, () => Explode(), Node); }
    public void Explode(Node? from = null)
    {
        if (gone || !Alive) return;
        if (Net.Echo || !Mine) { gone = true; Exploded?.Invoke(); Node.Destroy(); return; } // the blast itself comes from whoever decides
        gone = true; var at = Get<Body>() is { } b ? b.Center : Position; Exploded?.Invoke();
        Node.Destroy(); Blast(at, Radius, Damage, Force, from ?? From, Crater);
    }
    /// <summary>An explosion at a place, with everything that comes with it: fire, sound, harm, broken walls and flying things. crater is how many metres of ground go too.</summary>
    public static void Blast(Vector3 at, float radius = 5, float damage = 140, float force = 16, Node? from = null, float crater = 0)
    {
        bool echo = Net.Echo; if (!echo) Net.Others(new Combat.Boom(at, radius, damage, force, from, crater));
        // Who is hurt is decided while the walls still stand
        foreach (var h in Health.all.ToArray())
        {
            if (!h.Alive || h.Dead) continue;
            var middle = h.Get<Body>() is { } b ? b.Center : h.Position + Vector3.UnitY * (h.Get<Character>()?.Height ?? 1) * .55f; float far = Vector3.Distance(middle, at);
            if (far > radius * 1.25f) continue;
            float k = 1 - Maths.Clamp01(far / (radius * 1.25f));
            if (Physics.Ray(at + (middle - at).Unit() * .05f, middle - at, out var wall, far, Layers.Only(Layers.World, Layers.Doors)) && Health.Of(wall.Node) != h) k *= .25f;
            var way = (middle - at).Unit(Vector3.UnitY) + Vector3.UnitY * .45f; float mass = h.Get<Ragdoll>()?.Mass ?? 60;
            // Chain reactions run on, one after the other
            var blow = new Damage(damage * k, middle, way * force * k * mass * .55f, from) { Whole = true };
            if (h.Get<Explosive>() != null) World.After(.08f + far * .02f + Rng.Game.Range(0, .08f), () => { bool was = Net.Echo; Net.Echo = echo; h.Take(blow); Net.Echo = was; }, h.Node); else h.Take(blow);
        }
        Fx.Explosion(at, radius); Physics.Blast(at, radius, force); Liquid.Blast(at, radius); Gas.Blast(at, radius); Senses.Noise(at, radius * 14, from);
        if (crater <= 0) return; var ground = Physics.Overlap(Shape.Ball(crater), at, null, Layers.Only(Layers.World)).Select(h => h.Node).FirstOrDefault(n => n?.Above<Terrain>() != null || n?.Above<Blocks>() != null || n?.Above<Volume>() != null);
        if (ground != null) for (int i = 0; i < 3; ++i) Fx.Crumbs(at, Vector3.UnitY + Rng.Game.Direction * .8f, Fx.DustOf(ground, at - Vector3.UnitY * crater * .5f), crater * .8f, Stuff.Stone);
        if (!echo) World.Dig(Form.Ball(at, crater).Rough(crater * .22f, crater * .7f, (int)(Time.Tick & 1023))); // the others hear about the ground by itself
    }
}

/// <summary>Shoots: rifles, shotguns, turrets, blasters. It handles rate, magazine, spread, tracers, marks and sounds.
/// Hold Trigger or call Shoot, and tell it where to aim.</summary>
[Menu("Gameplay", "crosshair")]
public sealed class Gun : Component
{
    public float Damage { get; set; } = 26;
    /// <summary>Rounds a minute.</summary>
    public float Rate { get; set; } = 650;
    /// <summary>Keeps firing while Trigger is held.</summary>
    public bool Auto { get; set; } = true;
    public int Pellets { get; set; } = 1;
    /// <summary>Degrees shots may be off.</summary>
    public float Spread { get; set; } = .5f;
    public float Range { get; set; } = 300;
    /// <summary>Metres per second. 0 hits at once, anything else sends a round that flies, and falls with Gravity.</summary>
    public float Speed { get; set; }
    /// <summary>Gravity on flying rounds, as a multiple.</summary>
    public float Gravity { get; set; }
    /// <summary>How well it breaks things, as the speed of a hit. Compare with Breakable.Strength.</summary>
    public float Punch { get; set; } = 7;
    /// <summary>Newton seconds it gives to what it hits.</summary>
    public float Push { get; set; } = 6;
    /// <summary>Rounds before it has to reload, 0 for endless.</summary>
    public int Magazine { get; set; } = 30;
    /// <summary>Rounds left besides those loaded, -1 for endless.</summary>
    public int Reserve { get; set; } = -1;
    public float ReloadTime { get; set; } = 2;
    /// <summary>End of the barrel, relative to the node. Its forward is the way it shoots unless Aim says otherwise.</summary>
    public Vector3 Muzzle { get; set; } = new(0, 0, .5f);
    public Color Tracer { get; set; } = new(1, .72f, .36f);
    /// <summary>Size of the flash, 0 for none.</summary>
    public float Flash { get; set; } = 1;
    /// <summary>A sound, or the start of the names of several to pick from.</summary>
    public string Sound { get; set; } = "engine/sounds/shot_rifle";
    public float Loudness { get; set; } = 1;
    public uint Mask { get; set; } = Layers.Solid;
    /// <summary>Whoever holds it. Its shots pass through them.</summary>
    [Hide] public Node? Owner { get; set; }
    /// <summary>Where shots start and go, for example the camera's centre. Tracers still leave the muzzle.</summary>
    [Hide] public Func<(Vector3 from, Vector3 way)>? Aim { get; set; }
    [Hide] public bool Trigger { get; set; }
    [Hide] public int Loaded { get; set; } = -1;
    /// <summary>0 to 1 while it reloads.</summary>
    [Hide] public float Progress { get; private set; } = 1;
    [Hide] public bool Reloading => Progress < 1;
    [Hide] public Vector3 End => Node.ToWorld(Muzzle);
    public event Action? Fired, Emptied, Reloaded;
    /// <summary>What it hit, and whose life that was, if anyone's.</summary>
    public event Action<Hit, Health?>? Struck;
    float wait; bool held;

    public override void Start() { if (Loaded < 0) Loaded = Magazine; }
    public override void Tick()
    {
        wait = MathF.Max(wait - Time.Step, Trigger ? -Time.Step : 0);
        if (Reloading)
        {
            Progress = MathF.Min(1, Progress + Time.Step / MathF.Max(.01f, ReloadTime));
            if (!Reloading) { int want = Magazine - Loaded, got = Reserve < 0 ? want : Math.Min(want, Reserve); Loaded += got; if (Reserve > 0) Reserve -= got; Reloaded?.Invoke(); }
        }
        if (Trigger && (Auto || !held)) while (wait <= 0 && Shoot()) { }
        held = Trigger;
    }
    public void Reload() { if (!Reloading && Loaded < Magazine && Reserve != 0) Progress = 0; }
    /// <summary>Fire once if it can.</summary>
    public bool Shoot()
    {
        if (wait > 0 || Reloading || !running) return false;
        if (Magazine > 0 && Loaded <= 0) { Emptied?.Invoke(); held = true; wait = .2f; return false; }
        if (Magazine > 0) --Loaded;
        wait += 60 / MathF.Max(1, Rate);
        var (from, way) = Aim?.Invoke() ?? (End, Node.Forward); way = way.Unit(Vector3.UnitZ); uint chance = 0;
        if (Net.On && Node.Above<Shared>() != null) { chance = (uint)Rng.Game.Next() | 1; Net.Others(new Combat.Shot(this, from, way, chance)); }
        Fire(from, way, chance); Fired?.Invoke(); return true;
    }
    /// <summary>One shot, on every machine: the flash, the sound and what it hits. chance makes the spread the same everywhere.</summary>
    internal void Fire(Vector3 from, Vector3 way, uint chance)
    {
        var end = End; var dice = chance == 0 ? Rng.Game : new Rng(chance);
        if (Flash > 0) Fx.Muzzle(end, (Aim == null ? way : Node.Forward), Flash);
        Ara.Sound.Pick(Sound)?.Play(end, Loudness, Rng.Game.Range(.95f, 1.05f), 240, Bus.Effects, 5);
        Senses.Noise(end, 60 * Loudness, Owner);
        for (int i = 0; i < Pellets; ++i)
        {
            var off = dice.InCircle * MathF.Tan(Spread * Maths.Degrees); var turn = Maths.Look(way); var to = (way + Vector3.Transform(new(off, 0), turn)).Unit();
            if (Speed > 0)
            {
                var n = World.Spawn("Round", from); n.Helper = true; n.Rotation = Maths.Look(to); n.Add<MeshView>(v => { v.Mesh = Fx.Beam; v.Glow = Tracer; v.Shadows = false; }); n.LocalScale = new(1.6f, 1.6f, 1.2f);
                n.Add<Round>(r => { r.Of = this; r.Velocity = to * Speed; r.Echo = Net.Echo; }); continue;
            }
            bool any = Trace(from, to, Range, out var hit, out var limb); if (any) Land(hit, limb, to);
            var target = any ? hit.Point : from + to * MathF.Min(Range, 160); if (Tracer.A > 0) Fx.Tracer(end, target, Tracer);
        }
    }
    /// <summary>The first thing on the way that is not the owner. Panes too weak to stop the round break as it passes.</summary>
    internal bool Trace(Vector3 from, Vector3 way, float range, out Hit hit, out string limb)
    {
        limb = "";
        foreach (var h in Physics.RayAll(from, way, range, Mask))
        {
            hit = h; if (h.Node is { } n && Owner is { } o) { bool own = false; for (var p = n; p != null; p = p.Parent) own |= p == o; if (own || n.Get<Fallen>()?.Of.Node == o) continue; }
            if (h.Other is Character && h.Node?.Get<Ragdoll>() is { Limp: false } r && r.Limbs.Count > 0)
            {
                // Between the arms or past the ear is a miss
                if (r.Struck(from, way, out var at) is not { } l) continue;
                limb = l.Name; hit = h with { Point = at, Normal = -way }; return true;
            }
            if (h.Node?.Get<Fallen>() is { } f) limb = f.Limb.Name;
            if (h.Node?.Get<Breakable>() is { } b && b.Strength * 3 < Punch) { Physics.Strike(h, way, Punch, Push); continue; }
            return true;
        }
        hit = default; return false;
    }
    internal void Land(Hit hit, string limb, Vector3 way)
    {
        var life = Health.Of(hit.Node);
        if (limb != "") { Fx.Puff(hit.Point, -way, new(.34f, .2f, .17f, .5f), .5f); Foley.Hit(hit.Point, Stuff.Soft, 7, 8); }
        else
        {
            var stuff = Foley.Of(hit.Node, hit.Point); Fx.Impact(hit);
            if (stuff is Stuff.Metal or Stuff.Stone && Rng.Game.Chance(.3f)) Ara.Sound.Pick("engine/sounds/ricochet")?.Play(hit.Point, .5f * Foley.Volume, Rng.Game.Range(.9f, 1.1f), 60);
        }
        life?.Take(new(Damage, hit.Point, way * Push, Owner) { Limb = limb });
        if (hit.Node?.Alive == true && hit.Node.Get<Fallen>() == null) Physics.Strike(hit, way, Punch, Push);
        Struck?.Invoke(hit, life);
    }
}

/// <summary>A round in flight.</summary>
sealed class Round : Component
{
    [Hide] public Gun Of = null!; [Hide] public Vector3 Velocity; [Hide] public bool Echo; float gone;
    public override void Tick() { bool was = Net.Echo; Net.Echo = Echo; try { Fly(); } finally { Net.Echo = was; } }
    void Fly()
    {
        var step = Velocity * Time.Step; float length = step.Length();
        if (Of.Trace(Position, step, length, out var hit, out var limb)) { Of.Land(hit, limb, step.Unit()); Node.Destroy(); return; }
        Node.Position += step; Node.Rotation = Maths.Look(step); Velocity += Physics.Gravity * Of.Gravity * Time.Step; gone += length; if (gone > Of.Range) Node.Destroy();
    }
}

/// <summary>What somebody knows of somebody else: where they were, which way they went, and since when that has not been checked.</summary>
public sealed class Trace
{
    public Health Who { get; internal set; } = null!;
    /// <summary>Where they were, and how fast they went.</summary>
    public Vector3 At { get; internal set; }
    public Vector3 Way { get; internal set; }
    /// <summary>The time at which that was so.</summary>
    public double When { get; internal set; }
    /// <summary>In view right now.</summary>
    public bool Seen { get; internal set; }
    /// <summary>Somebody else said so.</summary>
    public bool Told { get; internal set; }
}

/// <summary>Eyes and ears: finds the nearest enemy it can see, remembers where it saw them last, and hears noises. For guards, animals and monsters.</summary>
[Menu("Gameplay", "eye")]
public sealed class Senses : Component
{
    /// <summary>Metres it can see.</summary>
    public float Sight { get; set; } = 50;
    /// <summary>Width of its view in degrees.</summary>
    [Range(10, 360)] public float Angle { get; set; } = 120;
    /// <summary>Seconds in plain view before it is sure. Distance makes it longer.</summary>
    public float Doubt { get; set; } = .7f;
    /// <summary>Seconds until it gives up on what it no longer sees.</summary>
    public float Memory { get; set; } = 10;
    /// <summary>Multiplies how far it hears, 0 is deaf.</summary>
    public float Hearing { get; set; } = 1;
    /// <summary>Eyes above the feet.</summary>
    public float Eyes { get; set; } = 1.6f;
    /// <summary>Whom it looks for. When not set: whoever has a Health of another Team, but no barrels and lamps, which are in team 0 and do not walk.</summary>
    [Hide] public Func<Health, bool>? Cares { get; set; }
    /// <summary>Whom it knows about. Null while it is calm.</summary>
    [Hide] public Health? Target { get; private set; }
    [Hide] public bool Sees { get; private set; }
    /// <summary>0 calm to 1 sure.</summary>
    [Hide] public float Alarm { get; private set; }
    [Hide] public Vector3 LastSeen { get; private set; }
    [Hide] public double SeenAt { get; private set; } = -1e9;
    public event Action<Health>? Noticed;
    public event Action? Lost;
    /// <summary>A noise and who made it, if known.</summary>
    public event Action<Vector3, Node?>? Heard;
    /// <summary>Also hears steps, not only shots and blows, and walls muffle what it hears. A Mind turns it on. Whoever creeps is not heard.</summary>
    public bool Steps { get; set; }
    /// <summary>Everyone it knows of and has not forgotten.</summary>
    [Hide] public IReadOnlyList<Trace> Known => known;
    internal readonly List<Trace> known = [];
    static readonly List<Senses> all = []; int turn; double stepped = -9;
    public override void Start() { all.Add(this); turn = all.Count; }
    public override void Stop() => all.Remove(this);
    /// <summary>Make a noise that carries this many metres, and half as far through walls.</summary>
    public static void Noise(Vector3 at, float reach, Node? from = null)
    {
        for (int i = all.Count - 1; i >= 0; --i)
        {
            if (i >= all.Count || all[i] is not { Alive: true, Hearing: > 0 } s || s.Node == from) continue; float far = Vector3.Distance(s.Position, at), most = reach * s.Hearing; if (far >= most) continue;
            if (far > most * .5f && s.Steps && !Physics.Clear(at + Vector3.UnitY * .8f, s.Position + Vector3.UnitY * s.Eyes, 1u << Layers.World | 1u << Layers.Doors)) continue; s.Heard?.Invoke(at, from);
        }
    }
    /// <summary>Tell it about someone, as a comrade or an alarm would.</summary>
    public void Tell(Health who) { bool news = Target == null; Target = who; LastSeen = who.Position; SeenAt = Time.Now; Alarm = 1; if (Find(who) is not { Seen: true }) { var t = Note(who); t.Seen = false; t.Told = true; } if (news) Noticed?.Invoke(who); }
    /// <summary>As if it had never seen them.</summary>
    public void Forget(Health who) { known.RemoveAll(k => k.Who == who); if (Target == who) { Target = null; Alarm = 0; } }
    Trace? Find(Health who) { foreach (var k in known) if (k.Who == who) return k; return null; }
    Trace Note(Health who)
    {
        if (Find(who) is not { } t) known.Add(t = new() { Who = who }); t.At = who.Position; t.Way = who.Get<Character>()?.Velocity.Flat() ?? default; t.When = Time.Now; t.Seen = true; t.Told = false; return t;
    }
    /// <summary>How visible someone is from here: 0 hidden, 1 in full view.</summary>
    public bool Views(Health h, float slack = 1)
    {
        var eye = Position + Vector3.UnitY * Eyes; float high = h.Get<Character>()?.Height ?? 1; var middle = h.Position + Vector3.UnitY * high * .55f; var to = middle - eye; float far = to.Length();
        if (far > Sight * slack) return false;
        if (far > 2 && Vector3.Dot(to.Flat().Unit(), Node.Forward.Flat().Unit()) < MathF.Cos(MathF.Min(360, Angle * slack) * .5f * Maths.Degrees)) return false;
        const uint walls = 1u << Layers.World | 1u << Layers.Doors | 1u << Layers.Vehicles;
        return Physics.Clear(eye, middle, walls) || Physics.Clear(eye, h.Position + Vector3.UnitY * high * .92f, walls);
    }
    public override void Tick()
    {
        if ((Time.Tick + turn) % 6 != 0) return;
        const float dt = 6 * Time.Step; const int few = 5; Health? found = null; float near = float.MaxValue; int team = Get<Health>()?.Team ?? 0; var here = Position; float most = Sight * Sight * 2.25f;
        // The few nearest, because looking costs more than counting
        Span<int> who = stackalloc int[few]; Span<float> far = stackalloc float[few]; int n = 0;
        for (int i = 0; i < Health.all.Count; ++i)
        {
            var h = Health.all[i]; if (Cares == null && (h.Team == team || h.Ignored) || h.Dead || !h.Alive || h.Node == Node) continue; float d = Vector3.DistanceSquared(h.Position, here); if (d > most || n == few && d >= far[few - 1]) continue;
            if (!(Cares?.Invoke(h) ?? h.Team != 0 || h.Get<Character>() != null)) continue; int k = Math.Min(n, few - 1); while (k > 0 && far[k - 1] > d) { far[k] = far[k - 1]; who[k] = who[k - 1]; --k; } far[k] = d; who[k] = i; n = Math.Min(few, n + 1);
        }
        foreach (var k in known) k.Seen = false;
        for (int k = 0; k < n; ++k)
        {
            var h = Health.all[who[k]]; if (found != null && Target == null) break;
            if (!Views(h, h == Target ? 1.5f : 1))
            {
                // Steps: those who run are heard further away than those who walk, those who creep not at all
                if (!Steps || Heard == null || Time.Now - stepped < .5) continue; float pace = h.Get<Character>() is { Grounded: true } c ? c.Velocity.Flat().Length() : 0, reach = (pace > 3.6f ? 10 : pace > 1.1f ? 4 : 0) * Hearing;
                if (far[k] < reach * reach && (far[k] < reach * reach * .25f || Physics.Clear(here + Vector3.UnitY * Eyes, h.Position + Vector3.UnitY, 1u << Layers.World | 1u << Layers.Doors))) { stepped = Time.Now; Heard?.Invoke(h.Position, h.Node); } continue;
            } if (found == null) { near = far[k]; found = h; } if (Target != null) Note(h);
        }
        for (int k = known.Count - 1; k >= 0; --k) if (known[k] is var t && (t.Who.Dead || !t.Who.Alive || Time.Now - t.When > Memory)) known.RemoveAt(k);
        Sees = found != null;
        if (found != null)
        {
            Alarm = MathF.Min(1, Alarm + dt / MathF.Max(.01f, Doubt * Maths.Lerp(.35f, 2.2f, MathF.Sqrt(near) / Sight)));
            if (Alarm >= 1 || Target != null) { bool news = Target == null; Target = found; LastSeen = found.Position; SeenAt = Time.Now; if (news) { Note(found); Noticed?.Invoke(found); } }
        }
        else if (Target != null && (Time.Now - SeenAt > Memory || Target.Dead || !Target.Alive)) { Target = null; Alarm = 0; Lost?.Invoke(); }
        else if (Target == null) Alarm = MathF.Max(0, Alarm - dt * .4f);
    }
}
