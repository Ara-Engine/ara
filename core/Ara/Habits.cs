namespace Ara;

/// <summary>Looks for a good place near somewhere. Set what matters and leave out the rest:
/// if (new Place(mind.Position, 12) { HiddenFrom = eye, Of = foe.Position, Least = 6, For = mind }.Find(out var at)) mind.Go(at);</summary>
public struct Place(Vector3 near, float reach)
{
    /// <summary>Somebody who stands there cannot be seen from here.</summary>
    public Vector3? HiddenFrom;
    /// <summary>From there one sees this.</summary>
    public Vector3? Sees;
    /// <summary>Keep between Least and Most metres from this.</summary>
    public Vector3? Of;
    public float Least, Most = float.MaxValue;
    /// <summary>Rather on this side of Of, such as behind somebody's back.</summary>
    public Vector3 Side;
    /// <summary>Who goes there: closer to it is better, and what others are heading for is taken.</summary>
    public Mind? For;
    /// <summary>Metres to where others are or want to go.</summary>
    public float Room = 1.3f;

    /// <summary>The best one. False when there is none.</summary>
    public readonly bool Find(out Vector3 at)
    {
        // Cheap questions for all of them, dear ones only for the best until one passes
        const int many = 40; Span<float> worth = stackalloc float[many]; Span<Vector3> spots = stackalloc Vector3[many]; float turn = For?.Dice.Range(0, 6.28f) ?? 0; const uint walls = 1u << Layers.World | 1u << Layers.Doors;
        for (int i = 0; i < many; ++i)
        {
            float r = reach * MathF.Sqrt((i + .5f) / many), a = turn + i * 2.39996f; var p = spots[i] = near + new Vector3(MathF.Sin(a) * r, 0, MathF.Cos(a) * r); worth[i] = r / reach;
            if (Of is { } o) { float d = (p - o).Flat().Length(); if (d < Least || d > Most) { worth[i] = float.MaxValue; continue; } if (Side != default) worth[i] -= Vector3.Dot((p - o).Flat().Unit(), Side) * 1.5f; }
            if (For is { } me) { worth[i] += Vector3.Distance(p, me.Position) / reach * .6f; if (me.Taken(p, Room)) worth[i] = float.MaxValue; }
        }
        for (int tries = 0; tries < 14; ++tries)
        {
            int best = 0; for (int i = 1; i < many; ++i) if (worth[i] < worth[best]) best = i; if (worth[best] == float.MaxValue) break; worth[best] = float.MaxValue;
            if (!Nav.Stand(spots[best], out at, 1)) continue; var body = at + Vector3.UnitY * 1.1f;
            if (HiddenFrom is { } eye && Physics.Clear(eye, body, walls) || Sees is { } what && !Physics.Clear(at + Vector3.UnitY * 1.5f, what, walls)) continue;
            return true;
        }
        at = near; return false;
    }
}

/// <summary>Something to do for those who have nothing to do: a bench, a fire to warm oneself at, a stall. Idle minds nearby come by, stay for a while and go again. They stand or sit where the node is and face its way.</summary>
[Menu("Gameplay", "armchair")]
public sealed class Pastime : Component
{
    /// <summary>What they do there: sit, work, look, talk, or any other movement of theirs.</summary>
    public string Clip { get; set; } = "sit";
    /// <summary>Seconds, from and to.</summary>
    public Vector2 Seconds { get; set; } = new(10, 30);
    /// <summary>How far away they come from.</summary>
    public float Reach { get; set; } = 14;
    /// <summary>Who is there now.</summary>
    [Hide] public Mind? User { get; internal set; }
    internal static readonly List<Pastime> all = [];
    public override void Start() => all.Add(this);
    public override void Stop() => all.Remove(this);
    public override void Guide() { Sketch.Ring(Position + Vector3.UnitY * .05f, Vector3.UnitY, .35f, "#7dff9a"); Sketch.Arrow(Position + Vector3.UnitY * .05f, Position + Vector3.UnitY * .05f + Node.Forward * .8f, "#7dff9a"); }
}

public sealed partial class Mind
{
    public sealed partial class Rule
    {
        /// <summary>Lives its life: stands and looks about, strolls within so many metres of its home, talks with others who idle, sits down where there is a Pastime.</summary>
        public Rule Idle(float roam = 5) => Set("idle", m => m.Idling(roam));
        /// <summary>From one place to the next and round again, with a look about at each.</summary>
        public Rule Patrol(params Vector3[] way) => Set("patrol", m => m.Patrolling(way));
        /// <summary>Stays at its home, goes back there when it is elsewhere, and keeps its eyes open.</summary>
        public Rule Guard() => Set("guard", m => m.Guarding());
        /// <summary>Goes to where it heard something and looks around.</summary>
        public Rule Investigate() => Set("investigate", m => m.Investigating());
        /// <summary>Runs after the enemy and stays this close.</summary>
        public Rule Chase(float near = 1.5f) => Set("chase", m => m.Chasing(near));
        /// <summary>Fights with what its Fighter has: keeps the distance its attacks want, waits for its turn while others attack, circles and threatens, blocks and evades.</summary>
        public Rule Fight() => Set("fight", m => m.Fighting());
        /// <summary>Fights with the Gun it carries: runs from cover to cover, ducks, comes up for a few shots, and goes around the side while others keep the enemy busy.</summary>
        public Rule Shoot() => Set("shoot", m => m.Shooting());
        /// <summary>Goes to where it saw the enemy last and on in the way he went, looks behind things, and gives up after so many seconds.</summary>
        public Rule Search(float seconds = 22) => Set("search", m => m.Searching(seconds));
        /// <summary>Runs out of sight and stays there until it has courage again. In a corner it turns around and fights.</summary>
        public Rule Flee() => Set("flee", m => m.Fleeing());
        /// <summary>Stays with somebody, at their side and as fast as they are, and helps them against whomever they fight.</summary>
        public Rule Follow(Node leader, float near = 2.2f) { Of.Leader = leader; return Set("follow", m => m.Following(leader, near)); }
        /// <summary>Goes back home.</summary>
        public Rule Return(bool run = false) => Set("return", m => m.Returning(run));
    }

    /// <summary>Whether somebody else is there or on the way there.</summary>
    internal bool Taken(Vector3 p, float room) { foreach (var m in all) if (m != this && Vector3.DistanceSquared(m.walker?.Goal ?? m.Position, p) < room * room) return true; return false; }
    float Gap(Health h) => MathF.Max(0, (h.Position - Position).Flat().Length() - (h.Get<Character>()?.Radius ?? .3f));
    Vector3 Ahead(float degrees) => Position + Vector3.Transform(Node.Forward, Maths.Yaw(degrees)) * 5;
    IEnumerable<float> Until(float most) { for (double end = Time.Now + most; !There && Time.Now < end && !invited;) yield return 0; }
    /// <summary>Turns to look here and there.</summary>
    IEnumerable<float> LookAbout(int times)
    {
        Step = "looks around"; for (int i = 0; i < times; ++i) { var at = Ahead(Dice.Range(50f, 120f) * (i % 2 == 0 ? 1 : -1)); Look(at + Vector3.UnitY * Dice.Range(.6f, 2f)); yield return .25f; Face(at); yield return Dice.Range(.8f, 1.7f); } Look(null);
    }

    // ---- while nothing happens
    Mind? friend; bool invited; double talks;
    bool Resting => now?.Name is "idle" && friend == null && Time.Now > talks;
    IEnumerable<float> Idling(float roam)
    {
        try
        {
            if (FromHome > roam + 2) { Step = "goes home"; Go(Home); foreach (var w in Until(40)) yield return w; }
            while (true)
            {
                if (invited && friend != null) { invited = false; foreach (var w in Talking(false)) yield return w; continue; } invited = false;
                float luck = Dice.Value; Pastime? thing = null; if (luck < .4f) foreach (var p in Pastime.all) if (p.User == null && Vector3.Distance(p.Position, Home) < p.Reach && (thing == null || Dice.Chance(.4f))) thing = p;
                if (thing != null)
                {
                    thing.User = this; talks = double.MaxValue; // no talking until it is up again
                    try
                    {
                        Step = "goes to " + thing.Node.Name; Face((Node?)null); Go(thing.Position); foreach (var w in Until(30)) yield return w;
                        if (Vector3.Distance(Position, thing.Position) < 1.5f) { Step = thing.Clip; Face(thing.Position + thing.Node.Forward * 9); yield return .5f; body.Enabled = false; Node.Position = thing.Position; Node.Rotation = thing.Node.Rotation; Settle(thing.Clip); yield return Dice.Range(thing.Seconds.X, thing.Seconds.Y); }
                    }
                    finally { thing.User = null; if (!body.Enabled && !Life.Dead) body.Enabled = true; Rise(); talks = Time.Now + 8; }
                    yield return .6f;
                }
                else if (luck < .62f && Mate() is { } mate) { friend = mate; mate.friend = this; mate.invited = true; mate.wake = 0; foreach (var w in Talking(true)) yield return w; }
                else if (luck < .85f && roam > 0 && new Place(Home, roam) { For = this }.Find(out var at)) { Step = "strolls"; Face((Node?)null); Go(at, Walk * .8f); foreach (var w in Until(20)) yield return w; }
                else if (luck < .93f && figure?.Has("look") == true) { Step = "looks around"; Gesture("look"); yield return Dice.Range(3f, 5f); }
                else { Step = "stands"; var to = Ahead(Dice.Range(-80f, 80f)) + Vector3.UnitY * Dice.Range(.5f, 2.2f); Look(to); yield return Dice.Range(1.5f, 3.5f); Look(null); yield return Dice.Range(.5f, 2.5f); }
            }
        }
        finally { invited = false; if (friend is { } f) { friend = null; f.friend = null; } }
    }
    Mind? Mate() { foreach (var m in all) if (m != this && m.Life.Team == Life.Team && m.Resting && m.Alive && Vector3.Distance(m.Position, Position) < 9) return m; return null; }
    IEnumerable<float> Talking(bool first)
    {
        var other = friend!; Face(other.Node); if (first) { Step = "goes to talk with " + other.Node.Name; var side = (Position - other.Position).Flat().Unit(Vector3.UnitZ) * 1.25f; Go(other.Position + side); foreach (var w in Until(12)) yield return w; } else { Step = "is spoken to"; Halt(); }
        for (int i = 0, n = Dice.Range(3, 7); i < n && friend == other && other.friend == this; ++i)
        {
            bool mine = i % 2 == 0 == first; if (Vector3.Distance(other.Position, Position) < 2.4f) { Step = (mine ? "talks with " : "listens to ") + other.Node.Name; Gesture(mine ? "talk" : "listen"); } yield return 2.9f;
        }
        if (friend == other) friend = null; if (other.friend == this && first) other.friend = null; talks = Time.Now + Dice.Range(10f, 25f); Face((Node?)null);
    }
    IEnumerable<float> Patrolling(Vector3[] way)
    {
        if (way.Length == 0) yield break; int at = 0; for (int i = 1; i < way.Length; ++i) if (Vector3.Distance(way[i], Position) < Vector3.Distance(way[at], Position)) at = i;
        while (true) { Step = "walks"; Face((Node?)null); Go(way[at]); foreach (var w in Until(90)) yield return w; foreach (var w in LookAbout(Dice.Range(1, 3))) yield return w; at = (at + 1) % way.Length; if (way.Length == 1) yield return 3; }
    }
    IEnumerable<float> Guarding()
    {
        var watch = Home + Node.Forward * 5; if (FromHome > 1) { Step = "goes to its post"; Face((Node?)null); Go(Home); foreach (var w in Until(60)) yield return w; }
        while (true) { Step = "keeps watch"; Face(watch); Look(null); yield return Dice.Range(3f, 7f); Look(Position + Vector3.Transform((watch - Position).Flat(), Maths.Yaw(Dice.Range(-60f, 60f))) + Vector3.UnitY * 1.5f); yield return Dice.Range(1.5f, 3.5f); if (FromHome > 1.5f) { Go(Home); foreach (var w in Until(20)) yield return w; } }
    }
    IEnumerable<float> Returning(bool run) { Step = "goes home"; Face((Node?)null); Go(Home, run); foreach (var w in Until(60)) yield return w; }

    // ---- when something is not as it should be
    IEnumerable<float> Investigating()
    {
        while (Noise is { } at)
        {
            Step = "listens"; Halt(); Look(at + Vector3.UnitY * 1.2f); yield return Dice.Range(.35f, .8f); Face(at); yield return Dice.Range(.5f, 1.1f);
            Step = "goes to see"; Go(at, Walk * 1.35f); for (double end = Time.Now + 25; !There && Time.Now < end && Noise is { } still && Vector3.Distance(still, at) < 3;) yield return 0; if (Noise is { } other && Vector3.Distance(other, at) >= 3) continue;
            foreach (var w in LookAbout(3)) yield return w; Noise = null;
        }
    }
    IEnumerable<float> Searching(float seconds)
    {
        double end = Time.Now + seconds; if (Fighter != null) Fighter.Alert = true; Noise = null; var way = fact?.Way ?? default; var from = Last; Step = "goes where it lost sight"; Face((Node?)null); Go(from + way.ClampLength(4) * .4f, true);
        for (double most = Time.Now + 12; !There && Time.Now < most;) yield return 0; foreach (var w in LookAbout(1)) yield return w;
        for (int i = 1; Time.Now < end && Enemy != null; ++i)
        {
            // Where it cannot look yet, rather in the way he went
            var eye = Position + Vector3.UnitY * Senses.Eyes; if (new Place(from + way.Unit() * MathF.Min(10, i * 3), 5 + i * 2.5f) { HiddenFrom = eye, For = this, Room = 3 }.Find(out var at) || new Place(from, 9) { For = this, Room = 3 }.Find(out at)) { Step = "looks behind things"; Face((Node?)null); Go(at, Maths.Lerp(Walk, Run, .45f)); foreach (var w in Until(9)) yield return w; }
            foreach (var w in LookAbout(Dice.Range(1, 3))) yield return w;
        }
        Step = "gives up"; Gesture("look"); yield return 1.5f; Forget();
    }
    IEnumerable<float> Fleeing()
    {
        Call(); Fighter?.StandDown(); Face((Node?)null);
        while (true)
        {
            var from = Last; var away = (Position - from).Flat().Unit(Node.Forward); if (Far > 24 && Unseen > 2.5f) { Step = "hides"; Halt(); Face(from); fear = MathF.Max(0, fear - .03f); yield return .5f; continue; }
            Step = "runs"; Face((Node?)null); if (!new Place(Position + away * 11, 9) { HiddenFrom = from + Vector3.UnitY * 1.6f, Of = from, Least = Far + 3, For = this }.Find(out var at)) Nav.Stand(Position + away * 10, out at, 5);
            Go(at, Run * 1.12f); for (double end = Time.Now + 2.2; !There && Time.Now < end;) yield return 0; if (Far < 4 && !Lost && body.Velocity.Flat().Length() < 1) { Step = "is cornered"; fear = MathF.Min(fear, Bravery + .1f - (1 - Life.Share) * .45f); yield return .1f; }
        }
    }
    IEnumerable<float> Following(Node leader, float near)
    {
        float side = number % 2 == 0 ? 1 : -1; var with = leader.Get<Character>(); double turned = 0;
        while (leader.Alive)
        {
            var pace = with?.Velocity.Flat() ?? default; float far = FarFrom(leader), fast = pace.Length(); var spot = leader.Position + leader.Right * side * near * .75f - leader.Forward * near * .5f + pace * .3f; float gap = (spot - Position).Flat().Length();
            if (far > 45 && Camera.ToScreen(Position + Vector3.UnitY) is not { Z: > 0 } && Nav.Stand(leader.Position - leader.Forward * 7, out var at)) Node.Teleport(at); // left far behind, and nobody looks
            if (gap > (fast > .5f ? .5f : near * 1.1f)) { Step = "comes along"; Face((Node?)null); Look(null); Go(spot, Math.Clamp(fast + gap * .7f, Walk, Run * 1.5f)); yield return .1f; }
            else { Step = "stays close"; if (fast < .3f) Halt(); if (Time.Now > turned) { turned = Time.Now + Dice.Range(3f, 7f); if (Dice.Chance(.5f)) Look(leader.Position + Vector3.UnitY * 1.6f); else { var to = Ahead(Dice.Range(-100f, 100f)); Look(to + Vector3.UnitY); if (Dice.Chance(.5f)) Face(to); } } yield return .2f; }
        }
    }

    // ---- against somebody
    IEnumerable<float> Chasing(float near)
    {
        while (Enemy != null) { Step = "runs after them"; if (Gap(Enemy) > near || Unseen > .5f) { Face((Node?)null); Go(Last, true); } else { Halt(); Face(Enemy.Node); } yield return .1f; }
    }
    readonly List<(Attack what, double again)> used = [];
    /// <summary>One of the attacks that would arrive from here, by chance. Otherwise how near, or how far, it has to be for one.</summary>
    Attack? Pick(Fighter f, float gap, out Vector2 want)
    {
        want = new(0, 0); Attack? found = null; float sum = 0, best = float.MaxValue;
        foreach (var list in (ReadOnlySpan<List<Attack>>)[f.Light, f.Heavy]) foreach (var a in list)
        {
            float from = a.Range.X, to = a.Range.Y > 0 ? a.Range.Y : f.Reach(a) + f.Step * .8f; bool rests = false; foreach (var (what, again) in used) rests |= what == a && Time.Now < again;
            float off = gap < from ? from - gap : MathF.Max(0, gap - to); if (off < best && !rests) { best = off; want = new(from, to); } if (off > 0 || rests) continue; sum += a.Often; if (Dice.Value * sum < a.Often) found = a;
        }
        return found;
    }
    IEnumerable<float> Fighting()
    {
        if (Fighter is not { } f) { foreach (var w in Chasing(1.4f)) yield return w; yield break; }
        f.Alert = true; Halt(); if (Enemy != null) Face(Enemy.Node); Step = "sees them"; yield return Dice.Range(.1f, .45f); float side = Dice.Chance(.5f) ? 1 : -1, size = body.Height / 1.8f; double bored = Time.Now + Dice.Range(2f, 6f); bool shoots = f.Light.Count > 0 && f.Light.TrueForAll(a => a.Missile != null);
        while (Enemy is { } e)
        {
            f.Target = e; Face(e.Node); if (f.Busy) { yield return 0; continue; }
            float gap = Gap(e); var to = (e.Position - Position).Flat().Unit(Node.Forward); var a = Pick(f, gap, out var want);
            if (shoots && gap < want.X * .8f && want.X > 0 && new Place(Position - to * 5, 7) { Of = e.Position, Least = want.X * 1.25f, Most = want.Y, Sees = e.Position + Vector3.UnitY * 1.2f, For = this }.Find(out var back)) { Step = "keeps its distance"; Go(back, Run); for (double end = Time.Now + 1.6; !There && Time.Now < end;) yield return 0; Halt(); continue; }
            if (shoots && Time.Now < rested) { Step = "takes aim"; if (Dice.Chance(.12f)) { var aside = Position + Vector3.Cross(to, Vector3.UnitY) * side * 2.2f; side = -side; if (Nav.Straight(Position, aside)) Go(aside, Walk); } yield return .2f; continue; }
            if (!shoots && !Turn())
            {
                // Around the enemy, away from the others who do the same
                Step = Time.Now < rested ? "catches its breath" : "waits for its turn"; float mine = MathF.Atan2(-to.X, -to.Z), push = 0; var s = Around(e); float share = MathF.Min(100, 360f / Math.Max(1, s.All.Count)) * Maths.Degrees;
                foreach (var m in s.All) if (m != this) { var d = (m.Position - e.Position).Flat(); float apart = Maths.AngleDelta(mine, MathF.Atan2(d.X, d.Z)); if (MathF.Abs(apart) < share) push -= MathF.Sign(apart == 0 ? side : apart) * (share - MathF.Abs(apart)) * .5f; }
                if (MathF.Abs(push) < .08f) push = side * .22f; float radius = (3.3f + number % 3 * .55f) * MathF.Max(1, size * .85f), angle = mine + Math.Clamp(push, -.6f, .6f); var at = e.Position + new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)) * radius;
                if (!Nav.Stand(at, out at, 1.2f) || !Nav.Straight(Position, at)) side = -side; Go(at, gap > radius + 3 ? Run : Walk * 1.1f);
                if (Time.Now > bored) { bored = Time.Now + Dice.Range(4f, 9f); side = Dice.Chance(.5f) ? 1 : -1; if (gap > 2.4f * size && Dice.Chance(.6f)) { Halt(); f.Perform(f.Stance == Stance.Heavy ? "roar" : "taunt"); } }
                yield return .2f; continue;
            }
            if (a == null) { Step = "closes in"; if (gap < want.X) Go(Position - to * 2, Walk * 1.4f); else Go(e.Position - to * MathF.Max(0, want.Y * .7f), gap > want.Y + 2.5f ? Run : Maths.Lerp(Walk, Run, .4f)); yield return 0; continue; }
            // Not into a blow that lands first, and not at the same moment as the next one
            if (!shoots && (f.Menace is { } m0 && m0.Arrives < f.Delay(a) + .1f && Dice.Chance(Skill) || Time.Now < Around(e).Blow)) { Step = "waits for an opening"; yield return .08f; continue; }
            Around(e).Blow = Time.Now + Maths.Lerp(1, .3f, Skill); Halt(); Step = a.Clip; if (!f.Strike(a, e)) { yield return .1f; continue; }
            if (a.Rest > 0) { used.RemoveAll(u => u.what == a); used.Add((a, Time.Now + a.Rest)); }
            for (int next = f.Light.IndexOf(a) + 1; next > 0 && next < f.Light.Count && Dice.Chance(Skill * .8f);) // and another one right after it
            {
                bool more = false; for (int k = 0; k < 14 && f.Attacking && !more; ++k) { yield return 0; if (Enemy == e && Gap(e) < f.Reach(f.Light[next]) + f.Step) more = f.Strike(f.Light[next], e); } if (!more) break; Step = f.Light[next].Clip; ++next;
            }
            while (f.Busy) yield return 0; Yield(Maths.Lerp(2.6f, .7f, Skill) * Dice.Range(.7f, 1.3f)); if (!shoots && Dice.Chance(.3f) && Gap(e) < 1.5f * size) f.Dodge();
        }
    }
    IEnumerable<float> Shooting()
    {
        var gun = Get<Gun>() ?? Node.Below<Gun>().FirstOrDefault(); if (gun == null) { Log.Error($"{Node.Path}: Shoot needs a Gun"); yield break; }
        gun.Owner ??= Node; var aim = gun.Aim; Vector3 error = default; gun.Aim = () => (gun.End, Enemy is { } e ? Last + Vector3.UnitY * (e.Get<Character>()?.Height ?? 1.7f) * .62f + error - gun.End : Node.Forward); bool placed = false; float near = walker.Near; walker.Near = .2f; // half a step short of cover is no cover
        try
        {
            while (Enemy is { } e)
            {
                Face(e.Node); bool others = false; foreach (var m in Around(e).All) others |= m != this && m.now?.Name == "shoot"; var eye = Last + Vector3.UnitY * 1.6f;
                if (!placed)
                {
                    // Around the side while somebody else keeps him busy, otherwise the nearest thing to hide behind
                    placed = true; bool flank = others && Dice.Chance(.4f); var aside = Vector3.Cross((Position - Last).Flat().Unit(), Vector3.UnitY) * (Dice.Chance(.5f) ? 1 : -1); Duck(false);
                    if (flank && new Place(Last, 16) { Of = Last, Least = 6, Most = 16, Side = aside, HiddenFrom = eye, For = this }.Find(out var at) || Nav.Cover(Position, Last, out at, 14, p => !Taken(p, 1.2f))) { Step = flank ? "goes around the side" : "runs to cover"; Go(at, true); if (Far > 9) Face((Node?)null); foreach (var w in Until(8)) yield return w; Face(e.Node); }
                }
                Step = Physics.Clear(eye, Position + Vector3.UnitY * .75f, Nav.Mask) ? "in the open" : "in cover"; Duck(true); if (gun.Magazine > 0 && gun.Loaded < gun.Magazine * .4f) { gun.Reload(); while (gun.Reloading) yield return .1f; } yield return Dice.Range(.5f, Maths.Lerp(2.4f, 1.1f, Skill));
                // Over what it hides behind, or a step out from behind a wall
                Duck(false); Vector3? back = null; var side = Vector3.Cross(Vector3.UnitY, (Last - Position).Flat().Unit()); bool Free(Vector3 step, float high) => Physics.Clear(eye, Position + step + Vector3.UnitY * high, Nav.Mask);
                if (!Free(default, 1.55f)) foreach (var step in (ReadOnlySpan<Vector3>)[side * 1.1f, -side * 1.1f]) if (back == null && Free(step, 1.4f)) { back = Position; Step = "steps out"; Go(Position + step); }
                if (back != null) foreach (var w in Until(1.5f)) yield return w;
                Step = "shoots"; yield return .35f;
                for (int i = Dice.Range(2, 5); i > 0 && Unseen < 2 && gun.Loaded != 0; --i) { error = Dice.Direction * Far * Maths.Lerp(.05f, .012f, Skill); gun.Trigger = true; yield return Dice.Range(.12f, .5f); gun.Trigger = false; yield return Dice.Range(.25f, .6f); }
                if (Dice.Chance(Hurt ? .8f : .3f) || Unseen > 2) placed = false; else if (back is { } b) { Step = "steps back"; Go(b, true); foreach (var w in Until(1.5f)) yield return w; }
            }
        }
        finally { gun.Trigger = false; gun.Aim = aim; walker.Near = near; Duck(false); }
    }
    /// <summary>Crouches, for figures whose Moves know "low".</summary>
    void Duck(bool low) { if (figure is { Moves: not null } f) f["low"] = low; }
}
