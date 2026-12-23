namespace Ara;

/// <summary>How somebody holds what they fight with, and so how they stand and walk.</summary>
public enum Stance { Sword, Heavy, Bow }

/// <summary>What became of a blow.</summary>
public enum Outcome { Missed, Hit, Blocked, Parried }

/// <summary>One way to hit somebody: a movement, and what it does to whoever is in the way of the weapon. How far it reaches and when it hurts follows from the movement.
/// fighter.Light = [new("slash"), new("chop", 30, 1.5f)].</summary>
public sealed class Attack
{
    /// <summary>The name of the movement: slash, backslash, chop, thrust, cleave, whirl, finish; smash, sweep, backsweep and leap with both hands; loose for a bow, hurl for something thrown.</summary>
    public string Clip = "slash";
    public float Harm = 20;
    /// <summary>1 makes a person flinch, 2.5 throws them on their back. For others it counts against their Bulk.</summary>
    public float Weight = 1;
    public float Speed = 1;
    /// <summary>Neither shield nor blade stops it: it glows before it comes, and one has to get out of the way.</summary>
    public bool Sure;
    /// <summary>Metres around the place where it strikes the ground in which it hurts as well. 0 only cuts.</summary>
    public float Quake;
    /// <summary>A movement before it, such as drawing a bow.</summary>
    public string Before = "";
    /// <summary>What leaves the hand: an arrow, an axe, a stone. It flies at Pace metres per second.</summary>
    public Mesh? Missile;
    public float Pace = 34;
    /// <summary>Metres at which whoever chooses by himself takes it, from and to. Without a second one it is as far as it reaches.</summary>
    public Vector2 Range;
    /// <summary>Seconds before whoever chooses by himself takes it again.</summary>
    public float Rest;
    /// <summary>How often it is chosen compared with others that would do as well.</summary>
    public float Often = 1;
    public Attack() { }
    public Attack(string clip, float harm = 20, float weight = 1) { Clip = clip; Harm = harm; Weight = weight; }
    public override string ToString() => Clip;
}

/// <summary>
/// Fights with a sword, a heavy weapon or a bow: attacks in chains, blocks, parries, rolls out of the way, staggers and falls.
/// Next to a ThirdPerson it is the player's and listens to the controls. For everybody else code calls Strike, Dodge and Block, or a Mind does.
/// A model of a person is all it needs: World.Model("engine/models/knight.glb", at).Node.Add&lt;Fighter&gt;().
/// </summary>
[Menu("Gameplay", "swords")]
public sealed unsafe class Fighter : Component
{
    [Section("Weapon")]
    public Stance Stance { get; set; }
    /// <summary>What is in the hand, with its handle at the origin, as Arms makes them. A sword, or a club, when it is not set.</summary>
    [Hide] public Mesh? Weapon { get; set { field = value; armed = false; } }
    /// <summary>On the other arm. Without one, blows are stopped with the weapon.</summary>
    [Hide] public Mesh? Shield { get; set { field = value; armed = false; } }
    /// <summary>One after the other, as long as the next one comes in time.</summary>
    public List<Attack> Light { get; set; } = [];
    public List<Attack> Heavy { get; set; } = [];
    /// <summary>Out of a run or a roll.</summary>
    [Hide] public Attack? Rush { get; set; }
    /// <summary>For one who has lost his balance.</summary>
    [Hide] public Attack? Finish { get; set; }
    /// <summary>Multiplies all harm.</summary>
    public float Strength { get; set; } = 1;
    /// <summary>The weapon glows: magic, or an edge in the fire. It leaves its light behind.</summary>
    public Color Glow { get; set; } = Color.Clear;
    /// <summary>How heavily it stands. Blows lighter than this do not make it flinch, two and a half times as heavy ones throw it over. 1 for people, 3 for an ogre.</summary>
    [Section("Body")]
    public float Bulk { get; set; } = 1;
    /// <summary>What it can take before it reels: blocking and being hit wear it down, and it comes back by itself.</summary>
    public float Balance { get; set; } = 100;
    /// <summary>What it sounds like when hit. Auto listens to the materials of the model.</summary>
    public Stuff Skin { get; set; }
    /// <summary>Seconds after raising the guard in which a blow is thrown back.</summary>
    [Range(0, .5f)] public float Parry { get; set; } = .2f;
    /// <summary>Metres it steps in by itself so that a blow arrives.</summary>
    public float Step { get; set; } = 1.7f;
    /// <summary>Blood. Off, so that a game for everybody needs no switch.</summary>
    public static bool Blood { get; set; }

    /// <summary>What it is doing now: the name of the movement, or "".</summary>
    [Hide] public string Doing { get; private set; } = "";
    /// <summary>Seconds into it.</summary>
    [Hide] public float Since => (float)time;
    /// <summary>What is left of its balance, from 1 to 0.</summary>
    [Hide, Synced] public float Steady { get; private set; } = 1;
    /// <summary>In the middle of something that cannot be broken off.</summary>
    [Hide] public bool Busy => act != Act.None;
    [Hide] public bool Attacking => act == Act.Attack;
    /// <summary>The attack it is in.</summary>
    [Hide] public Attack? Now => act == Act.Attack ? attack : null;
    /// <summary>Has lost its balance and can do nothing.</summary>
    [Hide] public bool Reeling => act == Act.Reel;
    [Hide] public bool Down => act is Act.Down;
    /// <summary>Nothing hits it at this moment.</summary>
    [Hide] public bool Slips => act == Act.Dodge && time > .04f && time < (Doing == "roll" ? .46f : .32f) || act == Act.Down;
    /// <summary>Whom it fights: it turns to them, and steps in to reach them.</summary>
    [Hide] public Health? Target { get; set; }
    /// <summary>The player keeps this one in view.</summary>
    [Hide] public Health? Lock { get; set; }
    /// <summary>Holds the shield or the blade before it.</summary>
    [Hide, Synced] public bool Block { get; set { if (value && !field) raised = Time.Now; field = value; } }
    /// <summary>Stands ready to fight instead of at ease. It does so by itself for a while after a blow.</summary>
    [Hide, Synced] public bool Alert { get; set; }
    /// <summary>Off while the player shall not control it.</summary>
    [Hide] public bool Control { get; set; } = true;
    /// <summary>Its weapon met somebody.</summary>
    public event Action<Health, Outcome>? Struck;
    /// <summary>Somebody's weapon met it. Without a fighter when it was something else.</summary>
    public event Action<Fighter?, Outcome>? Met;
    /// <summary>It begins something: an attack, a roll, a fall.</summary>
    public event Action<string>? Began;

    /// <summary>Counts what it began, so that others notice a new one.</summary>
    internal int Count;
    enum Act { None, Attack, Before, Dodge, Flinch, Reel, Down, Rise, Other }
    enum Want { None, Light, Heavy, Dodge }
    internal static readonly List<Fighter> all = [];
    Act act; double time; float length, pace = 1; Attack? attack; Cut? cut; int chain; double chainUntil, raised = -9, readyUntil, worn; Vector3 dodge;
    Want want; double wantUntil, held; float stop, budget; Vector3 shove, low, tip; bool swept, armed, landed, thrown; readonly List<Health> met = [];
    Animator figure = null!; ModelView? view; Health life = null!; Character body = null!; ThirdPerson? player; Node? blade, plate; Model? made; float size = 1, guard; Stuff skin;
    static readonly Moves[] stances = [Learn("ready", "block"), Learn("heavy ready", "heavy block"), Learn("bow ready", "bow ready")];
    static Moves Learn(string ready, string block)
    {
        var m = new Moves();
        m.Blend("ease", "speed", ("idle", 0), ("walk", 1.5f), ("run", 4.6f)); m.Blend("ready", "speed", (ready, 0), ("walk", 1.5f), ("run", 4.6f)); m.State("fall", "fall"); m.State("swim", "swim"); m.State("tread", "tread");
        m.Go("ease", "ready", "ready", .22f); m.Go("ready", "ease", "not ready", .5f); m.Go("ease, ready", "fall", "not grounded and up < -3.5 and not swimming", .3f); m.Go("fall", "ease", "grounded", .15f);
        m.Go("ease, ready, fall, swim", "tread", "swimming and speed < .5", .35f); m.Go("ease, ready, fall, tread", "swim", "swimming and speed > .6", .35f); m.Go("swim, tread", "ease", "not swimming", .3f);
        var arms = m.Layer("arms", "upper body", weight: "guard"); arms.State("ready", ready); arms.State("block", block); arms.Go("ready", "block", "block", .09f); arms.Go("block", "ready", "not block", .2f); return m;
    }

    public override void Start()
    {
        all.Add(this); view = Get<ModelView>() ?? Node.Below<ModelView>().FirstOrDefault(); if (view?.Model is not { } model) { Log.Error($"{Node.Path}: a Fighter needs a ModelView with a figure"); return; }
        size = Size(view.Node); body = Body(Node, view); life = Node.Above<Health>() ?? Node.Add<Health>(h => h.Team = Get<Mind>() != null ? 2 : 1); life.Died += _ => Quit();
        figure = view.Node.Need<Animator>(); figure.RootMotion = Mine; figure.Moves ??= stances[(int)Stance]; if (view.Get<Gait>() is { } gait) gait.Enabled = false;
        view.Node.Need<Feet>(); view.Node.Need<Steps>(); if (view.Get<Springs>() == null && Springs.Any(model)) view.Node.Add<Springs>(); if (view.Get<Ara.Face>() == null && Ara.Face.Any(model)) view.Node.Add<Ara.Face>(); if (view.Get<Ragdoll>() == null) view.Node.Add<Ragdoll>(r => r.Mass = body.Mass);
        bool two = Stance == Stance.Heavy; if (Light.Count == 0) Light = two ? [new("sweep", 34, 2.6f), new("backsweep", 30, 2)] : Stance == Stance.Bow ? [new("loose", 18) { Before = "draw", Missile = Arms.Arrow(), Range = new(6, 30) }] : [new("slash", 20), new("backslash", 20), new("chop", 28, 1.6f)];
        if (Heavy.Count == 0) Heavy = two ? [new("smash", 48, 3) { Quake = 1.6f, Often = .6f }] : Stance == Stance.Bow ? [] : [new("cleave", 42, 2) { Often = .4f, Rest = 4 }, new("whirl", 34, 1.6f) { Often = .25f, Rest = 7 }];
        if (Stance == Stance.Sword) { Rush ??= new("thrust", 26, 1.4f); Finish ??= new("finish", 75, 2.4f); }
        player = Mine ? Node.Above<ThirdPerson>() : null; if (player != null) Controls();
    }
    static float Size(Node n) => MathF.Max(.05f, new Vector3(n.Matrix.M21, n.Matrix.M22, n.Matrix.M23).Length());
    /// <summary>The Character of a figure, made to its measure when it has none.</summary>
    internal static Character Body(Node n, ModelView? view)
    {
        if (n.Above<Character>() is { } has) return has; float high = view?.Model is { } m ? m.Bounds.Size.Y * Size(view.Node) : 1.8f;
        return n.Add<Character>(c => { c.Height = high * .97f; c.Radius = Math.Clamp(high * .17f, .2f, .9f); c.Speed = 3.4f; c.Grip = 30; c.Mass = 80 * high * high * high / 5.8f; });
    }
    public override void Stop() { all.Remove(this); if (player != null) player.Watch = null; }
    protected override void Apply() => armed = false;
    void Arm()
    {
        if (armed || view?.Model is not { } model) return; armed = true; made = model;
        if (blade is { Alive: true }) blade.Destroy(); if (plate is { Alive: true }) plate.Destroy(); blade = plate = null; bool two = Stance == Stance.Heavy;
        Weapon ??= Stance switch { Stance.Heavy => Arms.Club(), Stance.Bow => Arms.Bow(), _ => Arms.Sword() }; armed = true;
        blade = view.Hold(Weapon, Stance == Stance.Bow, two ? .045f : .032f); if (two) blade.Get<Held>()!.Both = true; if (Shield != null) plate = view.Strap(Shield);
        if (Glow.A > 0) { blade.Get<MeshView>()!.Glow = Glow; }
        skin = Skin != Stuff.Auto ? Skin : model.Materials.Any(m => Foley.Of(m) == Stuff.Metal) ? Stuff.Metal : Stuff.Soft;
        foreach (var a in Light.Concat(Heavy).Append(Rush).Append(Finish)) if (a != null) Of(a); // the first blow shall not wait for them
    }
    Cut? Of(Attack a) => view?.Model is { } m && Weapon is { } w ? Cut.Of(m, figure, a.Clip, a.Missile == null ? w.Bounds.Max.Y : .3f) : null;

    // ---- what it can do
    /// <summary>The next blow of the chain, now or as soon as the last one allows it.</summary>
    public void Swing(bool heavy = false) => Ask(heavy ? Want.Heavy : Want.Light);
    /// <summary>A certain attack at somebody, right away. False when it is busy.</summary>
    public bool Strike(Attack a, Health? at = null)
    {
        if (act != Act.None && !Free(Want.Light) || life.Dead || figure.Root == 0) return false; Arm(); if (at != null) Target = at;
        if (a.Before != "") { attack = a; return Begin(a.Before, Act.Before, a.Speed, .15f); }
        return Launch(a);
    }
    /// <summary>Out of the way. Back or without a direction it hops, everywhere else it rolls.</summary>
    public bool Dodge(Vector3 way = default) { dodge = way.Flat(); if (!Free(Want.Dodge)) { Ask(Want.Dodge); return false; } return Evade(); }
    /// <summary>Any movement of the figure as a whole, such as "taunt", "roar" or "drink". Blows still make it flinch.</summary>
    public bool Perform(string clip, float speed = 1) { if (act != Act.None || life.Dead || figure.Root == 0) return false; return Begin(clip, Act.Other, speed, .2f); }
    /// <summary>No longer ready to fight, right away.</summary>
    public void StandDown() { Alert = Block = false; readyUntil = 0; Target = null; }
    /// <summary>Loses its balance, as after a parry.</summary>
    public void Reel() { Steady = 0; Begin("reel", Act.Reel, 1, .06f); }
    /// <summary>Metres from its middle that an attack reaches, without a step.</summary>
    public float Reach(Attack a) => (Of(a)?.Reach ?? 1.5f) * size + (Of(a)?.Travel ?? 0) * size;
    /// <summary>Seconds until an attack meets somebody.</summary>
    public float Delay(Attack a) => (Of(a)?.Hit ?? .4f) / a.Speed;
    /// <summary>Seconds until the blow it is in arrives. Less than 0 when it is over, a large number when there is none.</summary>
    [Hide] public float Arrives => act == Act.Attack && cut is { } c && attack!.Missile == null ? (c.From - (float)time) / pace : act == Act.Attack || act == Act.Before ? 9 : 99;
    void Ask(Want w) { want = w; wantUntil = Time.Now + .38; }

    bool Free(Want w) => act switch
    {
        Act.None => true,
        Act.Attack => cut is { } c && (w == Want.Dodge ? time < c.From * .45f || time > c.To + .1f : time > c.To + (w == Want.None ? .16f : .1f)),
        Act.Dodge => w == Want.Dodge ? time > length * .86f : time > length * (Doing == "roll" ? .68f : .6f),
        Act.Flinch => time > length * (w == Want.Dodge ? .42f : .6f),
        Act.Before or Act.Other => w == Want.Dodge,
        _ => false
    };
    bool Begin(string clip, Act a, float speed = 1, float fade = .1f, bool hold = false)
    {
        int i = figure.Index(clip); if (i < 0) return false;
        length = figure.Model!.Clips[i].Seconds; act = a; ++Count; Doing = clip; time = 0; pace = speed; landed = thrown = swept = false; met.Clear(); if (a != Act.Attack && a != Act.Before) { attack = null; cut = null; }
        figure.RootMotion = Mine; figure.Overlay(clip, null, fade, speed, hold: hold); Ready(6); if (Mine && Net.On && Node.Above<Shared>() != null) Net.Others(new Did(this, clip, speed, hold, Target)); Began?.Invoke(clip); return true;
    }
    bool Launch(Attack a)
    {
        var speed = body.Velocity.Flat(); var last = attack; attack = a; if (!Begin(a.Clip, Act.Attack, a.Speed, a.Before != "" ? .03f : act == Act.Attack ? .13f : .1f)) { attack = last; return false; }
        if (Target?.Get<Fighter>() is { } them && (them.Menace == null || them.Menace.Arrives > 1)) them.menace = this;
        cut = Of(a); budget = Step; shove = speed; chainUntil = Time.Now + length / a.Speed + .45; return true;
    }
    bool Evade()
    {
        if (life.Dead || figure.Root == 0) return false; if (Steady < .06f) return false; Wear(.12f);
        var way = dodge.Unit(); bool back = way == default || Vector3.Dot(way, Node.Forward) < -.6f && Lock != null; if (!back) dodge = way; else dodge = default;
        return Begin(back ? "hop" : "roll", Act.Dodge, 1, .07f);
    }
    /// <summary>Whoever is about to strike this one, or null.</summary>
    [Hide] public Fighter? Menace => menace is { Alive: true, Attacking: true } m && m.Target == life ? m : null;
    Fighter? menace, struckBy; double struck = -9;
    /// <summary>The next of the chain, or what fits the moment better.</summary>
    Attack? Next(bool heavy)
    {
        if (!heavy && Finish is { } f && Target?.Get<Fighter>() is { Reeling: true } && Gap(Target) < 2.2f * size) return f;
        if (!heavy && Rush is { } r && (act == Act.Dodge || act == Act.None && body.Velocity.Flat().Length() > 5)) return r;
        var list = heavy ? Heavy : Light; if (list.Count == 0) return null; if (Time.Now > chainUntil) chain = 0; return list[chain++ % list.Count];
    }
    void Ready(float seconds) => readyUntil = Math.Max(readyUntil, Time.Now + seconds);
    void Wear(float share) { Steady = MathF.Max(0, Steady - share); worn = Time.Now; }
    /// <summary>Metres between the two, skin to skin.</summary>
    float Gap(Health h) => MathF.Max(0, (h.Position - Node.Position).Flat().Length() - (h.Get<Character>()?.Radius ?? .3f));
    /// <summary>Whatever it was doing is over.</summary>
    void Quit() { if (act == Act.None && Doing == "") return; act = Act.None; Doing = ""; attack = null; cut = null; want = Want.None; figure.Lunge = default; figure.Speed = 1; stop = 0; if (!life.Dead) figure.StopOverlay(.15f); }

    // ---- time
    public override void Tick()
    {
        if (view?.Model == null || figure == null || figure.Root == 0) return; if (!armed || made != view.Model) Arm();
        if (life.Dead) { if (player != null) player.Watch = null; return; }
        bool mine = Mine; stop -= Time.Step; figure.Speed = stop > 0 ? .02f : 1; float dt = stop > 0 ? 0 : Time.Step;
        if (Lock is { } l && (l.Dead || !l.Alive)) Lock = null;
        if (mine && player != null) Listen();
        if (mine && Time.Now - worn > .9 && act != Act.Reel) Steady = MathF.Min(1, Steady + (Block ? .14f : .38f) * Time.Step);
        figure.Lunge = default;
        if (act != Act.None) Go(dt, mine);
        if (mine && want != Want.None)
        {
            if (Time.Now > wantUntil) want = Want.None;
            else if (Free(want)) { var w = want; want = Want.None; if (w == Want.Dodge) Evade(); else { if (player != null) Choose(); if (Next(w == Want.Heavy) is { } a) Strike(a, Target); } }
        }
        bool ready = Alert || Block || Lock != null || Time.Now < readyUntil; float speed = figure.Going.Flat().Length();
        guard = Maths.Damp(guard, act != Act.None || figure.In("swim") || figure.In("tread") || figure.In("fall") ? 0 : Block ? 1 : ready && speed > .3f ? Maths.Lerp(1, .35f, Maths.Clamp01((speed - 2.5f) / 2.5f)) : 0, 12, Time.Step);
        figure["ready"] = ready; figure["block"] = Block; figure["guard"] = guard < .01f ? 0 : guard;
    }
    void Go(float dt, bool mine)
    {
        double before = time; time += dt * pace; float t = (float)time;
        if (act == Act.Attack && cut is { } c && attack is { } a)
        {
            // It turns to whom it means until just before the blow, and closes the gap by itself. Dodging at the last moment works because it stops doing so.
            if (mine && t < c.From * .8f) Face(Target, 420);
            if (mine && dt > 0)
            {
                shove = Maths.Damp(shove, default, 14, dt); var push = shove;
                if (a.Missile == null && Target is { Dead: false, Alive: true } h && t < c.Hit && Vector3.Dot(Node.Forward, (h.Position - Node.Position).Flat().Unit()) > .5f)
                {
                    float gap = Gap(h) - (c.Reach * .84f + c.Ahead(t)) * size, rest = MathF.Max(.07f, (c.Hit - t) / pace), v = Math.Clamp(gap / rest, -2.5f, 9);
                    v = MathF.Min(v, budget / dt); if (v > 0) budget -= v * dt; push = Node.Forward * v;
                }
                figure.Lunge = push;
            }
            if (before < c.From - .1f && t >= c.From - .1f) Whoosh(a);
            if (mine && t >= c.From && before < c.To && dt > 0 && a.Missile == null) Sweep(c, (float)before, t);
            if (!landed && t >= c.Low && a.Quake > 0) { landed = true; Slam(c, a, mine); }
            if (!thrown && a.Missile != null && t >= c.Hit) { thrown = true; Throw(a, mine); }
        }
        else if (act == Act.Before && attack is { } next) { if (mine) Face(Target, 300); if (time >= length - .05f) { if (mine) Launch(next); return; } }
        else if (act == Act.Dodge && mine) { if (dodge != default && t < .16f) Face(dodge, 1300); else if (t > length * .7f && Lock != null) Face(Lock, 500); }
        else if (act is Act.Flinch or Act.Reel or Act.Down && mine) { shove = Maths.Damp(shove, default, 7, Time.Step); figure.Lunge = shove; }
        if (act == Act.Before || time < length - (act == Act.Down ? 0 : .12f)) return;
        if (act == Act.Down) { if (time > length + .25f) Begin("rise", Act.Rise, 1.15f, .05f); return; }
        bool reeled = act == Act.Reel; act = Act.None; Doing = ""; attack = null; cut = null; if (reeled) Steady = 1; if (player != null) player.Heading = Node.Angles.Y;
    }
    void Face(Health? who, float speed) { if (who is { Alive: true }) Face((who.Position - Node.Position).Flat(), speed); }
    /// <summary>Turn towards a direction by at most this many degrees per second.</summary>
    internal void Face(Vector3 way, float speed)
    {
        if (way.LengthSquared() < 1e-4f) return; var f = Node.Forward; float now = MathF.Atan2(f.X, f.Z), to = Maths.AngleDelta(now, MathF.Atan2(way.X, way.Z)) / Maths.Degrees, most = speed * Time.Step;
        Node.Rotation = Maths.Yaw(now / Maths.Degrees + Math.Clamp(to, -most, most)); if (player != null) player.Heading = Node.Angles.Y;
    }

    // ---- the weapon on its way
    void Sweep(Cut c, float from, float to)
    {
        var m = view!.Node.Matrix; if (!swept) { c.At(MathF.Max(c.From, from), out low, out tip); low = Vector3.Transform(low, m); tip = Vector3.Transform(tip, m); swept = true; }
        c.At(MathF.Min(to, c.To), out var low1, out var tip1); low1 = Vector3.Transform(low1, m); tip1 = Vector3.Transform(tip1, m);
        float reach = (c.Reach + 1) * size + 1; int steps = Math.Clamp((int)((tip1 - tip).Length() / .16f) + 1, 1, 12); var chest = Node.Position + Vector3.UnitY * body.Height * .6f;
        for (int i = 0; i < Health.all.Count; ++i)
        {
            var h = Health.all[i]; if (h == life || h.Dead || !h.Alive || h.Team == life.Team && h.Team != 0 || met.Contains(h) || Vector3.DistanceSquared(h.Position, Node.Position) > (reach + 2) * (reach + 2) || h.Get<Character>() is not { } who) continue;
            Vector3 a = h.Position + Vector3.UnitY * who.Radius, b = h.Position + Vector3.UnitY * (who.Height - who.Radius * .6f), at = default; bool hit = false;
            for (int k = 0; k <= steps && !hit; ++k) { float s = k / (float)steps; hit = Near(Vector3.Lerp(low, low1, s), Vector3.Lerp(tip, tip1, s), a, b, out at, out var axis) < who.Radius + .09f * size; if (hit) at = axis + (at - axis).ClampLength(who.Radius * .8f); }
            if (!hit || !Physics.Clear(chest, (a + b) / 2, 1u << Layers.World | 1u << Layers.Doors)) continue;
            met.Add(h); Land(h, at, (tip1 - tip).Unit(Node.Forward));
        }
        // Barrels, doors, walls
        var middle = (low + tip) / 2; var solid = Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris);
        if (Physics.BallSweep(tip, .05f, tip1 - tip, out var wall, solid) || Physics.Ray(chest, tip1 - chest, out wall, (tip1 - chest).Length() * .96f, solid)) Knock(wall, (tip1 - tip).Unit(Node.Forward));
        low = low1; tip = tip1;
    }
    /// <summary>The weapon meets something that does not fight.</summary>
    void Knock(Hit wall, Vector3 way)
    {
        if (wall.Node == null || wall.Normal.Y > .8f) return; if (Health.Of(wall.Node) is { } h) { if (h == life || met.Contains(h)) return; met.Add(h); h.Take(new(attack!.Harm * Strength, wall.Point, way * 8 * attack.Weight, Node)); }
        else if (landed) return; landed = attack!.Quake <= 0 || landed; Physics.Strike(wall, way, 6 + attack.Weight * 6, 14 * attack.Weight, .5f); Fx.Impact(wall, .7f); Fx.Sparks(wall.Point, wall.Normal, 10, null, .7f); Sound.Pick("engine/sounds/hit_metal")?.Play(wall.Point, .5f, Rng.Game.Range(1.1f, 1.3f), 40); Senses.Noise(wall.Point, 14, Node);
    }
    /// <summary>Closest points of two lines from a to b and c to d. Returns how far they are apart.</summary>
    static float Near(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out Vector3 first, out Vector3 second)
    {
        Vector3 u = b - a, v = d - c, w = a - c; float uu = Vector3.Dot(u, u), vv = Vector3.Dot(v, v), uv = Vector3.Dot(u, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w), den = uu * vv - uv * uv;
        float s = den > 1e-6f ? Maths.Clamp01((uv * vw - vv * uw) / den) : 0, t = vv > 1e-6f ? (uv * s + vw) / vv : 0;
        if (t < 0) { t = 0; s = uu > 1e-6f ? Maths.Clamp01(-uw / uu) : 0; } else if (t > 1) { t = 1; s = uu > 1e-6f ? Maths.Clamp01((uv - uw) / uu) : 0; }
        first = a + u * s; second = c + v * t; return Vector3.Distance(first, second);
    }
    void Land(Health h, Vector3 at, Vector3 way)
    {
        var a = attack!; var blow = new Blow(this, h, at, (way + Node.Forward * .8f).Unit(), a.Harm * Strength, a.Weight, a.Sure);
        if (!h.Mine) { Net.Send(blow, h.Node.Above<Shared>()!.Owner); return; }
        Settle(blow);
    }
    void Slam(Cut c, Attack a, bool mine)
    {
        c.At(c.Low, out _, out var end); var at = Vector3.Transform(end, view!.Node.Matrix); if (Physics.Ray(at + Vector3.UnitY * 1.2f, -Vector3.UnitY, out var ground, 4, Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris))) at = ground.Point;
        Fx.Dust(at, .5f + a.Quake * .5f, Fx.DustOf(ground.Node, at)); Fx.Debris(at, a.Quake, 8, null, .07f); Foley.Hit(at, Foley.Of(ground.Node, at), 9, 160); Sound.Pick("engine/sounds/boom_small")?.Play(at, .35f, .8f, 60); Camera.Shake(.35f + a.Weight * .08f, at, 22); Senses.Noise(at, 25, Node);
        if (!mine) return;
        for (int i = 0; i < Health.all.Count; ++i)
        {
            var h = Health.all[i]; if (h == life || h.Dead || !h.Alive || h.Team == life.Team && h.Team != 0 || met.Contains(h) || h.Get<Character>() is not { } who) continue;
            var to = h.Position - at; if (MathF.Abs(to.Y) > 1.2f || to.Flat().Length() > a.Quake + who.Radius || !who.Grounded) continue; met.Add(h);
            Land(h, h.Position + Vector3.UnitY * .3f, to.Flat().Unit(Node.Forward));
        }
    }
    void Throw(Attack a, bool mine)
    {
        var m = view!.Node.Matrix; cut!.At(cut.Hit, out var hand, out _); hand = Vector3.Transform(hand, m); var way = Node.Forward;
        if (Target is { Alive: true } h && Vector3.Dot(Node.Forward, (h.Position - Node.Position).Unit()) > .3f)
        {
            // Where they will be when it arrives, and a little higher for the drop
            var aim = h.Position + Vector3.UnitY * (h.Get<Character>()?.Height ?? 1.7f) * .62f; float t = Vector3.Distance(aim, hand) / a.Pace; aim += (h.Get<Character>()?.Velocity.Flat() ?? default) * t * .7f + Vector3.UnitY * 4.9f * t * t; way = (aim - hand).Unit(way);
        }
        var n = World.Spawn("Missile", hand); n.Helper = true; n.Rotation = Maths.Look(way); n.LocalScale = Vector3.One * size; n.Add<MeshView>(v => v.Mesh = a.Missile); n.Add<Missile>(s => { s.By = this; s.Of = a; s.Velocity = way * a.Pace; s.Real = mine; });
        Sound.Pick("engine/sounds/whoosh")?.Play(hand, .5f, a.Pace > 25 ? 1.7f : 1.1f, 40); if (a.Pace > 25) Foley.Hit(hand, Stuff.Wood, 3, .4f);
    }

    // ---- being hit. The machine that owns whoever is hit decides, and tells the others
    internal readonly record struct Blow(Fighter? By, Health? Who, Vector3 At, Vector3 Way, float Harm, float Weight, bool Sure);
    internal readonly record struct Result(Blow Of, Outcome How);
    internal readonly record struct Did(Fighter? Who, string Clip, float Speed, bool Hold, Health? At);
    internal static void Listening()
    {
        Net.Own<Blow>((b, _) => { Net.Echo = false; Settle(b); }); Net.Own<Result>((r, _) => Show(r));
        Net.Own<Did>((d, _) => { if (d.Who is { Mine: false, figure: { } f } who && f.Root != 0) who.Copy(d); });
    }
    /// <summary>Does what it did on its owner's machine. A blow with all there is to see of it, and whoever it is meant for is warned, but it hits nobody here.</summary>
    void Copy(Did d)
    {
        Target = d.At; foreach (var a in Light) if (a.Clip == d.Clip) { Launch(a); return; } foreach (var a in Heavy) if (a.Clip == d.Clip) { Launch(a); return; }
        if (Rush?.Clip == d.Clip) Launch(Rush); else if (Finish?.Clip == d.Clip) Launch(Finish); else Begin(d.Clip, Act.Other, d.Speed, .1f, d.Hold);
    }
    internal static Outcome Settle(Blow b)
    {
        if (b.Who is not { Dead: false, Alive: true } h) return Outcome.Missed; var how = Outcome.Hit;
        if (h.Get<Fighter>() is { } f && f.figure != null) how = f.Take(b); else h.Take(new(b.Harm, b.At, b.Way * 3 * b.Weight, b.By?.Node));
        if (how == Outcome.Missed) return how; var r = new Result(b, how); if (h.Node.Above<Shared>() != null) Net.Others(r); Show(r); return how;
    }
    Outcome Take(Blow b)
    {
        if (Slips) return Outcome.Missed; Ready(6); var from = b.By != null ? (b.By.Node.Position - Node.Position).Flat().Unit() : -b.Way.Flat().Unit(); bool light = b.Weight < Bulk;
        if (Block && !b.Sure && Free(Want.None) && Vector3.Dot(from, Node.Forward) > .25f)
        {
            if (Time.Now - raised < Parry) { Begin("parry", Act.Flinch, 1.25f, .04f); time = length * .3; Met?.Invoke(b.By, Outcome.Parried); return Outcome.Parried; }
            Wear(b.Harm * .9f / Balance); shove = -from * (1.2f + b.Weight * .9f); Met?.Invoke(b.By, Outcome.Blocked);
            if (Steady <= 0) Reel(); else if (act == Act.None || act == Act.Flinch) { Begin(Stance == Stance.Heavy ? "heavy blocked" : "blocked", Act.Flinch, 1, .04f); time = length * .35; } return Outcome.Blocked;
        }
        // Two who strike in turns must not keep somebody from ever moving again
        bool open = Reeling, juggled = b.By != struckBy && Time.Now - struck < 1.2 && b.Weight < Bulk * 2; if (!juggled) { struckBy = b.By; struck = Time.Now; } Wear(b.Weight * .2f / Bulk); shove = -from * MathF.Min(5, b.Weight / Bulk * 1.7f); Met?.Invoke(b.By, Outcome.Hit);
        life.Take(new(b.Harm * (open ? 1.5f : 1), b.At, b.Way * 5 * b.Weight, b.By?.Node)); if (life.Dead) return Outcome.Hit;
        if (b.Weight >= Bulk * 2.5f && !open) { if (b.By != null) Turn(from); Begin("floored", Act.Down, 1, .05f, true); }
        else if (Steady <= 0 && !open) Reel();
        else if (!light && !open && !juggled && !(act == Act.Attack && attack!.Weight > b.Weight * 1.4f && cut != null && time > cut.From * .5f)) Begin(Stance == Stance.Heavy ? "heavy hurt" : "stagger", Act.Flinch, 1, .05f);
        return Outcome.Hit;
    }
    void Turn(Vector3 to) { Node.Rotation = Maths.Look(to); if (player != null) player.Heading = Node.Angles.Y; }
    /// <summary>What everybody sees and hears of a blow.</summary>
    static void Show(Result r)
    {
        var (b, how) = (r.Of, r.How); if (b.Who is not { } h) return; var by = b.By; var f = h.Get<Fighter>(); float weight = b.Weight; var at = b.At; var eye = (Camera.Eye.at - at).Unit();
        float freeze = how == Outcome.Parried ? .16f : .045f + weight * .025f; if (by != null) { by.stop = freeze; by.Ready(6); } if (f != null) f.stop = freeze;
        bool close = by?.player != null || f?.player != null; Senses.Noise(at, 18, by?.Node);
        if (how == Outcome.Hit)
        {
            var stuff = f?.skin ?? Stuff.Soft; Foley.Hit(at, Stuff.Soft, 6 + weight * 2, 30 * weight); if (stuff == Stuff.Metal) Sound.Pick("engine/sounds/hit_metal")?.Play(at, .55f, Rng.Game.Range(.85f, 1.05f), 45); Sound.Pick("engine/sounds/impact")?.Play(at, .3f + weight * .12f, Rng.Game.Range(.9f, 1.1f) / MathF.Sqrt(weight), 45);
            Fx.Sparks(at, b.Way + eye * .4f, (int)((stuff == Stuff.Metal ? 16 : 5) * MathF.Sqrt(weight)), null, .8f); Fx.Puff(at, b.Way, Blood ? new(.32f, .02f, .015f, .8f) : new(.5f, .46f, .42f, .45f), .7f + weight * .2f); if (Blood) Bleed(at, b.Way, weight);
            Fx.Flash(at + eye * .2f, new(1, .75f, .5f), 1.1f * weight, 2.2f, 0, .09f); if (close) Camera.Shake(.12f + weight * .1f);
        }
        else
        {
            bool parried = how == Outcome.Parried; at += (by != null ? (by.Node.Position - h.Position).Flat().Unit() : -b.Way) * .35f; Sound.Pick("engine/sounds/hit_metal")?.Play(at, parried ? 1.2f : .8f, parried ? 1.35f : Rng.Game.Range(.9f, 1.05f), 60); Foley.Hit(at, f?.Shield != null ? Stuff.Wood : Stuff.Metal, 7, 18);
            Fx.Sparks(at, (Vector3.Cross(eye, Vector3.UnitY) * (parried ? .8f : .3f) + Vector3.UnitY * .7f - b.Way * .6f).Unit(), parried ? 70 : 24, null, parried ? 1.2f : .8f); Fx.Flash(at, new(1, .8f, .5f), parried ? 7 : 3, parried ? 4 : 2.5f, 0, parried ? .2f : .1f); if (close) Camera.Shake(parried ? .4f : .16f + weight * .07f);
            if (parried && by is { Mine: true }) { by.Wear(.5f / MathF.Sqrt(by.Bulk)); if (by.Bulk < 2 || by.Steady <= 0) by.Reel(); }
        }
        if (close && Input.UsingPad) Input.Rumble(.3f * weight, .5f, .1f + freeze); if (by is { Mine: true }) by.Struck?.Invoke(h, how);
    }
    static void Bleed(Vector3 at, Vector3 way, float weight) => Fx.Shared("blood", p => { p.Material = new(Color.White, .25f) { Map = Fx.Dot, Blend = Blend.Alpha }; p.Look = ParticleLook.Lit; p.Max = 1500; p.Life = .7f; p.LifeRandom = .6f; p.Size = .02f; p.Random = 1; p.Spread = 1.3f; p.Velocity = Vector3.UnitZ * 3.4f; p.Gravity = Physics.Gravity; p.Streak = .02f; p.Turn = 0; p.Collide = true; p.FadeIn = 0; p.FadeOut = .7f; }).Burst((int)(16 * weight), at, (way + Vector3.UnitY * .3f).Unit(), new Color(.3f, .01f, .01f), 1);

    // ---- the player
    static void Controls()
    {
        Input.Bind("Attack", Pad.RightShoulder, Key.Mouse1); Input.Bind("Heavy attack", Pad.RightTrigger, Key.E); Input.Bind("Block", Pad.LeftShoulder, Key.Mouse2); Input.Bind("Dodge", Pad.B, Key.Space); Input.Bind("Lock on", Pad.RightStick, Key.Q, Key.Tab); Input.Bind("Jump", Pad.A, Key.F);
    }
    void Listen()
    {
        var p = player!; if (Get<Mind>() is { Enabled: true } mind) { p.Moves = false; p.Watch = mind.Enemy; return; } // it plays by itself
        bool on = Control && p.Control; Block = on && Input.Down("Block") && (Shield != null || Stance != Stance.Bow);
        if (on)
        {
            if (Input.Pressed("Attack")) { Swing(); held = Time.Now; } else if (Input.Pressed("Heavy attack")) Swing(true);
            // Held down, a light blow turns into a heavy one while the arm still goes back
            else if (Input.Down("Attack") && held > 0 && act == Act.Attack && Light.Contains(attack!) && Heavy.Count > 0 && cut != null && time < cut.From && Time.Now - held > .17) { held = 0; Choose(); Launch(Heavy[0]); }
            if (!Input.Down("Attack")) held = 0;
            if (Input.Pressed("Dodge")) { var move = Input.Move; Dodge(Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(p.Yaw))); }
            if (Input.Pressed("Lock on")) Lock = Lock != null ? null : Best(24, true);
            else if (Lock == null && relock) { Lock = Best(12, true); }
            relock = Lock != null; if (Lock != null) { flick = Maths.Damp(flick, Input.UsingPad ? Input.RightStick().X * 26 : 0, 9, Time.Step); if (MathF.Abs(flick) > 14 && Time.Now > flicked) { flicked = Time.Now + .45; Lock = Beside(MathF.Sign(flick)) ?? Lock; } if (Vector3.Distance(Lock.Position, Node.Position) > 30) Lock = null; }
        }
        p.Watch = Lock; p.Strafe = Lock != null && !(act == Act.None && !Block && Input.Down("Run")); p.Moves = act == Act.None; p.Pace = Block ? .42f : Lock != null ? .62f : 1;
        if (act != Act.None) body.Wish = default;
    }
    bool relock; float flick; double flicked;
    /// <summary>Whom a blow is meant for: the one in the lock, or whoever stands best in the way the stick or the figure points.</summary>
    void Choose() { if (Lock != null) { Target = Lock; return; } Target = Best(4.5f, false); }
    Health? Best(float reach, bool looking)
    {
        var move = Input.Move; var way = looking ? (player!.Camera.Node.Forward.Flat()).Unit(Node.Forward) : move.LengthSquared() > .1f ? Vector3.Transform(new(move.X, 0, move.Y), Maths.Yaw(player!.Yaw)).Unit() : Node.Forward; Health? best = null; float most = -9;
        foreach (var h in Health.all) if (!h.Dead && h.Alive && !h.Ignored && h != life && h.Team != life.Team && h.Get<Character>() is { } who)
        {
            var to = (h.Position - Node.Position).Flat(); float far = to.Length() - who.Radius, along = Vector3.Dot(to.Unit(way), way); if (far > reach || MathF.Abs(h.Position.Y - Node.Position.Y) > 5 || along < (looking ? .1f : far < 1.2f ? -.2f : .4f)) continue;
            float worth = along * (looking ? 2 : 1.4f) - far / reach; if (worth > most && Physics.Clear(Node.Position + Vector3.UnitY * 1.5f, h.Position + Vector3.UnitY * who.Height * .7f, 1u << Layers.World | 1u << Layers.Doors)) { most = worth; best = h; }
        }
        return best;
    }
    Health? Beside(int side)
    {
        var right = player!.Camera.Node.Right; var from = (Lock!.Position - Node.Position).Flat().Unit(); Health? best = null; float near = 9;
        foreach (var h in Health.all) if (!h.Dead && h.Alive && !h.Ignored && h != life && h != Lock && h.Team != life.Team && h.Get<Character>() != null && Vector3.Distance(h.Position, Node.Position) < 24)
        { var to = (h.Position - Node.Position).Flat().Unit(); float turn = Maths.AngleDelta(MathF.Atan2(from.X, from.Z), MathF.Atan2(to.X, to.Z)) * side; if (Vector3.Dot(to - from, right) * side > 0 && MathF.Abs(turn) < near) { near = MathF.Abs(turn); best = h; } }
        return best;
    }

    // ---- what one sees of a swing
    void Whoosh(Attack a) => Sound.Pick("engine/sounds/whoosh")?.Play(Node.Position + Vector3.UnitY * 1.3f * size, .35f + a.Weight * .12f, Rng.Game.Range(.95f, 1.1f) / MathF.Pow(a.Weight, .3f), 30);
    public override void LateFrame()
    {
        if (view?.Model == null || figure == null) return;
        if (act == Act.Attack && cut is { } c && attack is { Missile: null } a) Streak.Draw(c, view.Node.Matrix, (float)time - (1 - Time.Blend) * (stop > 0 ? 0 : Time.Step * pace), size, a.Sure ? new Color(1, .25f, .1f) : Glow.A > 0 ? Glow : new Color(.86f, .9f, 1), a.Sure || Glow.A > 0);
    }
}

/// <summary>Where the weapon goes during a movement, sixty times a second and seen from the figure. Measured once for each kind of figure.</summary>
sealed unsafe class Cut
{
    /// <summary>Seconds in which it hurts, the moment of its greatest speed, and when the weapon is lowest.</summary>
    public float From, To, Hit, Low;
    /// <summary>Metres ahead of the figure that three quarters of the blade are at that moment, and what the movement walks until then.</summary>
    public float Reach, Travel;
    Vector3[] low = [], tip = []; float[] gone = [];
    static readonly Dictionary<(Model, int, float), Cut> known = [];
    public static Cut? Of(Model model, Animator figure, string clip, float length)
    {
        int i = figure.Index(clip); if (i < 0) return null; if (known.TryGetValue((model, i, length), out var c)) return c;
        if (Hand.Of(model, "R") is not { } hand || model.Find(hand.Bone) is not { } bone) return null;
        float seconds = model.Clips[i].Seconds; int n = (int)MathF.Round(seconds * 60); c = known[(model, i, length)] = new() { low = new Vector3[n + 1], tip = new Vector3[n + 1], gone = new float[n + 1] };
        hand.Close(new(default, Vector3.UnitY, new(1, 0, -.12f), .016f)); var root = Native.ara_instance_create(model.Id); var here = Matrix4x4.Identity; float fastest = 0; int peak = 0;
        for (int k = 0; k <= n; ++k)
        {
            var s = new AraClipState { clip = i, time = MathF.Min(k / 60f, seconds), weight = 1, mask = -1, path = 2 }; Native.ara_instance_pose(root, &s, 1, 0); Matrix4x4 m; Native.ara_instance_node(root, bone.Index, &here, &m);
            Matrix4x4.Decompose(m, out var big, out var turn, out var at); var item = turn * Quaternion.Conjugate(hand.Turn); var fist = at + Vector3.Transform(hand.Middle, turn) * big; var along = Vector3.Transform(Vector3.UnitY, item) * big;
            c.low[k] = fist + along * MathF.Min(.1f, length * .3f); c.tip[k] = fist + along * length; Vector3 went; Native.ara_model_travel(model.Id, i, 0, 0, s.time, &went); c.gone[k] = went.Z;
        }
        Native.ara_remove(root);
        // It hurts around its greatest speed on the way forward, not while the arm goes back
        float Speed(int k) => k == 0 ? 0 : Vector3.Distance(c.tip[k], c.tip[k - 1]) * 60;
        for (int k = 2; k <= n; ++k) { float v = (Speed(k - 1) + Speed(k)) / 2 * (c.tip[k].Z > .35f ? 1 : .4f); if (v > fastest) { fastest = v; peak = k; } }
        int a = peak, b = peak; while (a > 1 && Speed(a - 1) > fastest * .38f) --a; while (b < n && Speed(b + 1) > fastest * .25f) ++b; c.From = a / 60f; c.To = MathF.Min(seconds, b / 60f + .035f);
        int far = a, deep = a; for (int k = a; k <= b; ++k) { if (Ahead(c, k) > Ahead(c, far)) far = k; if (c.tip[k].Y < c.tip[deep].Y) deep = k; }
        c.Hit = far / 60f; c.Low = deep / 60f; c.Reach = Ahead(c, far); c.Travel = c.gone[far]; return c;
        static float Ahead(Cut c, int k) => Vector3.Lerp(c.low[k], c.tip[k], .75f).Z;
    }
    /// <summary>Metres it will still walk by itself before the blow.</summary>
    public float Ahead(float t) => MathF.Max(0, Travel - gone[Math.Clamp((int)(t * 60), 0, gone.Length - 1)]);
    public void At(float t, out Vector3 a, out Vector3 b)
    {
        float k = Math.Clamp(t * 60, 0, low.Length - 1.001f); int i = (int)k; k -= i; int p = Math.Max(0, i - 1), n = Math.Min(low.Length - 1, i + 2);
        a = Curve(low[p], low[i], low[i + 1], low[n], k); b = Curve(tip[p], tip[i], tip[i + 1], tip[n], k);
    }
    static Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) => .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
}

/// <summary>The light a blade leaves in the air: many fine threads along its length, each where that part of the edge has been, so that it has depth from every side.</summary>
static unsafe class Streak
{
    const float Life = .13f; const int Threads = 13, Points = 14;
    static Texture Soft => field ??= Texture.Paint(4, 32, (_, v) => new(1, 1, 1, MathF.Pow(MathF.Sin(MathF.PI * v), 2)));
    public static void Draw(Cut c, in Matrix4x4 at, float t, float size, Color color, bool glows)
    {
        float from = MathF.Max(c.From - .05f, t - Life), to = MathF.Min(t, c.To + .02f); if (to - from < .012f) return; var p = stackalloc AraRibbonPoint[Points]; var light = color.Linear; float strong = glows ? 5 : .55f;
        for (int s = 0; s < Threads; ++s)
        {
            float along = .3f + .7f * s / (Threads - 1), chance = Hash(s), wide = (.012f + .05f * chance * chance) * size, age = Life * (.45f + .55f * Hash(s + 40)), share = strong * (.25f + .75f * along * along) * (.35f + .65f * Hash(s + 80)); if (s == Threads - 1) { wide = .014f * size; age = Life; share = strong * 1.6f; }
            for (int i = 0; i < Points; ++i)
            {
                float k = i / (Points - 1f), when = Maths.Lerp(MathF.Max(from, t - age), to, k); c.At(when, out var a, out var b); float fade = MathF.Pow(k, 1.6f) * Maths.Clamp01((c.To + Life * .8f - t) / (Life * .8f)) * Maths.Smooth(c.From - .06f, c.From + .02f, when);
                p[i] = new() { position = Vector3.Transform(Vector3.Lerp(a, b, along), at), width = wide * (.35f + .65f * k), color = new(light.X * share * fade, light.Y * share * fade, light.Z * share * fade, fade) };
            }
            Native.ara_ribbon(p, Points, Soft.Id, 1, .1f, new(1, 1, 0, 0));
        }
    }
    static float Hash(int i) { float x = MathF.Sin(i * 127.1f + 11.7f) * 43758.547f; return x - MathF.Floor(x); }
}

/// <summary>Something thrown or shot by a Fighter. It sticks where it hits.</summary>
sealed class Missile : Component
{
    [Hide] public Fighter By = null!; [Hide] public Attack Of = null!; [Hide] public Vector3 Velocity; [Hide] public bool Real; float age; bool stuck;
    public override void Tick()
    {
        if (stuck) return; if ((age += Time.Step) > 6) { Node.Destroy(); return; } var step = Velocity * Time.Step; var from = Position;
        if (Real && By.Alive) for (int i = 0; i < Health.all.Count; ++i)
        {
            var h = Health.all[i]; if (h.Dead || !h.Alive || h.Node == By.Node || h.Team == By.Get<Health>()?.Team && h.Team != 0 || h.Get<Character>() is not { } who) continue;
            var middle = h.Position + Vector3.UnitY * who.Height * .5f; float t = Maths.Clamp01(Vector3.Dot(middle - from, step) / MathF.Max(1e-6f, step.LengthSquared())); var at = from + step * t;
            if ((at - middle).Flat().Length() > who.Radius + .06f || MathF.Abs(at.Y - middle.Y) > who.Height * .52f) continue;
            if (h.Get<Fighter>()?.Slips == true) continue; var b = new Fighter.Blow(By, h, at, Velocity.Unit(), Of.Harm * By.Strength, Of.Weight, Of.Sure);
            if (h.Mine) Fighter.Settle(b); else Net.Send(b, h.Node.Above<Shared>()!.Owner); Node.Destroy(); return;
        }
        if (Physics.Ray(from, step, out var wall, step.Length(), Layers.Except(Layers.Characters, Layers.Zones, Layers.Debris)))
        {
            stuck = true; Position = wall.Point - Velocity.Unit() * .12f; Fx.Impact(wall, .5f); if (Real) { Physics.Strike(wall, Velocity, Velocity.Length() * .5f, 2); if (wall.Node is { Alive: true } n && Health.Of(n) is { } h) h.Take(new(Of.Harm, wall.Point, Velocity.Unit() * 3, By.Alive ? By.Node : null)); }
            if (wall.Node is { Alive: true } on && wall.Body is { Kind: BodyKind.Dynamic }) Node.SetParent(on); Node.Destroy(20); return;
        }
        Position += step; Velocity += Physics.Gravity * Time.Step; Node.Rotation = Of.Pace > 25 ? Maths.Look(Velocity) : Maths.Look(Velocity.Flat().Unit(Vector3.UnitZ)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, age * 14);
    }
}
