using System.Runtime.CompilerServices;
using System.Text;
namespace Ara;

/// <summary>
/// Decides what somebody does who is not the player: enemies, guards, animals, companions, villagers. It knows what it saw, heard and was told, and has rules. The first one that is so wins:
/// <code>
/// mind.When(m => m.Afraid).Flee();
/// mind.When(m => m.Sees).Fight();
/// mind.When(m => m.Lost).Search();
/// mind.When(m => m.Noise != null).Investigate();
/// mind.Otherwise.Patrol(gate, tower, well);
/// </code>
/// Without any rules it does just that, and idles where it stands. Knows, Wants, Why and Story say in words what goes on inside it; F4 draws the same into the world.
/// </summary>
[Menu("Gameplay", "brain"), OwnerOnly]
public sealed partial class Mind : Component
{
    /// <summary>Minds with the same word here belong together: they tell each other what they see, answer a call and lose courage when one of them falls.</summary>
    public string Band { get; set { Leave(); field = value; if (began) Join(); } } = "";
    /// <summary>How well it fights: how often it blocks, parries and rolls away, and how soon it strikes again.</summary>
    [Range(0, 1)] public float Skill { get; set; } = .5f;
    /// <summary>1 is never afraid.</summary>
    [Range(0, 1)] public float Bravery { get; set; } = .65f;
    /// <summary>Metres per second when it takes its time, and when it does not.</summary>
    public float Walk { get; set; } = 1.5f;
    public float Run { get; set; } = 4.4f;
    /// <summary>How many go for the same one at a time. The others stand around him and wait for their turn.</summary>
    public static int AtOnce { get; set; } = 2;

    // ---- what it knows
    /// <summary>Whom it is after, out of all it knows. Null while there is nobody.</summary>
    [Hide] public Health? Enemy { get; private set; }
    /// <summary>It sees the enemy, or did a moment ago.</summary>
    [Hide] public bool Sees => Enemy != null && Unseen < 1;
    /// <summary>There is an enemy, but it does not know where.</summary>
    [Hide] public bool Lost => Enemy != null && Unseen >= 1;
    /// <summary>Seconds since it saw the enemy.</summary>
    [Hide] public float Unseen => fact == null ? 999 : (float)(Time.Now - fact.When);
    /// <summary>Where it believes the enemy is.</summary>
    [Hide] public Vector3 Last => fact?.At ?? Position;
    /// <summary>Metres to where it believes the enemy is.</summary>
    [Hide] public float Far => fact == null ? 999 : Vector3.Distance(Last, Position);
    /// <summary>Where it heard something that it has not looked into yet.</summary>
    [Hide] public Vector3? Noise { get; set; }
    /// <summary>From 1 to 0. Wounds and fallen friends take it away, and it comes back with time.</summary>
    [Hide] public float Courage { get; private set; } = 1;
    [Hide] public bool Afraid => Courage < .25f;
    /// <summary>Something hurt it in the last two seconds.</summary>
    [Hide] public bool Hurt => Time.Now - Life.HurtAt < 2;
    /// <summary>Where it belongs: where it was when it began.</summary>
    [Hide] public Vector3 Home { get; set; }
    [Hide] public float FromHome => Vector3.Distance(Home, Position);
    /// <summary>Whom it follows and helps.</summary>
    [Hide] public Node? Leader { get; private set; }
    [Hide] public Health Life { get; private set; } = null!;
    [Hide] public Senses Senses { get; private set; } = null!;
    [Hide] public Fighter? Fighter { get; private set; }
    /// <summary>Chance of its own, so that the same game goes the same way.</summary>
    [Hide] public Rng Dice { get; private set; } = null!;
    public float FarFrom(Node other) => Vector3.Distance(other.Position, Position);

    // ---- in words
    /// <summary>What it does now, and at which point of it.</summary>
    [Hide] public string Wants => now == null ? "nothing" : Step == "" ? now.Name : $"{now.Name}: {Step}";
    /// <summary>The rule that made it do so.</summary>
    [Hide] public string Why => now?.Why ?? "";
    /// <summary>Everything it knows.</summary>
    [Hide] public string Knows
    {
        get
        {
            if (Senses == null) return ""; var s = new StringBuilder();
            foreach (var k in Senses.Known) s.Append(s.Length > 0 ? "; " : "").Append(k.Who.Node.Name).Append($" {Vector3.Distance(k.At, Position):0.0} m, ").Append(k.Seen ? "in sight" : $"{(k.Told ? "told" : "seen")} {Time.Now - k.When:0.0} s ago").Append(k == fact ? " (the one it wants)" : "");
            if (Senses.Known.Count == 0 && Senses.Alarm > 0) s.Append($"thinks it saw something ({Senses.Alarm:0%})"); if (Noise is { } n) s.Append(s.Length > 0 ? "; " : "").Append($"a noise {Vector3.Distance(n, Position):0} m away"); if (s.Length == 0) s.Append("of nobody");
            return s.Append($"; courage {Courage:0%}").Append(turn ? "; its turn to attack" : "").ToString();
        }
    }
    /// <summary>Its rules in order, with a mark at the one that rules now.</summary>
    [Hide] public string Rules => string.Join("\n", rules.Select(r => $"{(r == now ? ">" : " ")} when {r.Why}: {r.Name}{(r.again > Time.Now ? $" (rests {r.again - Time.Now:0} s)" : "")}"));
    /// <summary>What it did before, the latest last.</summary>
    [Hide] public string Story { get { var s = new StringBuilder(); for (int i = Math.Max(0, turns - story.Length); i < turns; ++i) { var (at, r) = story[i % story.Length]; s.Append($"{at:0.0} {r.Name}, because {r.Why}\n"); } return s.ToString(); } }
    /// <summary>Which part of what it does it is at, for whoever looks on. Steps set it.</summary>
    [Hide] public string Step { get; set; } = "";
    /// <summary>Draw what every mind knows and wants into the world. F4 does it while a game is being made.</summary>
    public static bool Show { get; set; }

    // ---- rules
    readonly List<Rule> rules = []; Rule? now; readonly (double, Rule)[] story = new (double, Rule)[10]; int turns;
    /// <summary>What it does when something is so. Rules are asked in the order in which they were written, several times a second, and the first that is so wins, also in the middle of what a later one does.</summary>
    public Rule When(Func<Mind, bool> so, [CallerArgumentExpression(nameof(so))] string why = "") { var r = new Rule(this, so, Plain(why)); rules.Add(r); return r; }
    /// <summary>m => m.Sees and m => !m.Sees, without the letters that say nothing.</summary>
    static string Plain(string why) { int arrow = why.IndexOf("=>"); if (arrow < 0) return why; var name = why[..arrow].Trim(); return System.Text.RegularExpressions.Regex.Replace(why[(arrow + 2)..].Trim(), $@"\b{System.Text.RegularExpressions.Regex.Escape(name)}\.", "").Replace("!= ", "is not ").Replace("!", "not ").Replace("&&", "and").Replace("||", "or"); }
    /// <summary>What it does when nothing else is so. Write it last.</summary>
    public Rule Otherwise { get { var r = new Rule(this, _ => true, "nothing else is so"); rules.Add(r); return r; } }
    /// <summary>Forget all rules, to write others.</summary>
    public void Clear() { End(); rules.Clear(); }

    // ---- its body, for steps
    /// <summary>Walk there, or run. Call it as often as you like for a goal that moves.</summary>
    public void Go(Vector3 to, bool run = false) => Go(to, run ? Run : Walk);
    public void Go(Vector3 to, float speed) { body.Speed = speed * slow; walker.Go(to); }
    public void Halt() => walker.Halt();
    /// <summary>It is where it wanted to go, or there was no way.</summary>
    [Hide] public bool There => walker.Arrived;
    /// <summary>Turn to a place and keep facing it. Without one it faces the way it walks.</summary>
    public void Face(Vector3? at) { facing = at; whom = null; }
    /// <summary>Keep facing somebody.</summary>
    public void Face(Node? who) { whom = who; facing = null; }
    /// <summary>Turn only the head.</summary>
    public void Look(Vector3? at) => glance = at;
    /// <summary>A gesture with the upper body: talk, listen, wave, cheer, clap, look.</summary>
    public void Gesture(string clip, float speed = 1) { if (Fighter?.Busy != true && figure is { } f && f.Has(clip)) f.Overlay(clip, "upper body", .3f, speed); }
    /// <summary>Do something with the whole body until Rise: sit, work, crouch.</summary>
    public void Settle(string clip) { if (figure is not { } f) return; settled = true; Halt(); if (gait != null) gait.Control = false; f.Play(clip, .35f); }
    public void Rise() { if (!settled) return; settled = false; if (gait != null) gait.Control = true; else figure?.Go("ease", .35f); }
    /// <summary>Call for help: whoever is in the same band and near enough learns of the enemy a moment later.</summary>
    public void Call(float reach = 30)
    {
        if (Enemy is not { } who || Band == "") return; Senses.Noise(Position, 16, Node); called = Time.Now;
        foreach (var m in band) if (m != this && Vector3.Distance(m.Position, Position) < reach) { var mate = m; World.After(Dice.Range(.35f, 1.1f), () => { if (!mate.Life.Dead && who is { Alive: true, Dead: false }) mate.Senses.Tell(who); }, mate.Node); }
    }
    /// <summary>Make it know of somebody, as if it had seen them.</summary>
    public void Tell(Health who) => Senses.Tell(who);
    /// <summary>Put the enemy out of its mind.</summary>
    public void Forget() { if (Enemy is { } e) Senses.Forget(e); Enemy = null; fact = null; Quit(); }

    Walker walker = null!; Character body = null!; Animator? figure; Gait? gait; bool began, settled, turn; Trace? fact; Vector3? facing, glance; Node? whom; float slow = 1, fear, turning; double called = -99, wake; IEnumerator<float>? steps; int number;
    static readonly List<Mind> all = []; static readonly Dictionary<string, List<Mind>> bands = []; List<Mind> band = []; static readonly List<Mind> alone = [];
    void Join() { if (Band == "") { band = alone; return; } if (!bands.TryGetValue(Band, out var b)) bands[Band] = b = []; band = b; b.Add(this); }
    void Leave() { if (began && band != alone) band.Remove(this); }

    public override void Start()
    {
        number = ++count; Dice = new Rng((uint)(number * 7919 + 17)); var view = Get<ModelView>() ?? Node.Below<ModelView>().FirstOrDefault(); body = Fighter.Body(Node, view); Life = Node.Above<Health>() ?? Node.Add<Health>(h => h.Team = 2); Fighter = Get<Fighter>(); walker = Need<Walker>(); walker.Turn = 0; Home = Position; talks = Time.Now + number % 5 * 2 + 3;
        Senses = Get<Senses>() ?? Node.Add<Senses>(s => { s.Memory = 25; s.Sight = 30; s.Eyes = body.Height * .9f; }); Senses.Steps = true; Senses.Heard += Hear; Life.Hurt += Harm; Life.Died += _ => Fall();
        if (Fighter == null && view != null) { var f = view.Node.Need<Animator>(); if (f.Moves == null) gait = view.Node.Get<Gait>() ?? view.Node.Add<Gait>(); }
        all.Add(this); began = true; Join(); if (rules.Count == 0) Usual();
    }
    static int count;
    /// <summary>What a mind does that was given no rules.</summary>
    void Usual() { When(m => m.Afraid).Flee(); When(m => m.Sees).Fight(); When(m => m.Lost).Search(); When(m => m.Noise != null).Investigate(); Otherwise.Idle(); }
    public override void Stop() { End(); Quit(); all.Remove(this); Leave(); if (all.Count == 0) count = 0; }
    void Fall() { End(); Quit(); Halt(); foreach (var m in band) if (m != this && Vector3.Distance(m.Position, Position) < 20) m.fear += m.Bravery >= 1 ? 0 : .3f * MathF.Max(1, Fighter?.Bulk ?? 1); }
    void Harm(Damage d) { fear += d.Amount / Life.Max * .4f; if (d.From is { Alive: true } n && Health.Of(n) is { } who && who.Team != Life.Team) { Senses.Tell(who); blame = who; blamed = Time.Now; } else if (Enemy == null && d.Push != default) Noise = Position - d.Push.Flat().Unit() * 8; wake = 0; }
    Health? blame; double blamed = -99;
    void Hear(Vector3 at, Node? from)
    {
        if (from != null && Health.Of(from) is { } who && (who == Life || who.Team == Life.Team)) { if (Enemy == null && who.Get<Mind>() is { Enemy: { } e } friend) { if (Band != "" && friend.Band == Band) Senses.Tell(e); else Noise = at; } return; }
        if (Sees) return; if (Lost && from != null && Enemy!.Node == from) { fact!.At = at; return; } if (Noise == null || Vector3.Distance(at, Position) < Vector3.Distance(Noise.Value, Position)) Noise = at;
    }

    // ---- thinking, ten times a second and not all in the same tick
    void Think()
    {
        Trace? best = null; float least = float.MaxValue;
        foreach (var k in Senses.known)
        {
            float worth = Vector3.Distance(k.At, Position) + (float)(Time.Now - k.When) * 2 - (k == fact ? 3 : 0) - (k.Who == blame && Time.Now - blamed < 5 ? 5 : 0); if (worth < least) { least = worth; best = k; }
        }
        if (best?.Who != Enemy) { Quit(); Enemy = best?.Who; if (Enemy != null && Time.Now - called > 8) Call(); } fact = best;
        if (Leader is { Alive: true } l && l.Get<Fighter>() is { } lead && (lead.Lock ?? (lead.Attacking ? lead.Target : null)) is { Dead: false } his && Enemy != his && Vector3.Distance(his.Position, Position) < 16) Senses.Tell(his);
        if (fact is { Seen: true } && band.Count > 1) foreach (var m in band) if (m != this && m.Enemy == Enemy && m.fact is { Seen: false } f && Vector3.DistanceSquared(m.Position, Position) < 900) { f.At = fact.At; f.Way = fact.Way; if (Time.Now - f.When > .9) f.When = Time.Now - .9; f.Told = true; }
        fear = MathF.Max(0, fear - .004f); Courage = Bravery >= 1 ? 1 : Maths.Clamp01(Bravery + .5f - fear - (1 - Life.Share) * .45f);

        Rule? want = null; foreach (var r in rules) if ((r == now && Time.Now < r.until || Time.Now >= r.again) && r.So(this)) { want = r; break; }
        if (now is { } held && Time.Now < held.until && want != null && rules.IndexOf(held) < rules.IndexOf(want)) want = held; // it has not done so for long enough
        if (want != now && (Fighter == null || !Fighter.Busy || Fighter.Down)) { End(); now = want; if (want != null) { want.until = Time.Now + want.least; story[turns++ % story.Length] = (Time.Now, want); if (want.shout) Call(); } }
        if (now == null || Time.Now < wake) return;
        steps ??= now.Steps(this).GetEnumerator(); if (steps.MoveNext()) wake = steps.Current <= 0 ? 0 : Time.Now + steps.Current - .01; else { steps.Dispose(); steps = null; if (now.once) now.again = double.MaxValue; else if (now.rest > 0) { now.again = Time.Now + now.rest; now.until = 0; } }
    }
    void End()
    {
        if (now == null) return; steps?.Dispose(); steps = null; if (now.rest > 0) now.again = Time.Now + now.rest; now = null; wake = 0; Step = ""; Halt(); Rise(); facing = null; whom = null; glance = null; Quit(); slow = 1; if (Fighter != null) { Fighter.Alert = false; Fighter.Block = false; }
    }
    public override void Tick()
    {
        if (Life.Dead) return; if (!looked) { Fighter ??= Get<Fighter>(); figure = Get<Animator>() ?? Node.Below<Animator>().FirstOrDefault(); looked = true; } // they may have begun after it
        if ((Time.Tick + number) % 6 == 0) Think(); if (Fighter != null && Enemy != null) Reflex(); if (Fighter?.Busy == true || settled) return;
        var to = whom is { Alive: true } w ? w.Position - Position : facing is { } f ? f - Position : body.Wish; to.Y = 0; if (to.LengthSquared() < .02f) { turning = Maths.Damp(turning, 0, 12, Time.Step); return; }
        float at = MathF.Atan2(Node.Forward.X, Node.Forward.Z), way = Maths.AngleDelta(at, MathF.Atan2(to.X, to.Z)) / Maths.Degrees; turning = Maths.Damp(turning, Math.Clamp(way * 7, -430, 430), 16, Time.Step); if (MathF.Abs(way) > .2f) Node.Rotation = Maths.Yaw(at / Maths.Degrees + turning * Time.Step);
    }
    bool looked;
    public override void Frame()
    {
        if (Life.Dead || figure is not { } f || Vector3.DistanceSquared(Camera.Eye.at, Position) > 30 * 30) return; var at = Sees ? Enemy!.Position + Vector3.UnitY * (Enemy.Get<Character>()?.Height ?? 1.7f) * .9f : glance ?? (whom is { Alive: true } w ? w.Position + Vector3.UnitY * 1.6f : facing is { } to ? to + Vector3.UnitY * 1.5f : null);
        bool can = at != null && !settled && Fighter?.Busy != true; gaze = Maths.Damp(gaze, can ? .8f : 0, 5, Time.Delta); if (at is { } p) seen = gaze < .1f ? p : Maths.Damp(seen, p, 7, Time.Delta); f.LookAt("head", seen, gaze < .02f ? 0 : gaze, 62);
    }
    float gaze; Vector3 seen;

    // ---- taking turns: everyone after the same enemy
    sealed class Siege { public readonly List<Mind> All = [], Turn = []; public double Next, Blow; }
    static readonly Dictionary<Health, Siege> sieges = []; Siege? siege; double rested;
    Siege Around(Health who) { if (siege != null) return siege; if (!sieges.TryGetValue(who, out siege)) { foreach (var dead in sieges.Where(s => s.Value.All.Count == 0).Select(s => s.Key).ToArray()) sieges.Remove(dead); sieges[who] = siege = new(); } siege.All.Add(this); return siege; }
    /// <summary>Whether it is its turn to go for the enemy.</summary>
    bool Turn() { if (turn) return true; if (Enemy is not { } e || Time.Now < rested) return false; var s = Around(e); if ((Fighter?.Bulk ?? 1) < 2) { if (s.Turn.Count >= AtOnce || Time.Now < s.Next) return false; s.Next = Time.Now + Maths.Lerp(1.6f, .5f, Skill); } s.Turn.Add(this); return turn = true; }
    void Yield(float rest) { if (turn) siege?.Turn.Remove(this); turn = false; rested = Time.Now + rest; }
    void Quit() { Yield(0); siege?.All.Remove(this); siege = null; }

    // ---- quicker than thought: an answer to a blow that is on its way
    Fighter? foe; int answered; bool parry, dodge, guard; double lower;
    void Reflex()
    {
        var f = Fighter!; if (guard && Time.Now > lower) { guard = false; f.Block = false; } if (guard && foe is { Alive: true }) Face(foe.Node);
        if (f.Menace is not { } him || him.Now is not { } blow) return; var to = (him.Node.Position - Position).Flat(); if (to.Length() > him.Reach(blow) + him.Step + 1.2f) return; float comes = him.Arrives;
        if (him != foe || him.Count != answered) { foe = him; answered = him.Count; float r = Dice.Value; bool sure = blow.Sure, open = f.Stance != Stance.Bow && !f.Busy; parry = !sure && open && r < (Skill - .6f) * .8f; guard = !sure && open && !parry && r < Skill * .7f; dodge = !guard && !parry && r < (sure ? Skill : Skill * .95f); if (guard) lower = Time.Now + comes + .55f; }
        if (guard && comes < .32f && !f.Busy) f.Block = true;
        if (parry && comes < .1f) { parry = false; guard = true; lower = Time.Now + .3; f.Block = true; }
        if (dodge && comes < .16f) { dodge = false; var aside = Vector3.Cross(to.Unit(), Vector3.UnitY) * (Dice.Chance(.5f) ? 1 : -1); f.Dodge(Dice.Chance(.55f) ? default : aside); }
    }

    // ---- seen from outside
    public override void Guide() => Draw(this);
    public override void Draw() { if (Show && Vector3.DistanceSquared(Camera.Eye.at, Position) < 80 * 80) Draw(this); }
    static void Draw(Mind m)
    {
        if (m.Senses == null || m.Life == null || m.Life.Dead) return; var up = Vector3.UnitY; var eye = m.Position + up * m.Senses.Eyes; float high = m.body.Height; Color calm = "#8fd3ff", doubt = "#ffc14d", angry = "#ff5a3c", tint = m.Sees ? angry : m.Lost || m.Noise != null || m.Senses.Alarm > 0 ? doubt : calm;
        // The way it looks, as far as it sees someone at once
        float half = m.Senses.Angle / 2 * Maths.Degrees, reach = MathF.Min(m.Senses.Sight, 9), yaw = MathF.Atan2(m.Node.Forward.X, m.Node.Forward.Z); Vector3 Ray(float a) => new(MathF.Sin(yaw + a), 0, MathF.Cos(yaw + a)); var floor = m.Position + up * .06f;
        Vector3 last = floor; for (int i = 0; i <= 10; ++i) { var p = floor + Ray(Maths.Lerp(-half, half, i / 10f)) * reach; Sketch.Line(last, p, tint.Fade(.55f)); last = p; } Sketch.Line(last, floor, tint.Fade(.55f));
        if (m.walker.Goal is { } goal) { var from = floor; foreach (var c in m.walker.Way) { Sketch.Line(from, c + up * .06f, Color.White.Fade(.7f)); from = c + up * .06f; } Sketch.Ring(goal + up * .06f, up, .3f, Color.White); }
        foreach (var k in m.Senses.Known) { var at = k.At + up * 1.1f; if (k.Seen) Sketch.Line(eye, at, k == m.fact ? angry : tint.Fade(.5f), k == m.fact ? 2.5f : 1.2f); else { Sketch.Line(eye, at, doubt.Fade(.6f)); Sketch.Ball(k.At + up * .5f, .5f, doubt); if (k.Way.LengthSquared() > .2f) Sketch.Arrow(k.At + up * .5f, k.At + up * .5f + k.Way, doubt); Sketch.Text(k.At + up * 1.3f, $"{(k.Told ? "told" : "seen")} {Time.Now - k.When:0} s ago", doubt); } }
        if (m.Noise is { } n) { Sketch.Ring(n + up * .1f, up, .5f, doubt); Sketch.Ring(n + up * .1f, up, .9f, doubt.Fade(.6f)); Sketch.Text(n + up * .4f, "heard", doubt); }
        if (m.turn) Sketch.Ring(floor, up, m.body.Radius + .25f, angry, 3); else if (m.siege != null) Sketch.Ring(floor, up, m.body.Radius + .25f, doubt.Fade(.6f));
        if (Vector3.DistanceSquared(m.Position, Camera.Eye.at) > 28 * 28 && !m.Sees) return; // words that far away only cover each other
        var head = m.Position + up * (high + .35f); var line = up * MathF.Max(.12f, Vector3.Distance(head, Camera.Eye.at) * .019f); Sketch.Text(head + line * 2, m.Wants, tint); Sketch.Text(head + line, "because " + m.Why, Color.White.Fade(.8f)); if (m.Courage < .99f) Sketch.Text(head, $"courage {m.Courage:0%}", m.Afraid ? angry : Color.White.Fade(.6f));
    }

    /// <summary>One thing a mind does when something is so. Mind.When makes it; what follows says what it does.</summary>
    public sealed partial class Rule
    {
        internal readonly Mind Of; internal readonly Func<Mind, bool> So; internal Func<Mind, IEnumerable<float>> Steps = _ => []; internal float least, rest; internal double until, again; internal bool once, shout;
        /// <summary>What it asks for, as it was written.</summary>
        public string Why { get; }
        public string Name { get; internal set; } = "nothing";
        internal Rule(Mind of, Func<Mind, bool> so, string why) { Of = of; So = so; Why = why; }
        /// <summary>At least this many seconds, even when it is no longer so. Earlier rules still interrupt it.</summary>
        public Rule For(float seconds) { least = seconds; return this; }
        /// <summary>And then not again for this many seconds.</summary>
        public Rule Rest(float seconds) { rest = seconds; return this; }
        /// <summary>Only a single time, until it has come to its end.</summary>
        public Rule Once() { once = true; return this; }
        /// <summary>Calls its band when it begins.</summary>
        public Rule Shout() { shout = true; return this; }
        /// <summary>Something of your own, as steps: each yield return waits that many seconds, 0 a tenth. When something more important comes, it simply ends there, and finally blocks run.</summary>
        public Rule Do(Func<Mind, IEnumerable<float>> steps, [CallerArgumentExpression(nameof(steps))] string name = "") => Set(name.All(c => char.IsLetterOrDigit(c) || c == '.') ? name[(name.LastIndexOf('.') + 1)..].ToLowerInvariant() : "something of its own", steps);
        /// <summary>Something of your own, ten times a second.</summary>
        public Rule Do(string name, Action<Mind> act) { IEnumerable<float> Again(Mind m) { while (true) { act(m); yield return 0; } } return Set(name, Again); }
        Rule Set(string name, Func<Mind, IEnumerable<float>> steps) { Name = name; Steps = steps; return this; }
    }
}
